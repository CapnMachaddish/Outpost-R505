using System.Linq;
using System.Numerics;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.GhostEvents;
using Content.Server._WG.PlanetPois;
using Content.Server._WG.Remade.Monolith;
using Content.Server._WG.SectorControl.Components;
using Content.Server._WG.TradeGoods.Components;
using Content.Server.Station.Components;
using Content.Server.Station.Systems;
using Content.Server.Warps;
using Content.Shared._Mono.Company;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Ghost;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.NpcCrew;
using Content.Shared._WG.Planets;
using Content.Shared._WG.SectorControl;
using Content.Shared.Roles;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Ghost;

// Hulls, and the places of the menu's Places tab: which there are, who may see them and what section each is in.
public sealed partial class GhostOrbitSystem
{
    [Dependency] private StationJobsSystem _stationJobs = default!;
    [Dependency] private StationSystem _station = default!;
    [Dependency] private WGLivePeopleSystem _people = default!;

    /// <summary>Hulls with an open warp point, and those whose every warp point is for admins only.</summary>
    private readonly HashSet<EntityUid> _openHulls = new();
    private readonly HashSet<EntityUid> _hiddenHulls = new();

    /// <summary>Hulls that are nobody's ship and have something listed aboard.</summary>
    private readonly HashSet<EntityUid> _visited = new();

    /// <summary>Where the sections name a station, an entity prototype or a kind of place.</summary>
    private readonly Dictionary<string, WGGhostPlacesPrototype> _sectionByStation = new();
    private readonly Dictionary<string, WGGhostPlacesPrototype> _sectionByEntity = new();
    private readonly Dictionary<WGGhostPlaceKind, WGGhostPlacesPrototype> _sectionByKind = new();
    private readonly Dictionary<string, string> _companyByStation = new();

    private void BeginPlaces()
    {
        _visited.Clear();
        _openHulls.Clear();
        _hiddenHulls.Clear();
        var warps = AllEntityQuery<WarpPointComponent, TransformComponent>();
        while (warps.MoveNext(out var uid, out var warp, out var xform))
        {
            // A thing with a warp opens no way to the place it lies in.
            if (xform.GridUid is { } grid && !IsObject(uid))
                (warp.AdminOnly ? _hiddenHulls : _openHulls).Add(grid);
        }

        _hiddenHulls.ExceptWith(_openHulls);

        _sectionByStation.Clear();
        _sectionByEntity.Clear();
        _sectionByKind.Clear();
        _companyByStation.Clear();
        foreach (var section in _proto.EnumeratePrototypes<WGGhostPlacesPrototype>())
        {
            foreach (var station in section.Stations)
            {
                _sectionByStation[station] = section;
            }

            foreach (var entity in section.Entities)
            {
                _sectionByEntity[entity] = section;
            }

            foreach (var (station, company) in section.Companies)
            {
                _companyByStation[station] = company;
            }

            if (section.Kind is { } kind)
                _sectionByKind[kind] = section;
        }
    }

    /// <summary>
    /// Whether a hull is for admins only: every warp point on it is, its point of interest says so, or it belongs to an
    /// encounter that is kept off the map. So is a cloaked one that is nobody's ship. Every way to tell a ghost of a hull
    /// asks here.
    /// </summary>
    private bool HullHidden(EntityUid grid)
    {
        return _hiddenHulls.Contains(grid) || _people.AdminPlace(grid)
            || TryComp<WGEncounterGridComponent>(grid, out var marker) && TryComp<WGEncounterComponent>(marker.Encounter, out var encounter) && encounter.Hidden
            || !IsShip(grid) && _people.Cloaked(grid);
    }

    /// <summary>Whether a grid is somebody's ship. A station, an outpost or a planet's ground is a place instead.</summary>
    private bool IsShip(EntityUid grid)
    {
        return HasComp<MapGridComponent>(grid) && !HasComp<MapComponent>(grid)
            && (HasComp<ShuttleDeedComponent>(grid) || HasComp<ShipOwnershipComponent>(grid));
    }

    /// <summary>
    /// Fills in the ship or place a target is aboard, and notes the place. Ordinary ghosts aren't told of a hull only
    /// admins may warp to.
    /// </summary>
    private void SetHull(ref GhostOrbitTarget target, EntityUid? grid, bool isAdmin)
    {
        if (grid is not { } hull || HasComp<MapComponent>(hull) || !isAdmin && HullHidden(hull))
            return;

        // A nameless hull, such as a rock, has nothing to be listed by.
        if (!IsShip(hull))
        {
            if (string.IsNullOrWhiteSpace(HullName(hull)))
                return;

            _visited.Add(hull);
        }

        target.Hull = GetNetEntity(hull);
    }

