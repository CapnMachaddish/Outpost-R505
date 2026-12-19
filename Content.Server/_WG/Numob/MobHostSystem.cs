using Content.Server.NPC.HTN;
using Content.Shared.Bed.Sleep;
using Content.Shared._WG.Xenonids;
using Content.Shared._WG.Xenonids.Construction.Nest;
using Content.Shared._WG.Xenonids.Egg;
using Content.Shared._WG.Xenonids.Parasite;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.Standing;
using Robust.Shared.Map.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>Where a mob's job of taking a host to an egg stands.</summary>
public enum MobHostStage : byte
{
    /// <summary>No host.</summary>
    None,

    /// <summary>Walking to the downed host.</summary>
    Seek,

    /// <summary>Dragging the host to the egg.</summary>
    Towing,
}

/// <summary>
/// Xenos and the like that take a downed host to an egg (<see cref="MobTakesHostsComponent"/>): the job "TakeHost"
/// walks to the host, pulls it to the nearest grown egg and nests it on a resin wall there, else lets go beside the
/// egg, whose own step trigger opens it. A nested host is never fought, and the host being taken is held, not fought.
/// </summary>
public sealed partial class MobHostSystem : EntitySystem, IMobJob
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MobErrandSystem _errands = default!;
    [Dependency] private MobJobSystem _jobs = default!;
    [Dependency] private MobNavigationSystem _navigation = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private NumobSystem _ai = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private XenoNestSystem _nests = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private StandingStateSystem _standing = default!;

    /// <summary>How close to a nest spot the walk ends, so the mob stands on that side of the wall.</summary>
    private const float NestSpotRange = 0.4f;

    /// <summary>How near a grown egg a host lies for a xeno that takes none to leave it to the egg.</summary>
    private const float DefaultDropRange = 1f;

    /// <summary>How long a xeno that takes none fights an infected host after it hurt a xeno.</summary>
    private static readonly TimeSpan DefaultAttackMemory = TimeSpan.FromSeconds(60);

    /// <summary>How many hosts that hurt a xeno are remembered before the list starts over.</summary>
    private const int HostAttackLimit = 64;

    private static readonly Direction[] NestSides = { Direction.North, Direction.East, Direction.South, Direction.West };

    /// <summary>The reject list of hosts a mob left at an egg or could not take.</summary>
    private const string LeftKind = "MobHostLeft";

    private static readonly IReadOnlyCollection<string> JobStages = MobJobSystem.StagesOf<MobHostStage>();

    private readonly HashSet<Entity<InfectableComponent>> _hosts = new();
    private readonly Dictionary<EntityUid, TimeSpan> _hostAttacks = new();
    private readonly HashSet<Entity<XenoEggComponent>> _eggs = new();
    private readonly HashSet<Entity<XenoNestSurfaceComponent>> _surfaces = new();

    string IMobJob.JobName => "TakeHost";
    int IMobJob.Priority => 85;
    MobJobCategory IMobJob.Category => MobJobCategory.Duty;
    IReadOnlyCollection<string> IMobJob.Stages => JobStages;
    string IMobJob.Stage(EntityUid mob) => Stage(mob).ToString();
    int IMobJob.Revision(EntityUid mob) => CompOrNull<MobTakesHostsComponent>(mob)?.Revision ?? 0;

    bool IMobJob.Goal(EntityUid mob, out EntityCoordinates goal, out float? range)
    {
        goal = default;
        range = null;
        if (!TryComp<MobTakesHostsComponent>(mob, out var comp) || comp.Host is not { } host || comp.Egg is not { } egg
            || TerminatingOrDeleted(host) || TerminatingOrDeleted(egg))
            return false;

        var towing = Tows(mob, host);
        if (towing && comp.NestSpot is { } spot)
        {
            range = NestSpotRange;
            goal = _navigation.Waypoint(mob, spot, NestSpotRange);
            return true;
        }

        if (towing && PastEgg(host, egg, comp.DropRange) is { } past)
        {
            range = NestSpotRange;
            goal = _navigation.Waypoint(mob, past, NestSpotRange);
            return true;
        }

        range = towing ? comp.DropRange : comp.GrabRange;
        goal = _navigation.Waypoint(mob, Transform(towing ? egg : host).Coordinates, range.Value);
        return true;
    }

    /// <summary>The free spot past the egg on the far side from the host, so the host trailing behind ends up by it.</summary>
    private EntityCoordinates? PastEgg(EntityUid host, EntityUid egg, float dropRange)
    {
        var eggAt = Transform(egg).Coordinates;
        var hostAt = _transform.WithEntityId(Transform(host).Coordinates, eggAt.EntityId);
        var away = eggAt.Position - hostAt.Position;
        if (away.LengthSquared() < 0.01f)
            return null;

        var spot = eggAt.Offset(away.Normalized() * dropRange);
        return _transform.GetGrid(spot) is { } gridUid && TryComp<MapGridComponent>(gridUid, out var grid)
               && !_turf.IsTileBlocked(gridUid, _map.TileIndicesFor(gridUid, grid, spot), CollisionGroup.MobMask, grid)
            ? spot
            : null;
    }

    HTNOperatorStatus IMobJob.Act(EntityUid mob, string stage)
    {
        if (!TryComp<MobTakesHostsComponent>(mob, out var comp) || comp.Host is not { } host || comp.Egg is not { } egg)
            return HTNOperatorStatus.Finished;

        switch (stage)
        {
            case nameof(MobHostStage.Seek):
                if (_interaction.InRangeUnobstructed(mob, host, comp.GrabRange) && !_pulling.TryStartPull(mob, host))
                    Clear((mob, comp), true);
                break;
            // By the egg: nests the host on a resin wall there as a player xeno does, else lets go, and the host lies
            // where it trailed, inside the egg's reach.
            case nameof(MobHostStage.Towing):
                var now = _timing.CurTime;
                if (now < comp.NestingUntil)
                {
                    if (!HasComp<XenoNestedComponent>(host))
                        return HTNOperatorStatus.Continuing;

                    Clear((mob, comp), true);
                    Delivered(mob);
                    break;
                }

                var there = comp.NestSpot is { } spot
                    ? _transform.InRange(Transform(mob).Coordinates, spot, NestSpotRange + 0.3f)
                    : _transform.InRange(Transform(mob).Coordinates, Transform(egg).Coordinates, comp.DropRange + 0.5f);
                if (!Tows(mob, host) || !there)
                    break;

                if (FindNest((mob, comp), egg, host) is { } surface && _nests.TryStartNesting(mob, surface, host))
                {
                    comp.NestingUntil = now + comp.NestTime;
                    return HTNOperatorStatus.Continuing;
                }

                // No wall takes a nest from here: round to a free side of one, once, before letting go.
                if (comp.NestSpot == null && FindNestSpot((mob, comp), egg) is { } side)
                {
                    comp.NestSpot = side;
                    comp.Revision++;
                    _jobs.Invalidate(mob);
                    break;
                }

                if (_ai.Tracing)
                {
                    _ai.TraceNote(mob, "nest", $"let go of {GetNetEntity(host).Id}: walls {_surfaces.Count}, host down "
                        + $"{_standing.IsDown(host)}, spot {(comp.NestSpot is { } at ? at.Position.ToString() : "-")}");
                }

                Clear((mob, comp), true);
                Delivered(mob);
                break;
        }

        return HTNOperatorStatus.Finished;
    }

    /// <summary>Ends the mob's guard after the fight once its host is at the egg, so it goes on to what the hive needs.</summary>
    private void Delivered(EntityUid mob)
    {
        if (!TryComp<MobSensesComponent>(mob, out var senses) || senses.GuardUntil <= _timing.CurTime)
            return;

        senses.GuardUntil = _timing.CurTime;
        senses.Rethink = true;
    }

    void IMobJob.GoalUnreachable(EntityUid mob, MobJobFailure failure)
    {
        if (TryComp<MobTakesHostsComponent>(mob, out var comp))
            Clear((mob, comp), true);
    }

    void IMobJob.GoalEnded(EntityUid mob, MobJobEnd end)
    {
        // A walk that fails at once would be planned again every tick: the host is left a while.
        if (end == MobJobEnd.Failed && TryComp<MobTakesHostsComponent>(mob, out var comp))
            Clear((mob, comp), true);
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MobTakesHostsComponent, MobSenseHostilesEvent>(OnSenseHostiles);
        SubscribeLocalEvent<XenoComponent, MobSenseHostilesEvent>(OnXenoSenseHostiles);
        SubscribeLocalEvent<MobTakesHostsComponent, PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<MobTakesHostsComponent, MobTraitsRemovedEvent>(OnTraitsRemoved);
        SubscribeLocalEvent<MobTakesHostsComponent, MobStateChangedEvent>(OnMobStateChanged);
    }

    /// <summary>Where the mob's job stands, read off the host as it is now.</summary>
    public MobHostStage Stage(EntityUid mob)
    {
        if (!TryComp<MobTakesHostsComponent>(mob, out var comp) || comp.Host is not { } host || comp.Egg == null
            || TerminatingOrDeleted(host))
            return MobHostStage.None;

        return Tows(mob, host) ? MobHostStage.Towing : MobHostStage.Seek;
    }

    /// <summary>
    /// A nested host is no hostile at all. The host being taken, one another taker has claimed, one left down by an egg
    /// and an infected host that hurt no xeno lately are watched, not fought.
    /// </summary>
    private void OnSenseHostiles(Entity<MobTakesHostsComponent> ent, ref MobSenseHostilesEvent args)
    {
        FilterHosts(ref args, ent, ent.Comp.DropRange, ent.Comp.AttackMemory);
    }

    /// <summary>
    /// Every xeno of a brood, taker or not, leaves a nested host alone and only watches a host left down by an egg
    /// or an infected host until it hurts a xeno.
    /// </summary>
    private void OnXenoSenseHostiles(Entity<XenoComponent> ent, ref MobSenseHostilesEvent args)
    {
        FilterHosts(ref args, null, DefaultDropRange, DefaultAttackMemory);
    }

    /// <summary>
    /// Drops nested hosts from the hostiles and holds spared ones. A <paramref name="taker"/> also holds its own host
    /// and one another taker has claimed.
    /// </summary>
    private void FilterHosts(ref MobSenseHostilesEvent args, Entity<MobTakesHostsComponent>? taker, float dropRange,
        TimeSpan attackMemory)
    {
        for (var i = args.Hostiles.Count - 1; i >= 0; i--)
        {
            var hostile = args.Hostiles[i];
            if (HasComp<XenoNestedComponent>(hostile))
            {
                args.Hostiles.RemoveAt(i);
                args.Known.RemoveAll(known => known.Uid == hostile);
            }
            else if (taker is { } own
                     && (hostile == own.Comp.Host
                         || _errands.Claimant(hostile, MobClaimPurpose.Host) is { } other && other != own.Owner)
                     || Spared(hostile, dropRange, attackMemory))
            {
                args.Hostiles.RemoveAt(i);
                args.Held.Add(hostile);
            }
        }
    }

    private void OnPlayerAttached(Entity<MobTakesHostsComponent> ent, ref PlayerAttachedEvent args)
    {
        Clear(ent, false);
    }

    private void OnTraitsRemoved(Entity<MobTakesHostsComponent> ent, ref MobTraitsRemovedEvent args)
    {
        Clear(ent, false);
    }

    private void OnMobStateChanged(Entity<MobTakesHostsComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive)
            Clear(ent, false);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_ai.Running)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<MobTakesHostsComponent, ActiveNPCComponent, NumobComponent>();
        while (query.MoveNext(out var uid, out var comp, out _, out var ai))
        {
            if (!ai.Live || now < comp.NextCheck)
                continue;

            comp.NextCheck = now + _ai.Pace(uid, comp.CheckInterval);
            Entity<MobTakesHostsComponent> ent = (uid, comp);
            if (comp.Host is { } host)
                Keep(ent, host);
            else
                Look(ent);
        }
    }

    /// <summary>Lets the host go once it can no longer be taken, and moves to another egg when its egg is gone.</summary>
    private void Keep(Entity<MobTakesHostsComponent> ent, EntityUid host)
    {
        if (!CanTake(ent, host, true))
        {
            Clear(ent, false);
            return;
        }

        if (ent.Comp.Egg is { } egg && Ready(egg))
            return;

        if (FindEgg(ent, host) is { } next)
        {
            ent.Comp.Egg = next;
            return;
        }

        Clear(ent, true);
    }

    /// <summary>Takes on the nearest downed host that has a grown egg near it.</summary>
    private void Look(Entity<MobTakesHostsComponent> ent)
    {
        var here = Transform(ent).Coordinates;
        _hosts.Clear();
        _lookup.GetEntitiesInRange(here, ent.Comp.SearchRange, _hosts);
        EntityUid? best = null;
        EntityUid? bestEgg = null;
        var bestDistance = float.MaxValue;
        foreach (var (host, _) in _hosts)
        {
            if (!CanTake(ent, host, false)
                || !here.TryDistance(EntityManager, Transform(host).Coordinates, out var distance)
                || distance >= bestDistance
                || FindEgg(ent, host) is not { } egg)
                continue;

            best = host;
            bestEgg = egg;
            bestDistance = distance;
        }

        if (best is not { } chosen || !_errands.TryClaim(ent, chosen, MobClaimPurpose.Host))
            return;

        ent.Comp.Host = chosen;
        ent.Comp.Egg = bestEgg;
        ent.Comp.Revision++;
        _jobs.Invalidate(ent);
    }

    /// <summary>
    /// Whether the mob can take the host: not a xeno, downed but alive, open to a parasite as an egg judges it, not
    /// nested or held by someone else, and one it can pull.
    /// </summary>
    private bool CanTake(Entity<MobTakesHostsComponent> ent, EntityUid host, bool own)
    {
        if (host == ent.Owner || TerminatingOrDeleted(host) || !_mobState.IsAlive(ent)
            || HasComp<XenoComponent>(host) || HasComp<XenoNestedComponent>(host)
            || !TryComp<InfectableComponent>(host, out var infectable) || infectable.BeingInfected
            || HasComp<VictimInfectedComponent>(host) || _mobState.IsDead(host) || !HostDown(host)
            || _container.IsEntityOrParentInContainer(host))
            return false;

        if (CompOrNull<PullableComponent>(host)?.Puller is { } puller && puller != ent.Owner)
            return false;
        if (own)
            return true;

        return !_errands.RejectedFor(ent, host, LeftKind) && !_errands.ClaimedByOther(ent, host)
               && _pulling.CanPull(ent, host) && !AtEgg(host, ent.Comp.DropRange);
    }

    /// <summary>Whether the host lies by an egg that is grown or opening for it, so nobody drags it off again.</summary>
    private bool AtEgg(EntityUid host, float dropRange)
    {
        _eggs.Clear();
        _lookup.GetEntitiesInRange(Transform(host).Coordinates, dropRange + 0.5f, _eggs);
        foreach (var (_, comp) in _eggs)
        {
            if (comp.State is XenoEggState.Grown or XenoEggState.Opening or XenoEggState.Opened)
                return true;
        }

        return false;
    }

    /// <summary>The nearest grown egg to the host, within the mob's leash.</summary>
    private EntityUid? FindEgg(Entity<MobTakesHostsComponent> ent, EntityUid host)
    {
        var at = Transform(host).Coordinates;
        _eggs.Clear();
        _lookup.GetEntitiesInRange(at, ent.Comp.EggRange, _eggs);
        EntityUid? best = null;
        var bestDistance = float.MaxValue;
        foreach (var (egg, comp) in _eggs)
        {
            var xform = Transform(egg);
            if (comp.State != XenoEggState.Grown || !xform.Anchored
                || !at.TryDistance(EntityManager, xform.Coordinates, out var distance) || distance >= bestDistance
                || !_ai.IsInsideLeash(ent, xform.GridUid, _transform.GetMapCoordinates(egg, xform), true))
                continue;

            best = egg;
            bestDistance = distance;
        }

        return best;
    }

    /// <summary>A resin wall by the egg, in the mob's reach, to nest the host on.</summary>
    private Entity<XenoNestSurfaceComponent>? FindNest(Entity<MobTakesHostsComponent> ent, EntityUid egg, EntityUid host)
    {
        _surfaces.Clear();
        _lookup.GetEntitiesInRange(Transform(egg).Coordinates, ent.Comp.NestRange, _surfaces);
        foreach (var surface in _surfaces)
        {
            // A wall the nesting refuses, for no hive weeds or no room beside it, is passed over for the next.
            if (_interaction.InRangeUnobstructed(ent.Owner, surface.Owner, ent.Comp.GrabRange + 0.5f)
                && _nests.CanNestPopup(ent.Owner, host, surface, out _, silent: true))
                return surface;
        }

        return null;
    }

    /// <summary>
    /// The nearest free tile beside a nest wall by the egg: the nest goes on the side the mob stands. The nesting
    /// itself still checks the weeds there and a nest already on that side.
    /// </summary>
    private EntityCoordinates? FindNestSpot(Entity<MobTakesHostsComponent> ent, EntityUid egg)
    {
        var own = _transform.GetMapCoordinates(ent);
        EntityCoordinates? best = null;
        var nearest = float.MaxValue;
        _surfaces.Clear();
        _lookup.GetEntitiesInRange(Transform(egg).Coordinates, ent.Comp.NestRange, _surfaces);
        foreach (var surface in _surfaces)
        {
            var xform = Transform(surface);
            if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
                continue;

            var wall = _map.TileIndicesFor(gridUid, grid, xform.Coordinates);
            foreach (var dir in NestSides)
            {
                var tile = wall + dir.ToIntVec();
                if (!_map.TryGetTileRef(gridUid, grid, tile, out var tileRef) || tileRef.Tile.IsEmpty
                    || _turf.IsTileBlocked(gridUid, tile, CollisionGroup.Impassable, grid))
                    continue;

                var at = _map.GridTileToLocal(gridUid, grid, tile);
                var distance = (_transform.ToMapCoordinates(at).Position - own.Position).LengthSquared();
                if (distance >= nearest)
                    continue;

                nearest = distance;
                best = at;
            }
        }

        return best;
    }

    /// <summary>Records an infected host hurting a xeno, so every xeno fights it for a while.</summary>
    public void Hurt(EntityUid victim, EntityUid attacker)
    {
        if (!HasComp<XenoComponent>(victim) || !HasComp<VictimInfectedComponent>(attacker))
            return;

        if (_hostAttacks.Count >= HostAttackLimit)
            _hostAttacks.Clear();

        _hostAttacks[attacker] = _timing.CurTime;
    }

    /// <summary>Whether the hostile is an infected host that hurt no xeno lately, or a downed host by an egg.</summary>
    private bool Spared(EntityUid hostile, float dropRange, TimeSpan attackMemory)
    {
        if (!HasComp<InfectableComponent>(hostile) || _mobState.IsDead(hostile))
            return false;

        if (HasComp<VictimInfectedComponent>(hostile))
            return !_hostAttacks.TryGetValue(hostile, out var at) || _timing.CurTime - at > attackMemory;

        return HostDown(hostile) && AtEgg(hostile, dropRange);
    }

    /// <summary>Whether the host lies helpless: down, or asleep or knocked out.</summary>
    private bool HostDown(EntityUid host)
    {
        return _ai.IsDowned(host) || HasComp<SleepingComponent>(host);
    }

    private bool Ready(EntityUid egg)
    {
        return !TerminatingOrDeleted(egg) && CompOrNull<XenoEggComponent>(egg)?.State == XenoEggState.Grown;
    }

    private bool Tows(EntityUid mob, EntityUid host)
    {
        return CompOrNull<PullableComponent>(host)?.Puller == mob;
    }

    /// <summary>Lets go of the host and drops the job, and with <paramref name="leave"/> passes it over a while.</summary>
    private void Clear(Entity<MobTakesHostsComponent> ent, bool leave)
    {
        if (ent.Comp.Host is not { } host)
            return;

        if (TryComp<PullableComponent>(host, out var pullable) && pullable.Puller == ent.Owner)
            _pulling.TryStopPull(host, pullable, ent);

        _errands.Release(ent, host);
        if (leave)
            _errands.Reject(ent, host, ent.Comp.LeaveTime, LeftKind);

        ent.Comp.Host = null;
        ent.Comp.Egg = null;
        ent.Comp.NestSpot = null;
        ent.Comp.Revision++;
        _jobs.Invalidate(ent);
    }
}
