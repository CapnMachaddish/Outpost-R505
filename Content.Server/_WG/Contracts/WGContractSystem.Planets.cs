using System.Linq;
using Content.Server._WG.Caverns;
using Content.Server._WG.PlanetPois;
using Content.Server._WG.Planets;
using Content.Server.Ghost.Roles.Components;
using Content.Shared._WG.Contracts;
using Content.Shared.Mobs.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;

namespace Content.Server._WG.Contracts;

/// <summary>Planetside contracts: a free site on one of the sector's worlds instead of a wreck, armed with the world's own wildlife.</summary>
public sealed partial class WGContractSystem
{
    [Dependency] private WGPlanetPoiSystem _pois = default!;
    [Dependency] private Content.Server.Parallax.BiomeSystem _biome = default!;
    [Dependency] private Content.Server.Salvage.SalvageSystem _salvage = default!;

    /// <summary>Worlds no contract is ever posted on. Carcinoma is a quarantined death world.</summary>
    public static readonly HashSet<string> ExcludedWorlds = new() { "WGSurfaceCarcinoma" };

    /// <summary>Tiles past a site's bounds that still count as setting a kit down on it.</summary>
    private const int KitMargin = 6;

    /// <summary>How close a player must be to a released site to keep what is left on it.</summary>
    private const float SiteKeepRange = 64f;

    /// <summary>Ground maps of worlds a planetside objective may use now, with a free site, by surface.</summary>
    private List<(EntityUid Ground, string World)> PlanetGrounds(WGContractPlanet planet)
    {
        var grounds = new List<(EntityUid, string)>();
        var networks = EntityQueryEnumerator<WGPlanetNetworkComponent>();
        while (networks.MoveNext(out var network))
        {
            string world = network.Surface;
            // A cavern chamber needs the world's cavern, not a free surface site.
            if (!WorldAllowed(planet, world) || !TryComp<WGPlanetPoiComponent>(network.GroundMap, out var record)
                || !record.NetworkReady || (planet.Cavern ? !HasCavern(network.GroundMap) : FreeSite(record) == null))
                continue;

            grounds.Add((network.GroundMap, world));
        }

        return grounds;
    }

    /// <summary>Whether a planetside objective may stand on a world at all.</summary>
    private bool WorldAllowed(WGContractPlanet planet, string world)
    {
        return !ExcludedWorlds.Contains(world) && (planet.Worlds.Count == 0 || planet.Worlds.Any(w => w.Id == world))
               && FaunaFor(world) != null;
    }

    /// <summary>What the contract's world pays against its template, from the world's fauna pool; 1 off a planet.</summary>
    public float HazardPay(WGContract contract)
    {
        return (contract.PlanetWorld ?? contract.QuarryWorld) is { } world && FaunaFor(world) is { } fauna ? fauna.HazardPay : 1f;
    }

    /// <summary>Most an objective's work may pay against its template; a hunt's quarry may stand on any world.</summary>
    public float MaxHazardPayFor(WGContractObjective objective)
    {
        if (objective is not WGContractHunt)
            return MaxHazardPay(objective.Planet);

        return _proto.EnumeratePrototypes<WGContractWorldFaunaPrototype>()
            .Where(fauna => !ExcludedWorlds.Contains(fauna.World.Id))
            .Select(fauna => fauna.HazardPay)
            .DefaultIfEmpty(1f)
            .Max();
    }

    /// <summary>The world whose ground or one of whose layers, such as its cavern, holds an entity; null off the worlds.</summary>
    private string? WorldOf(EntityUid uid)
    {
        if (Transform(uid).MapUid is not { } map)
            return null;

        var networks = EntityQueryEnumerator<WGPlanetNetworkComponent>();
        while (networks.MoveNext(out var network))
        {
            if (network.GroundMap == map || network.Layers.Contains(map) || network.LowerLayers.Contains(map)
                || TryComp<WGCavernGroundComponent>(network.GroundMap, out var cavern) && cavern.Cavern == map)
                return network.Surface;
        }

        return null;
    }

    /// <summary>Most any world a planetside objective may stand on pays against its template; 1 for work off a planet.</summary>
    public float MaxHazardPay(WGContractPlanet? planet)
    {
        if (planet == null)
            return 1f;

        return _proto.EnumeratePrototypes<WGContractWorldFaunaPrototype>()
            .Where(fauna => WorldAllowed(planet, fauna.World.Id))
            .Select(fauna => fauna.HazardPay)
            .DefaultIfEmpty(1f)
            .Max();
    }