    /// <summary>A hull's name: a ship's own, or the station a place belongs to.</summary>
    private string HullName(EntityUid grid)
    {
        return !IsShip(grid) && _station.GetOwningStation(grid) is { } station ? Name(station) : Name(grid);
    }

    /// <summary>The middle of a hull, whose origin can lie off it.</summary>
    private Vector2 HullCentre(EntityUid grid, TransformComponent xform)
    {
        return TryComp<MapGridComponent>(grid, out var comp)
            ? Rounded(Vector2.Transform(comp.LocalAABB.Center, _transform.GetWorldMatrix(xform)))
            : Rounded(_transform.GetWorldPosition(xform));
    }

    /// <summary>
    /// Every station and anchor, and every other named hull with something listed aboard. Runs after whatever could be
    /// aboard has been listed.
    /// </summary>
    private void AddPlaces(List<GhostOrbitTarget> targets, HashSet<EntityUid> seen, bool isAdmin)
    {
        var query = AllEntityQuery<MapGridComponent, TransformComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out _, out var xform, out var meta))
        {
            if ((_visited.Contains(uid) || IsPublicPlace(uid, xform)) && MayBePlace(uid, xform, meta, isAdmin) && seen.Add(uid))
                targets.Add(PlaceTarget(uid, xform, isAdmin));
        }
    }

    /// <summary>Whether a grid can be listed as a place for this viewer, once there is a reason to.</summary>
    private bool MayBePlace(EntityUid uid, TransformComponent xform, MetaDataComponent meta, bool isAdmin)
    {
        return HasComp<MapGridComponent>(uid) && !HasComp<MapComponent>(uid) && !IsShip(uid) && Listable(uid, xform, meta)
            && (isAdmin || !HullHidden(uid)) && !string.IsNullOrWhiteSpace(HullName(uid));
    }

    /// <summary>Whether a place is listed with nobody there. One on a world's ground needs an open warp point for that.</summary>
    private bool IsPublicPlace(EntityUid grid, TransformComponent xform)
    {
        return _openHulls.Contains(grid) || HasComp<WGLatticeAnchorStationComponent>(grid)
            || !OnGround(xform) && _people.IsStation(grid);
    }

    private bool OnGround(TransformComponent xform)
    {
        return HasComp<WGPlanetLayerComponent>(xform.MapUid) && !HasComp<WGOrbitLayerComponent>(xform.MapUid);
    }

    private GhostOrbitTarget PlaceTarget(EntityUid uid, TransformComponent xform, bool isAdmin)
    {
        var target = new GhostOrbitTarget
        {
            Entity = GetNetEntity(uid),
            Name = HullName(uid),
            Category = GhostOrbitCategory.Place,
            Followers = CountFollowers(uid, isAdmin),
            AdminOnly = HullHidden(uid),
            Hull = GetNetEntity(uid),
        };
        var station = CompOrNull<WGTradeStationComponent>(uid)?.Id;
        SetCompany(ref target, PlaceCompany(uid, station));
        SetPlace(ref target, xform);
        target.Position = HullCentre(uid, xform);

        var kind = HasComp<WGLatticeAnchorStationComponent>(uid) ? WGGhostPlaceKind.Anchor
            : OnGround(xform) ? WGGhostPlaceKind.PlanetSite
            : target.Faction != null ? WGGhostPlaceKind.Faction
            : _people.IsStation(uid) ? WGGhostPlaceKind.Station
            : WGGhostPlaceKind.Other;
        target.Section = SectionOf(kind);
        if (station != null && _sectionByStation.TryGetValue(station, out var named))
            target.Section = named.ID;
        return target;
    }

    private ProtoId<WGGhostPlacesPrototype>? SectionOf(WGGhostPlaceKind kind)
    {
        if (_sectionByKind.TryGetValue(kind, out var section))
            return section.ID;

        return null;
    }

    /// <summary>The company a place flies for: the one it is put down for, its grid's own, or the one most of its jobs belong to.</summary>
    private string? PlaceCompany(EntityUid grid, string? station)
    {
        if (station != null && _companyByStation.TryGetValue(station, out var named))
            return named;
        if (CompOrNull<CompanyComponent>(grid)?.CompanyName.Id is { } own && WGCompanyFamily.Of(own).Length > 0)
            return own;
        if (_station.GetOwningStation(grid) is not { } owner || !HasComp<StationJobsComponent>(owner))
            return null;

        var jobs = new Dictionary<string, int>();
        foreach (var id in _stationJobs.GetJobs(owner).Keys)
        {
            if (!_proto.TryIndex(id, out JobPrototype? job))
                continue;

            var family = WGCompanyFamily.Of(job.AssignedCompany.Id);
            if (family.Length > 0)
                jobs[family] = jobs.GetValueOrDefault(family) + 1;
        }

        return jobs.Count == 0 ? null : jobs.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key, StringComparer.Ordinal).First().Key;
    }

    /// <summary>
    /// What holds the sector's cells for a faction: ADS nodes and Reaver strongholds, which the sector map shows and names
    /// too. One kept off the map is for admins.
    /// </summary>
    private void AddHeldPlaces(List<GhostOrbitTarget> targets, HashSet<EntityUid> seen, bool isAdmin)
    {
        var sources = new Dictionary<EntityUid, ProtoId<WGSectorFactionPrototype>>();
        var maps = AllEntityQuery<WGSectorTerritoryComponent>();
        while (maps.MoveNext(out _, out var territory))
        {
            foreach (var claim in territory.Claims.Values)
            {
                foreach (var source in claim.Sources)
                {
                    sources.TryAdd(source, claim.Faction);
                }
            }
        }

        foreach (var (source, faction) in sources)
        {
            if (!TryComp<WGEncounterComponent>(source, out var held) || held.Resolution != null)
                continue;

            // The encounter itself is only a point; its first ship is what holds the cell.
            var ship = held.Ships.Values.Select(state => state.Grid).FirstOrDefault(grid => grid.Valid && !TerminatingOrDeleted(grid));
            var uid = ship.Valid ? ship : source;
            var hidden = held.Hidden || _people.Cloaked(uid);
            var xform = Transform(uid);
            if (hidden && !isAdmin || !Listable(uid, xform, MetaData(uid)) || !seen.Add(uid))
                continue;

            var target = new GhostOrbitTarget
            {
                Entity = GetNetEntity(uid),
                Name = held.Name.Length > 0 ? held.Name : Name(uid),
                Category = GhostOrbitCategory.Place,
                Followers = CountFollowers(uid, isAdmin),
                AdminOnly = hidden,
                Section = SectionOf(WGGhostPlaceKind.Anchor),
            };
            if (ship.Valid)
                target.Hull = target.Entity;
            if (_proto.TryIndex(faction, out var side))
                SetCompany(ref target, side.Company?.Id);
            SetPlace(ref target, xform);
            targets.Add(target);
        }
    }

    /// <summary>
    /// Everything else with a warp of its own. A named point in a place goes with that place. The rest are the sector's
    /// worlds, loose points and things that can be followed, such as a vehicle or the nuclear disk.
    /// </summary>
    private void AddWarpPoints(List<GhostOrbitTarget> targets, HashSet<EntityUid> seen, bool isAdmin)
    {
        var query = AllEntityQuery<WarpPointComponent, TransformComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out var warp, out var xform, out var meta))
        {
            if (WarpTarget(uid, warp, xform, meta, isAdmin) is { } target && seen.Add(uid))
                targets.Add(target);
        }

        // One that isn't singing yet is no event, but can still be found.
        var scions = AllEntityQuery<WGMonolithComponent, TransformComponent, MetaDataComponent>();
        while (scions.MoveNext(out var uid, out _, out var xform, out var meta))
        {
            if (!InterestActive(uid) && Listable(uid, xform, meta) && seen.Add(uid))
                targets.Add(ScionTarget(uid, xform, meta, isAdmin));
        }
    }

    /// <summary>A warp point as the place, spot or thing it is. Null when it isn't listed for this viewer.</summary>
    private GhostOrbitTarget? WarpTarget(EntityUid uid, WarpPointComponent warp, TransformComponent xform, MetaDataComponent meta, bool isAdmin)
    {
        var isObject = IsObject(uid);

        // A ship's own points are its hull; what is parked on it is not.
        if (warp.AdminOnly && !isAdmin || !isObject && xform.GridUid is { } grid && (IsShip(grid) || !isAdmin && HullHidden(grid)))
            return null;
        if (!Listable(uid, xform, meta) || meta.EntityPrototype?.ID == OrbitMarker.Id)
            return null;

        var target = new GhostOrbitTarget
        {
            Entity = GetNetEntity(uid),
            Name = warp.Location ?? meta.EntityName,
            Prototype = meta.EntityPrototype?.ID,
            Followers = CountFollowers(uid, isAdmin),
            AdminOnly = warp.AdminOnly,
        };
        SetPlace(ref target, xform);
        SetHull(ref target, xform.GridUid, isAdmin);

        if (meta.EntityPrototype is { } prototype && _sectionByEntity.TryGetValue(prototype.ID, out var named))
        {
            target.Category = GhostOrbitCategory.Place;
            target.Section = named.ID;
        }
        else if (isObject)
        {
            target.Category = GhostOrbitCategory.Object;
            target.Section = SectionOf(WGGhostPlaceKind.Object);
        }
        else if (target.Hull.Valid)
            target.Category = GhostOrbitCategory.Location;
        else
        {
            target.Category = GhostOrbitCategory.Place;
            target.Section = SectionOf(OnGround(xform) ? WGGhostPlaceKind.PlanetSite : WGGhostPlaceKind.Other);
        }

        return target;
    }

    /// <summary>A quiet Scion, listed as a thing.</summary>
    private GhostOrbitTarget ScionTarget(EntityUid uid, TransformComponent xform, MetaDataComponent meta, bool isAdmin)
    {
        var target = new GhostOrbitTarget
        {
            Entity = GetNetEntity(uid),
            Name = meta.EntityName,
            Category = GhostOrbitCategory.Object,
            Detail = GameModeDetail(uid),
            Prototype = meta.EntityPrototype?.ID,
            Followers = CountFollowers(uid, isAdmin),
            Section = SectionOf(WGGhostPlaceKind.Object),
        };
        SetPlace(ref target, xform);
        SetHull(ref target, xform.GridUid, isAdmin);
        return target;
    }

    /// <summary>
    /// A place, a thing or an event as it is now, for a menu that watches it. As itself before as what is happening with it.
    /// Only the few lists it could be in are gone through.
    /// </summary>
    private GhostOrbitTarget? OtherTarget(EntityUid uid, TransformComponent xform, bool isAdmin)
    {
        var meta = MetaData(uid);
        if (TryComp<WarpPointComponent>(uid, out var warp) && WarpTarget(uid, warp, xform, meta, isAdmin) is { } point)
            return point;
        if (HasComp<WGMonolithComponent>(uid) && !InterestActive(uid))
            return ScionTarget(uid, xform, meta, isAdmin);

        var rows = new List<GhostOrbitTarget>();
        if (HasComp<WGPoiSignalComponent>(uid))
            AddPlanetPois(rows, new HashSet<EntityUid>(), isAdmin);
        else if (HasComp<WGEncounterComponent>(uid) || HasComp<WGEncounterGridComponent>(uid))
            AddHeldPlaces(rows, new HashSet<EntityUid>(), isAdmin);
        if (Find() is { } listed)
            return listed;

        // A hull that is only listed for who is aboard is one only while the list has it.
        if (MayBePlace(uid, xform, meta, isAdmin) && (IsPublicPlace(uid, xform) || InList(uid, isAdmin)))
            return PlaceTarget(uid, xform, isAdmin);

        AddInterests(rows, new HashSet<EntityUid>(), isAdmin);
        return Find();

        GhostOrbitTarget? Find()
        {
            var net = GetNetEntity(uid);
            foreach (var row in rows)
            {
                if (row.Entity == net)
                    return row;
            }

            return null;
        }
    }

    private bool InList(EntityUid uid, bool isAdmin)
    {
        var net = GetNetEntity(uid);
        foreach (var target in SharedList(EntityUid.Invalid, isAdmin, npcs: false).Targets)
        {
            if (target.Entity == net && target.Category == GhostOrbitCategory.Place)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Whether a warp point is a thing in the world, such as a bomb, and not a marker that names a spot. The Lattice puts one
    /// on each anchor core, which stands for its station.
    /// </summary>
    private bool IsObject(EntityUid uid)
    {
        return HasComp<PhysicsComponent>(uid) && !HasComp<WGLatticeAnchorComponent>(uid) && !HasComp<MapGridComponent>(uid);
    }
}
