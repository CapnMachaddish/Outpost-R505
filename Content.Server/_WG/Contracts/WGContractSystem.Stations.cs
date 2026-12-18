using System.Linq;
using Content.Server._NF.GameRule;
using Content.Server._WG.PoiArrivals;
using Content.Server.Warps;
using Content.Shared._Mono.Company;
using Content.Shared._WG.Contracts;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.Station.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Contracts;

/// <summary>Finding contractors' stations, the board, and where cargo is handed out.</summary>
public sealed partial class WGContractSystem
{
    /// <summary>Each contractor in the round and its home station: the first of its maps that exists.</summary>
    public Dictionary<string, EntityUid> ContractorHomes()
    {
        // Called many times a tick and scans every station, so cached briefly and dropped when a station comes, goes or arrives.
        var now = _timing.CurTime;
        var stations = EntityManager.Count<StationDataComponent>();
        var arriving = EntityManager.Count<WGPoiArrivalComponent>();
        if (_homes != null && stations == _homesStations && arriving == _homesArriving && now >= _homesAt && now - _homesAt < HomesLifetime
            && _homes.Values.All(home => !TerminatingOrDeleted(home)))
            return new Dictionary<string, EntityUid>(_homes);

        var homes = new Dictionary<string, EntityUid>();
        foreach (var contractor in _proto.EnumeratePrototypes<WGContractorPrototype>())
        {
            foreach (var map in contractor.Stations)
            {
                if (StationOf(map) is not { } station)
                    continue;

                homes[contractor.ID] = station;
                break;
            }
        }

        _homes = homes;
        _homesStations = stations;
        _homesArriving = arriving;
        _homesAt = now;
        return new Dictionary<string, EntityUid>(homes);
    }

    /// <summary>How long the contractors' stations are kept before they are looked up again.</summary>
    private static readonly TimeSpan HomesLifetime = TimeSpan.FromSeconds(2);

    /// <summary>The contractors' stations last looked up, how many stations and grids still jumping in there were then, and when.</summary>
    private Dictionary<string, EntityUid>? _homes;
    private int _homesStations;
    private int _homesArriving;
    private TimeSpan _homesAt;

    /// <summary>The round's station for a game map, matched by name.</summary>
    public EntityUid? StationOf(string map)
    {
        if (!_proto.TryIndex<Content.Shared.Maps.GameMapPrototype>(map, out var gameMap))
            return null;

        var names = new HashSet<string> { gameMap.MapName };
        if (_proto.TryIndex<PointOfInterestPrototype>(map, out var poi))
            names.Add(poi.Name);

        var query = EntityQueryEnumerator<StationDataComponent>();
        while (query.MoveNext(out var uid, out var data))
        {
            // A station still jumping into the sector isn't open for business yet.
            if (names.Contains(MetaData(uid).EntityName) && !data.Grids.Any(grid => HasComp<WGPoiArrivalComponent>(grid)))
                return uid;
        }

        return null;
    }

    // The lookups below count what is paused too: a station in stasis is still open for business.