    /// <summary>The world's fauna pool; a world without one takes no planetside contracts.</summary>
    private WGContractWorldFaunaPrototype? FaunaFor(string world)
    {
        return _proto.EnumeratePrototypes<WGContractWorldFaunaPrototype>().FirstOrDefault(p => p.World.Id == world);
    }

    /// <summary>
    /// A random site nobody holds or lives on, as expeditions take them. A site an expedition cleared is free too: a
    /// contract brings its own objectives, and the site's recovery only runs when an expedition console looks.
    /// </summary>
    private int? FreeSite(WGPlanetPoiComponent record)
    {
        var free = Enumerable.Range(0, record.Sites.Count)
            .Where(i => record.Sites[i] is { Expeditions: true, ExpeditionClaim: null, ContractClaim: null, City: false })
            .ToList();
        return free.Count == 0 ? null : _random.Pick(free);
    }

    /// <summary>Whether a planetside offer could claim a site now: its held one, or a free one on a world it allows.</summary>
    private bool SiteOpen(WGContract contract, WGContractPlanet planet)
    {
        return HeldSite(contract) != null || PlanetGrounds(planet).Count > 0;
    }

    /// <summary>Picks the world a planetside supply is for: any allowed world that is up, since it needs no site.</summary>
    private bool RollSupplyWorld(WGContract contract, WGContractPlanet planet)
    {
        var grounds = new List<(EntityUid Ground, string World)>();
        var networks = EntityQueryEnumerator<WGPlanetNetworkComponent>();
        while (networks.MoveNext(out var network))
        {
            string world = network.Surface;
            if (WorldAllowed(planet, world) && TryComp<WGPlanetPoiComponent>(network.GroundMap, out var record) && record.NetworkReady)
                grounds.Add((network.GroundMap, world));
        }

        if (grounds.Count == 0)
            return false;

        (contract.PlanetGround, contract.PlanetWorld) = _random.Pick(grounds);
        return true;
    }

    /// <summary>Picks the world a planetside offer is posted for.</summary>
    private bool RollPlanet(WGContract contract, WGContractPlanet planet)
    {
        // A chain link stays on the site its last link held, even with no other site free on that world.
        if (contract.PlanetWorld is { } held && HeldSite(contract) != null && WorldAllowed(planet, held))
            return true;

        contract.PreferredSite = null;
        var grounds = PlanetGrounds(planet);
        if (grounds.Count == 0)
            return false;

        var (ground, world) = _random.Pick(grounds);
        contract.PlanetGround = ground;
        contract.PlanetWorld = world;
        return true;
    }

    /// <summary>
    /// Claims a free site on the contract's world, clears what earlier work left on it and arms it with natives; the
    /// ground's grid, or null.
    /// </summary>
    private Entity<MapGridComponent>? ClaimSite(WGContract contract, WGContractPlanet planet, int tier, bool boss)
    {
        if (planet.Cavern)
            return ClaimCavern(contract, planet, tier, boss);

        if (HeldSite(contract) is not { } index)
        {
            // The world picked at posting may have filled up since; another allowed one will do.
            if (contract.PlanetGround is not { } picked || !TryComp<WGPlanetPoiComponent>(picked, out var pickedRecord)
                || FreeSite(pickedRecord) == null)
            {
                if (!RollPlanet(contract, planet))
                    return null;
            }

            if (FreeSite(Comp<WGPlanetPoiComponent>(contract.PlanetGround!.Value)) is not { } free)
                return null;
            index = free;
        }

        var ground = contract.PlanetGround!.Value;
        var record = Comp<WGPlanetPoiComponent>(ground);
        if (ExcludedWorlds.Contains(contract.PlanetWorld ?? string.Empty) || !TryComp<MapGridComponent>(ground, out var grid))
            return null;

        var site = record.Sites[index];
        site.ContractClaim = contract.Home;
        contract.PlanetSite = index;
        contract.SiteBounds = site.Bounds;
        var centre = (site.Bounds.BottomLeft + site.Bounds.TopRight) / 2;
        contract.Site = _transform.ToMapCoordinates(_map.GridTileToLocal(ground, grid, centre));

        // The ground loads round players; with nobody there yet, the site's terrain may not stand, so a spawn would find
        // no floor or end up inside rock laid later.
        if (TryComp<Content.Shared.Parallax.Biomes.BiomeComponent>(ground, out var biome))
            contract.HeldChunks = _biome.WgHoldArea((ground, biome, grid), site.Bounds);

        if (TryComp<WGPoiSignalComponent>(site.Signal, out var signal) && !signal.Revealed)
            _pois.Reveal((site.Signal, signal), null);

        contract.SiteFocus = SiteFocus((ground, grid), site.Bounds);
        ClearLeftovers(site);
        SpawnNatives(contract, (ground, grid), planet.Hostiles, tier, boss);
        return (ground, grid);
    }

