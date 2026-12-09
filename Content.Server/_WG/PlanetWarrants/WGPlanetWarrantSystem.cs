using System.Linq;
using System.Numerics;
using Content.Server._NF.BountyContracts;
using Content.Server._WG.NpcVehicleCrew;
using Content.Server._WG.PlanetPois;
using Content.Server._WG.PlanetSignals;
using Content.Server._WG.Planets;
using Content.Server._WG.Planets.Bounds;
using Content.Server.Parallax;
using Content.Shared._WG.Planets;
using Content.Shared._WG.PlanetWarrants;
using Content.Shared._WG.Vehicles.Core;
using Content.Shared.GameTicking;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Parallax.Biomes;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.PlanetWarrants;

/// <summary>
/// Posts warrants on the dangerous things of the planets to the Warrants board: camp leaders, road patrols, apex
/// creatures. Each world keeps a few posted once its ground is preloaded and posts another a while after one closes.
/// A warrant names the target, the world and a rough area, never where exactly.
/// </summary>
public sealed partial class WGPlanetWarrantSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private BountyContractSystem _board = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private BiomeSystem _biome = default!;
    [Dependency] private VehicleInteriorSystem _vehicles = default!;

    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);

    /// <summary>Between one post and the next on a world filling up, so the board's notifications don't come all at once.</summary>
    private static readonly TimeSpan PostSpacing = TimeSpan.FromSeconds(90);

    /// <summary>Bounties are rounded down to this.</summary>
    private const int BountyStep = 500;

    /// <summary>Where a wanted creature is set down, as a fraction of the world's radius from its centre.</summary>
    private const float SpawnInner = 0.35f;
    private const float SpawnOuter = 0.85f;
    private const int SpawnAttempts = 64;

    /// <summary>Fractions of the world's radius the rough areas end at: near the landing zone, then out.</summary>
    private const float NearBand = 0.35f;
    private const float MidBand = 0.7f;

    /// <summary>Compass points, counter-clockwise from east.</summary>
    private static readonly LocId[] Headings =
    {
        "wg-planet-warrant-direction-east",
        "wg-planet-warrant-direction-north-east",
        "wg-planet-warrant-direction-north",
        "wg-planet-warrant-direction-north-west",
        "wg-planet-warrant-direction-west",
        "wg-planet-warrant-direction-south-west",
        "wg-planet-warrant-direction-south",
        "wg-planet-warrant-direction-south-east",
    };

    private TimeSpan _nextPoll;
    private readonly List<(EntityUid Ground, WGPlanetWarrantWorldPrototype World)> _worlds = new();
    private readonly List<(EntityUid Uid, WGPlanetWarrantTargetComponent Warrant)> _wrecked = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnCleanup);
        SubscribeLocalEvent<WGPlanetWarrantTargetComponent, ComponentShutdown>(OnTargetShutdown);
        InitializePayout();
        InitializeRestoration();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _nextPoll)
            return;

        _nextPoll = now + PollInterval;
        ClaimWreckedVehicles();
        if (!_config.GetCVar(WGPlanetWarrantCVars.Enabled))
            return;

        _worlds.Clear();
        var networks = EntityQueryEnumerator<WGPlanetNetworkComponent>();
        while (networks.MoveNext(out var network))
        {
            if (HasComp<WGPlanetPreloadedComponent>(network.GroundMap)
                && _proto.TryIndex<WGPlanetWarrantWorldPrototype>(network.Surface.Id, out var world))
                _worlds.Add((network.GroundMap, world));
        }

        foreach (var (ground, world) in _worlds)
        {
            var state = EnsureWorld(ground, world);
            Prune(state);
            if (now < state.NextPost || state.Targets.Count >= state.Cap)
                continue;

            state.NextPost = now + (TryPostAny(ground, world, state) ? PostSpacing : world.RepostDelay);
        }

        _worlds.Clear();
    }

    /// <summary>
    /// Posts warrants on a world's ground until it has as many open as its cap allows, whatever its timer says; how many
    /// it posted.
    /// </summary>
    public int PostWarrants(EntityUid ground, ProtoId<WGPlanetWarrantWorldPrototype> worldId)
    {
        if (!_proto.TryIndex(worldId, out var world) || TerminatingOrDeleted(ground))
            return 0;

        var state = EnsureWorld(ground, world);
        Prune(state);
        var posted = 0;
        while (state.Targets.Count < state.Cap && TryPostAny(ground, world, state))
        {
            posted++;
        }

        state.NextPost = _timing.CurTime + (state.Targets.Count < state.Cap ? world.RepostDelay : PostSpacing);
        return posted;
    }

    /// <summary>Puts a warrant of some kind on one entity on a world's ground and posts it; false if it has one already.</summary>
    public bool TryPostWarrant(EntityUid target, ProtoId<WGPlanetWarrantTargetPrototype> kindId, EntityUid ground)
    {
        if (!_proto.TryIndex(kindId, out var kind) || TerminatingOrDeleted(target) || TerminatingOrDeleted(ground)
            || HasComp<WGPlanetWarrantTargetComponent>(target))
            return false;

        var warrant = AddComp<WGPlanetWarrantTargetComponent>(target);
        warrant.Kind = kind.ID;
        warrant.Ground = ground;
        warrant.World = MetaData(ground).EntityName;
        warrant.Contractor = kind.Contractor;
        warrant.Standing = kind.Standing;
        warrant.Bounty = Math.Max(kind.MinBounty, _random.Next(kind.MinBounty, Math.Max(kind.MinBounty, kind.MaxBounty) + 1) / BountyStep * BountyStep);

        var own = MetaData(target).EntityName;
        warrant.Name = Loc.GetString(kind.Name, ("name", own));
        if (TryComp<WGVehicleCrewComponent>(target, out var vehicle))
        {
            foreach (var member in VehicleCrew(vehicle))
            {
                if (TerminatingOrDeleted(member) || _mobs.IsDead(member))
                    continue;

                EnsureComp<WGPlanetWarrantCrewmanComponent>(member).Target = target;
                warrant.Crew.Add(member);
            }
        }

        var description = Loc.GetString(kind.Description, ("name", own), ("world", warrant.World), ("area", Area(target, ground)));
        var contract = _board.TryPostSystemContract(BountyContractSystem.WarrantCollection, kind.Category, warrant.Name,
            warrant.Bounty, description, warrant.World, Loc.GetString("wg-planet-warrant-author"));
        if (contract == null)
            Log.Warning($"Planetary warrant on {ToPrettyString(target)} could not be posted: the bounty board is not up. It stands unposted.");

        warrant.Contract = contract?.ContractId;
        if (TryComp<WGPlanetWarrantWorldComponent>(ground, out var state) && !state.Targets.Contains(target))
            state.Targets.Add(target);

        Log.Info($"Planetary warrant {warrant.Contract} ({kind.ID}) on {ToPrettyString(target)} for {warrant.Bounty} on {warrant.World}.");
        return true;
    }

    /// <summary>
    /// The open warrant on a world's ground nearest a point in the ground's map frame: its board name and the rough
    /// area it is in now. False, with both empty, if the world has none.
    /// </summary>
    public bool TryNearestWarrant(EntityUid ground, Vector2 near, out string targetName, out string area)
    {
        targetName = string.Empty;
        area = string.Empty;
        EntityUid? nearest = null;
        var best = float.MaxValue;
        // A target at a dormant site is paused, and still wanted.
        var query = AllEntityQuery<WGPlanetWarrantTargetComponent>();
        while (query.MoveNext(out var uid, out var warrant))
        {
            if (warrant.Closed || warrant.Ground != ground)
                continue;

            var distance = (_transform.GetMapCoordinates(uid).Position - near).LengthSquared();
            if (distance >= best)
                continue;

            best = distance;
            nearest = uid;
            targetName = warrant.Name;
        }

        if (nearest is not { } found)
            return false;

        area = Area(found, ground);
        return true;
    }

    /// <summary>Roughly where something is on a world: how far out from the landing zone and which way, never exactly.</summary>
    public string Area(EntityUid target, EntityUid ground)
    {
        if (!TryComp<WGPlanetBoundsComponent>(ground, out var bounds) || bounds.Radius <= 0f)
            return Loc.GetString("wg-planet-warrant-area-unknown");

        var centre = _transform.ToMapCoordinates(new EntityCoordinates(ground, bounds.Centre)).Position;
        var offset = _transform.GetMapCoordinates(target).Position - centre;
        var reach = offset.Length() / bounds.Radius;
        var band = reach < NearBand ? "near" : reach < MidBand ? "mid" : "far";
        var heading = (int) MathF.Round(MathF.Atan2(offset.Y, offset.X) / (MathF.PI / 4f));
        heading = (heading % Headings.Length + Headings.Length) % Headings.Length;
        return Loc.GetString("wg-planet-warrant-area", ("band", band), ("direction", Loc.GetString(Headings[heading])));
    }

    private WGPlanetWarrantWorldComponent EnsureWorld(EntityUid ground, WGPlanetWarrantWorldPrototype world)
    {
        if (TryComp<WGPlanetWarrantWorldComponent>(ground, out var state))
            return state;

        state = AddComp<WGPlanetWarrantWorldComponent>(ground);
        state.Cap = _random.Next(world.MinWarrants, Math.Max(world.MinWarrants, world.MaxWarrants) + 1);
        return state;
    }

    /// <summary>Drops targets whose warrants are closed or gone.</summary>
    private void Prune(WGPlanetWarrantWorldComponent state)
    {
        state.Targets.RemoveAll(uid => !TryComp<WGPlanetWarrantTargetComponent>(uid, out var warrant) || warrant.Closed);
    }

    /// <summary>
    /// Posts one warrant on the world, trying its kinds in a random order, those with fewest open here first so a
    /// world's warrants vary; false if nothing was found to post.
    /// </summary>
    private bool TryPostAny(EntityUid ground, WGPlanetWarrantWorldPrototype world, WGPlanetWarrantWorldComponent state)
    {
        var kinds = _proto.EnumeratePrototypes<WGPlanetWarrantTargetPrototype>()
            .Where(kind => kind.Worlds.Any(id => id.Id == world.ID))
            .ToList();
        _random.Shuffle(kinds);
        var open = state.Targets
            .Select(uid => CompOrNull<WGPlanetWarrantTargetComponent>(uid)?.Kind.Id)
            .ToList();
        foreach (var kind in kinds.OrderBy(kind => open.Count(id => id == kind.ID)))
        {
            if (FindTarget(ground, kind) is { } target && TryPostWarrant(target, kind.ID, ground))
                return true;
        }

        return false;
    }

    /// <summary>Something of a kind on a world's ground with no warrant on it yet, or one set down if the kind says so.</summary>
    private EntityUid? FindTarget(EntityUid ground, WGPlanetWarrantTargetPrototype kind)
    {
        var found = new List<EntityUid>();
        if (kind.Camp is { } camp)
        {
            // Camps away from players sleep paused; their leaders may still be wanted.
            var leaders = AllEntityQuery<WGPlanetCampLeaderComponent, TransformComponent>();
            while (leaders.MoveNext(out var uid, out var leader, out var xform))
            {
                if (leader.Camp == camp && xform.MapUid == ground && Wanted(uid))
                    found.Add(uid);
            }
        }

        if (kind.VehicleCrew is { } crew)
        {
            var vehicles = AllEntityQuery<WGVehicleCrewComponent, TransformComponent>();
            while (vehicles.MoveNext(out var uid, out var vehicle, out var xform))
            {
                // A crew all dead could never be killed to the last, so the warrant would never close.
                if (vehicle.Prototype == crew && xform.MapUid == ground && !HasComp<WGPlanetWarrantTargetComponent>(uid)
                    && !_vehicles.IsVehicleFrameDestroyed(uid)
                    && VehicleCrew(vehicle).Any(member => !TerminatingOrDeleted(member) && !_mobs.IsDead(member)))
                    found.Add(uid);
            }
        }

        if (kind.Entities.Count > 0)
        {
            var mobs = AllEntityQuery<MobStateComponent, MetaDataComponent, TransformComponent>();
            while (mobs.MoveNext(out var uid, out _, out var meta, out var xform))
            {
                if (xform.MapUid == ground && meta.EntityPrototype is { } proto && kind.Entities.Any(id => id.Id == proto.ID)
                    && Wanted(uid))
                    found.Add(uid);
            }

            if (found.Count == 0 && kind.Spawn && SpawnSpot(ground) is { } spot)
                return Spawn(_random.Pick(kind.Entities).Id, spot);
        }

        return found.Count == 0 ? null : _random.Pick(found);
    }

    /// <summary>Whether a mob may be wanted: alive, nobody playing it and no warrant on it yet.</summary>
    private bool Wanted(EntityUid uid)
    {
        return !HasComp<WGPlanetWarrantTargetComponent>(uid) && !HasComp<ActorComponent>(uid) && !_mobs.IsDead(uid);
    }

    /// <summary>Open ground away from the landing zone and the world's sites, with nothing built or growing on it.</summary>
    private EntityCoordinates? SpawnSpot(EntityUid ground)
    {
        if (!TryComp<WGPlanetBoundsComponent>(ground, out var bounds) || !TryComp<MapGridComponent>(ground, out var grid)
            || !TryComp<BiomeComponent>(ground, out var biome))
            return null;

        TryComp<WGPlanetPoiComponent>(ground, out var record);
        for (var attempt = 0; attempt < SpawnAttempts; attempt++)
        {
            var tile = (bounds.Centre + _random.NextAngle().ToVec() * bounds.Radius * _random.NextFloat(SpawnInner, SpawnOuter)).Floored();
            if (_maps.GetTileRef(ground, grid, tile).Tile.IsEmpty || _biome.WgIsWater((ground, biome), tile)
                || _maps.GetAnchoredEntitiesEnumerator(ground, grid, tile).MoveNext(out _)
                || record != null && record.Sites.Any(site => site.Bounds.Contains(tile)))
                continue;

            return new EntityCoordinates(ground, (Vector2) tile + new Vector2(0.5f));
        }

        return null;
    }

    private static IEnumerable<EntityUid> VehicleCrew(WGVehicleCrewComponent vehicle)
    {
        if (vehicle.Driver is { } driver)
            yield return driver;
        if (vehicle.Gunner is { } gunner)
            yield return gunner;
        foreach (var trooper in vehicle.Troopers)
        {
            yield return trooper;
        }
    }

    /// <summary>A wanted vehicle whose frame has been shot to nothing is taken.</summary>
    private void ClaimWreckedVehicles()
    {
        _wrecked.Clear();
        var query = EntityQueryEnumerator<WGPlanetWarrantTargetComponent>();
        while (query.MoveNext(out var uid, out var warrant))
        {
            if (!warrant.Closed && _vehicles.IsVehicleFrameDestroyed(uid))
                _wrecked.Add((uid, warrant));
        }

        foreach (var (uid, warrant) in _wrecked)
        {
            Claim(uid, warrant);
        }

        _wrecked.Clear();
    }

    /// <summary>A target gone unkilled, despawned or unloaded, loses its warrant quietly.</summary>
    private void OnTargetShutdown(Entity<WGPlanetWarrantTargetComponent> ent, ref ComponentShutdown args)
    {
        // Taken or withdrawn, it is no longer marked on the world's radars.
        if (!TerminatingOrDeleted(ent))
            RemCompDeferred<WGPlanetSignalRevealedComponent>(ent);

        if (ent.Comp.Closed)
            return;

        ent.Comp.Closed = true;
        RemoveContract(ent.Comp);
        ReleaseCrew(ent.Comp);
        Reopen(ent.Comp.Ground);
        Log.Info($"Planetary warrant on {ToPrettyString(ent)} withdrawn unclaimed.");
    }

    /// <summary>The board goes with the round: a target deleted with its world must not take a new round's entry down with it.</summary>
    private void OnCleanup(RoundRestartCleanupEvent args)
    {
        var query = AllEntityQuery<WGPlanetWarrantTargetComponent>();
        while (query.MoveNext(out var warrant))
        {
            warrant.Closed = true;
            warrant.Contract = null;
        }
    }

    private void RemoveContract(WGPlanetWarrantTargetComponent warrant)
    {
        if (warrant.Contract is { } id)
            _board.TryRemoveSystemContract(id);

        warrant.Contract = null;
    }

    /// <summary>Takes the warrant's marks off a wanted vehicle's crew.</summary>
    private void ReleaseCrew(WGPlanetWarrantTargetComponent warrant)
    {
        foreach (var member in warrant.Crew)
        {
            if (!TerminatingOrDeleted(member))
                RemCompDeferred<WGPlanetWarrantCrewmanComponent>(member);
        }

        warrant.Crew.Clear();
    }

    /// <summary>A world that lost a warrant posts another after its delay.</summary>
    private void Reopen(EntityUid ground)
    {
        if (TerminatingOrDeleted(ground) || !TryComp<WGPlanetWarrantWorldComponent>(ground, out var state))
            return;

        Prune(state);
        var next = _timing.CurTime + (WorldOf(ground)?.RepostDelay ?? PostSpacing);
        if (state.NextPost < next)
            state.NextPost = next;
    }

    /// <summary>The warrant settings of the world a ground layer belongs to.</summary>
    private WGPlanetWarrantWorldPrototype? WorldOf(EntityUid ground)
    {
        var networks = EntityQueryEnumerator<WGPlanetNetworkComponent>();
        while (networks.MoveNext(out var network))
        {
            if (network.GroundMap == ground)
                return _proto.TryIndex<WGPlanetWarrantWorldPrototype>(network.Surface.Id, out var world) ? world : null;
        }

        return null;
    }
}