    /// <summary>The station the public board at Caelestinus stands on, where board pickups and drop-offs are; no board, no offers.</summary>
    public EntityUid? BoardStation()
    {
        var query = AllEntityQuery<WGContractBoardComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var board, out _))
        {
            if (board.Board == WGContractBoards.Central && _station.GetOwningStation(uid) is { } station)
                return station;
        }

        return null;
    }

    /// <summary>What makes a tile no place for cargo: walls, tables, machines, racks and crates.</summary>
    private const CollisionGroup CargoBlockers = CollisionGroup.Impassable | CollisionGroup.MidImpassable | CollisionGroup.LowImpassable;

    /// <summary>How far, in tiles walked, cargo may be placed from where it was meant to go.</summary>
    private const int DropSearchTiles = 400;

    /// <summary>Where a board hands out cargo: its nearest drop, else the floor in front of it.</summary>
    private EntityCoordinates? BoardDrop(EntityUid board)
    {
        if (TerminatingOrDeleted(board) || Transform(board) is not { GridUid: { } grid } xform
            || !TryComp<MapGridComponent>(grid, out var gridComp))
            return null;

        if (NearestDrop(grid, xform.Coordinates, 8f) is { } drop)
            return ClearTileNear(grid, gridComp, drop);

        var front = xform.LocalRotation.RotateVec(new System.Numerics.Vector2(0f, -1f));
        return ClearTileNear(grid, gridComp, xform.Coordinates, front, skipStart: true);
    }

    /// <summary>Whether a station is home to a faction's contractor, so deliveries there stay with the faction.</summary>
    private bool HousesFaction(EntityUid station)
    {
        var homes = ContractorHomes();
        return _proto.EnumeratePrototypes<WGContractorPrototype>()
            .Any(c => c.Companies.Count > 0 && homes.TryGetValue(c.ID, out var home) && home == station);
    }

    /// <summary>Hands delivered goods to a faction station: into its material silo, else into a receiving crate at its pad.</summary>
    private void Receive(EntityUid station, EntityUid goods, List<ProtoId<CompanyPrototype>> companies, ref EntityUid? crate)
    {
        if (Stock(station, goods))
            return;

        if (Anchor(station) is not { } at)
        {
            Del(goods);
            return;
        }

        // The pad's standing crate takes the goods while it has room; a full one gets a fresh crate beside it.
        crate ??= PadCrate(at, companies);
        if (crate is { } standing && _entityStorage.Insert(goods, standing))
            return;

        crate = Spawn(ReceivingCrate, at);
        var lockComp = EnsureComp<WGContractReceivingComponent>(crate.Value);
        lockComp.Companies = companies;
        Dirty(crate.Value, lockComp);
        // Anchored, and only its faction may unanchor or pull it, so outsiders can't haul it off to sell.
        _transform.AnchorEntity(crate.Value);
        if (!_entityStorage.Insert(goods, crate.Value))
            Del(goods);
    }

    /// <summary>Puts delivered goods into a station's material silo; false if it has none or won't take them.</summary>
    private bool Stock(EntityUid station, EntityUid goods)
    {
        return SiloOf(station) is { } silo && _materials.TryInsertMaterialEntity(silo, goods, silo);
    }

    /// <summary>A receiving crate already standing at the pad for the same factions.</summary>
    private EntityUid? PadCrate(EntityCoordinates at, List<ProtoId<CompanyPrototype>> companies)
    {
        var pad = _transform.ToMapCoordinates(at);
        var crates = AllEntityQuery<WGContractReceivingComponent, TransformComponent>();
        while (crates.MoveNext(out var uid, out var comp, out var xform))
        {
            if (xform.Anchored && xform.MapID == pad.MapId && comp.Companies.ToHashSet().SetEquals(companies)
                && (_transform.GetWorldPosition(xform) - pad.Position).Length() < 1.5f)
                return uid;
        }

        return null;
    }

    /// <summary>Who may open a station's receiving crate: the delivering contractor's faction, else every faction homed there.</summary>
    private List<ProtoId<CompanyPrototype>> ReceivingCompanies(EntityUid station, WGContract contract)
    {
        var contractor = _proto.Index(_proto.Index(contract.Prototype).Contractor);
        if (contractor.Companies.Count > 0)
            return new List<ProtoId<CompanyPrototype>>(contractor.Companies);

        var homes = ContractorHomes();
        return _proto.EnumeratePrototypes<WGContractorPrototype>()
            .Where(c => c.Companies.Count > 0 && homes.TryGetValue(c.ID, out var home) && home == station)
            .SelectMany(c => c.Companies).Distinct().ToList();
    }

    /// <summary>The station's material silo, if it has one.</summary>
    private EntityUid? SiloOf(EntityUid station)
    {
        var silos = AllEntityQuery<Content.Shared.Materials.OreSilo.OreSiloComponent, TransformComponent>();
        while (silos.MoveNext(out var uid, out _, out var xform))
        {
            if (_station.GetOwningStation(uid, xform) == station)
                return uid;
        }

        return null;
    }

    /// <summary>The world position of the middle of a station's largest grid.</summary>
    private System.Numerics.Vector2? StationCentre(EntityUid station)
    {
        return _station.GetLargestGrid(station) is { } main && TryComp<MapGridComponent>(main, out var mainGrid)
            ? _transform.GetWorldMatrix(main).TransformBox(mainGrid.LocalAABB).Center
            : null;
    }

    /// <summary>Where a station hands out cargo: its central drop, else its warp point, else its centre.</summary>
    private EntityCoordinates? Anchor(EntityUid station)
    {
        EntityCoordinates? start = null;
        var centre = StationCentre(station) ?? System.Numerics.Vector2.Zero;
        var best = float.MaxValue;
        var drops = AllEntityQuery<WGContractDropComponent, TransformComponent>();
        while (drops.MoveNext(out var uid, out _, out var xform))
        {
            if (_station.GetOwningStation(uid, xform) != station)
                continue;

            var distance = (_transform.GetWorldPosition(xform) - centre).LengthSquared();
            if (distance >= best)
                continue;

            best = distance;
            start = xform.Coordinates;
        }

        var warps = AllEntityQuery<WarpPointComponent, TransformComponent>();
        while (start == null && warps.MoveNext(out var uid, out var warp, out var xform))
        {
            if (!warp.AdminOnly && _station.GetOwningStation(uid, xform) == station)
                start = xform.Coordinates;
        }

        if (_station.GetLargestGrid(station) is not { } largest || !TryComp<MapGridComponent>(largest, out var largestComp))
            return null;

        start ??= _map.GridTileToLocal(largest, largestComp, _map.TileIndicesFor(largest, largestComp,
            new EntityCoordinates(largest, largestComp.LocalAABB.Center)));
        if (start.Value.EntityId is not { Valid: true } startGrid || !TryComp<MapGridComponent>(startGrid, out var startComp))
        {
            startGrid = largest;
            startComp = largestComp;
        }

        return ClearTileNear(startGrid, startComp, start.Value);
    }

    /// <summary>The contract drop marker on a grid nearest a point, within a range.</summary>
    private EntityCoordinates? NearestDrop(EntityUid grid, EntityCoordinates near, float range)
    {
        EntityCoordinates? best = null;
        var bestDistance = range;
        var drops = AllEntityQuery<WGContractDropComponent, TransformComponent>();
        while (drops.MoveNext(out _, out _, out var xform))
        {
            if (xform.GridUid != grid || !xform.Coordinates.TryDistance(EntityManager, _transform, near, out var distance)
                || distance > bestDistance)
                continue;

            bestDistance = distance;
            best = xform.Coordinates;
        }

        return best;
    }

    /// <summary>Whether cargo can be left on a tile: floor with nothing solid on it.</summary>
    private bool IsClearTile(EntityUid grid, MapGridComponent comp, Vector2i index)
    {
        return _map.TryGetTileRef(grid, comp, index, out var tile) && !_turf.IsSpace(tile)
               && !_turf.IsTileBlocked(grid, index, CargoBlockers, comp);
    }

    /// <summary>The nearest clear floor tile to a point, walked out to in a fixed order without crossing walls.</summary>
    private EntityCoordinates? ClearTileNear(EntityUid grid, MapGridComponent comp, EntityCoordinates near,
        System.Numerics.Vector2? first = null, bool skipStart = false)
    {
        var start = _map.TileIndicesFor(grid, comp, near);
        var directions = new List<Vector2i> { new(0, -1), new(1, 0), new(0, 1), new(-1, 0) };
        if (first is { } toward && toward.LengthSquared() > 0.01f)
        {
            var preferred = new Vector2i((int) MathF.Round(toward.X), (int) MathF.Round(toward.Y));
            if (directions.Remove(preferred))
                directions.Insert(0, preferred);
        }

        var seen = new HashSet<Vector2i> { start };
        var queue = new Queue<Vector2i>();
        queue.Enqueue(start);
        while (queue.Count > 0 && seen.Count <= DropSearchTiles)
        {
            var tile = queue.Dequeue();
            if ((tile != start || !skipStart) && IsClearTile(grid, comp, tile))
                return _map.GridTileToLocal(grid, comp, tile);

            foreach (var direction in directions)
            {
                var next = tile + direction;
                if (!seen.Add(next) || !_map.TryGetTileRef(grid, comp, next, out var nextTile) || _turf.IsSpace(nextTile)
                    || _turf.IsTileBlocked(grid, next, CollisionGroup.Impassable, comp))
                    continue;

                queue.Enqueue(next);
            }
        }

        return null;
    }

    /// <summary>Metres between two stations' largest grids.</summary>
    private float Distance(EntityUid a, EntityUid b)
    {
        if (_station.GetLargestGrid(a) is not { } gridA || _station.GetLargestGrid(b) is not { } gridB)
            return 0f;

        var posA = _transform.GetMapCoordinates(gridA);
        var posB = _transform.GetMapCoordinates(gridB);
        return posA.MapId == posB.MapId ? (posA.Position - posB.Position).Length() : 0f;
    }

    public string StationName(EntityUid? station)
    {
        return station is { } uid && !TerminatingOrDeleted(uid) ? Name(uid) : Loc.GetString("wg-contract-station-unknown");
    }
}