    /// <summary>Removes what earlier work left standing on a site, so a new claim doesn't stack on it; corpses stay.</summary>
    private void ClearLeftovers(WGPlanetPoiSite site)
    {
        foreach (var uid in site.Leftovers)
        {
            if (!TerminatingOrDeleted(uid) && !_mobState.IsDead(uid))
                QueueDel(uid);
        }

        site.Leftovers.Clear();
    }

    /// <summary>The site held for a chain link, if it is still its own to take.</summary>
    private int? HeldSite(WGContract contract)
    {
        if (contract.PreferredSite is not { } index || contract.PlanetGround is not { } ground
            || !TryComp<WGPlanetPoiComponent>(ground, out var record) || index >= record.Sites.Count)
            return null;

        var site = record.Sites[index];
        return site.ExpeditionClaim == null && (site.ContractClaim == null || site.ContractClaim == contract.Home) ? index : null;
    }

    /// <summary>Holds a finished link's site for the next link of its chain.</summary>
    private void HoldSite(WGContract offer, EntityUid ground, string? world, int index)
    {
        if (world == null || ExcludedWorlds.Contains(world) || !TryComp<WGPlanetPoiComponent>(ground, out var record)
            || index >= record.Sites.Count || record.Sites[index].ExpeditionClaim != null
            || record.Sites[index].ContractClaim is { } other && other != offer.Home)
            return;

        offer.PlanetGround = ground;
        offer.PlanetWorld = world;
        offer.PreferredSite = index;
        record.Sites[index].ContractClaim = offer.Home;
    }

    /// <summary>Gives back a site held for a chain link nobody took.</summary>
    private void ReleaseHeld(WGContract offer)
    {
        if (offer.PreferredSite is { } index && offer.PlanetSite == null && offer.PlanetGround is { } ground
            && TryComp<WGPlanetPoiComponent>(ground, out var record) && index < record.Sites.Count
            && record.Sites[index].ContractClaim == offer.Home)
            record.Sites[index].ContractClaim = null;
    }

    /// <summary>Holds a chain link's site again after a failed start left the offer on the board, if nobody took it since.</summary>
    private void RestoreHeld(WGContract offer)
    {
        if (offer.PreferredSite is not { } index || offer.PlanetGround is not { } ground
            || !TryComp<WGPlanetPoiComponent>(ground, out var record) || index >= record.Sites.Count)
            return;

        var site = record.Sites[index];
        if (site.ExpeditionClaim == null && site.ContractClaim == null)
            site.ContractClaim = offer.Home;
    }

    /// <summary>
    /// Places native hostiles on the site: mostly common ones, tougher ones from tier 2, and one boss from tier 4 when
    /// asked for.
    /// </summary>
    private void SpawnNatives(WGContract contract, Entity<MapGridComponent> grid, Vector2i range, int tier, bool boss)
    {
        if (contract.PlanetWorld is not { } world || FaunaFor(world) is not { } fauna)
            return;

        var count = _random.Next(range.X, Math.Max(range.X, range.Y) + 1);
        var heavyChance = tier switch { <= 1 => 0f, 2 => 0.3f, 3 => 0.6f, _ => 0.75f };
        for (var i = 0; i < count; i++)
        {
            var pool = fauna.Heavy.Count > 0 && _random.Prob(heavyChance) ? fauna.Heavy : fauna.Light;
            PlaceNative(contract, grid, _random.Pick(pool));
        }

        if (boss && tier >= 4 && fauna.Boss.Count > 0)
            PlaceNative(contract, grid, _random.Pick(fauna.Boss));
    }

    /// <summary>Sets a native down a short walk from the objective, or from the site's buildings before it is placed.</summary>
    private void PlaceNative(WGContract contract, Entity<MapGridComponent> grid, string proto)
    {
        if (FreeTile(grid, contract.SiteBounds, ObjectiveTile(contract, grid) ?? contract.SiteFocus) is not { } tile)
            return;

        var uid = Spawn(proto, tile);
        // Contract hostiles are not ghost roles.
        RemComp<GhostTakeoverAvailableComponent>(uid);
        RemComp<GhostRoleComponent>(uid);
        contract.Spawned.Add(uid);
    }

    /// <summary>Each standing den with a player near breeds one of its world's common wildlife per interval, up to its cap.</summary>
    private void BreedDens(WGContract contract)
    {
        if (contract.PlanetWorld is not { } world || FaunaFor(world) is not { Light.Count: > 0 } fauna
            || (contract.CavernGrid ?? contract.PlanetGround) is not { } ground || !TryComp<MapGridComponent>(ground, out var grid))
            return;

        var now = _timing.CurTime;
        foreach (var den in contract.Targets)
        {
            if (TerminatingOrDeleted(den) || !TryComp<WGContractDenComponent>(den, out var breed))
                continue;

            breed.Brood.RemoveAll(Cleared);
            if (!PlayerNear(_transform.GetMapCoordinates(den), breed.Range, living: true))
            {
                breed.NextBirth = null;
                continue;
            }

            // The clock starts when someone arrives, and runs again from a kill once it is full, so nothing pops out at once.
            if (breed.NextBirth is not { } next || breed.Brood.Count >= breed.Cap)
            {
                breed.NextBirth = now + TimeSpan.FromSeconds(_random.NextFloat(breed.Interval.X, breed.Interval.Y));
                continue;
            }

            if (now < next)
                continue;

            breed.NextBirth = now + TimeSpan.FromSeconds(_random.NextFloat(breed.Interval.X, breed.Interval.Y));
            var tile = _map.TileIndicesFor(ground, grid, Transform(den).Coordinates);
            var mouth = new List<Vector2i>();
            for (var x = -1; x <= 1; x++)
            {
                for (var y = -1; y <= 1; y++)
                {
                    if ((x != 0 || y != 0) && IsClearTile(ground, grid, tile + new Vector2i(x, y)))
                        mouth.Add(tile + new Vector2i(x, y));
                }
            }

            // A den walled in has nowhere to let anything out.
            if (mouth.Count == 0)
                continue;

            var uid = Spawn(_random.Pick(fauna.Light), _map.GridTileToLocal(ground, grid, _random.Pick(mouth)));
            RemComp<GhostTakeoverAvailableComponent>(uid);
            RemComp<GhostRoleComponent>(uid);
            contract.Spawned.Add(uid);
            breed.Brood.Add(uid);
        }
    }

    /// <summary>The ground tile of the contract's first objective still standing on the site.</summary>
    private Vector2i? ObjectiveTile(WGContract contract, Entity<MapGridComponent> grid)
    {
        foreach (var uid in contract.Targets.Concat(contract.Items).Concat(contract.Anomalies))
        {
            if (!TerminatingOrDeleted(uid) && Transform(uid).GridUid == grid.Owner)
                return _map.WorldToTile(grid, grid.Comp, _transform.GetWorldPosition(uid));
        }

        return null;
    }

    /// <summary>
    /// Gives a planet site back. What was left on it goes, unless someone alive is there to see it; then it stays as
    /// the site's leftovers, removed when the site is next claimed.
    /// </summary>
    private void ReleaseSite(WGContract contract)
    {
        if (contract.CavernGrid != null)
        {
            ReleaseCavern(contract);
            return;
        }

        if (contract.PlanetGround is not { } ground || contract.PlanetSite is not { } index)
            return;

        // Sites can share a chunk; one another contract or an expedition still holds stays held.
        var shared = _contracts.Values.Where(c => c != contract && c.CavernGrid == null && c.PlanetGround == ground)
            .SelectMany(c => c.HeldChunks).Concat(_salvage.WgHeldChunksOn(ground)).ToHashSet();
        _biome.WgReleaseChunks(ground, contract.HeldChunks.Where(chunk => !shared.Contains(chunk)));
        contract.HeldChunks.Clear();

        WGPlanetPoiSite? released = null;
        if (TryComp<WGPlanetPoiComponent>(ground, out var record) && index < record.Sites.Count)
        {
            released = record.Sites[index];
            if (released.ContractClaim == contract.Home)
                released.ContractClaim = null;
        }

        var watched = contract.Site is { } site && PlayerNear(site, SiteKeepRange, living: true);
        foreach (var uid in contract.Spawned.Concat(contract.Targets).Concat(contract.Anomalies))
        {
            if (TerminatingOrDeleted(uid))
                continue;

            if (!watched)
                QueueDel(uid);
            else
                released?.Leftovers.Add(uid);
        }

        contract.Spawned.Clear();
        contract.Targets.Clear();
        contract.Anomalies.Clear();
        contract.PlanetSite = null;
        contract.SiteFocus = null;
    }

    /// <summary>Ground chunks the contracts on a ground hold for their sites.</summary>
    public IEnumerable<Vector2i> HeldChunksOn(EntityUid ground)
    {
        return _contracts.Values.Where(c => (c.CavernGrid ?? c.PlanetGround) == ground).SelectMany(c => c.HeldChunks);
    }

    /// <summary>The grid the contract's objective stands on: its wreck, or its world's ground while it holds a site.</summary>
    private Entity<MapGridComponent>? SiteGrid(WGContract contract)
    {
        var uid = contract.WreckGrid ?? contract.CavernGrid ?? (contract.PlanetSite != null ? contract.PlanetGround : null);
        return uid is { } grid && !TerminatingOrDeleted(grid) && TryComp<MapGridComponent>(grid, out var comp) ? (grid, comp) : null;
    }

    /// <summary>Whether an entity has left its contract's wreck or planet site.</summary>
    private bool OffSite(WGContract contract, EntityUid uid)
    {
        var xform = Transform(uid);
        if (contract.WreckGrid is { } wreck)
            return xform.GridUid != wreck;

        if ((contract.CavernGrid ?? contract.PlanetGround) is not { } ground || contract.SiteBounds is not { } bounds
            || xform.GridUid != ground)
            return true;

        var tile = _map.TileIndicesFor(ground, Comp<MapGridComponent>(ground), xform.Coordinates);
        return !bounds.Contains(tile);
    }

    /// <summary>Whether a kit stands free on the ground within reach of its contract's site.</summary>
    private bool SetDownOnSite(WGContract contract, EntityUid kit)
    {
        if (contract.PlanetGround is not { } ground || contract.SiteBounds is not { } bounds)
            return false;

        var xform = Transform(kit);
        if (xform.GridUid != ground || xform.ParentUid != ground)
            return false;

        var tile = _map.TileIndicesFor(ground, Comp<MapGridComponent>(ground), xform.Coordinates);
        var reach = new Box2i(bounds.BottomLeft - new Vector2i(KitMargin, KitMargin), bounds.TopRight + new Vector2i(KitMargin, KitMargin));
        return reach.Contains(tile);
    }

    /// <summary>Whether a set-down kit's tile is clear for what it unfolds into: no wall, machine or unfolded kit on it.</summary>
    private bool KitTileClear(EntityUid kit, out Vector2i tile)
    {
        var xform = Transform(kit);
        var grid = xform.GridUid!.Value;
        var comp = Comp<MapGridComponent>(grid);
        tile = _map.TileIndicesFor(grid, comp, xform.Coordinates);
        return IsClearTile(grid, comp, tile);
    }

    /// <summary>The site's name and world, for the board and app.</summary>
    private (string Site, string World) PlanetNames(WGContract contract)
    {
        var world = contract.PlanetGround is { } ground && !TerminatingOrDeleted(ground) ? Name(ground) : Loc.GetString("wg-contract-world-unknown");
        var site = contract.PlanetGround is { } g && contract.PlanetSite is { } i && TryComp<WGPlanetPoiComponent>(g, out var record)
                   && i < record.Sites.Count
            ? Loc.GetString(record.Sites[i].Name)
            : _proto.Index(contract.Prototype).Objective.Planet is { Cavern: true }
                ? Loc.GetString("wg-contract-site-cavern")
                : Loc.GetString("wg-contract-site-unknown");
        return (site, world);
    }

    /// <summary>Whether a target is out of the fight: gone, or a creature lying dead.</summary>
    private bool Cleared(EntityUid target)
    {
        return TerminatingOrDeleted(target) || TryComp<MobStateComponent>(target, out var state) && _mobState.IsDead(target, state);
    }
}
