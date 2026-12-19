using Content.Server.Bed.Components;
using Content.Server.NPC.HTN;
using Content.Shared._Shitmed.Medical.Surgery;
using Content.Shared._WG.NpcCrew;
using Content.Shared._WG.Performance;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.GameTicking;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.NPC;
using Content.Shared.Physics;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>Where a mob's job of moving a fallen ally stands.</summary>
public enum MobRescueStage : byte
{
    /// <summary>No ally.</summary>
    None,

    /// <summary>Walking to the fallen ally.</summary>
    Seek,

    /// <summary>Pulling the ally to the bed or the safe floor.</summary>
    Towing,
}

/// <summary>
/// Mobs that move their fallen (<see cref="MobRescueComponent"/>): the job "Rescue" walks to an ally that is down or
/// dead, pulls it as a player would, and lays it on a free bed that heals (medical beds first), else on the floor by a
/// medical bed, else on the nearest safe floor when it lay on a hazard. One mob per body. Ground hit from off the grid
/// is entered once it has gone a while without a hit.
/// </summary>
public sealed partial class MobRescueSystem : EntitySystem, IMobJob
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobRoomsSystem _rooms = default!;
    [Dependency] private MobAidSystem _aid = default!;
    [Dependency] private MobErrandSystem _errands = default!;
    [Dependency] private MobHazardSystem _hazard = default!;
    [Dependency] private MobInventorySystem _inventory = default!;
    [Dependency] private MobJobSystem _jobs = default!;
    [Dependency] private MobNavigationSystem _navigation = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private NumobSystem _ai = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;

    /// <summary>The reject list of allies a mob moved or could not move.</summary>
    private const string LeftKind = "MobRescueLeft";

    private const string TraceKind = "rescue";

    private static readonly IReadOnlyCollection<string> JobStages = MobJobSystem.StagesOf<MobRescueStage>();

    /// <summary>Every numob that is down or dead, read at most once per <see cref="DownedRefresh"/> for all rescuers.</summary>
    private readonly List<EntityUid> _downed = new();
    private TimeSpan _nextDowned;
    private static readonly TimeSpan DownedRefresh = TimeSpan.FromSeconds(0.5);

    /// <summary>How far a body's edge reaches from its centre, as the search is for bodies and not their centres.</summary>
    private const float BodyRadius = 0.35f;

    /// <summary>The rescuers are walked every this many ticks, each looked at within the walk its turn falls in.</summary>
    private const int WalkTicks = 3;

    private readonly List<(EntityUid Uid, StrapComponent Strap, TransformComponent Xform)> _beds = new();
    private GameTick _bedsTick;

    /// <summary>Where each body was last laid, and whether on a bed. One still lying there is left alone.</summary>
    private readonly Dictionary<EntityUid, (EntityCoordinates At, bool Bed)> _laid = new();

    /// <summary>The last mover who found no path to each body, and when.</summary>
    private readonly Dictionary<EntityUid, (EntityUid Mob, TimeSpan At)> _noPath = new();

    /// <summary>Where each body was when all left it, and how often in a row it was left there.</summary>
    private readonly Dictionary<EntityUid, (EntityCoordinates At, int Count)> _leftAt = new();

    /// <summary>The longest all movers leave a body that stays where nobody can reach it.</summary>
    private static readonly TimeSpan MaxLeave = TimeSpan.FromMinutes(10);

    /// <summary>How far a laid body may be nudged and still count as lying where it was laid.</summary>
    private const float LaidSlack = 1f;

    string IMobJob.JobName => "Rescue";
    int IMobJob.Priority => 82;
    MobJobCategory IMobJob.Category => MobJobCategory.Emergency;
    IReadOnlyCollection<string> IMobJob.Stages => JobStages;
    string IMobJob.Stage(EntityUid mob) => Stage(mob).ToString();
    int IMobJob.Revision(EntityUid mob) => CompOrNull<MobRescueComponent>(mob)?.Revision ?? 0;

    bool IMobJob.Goal(EntityUid mob, out EntityCoordinates goal, out float? range)
    {
        goal = default;
        range = null;
        if (!TryComp<MobRescueComponent>(mob, out var comp) || comp.Body is not { } body || TerminatingOrDeleted(body))
            return false;

        if (!Tows(mob, body))
        {
            range = comp.GrabRange;
            goal = _navigation.Waypoint(mob, Transform(body).Coordinates, comp.GrabRange);
            return true;
        }

        if (comp.Bed is { } bed && !TerminatingOrDeleted(bed))
        {
            range = comp.BedRange;
            goal = _navigation.Waypoint(mob, Transform(bed).Coordinates, comp.BedRange);
            return true;
        }

        if (comp.Spot is not { } spot)
            return false;

        range = comp.SpotRange;
        goal = _navigation.Waypoint(mob, spot, comp.SpotRange);
        return true;
    }

    HTNOperatorStatus IMobJob.Act(EntityUid mob, string stage)
    {
        if (!TryComp<MobRescueComponent>(mob, out var comp) || comp.Body is not { } body)
            return HTNOperatorStatus.Finished;

        Entity<MobRescueComponent> ent = (mob, comp);
        switch (stage)
        {
            case nameof(MobRescueStage.Seek):
                if (!_interaction.InRangeUnobstructed(mob, body, comp.GrabRange))
                {
                    // At the body by distance but something stands between: after a few tries nobody tries for a while.
                    if (_transform.InRange(Transform(mob).Coordinates, Transform(body).Coordinates, comp.GrabRange + 0.3f)
                        && ++comp.Misses >= comp.MaxMisses)
                    {
                        _ai.TraceNote(mob, TraceKind, $"grab blocked at {GetNetEntity(body).Id}");
                        _errands.Reject(body, comp.LeaveTime);
                        Clear(ent, true);
                    }

                    break;
                }

                // Out of the chair it fell in first, as a player unbuckles a body before pulling it.
                if (TryComp<BuckleComponent>(body, out var buckle) && buckle.Buckled)
                    _buckle.Unbuckle((body, buckle), mob);

                if (!_pulling.TryStartPull(mob, body))
                {
                    _ai.TraceNote(mob, TraceKind, $"no hold on {GetNetEntity(body).Id}");
                    Clear(ent, true);
                }
                else
                    _ai.TraceNote(mob, TraceKind, $"pulls {GetNetEntity(body).Id} to {Destination(comp)}");

                break;
            case nameof(MobRescueStage.Towing):
                if (!Tows(mob, body) || !Arrived(ent))
                    break;

                LetGo(mob, body);
                if (comp.Bed is { } bed && BedFree(bed))
                {
                    // The body trails a pace behind and the bed may be out of its reach: it is laid on it.
                    _transform.SetCoordinates(body, Transform(bed).Coordinates);
                    _buckle.TryBuckle(body, mob, bed, popup: false);
                }

                _ai.TraceNote(mob, TraceKind, $"laid {GetNetEntity(body).Id} at {Destination(comp)}");
                _laid[body] = (Transform(body).Coordinates, comp.Bed != null);
                // Laid where it belongs: nobody else takes it straight back up.
                _errands.Reject(body, comp.LeaveTime);
                Clear(ent, true);
                break;
        }

        return HTNOperatorStatus.Finished;
    }

    void IMobJob.GoalUnreachable(EntityUid mob, MobJobFailure failure)
    {
        if (!TryComp<MobRescueComponent>(mob, out var comp))
            return;

        if (comp.Body is { } body)
        {
            // A second mover with no way to the body means nobody has one: all leave it a while. One alone may just be
            // shut in itself.
            var stage = Stage(mob);
            Drop(mob, comp, body, stage, failure.ToString(),
                failure == MobJobFailure.NoPath && stage == MobRescueStage.Seek, stage == MobRescueStage.Towing);
        }
        Clear((mob, comp), true);
    }

    /// <summary>
    /// Notes why the mover drops the body, then counts it as no way to the body, or with <paramref name="reject"/>
    /// leaves this mover off it a while.
    /// </summary>
    private void Drop(EntityUid mob, MobRescueComponent comp, EntityUid body, MobRescueStage stage, string why,
        bool noWay, bool reject)
    {
        _ai.TraceNote(mob, TraceKind, $"dropped {GetNetEntity(body).Id}: {why} at {stage}, {Away(mob, body)}");
        if (noWay)
            NoWayTo(mob, comp, body);
        else if (reject)
            _errands.Reject(mob, body, comp.LeaveTime);
    }

    /// <summary>
    /// Counts a mover who found no way to the body. A second mover with no way means nobody has one: all leave it a
    /// while, longer each time it is left from the same spot. One alone may just be shut in itself.
    /// </summary>
    private void NoWayTo(EntityUid mob, MobRescueComponent comp, EntityUid body)
    {
        var now = _timing.CurTime;
        if (_noPath.TryGetValue(body, out var last) && last.Mob != mob && now - last.At < comp.LeaveTime)
        {
            // Left again from where it lay before: still nobody's way to it, so it is left longer each time.
            // Measured on its grid, which moves under it in flight.
            var at = _transform.GetMoverCoordinates(body);
            var count = _leftAt.TryGetValue(body, out var left) && left.At.EntityId == at.EntityId
                        && (left.At.Position - at.Position).Length() <= 1f
                ? left.Count + 1
                : 0;
            if (_leftAt.Count > 256)
                _leftAt.Clear();
            _leftAt[body] = (at, count);
            var leave = comp.LeaveTime * Math.Pow(2, Math.Min(count, 6));
            if (leave > MaxLeave)
                leave = MaxLeave;
            _errands.Reject(body, leave);
            _noPath.Remove(body);
            _ai.TraceNote(mob, TraceKind,
                $"no path to {GetNetEntity(body).Id} for two movers, left by all for {leave.TotalSeconds:0} s");
        }
        else
            _noPath[body] = (mob, now);
    }

    /// <summary>How far the body lies from the mover, for the trace.</summary>
    private string Away(EntityUid mob, EntityUid body)
    {
        if (TerminatingOrDeleted(body))
            return "body gone";

        return Transform(mob).Coordinates.TryDistance(EntityManager, Transform(body).Coordinates, out var distance)
            ? $"body {distance:0.0} tiles off"
            : "body off his map";
    }

    void IMobJob.GoalEnded(EntityUid mob, MobJobEnd end)
    {
        // A walk that fails at once would be planned again every tick: the ally is left a while.
        if (end == MobJobEnd.Failed && TryComp<MobRescueComponent>(mob, out var comp) && comp.Body is { } body)
        {
            // A walk to the body that keeps failing is no way to it, as a path not found is. A tow that fails leaves
            // this mover off that body a while, or it takes it straight back up and drops it again.
            var stage = Stage(mob);
            Drop(mob, comp, body, stage, "walk failed", stage == MobRescueStage.Seek, true);
            Clear((mob, comp), true);
        }
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MobRescueComponent, PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<MobRescueComponent, MobTraitsRemovedEvent>(OnTraitsRemoved);
        SubscribeLocalEvent<MobRescueComponent, MobStateChangedEvent>(OnMobStateChanged);
        SubscribeLocalEvent<MobRescueComponent, MobBravesGunfireEvent>(OnBravesGunfire);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _laid.Clear();
        _noPath.Clear();
        _leftAt.Clear();
        _downed.Clear();
        _beds.Clear();
        _nextDowned = TimeSpan.Zero;
        _bedsTick = GameTick.Zero;
    }

    /// <summary>
    /// Whether the body still lies where a mover laid it, on ground not since come under fire: dead, or living on the
    /// bed it was laid on. A living one laid on the floor may still go to a bed that came free. Forgets it once it was
    /// moved off or is gone.
    /// </summary>
    private bool LiesWhereLaid(EntityUid body)
    {
        if (!_laid.TryGetValue(body, out var laid))
            return false;

        if (TerminatingOrDeleted(body) || !_transform.InRange(Transform(body).Coordinates, laid.At, LaidSlack))
        {
            _laid.Remove(body);
            return false;
        }

        return !_hazard.UnderFire(Transform(body).Coordinates) && (laid.Bed || _mobState.IsDead(body));
    }

    private void OnPlayerAttached(Entity<MobRescueComponent> ent, ref PlayerAttachedEvent args)
    {
        Clear(ent, false);
    }

    private void OnTraitsRemoved(Entity<MobRescueComponent> ent, ref MobTraitsRemovedEvent args)
    {
        Clear(ent, false);
    }

    private void OnMobStateChanged(Entity<MobRescueComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive)
            Clear(ent, false);
    }

    /// <summary>A mob with an ally to fetch goes onto ground under fire for it.</summary>
    private void OnBravesGunfire(Entity<MobRescueComponent> ent, ref MobBravesGunfireEvent args)
    {
        args.Braves |= ent.Comp.Body != null;
    }

    /// <summary>Where the mob's job stands, read off the ally as it is now.</summary>
    public MobRescueStage Stage(EntityUid mob)
    {
        if (!TryComp<MobRescueComponent>(mob, out var comp) || comp.Body is not { } body || TerminatingOrDeleted(body))
            return MobRescueStage.None;

        return Tows(mob, body) ? MobRescueStage.Towing : MobRescueStage.Seek;
    }

    /// <summary>
    /// Whether the mob is free to go: not buckled (in a chair or a bed) and not kept by its own work, such as a
    /// console it mans (<see cref="MobRescueVetoEvent"/>).
    /// </summary>
    private bool Free(EntityUid mob)
    {
        if (CompOrNull<BuckleComponent>(mob)?.Buckled == true)
            return false;

        var veto = new MobRescueVetoEvent();
        RaiseLocalEvent(mob, ref veto);
        return !veto.Cancelled;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var tick = _timing.CurTick;
        if (!_ai.Running || tick.Value % WalkTicks != 0)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<MobRescueComponent, ActiveNPCComponent, NumobComponent>();
        while (query.MoveNext(out var uid, out var comp, out _, out var ai))
        {
            if (!ai.Live || now < comp.NextCheck)
                continue;

            // A crew spawned together would look on the same tick for good, so each first look waits for its own turn.
            if (comp.NextCheck == TimeSpan.Zero
                && !WGTickSpread.DueSince(uid, tick, WGTickSpread.Period(_timing, (float) comp.CheckInterval.TotalSeconds), WalkTicks))
                continue;

            comp.NextCheck = now + _ai.Pace(uid, comp.CheckInterval);
            Entity<MobRescueComponent> ent = (uid, comp);
            if (comp.Body is { } body)
                Keep(ent, body);
            else
                Look(ent);
        }
    }

    /// <summary>Lets the ally go once it needs no moving, and picks another place when its bed was taken.</summary>
    private void Keep(Entity<MobRescueComponent> ent, EntityUid body)
    {
        if (!CanMove(ent, body, true) || !Free(ent))
        {
            Clear(ent, false);
            return;
        }

        if (ent.Comp.Bed is not { } bed || BedFree(bed))
            return;

        if (!TryPickPlace(ent, body, out var next, out var spot))
        {
            Clear(ent, true);
            return;
        }

        ent.Comp.Bed = next;
        ent.Comp.Spot = spot;
        ent.Comp.Revision++;
        _jobs.Invalidate(ent);
    }

    /// <summary>Takes on the nearest fallen ally that has somewhere better to lie.</summary>
    private void Look(Entity<MobRescueComponent> ent)
    {
        if (Downed().Count == 0 || !_senses.IsFighting(ent))
            return;

        var own = _transform.GetMapCoordinates(ent);
        _ai.SearchCircle(ent, ent.Comp.SearchRange, out var radius, out var ship);
        TryComp<MobSensesComponent>(ent, out var senses);
        bool? free = null;
        bool? calm = null;
        EntityUid? best = null;
        EntityUid? bestBed = null;
        EntityCoordinates? bestSpot = null;
        var bestDistance = float.MaxValue;
        foreach (var body in _downed)
        {
            if (body == ent.Owner || TerminatingOrDeleted(body))
                continue;

            var xform = Transform(body);
            if (xform.MapID != own.MapId || ship != null && xform.GridUid != ship)
                continue;

            var at = _transform.GetMapCoordinates(body, xform);
            var distance = (at.Position - own.Position).Length();
            if (distance >= bestDistance || ship == null && distance > radius + BodyRadius || !CanMove(ent, body, false))
                continue;

            // Asked once a body is there to move: most looks find none.
            if (!(free ??= Free(ent)))
                return;

            // One it has no way to, as from behind shut blast doors, is left to an ally who can get there.
            if (!_ai.IsInsideLeash(ent, xform.GridUid, at, true) || _rooms.NoWay(ent, own, at))
                continue;

            // In a fight the ally must lie out of every known hostile's sight, as for aid.
            if (!(calm ??= _inventory.IsCalm(ent)) && (senses == null || Seen(senses, at, xform.GridUid)))
                continue;

            if (!TryPickPlace(ent, body, out var bed, out var spot))
                continue;

            best = body;
            bestBed = bed;
            bestSpot = spot;
            bestDistance = distance;
        }

        if (best is not { } chosen || !_errands.TryClaim(ent, chosen, MobClaimPurpose.Transport))
            return;

        ent.Comp.Body = chosen;
        ent.Comp.Misses = 0;
        ent.Comp.Bed = bestBed;
        ent.Comp.Spot = bestSpot;
        ent.Comp.Revision++;
        _jobs.Invalidate(ent);
        _ai.TraceNote(ent, TraceKind, $"goes for {GetNetEntity(chosen).Id}, to {Destination(ent.Comp)}");
    }

    /// <summary>The numobs that are down or dead, read again when the list is old.</summary>
    private List<EntityUid> Downed()
    {
        var now = _timing.CurTime;
        if (now < _nextDowned)
            return _downed;

        _nextDowned = now + DownedRefresh;
        _downed.Clear();
        var query = EntityQueryEnumerator<NumobComponent, MobStateComponent>();
        while (query.MoveNext(out var uid, out _, out _))
        {
            if (_ai.IsDowned(uid))
                _downed.Add(uid);
        }

        return _downed;
    }

    /// <summary>
    /// Whether the mob can move the body: an ally that is down or dead, on a grid, in no container, held by nobody
    /// else and not already in a bed that heals. With <paramref name="own"/> off also one nobody else has taken on or
    /// is treating, that this mob has not just left, and that it can pull.
    /// </summary>
    private bool CanMove(Entity<MobRescueComponent> ent, EntityUid body, bool own)
    {
        if (body == ent.Owner || TerminatingOrDeleted(body) || !_mobState.IsAlive(ent)
            || !HasComp<NumobComponent>(body) || !_ai.IsAlly(ent, body) || !_ai.IsDowned(body)
            || Transform(body).GridUid == null || _container.IsEntityOrParentInContainer(body) || OnCareBed(body))
            return false;

        if (CompOrNull<PullableComponent>(body)?.Puller is { } puller && puller != ent.Owner)
            return false;
        if (own)
            return true;

        return !LiesWhereLaid(body) && !_errands.Rejected(ent, body) && !_errands.RejectedFor(ent, body, LeftKind)
               && !_errands.ClaimedByOther(ent, body)
               && (!_aid.TreatedByOther(ent, body) || OnHazard(body))
               && _pulling.CanPull(ent, body);
    }

    /// <summary>Whether the body lies on ground under fire or that would hurt it.</summary>
    private bool OnHazard(EntityUid body)
    {
        var at = Transform(body).Coordinates;
        return _hazard.UnderFire(at) || _hazard.IsHazard(body, at);
    }

    /// <summary>
    /// Where the body should lie: a free bed that heals on its grid, medical beds first, else (and for the dead) the
    /// floor by a medical bed, else, for a body on a hazard, the nearest safe floor. False when it lies well enough where it is, or on
    /// ground under fire that was hit too lately to go in.
    /// </summary>
    private bool TryPickPlace(Entity<MobRescueComponent> ent, EntityUid body, out EntityUid? bed, out EntityCoordinates? spot)
    {
        bed = null;
        spot = null;
        var xform = Transform(body);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
            return false;

        var tile = _map.CoordinatesToTile(grid, gridComp, xform.Coordinates);
        var underFire = _hazard.UnderFire(grid, tile);
        if (underFire && _hazard.SinceGunfire(grid) is { } since && since < ent.Comp.BraveAfter)
            return false;

        var hazard = underFire || _hazard.IsHazard(body, grid, tile);
        // The dead leave the beds to the living and lie on the floor by them.
        var dead = _mobState.IsDead(body);
        if (ent.Comp.UsesBeds)
        {
            var from = xform.LocalPosition;
            var medical = false;
            EntityUid? nearestMedical = null;
            var nearestMedicalDistance = float.MaxValue;
            var bestDistance = float.MaxValue;
            foreach (var (uid, strap, bedXform) in Beds())
            {
                if (bedXform.GridUid != grid || !bedXform.Anchored || HasComp<OperatingTableComponent>(uid)
                    || _hazard.IsHazard(ent.Owner, bedXform.Coordinates))
                    continue;

                var isMedical = HasComp<WGMedicalBedComponent>(uid);
                var distance = (bedXform.LocalPosition - from).Length();
                if (isMedical && distance < nearestMedicalDistance)
                {
                    nearestMedical = uid;
                    nearestMedicalDistance = distance;
                }

                if (dead || strap.BuckledEntities.Count > 0 || _errands.ClaimedByOther(ent, uid)
                    || medical && !isMedical
                    || medical == isMedical && distance >= bestDistance)
                    continue;

                bed = uid;
                medical = isMedical;
                bestDistance = distance;
            }

            if (bed != null)
                return true;

            // Every bed taken: the floor of the room the medical beds are in, unless it lies there already.
            if (nearestMedical is { } ward)
            {
                if (!hazard && nearestMedicalDistance <= ent.Comp.RoomRange + 1f)
                    return false;

                var wardTile = _map.CoordinatesToTile(grid, gridComp, Transform(ward).Coordinates);
                if (TryFindFloor(ent, grid, gridComp, wardTile, ent.Comp.RoomRange, out var floor))
                {
                    spot = floor;
                    return true;
                }
            }
        }

        if (!hazard || !TryFindFloor(ent, grid, gridComp, tile, ent.Comp.SafeRange, out var safe))
            return false;

        spot = safe;
        return true;
    }

    /// <summary>Every bed that heals, read at most once a tick and reused for each rescuer and body.</summary>
    private List<(EntityUid Uid, StrapComponent Strap, TransformComponent Xform)> Beds()
    {
        if (_bedsTick == _timing.CurTick)
            return _beds;

        _bedsTick = _timing.CurTick;
        _beds.Clear();
        var beds = EntityQueryEnumerator<HealOnBuckleComponent, StrapComponent, TransformComponent>();
        while (beds.MoveNext(out var uid, out _, out var strap, out var xform))
        {
            _beds.Add((uid, strap, xform));
        }

        return _beds;
    }

    /// <summary>The nearest free tile round the origin that would hurt neither the mob nor a body laid on it.</summary>
    private bool TryFindFloor(Entity<MobRescueComponent> ent, EntityUid grid, MapGridComponent gridComp, Vector2i origin,
        int range, out EntityCoordinates floor)
    {
        floor = default;
        foreach (var tile in MobHazardSystem.TilesOutward(origin, range))
        {
            if (!_map.TryGetTileRef(grid, gridComp, tile, out var tileRef) || tileRef.Tile.IsEmpty
                || _turf.IsTileBlocked(grid, tile, CollisionGroup.MobMask, gridComp)
                || _hazard.UnderFire(grid, tile)
                || _hazard.IsHazard(ent.Owner, grid, tile)
                || _errands.TileClaimedByOther(ent, grid, tile))
                continue;

            floor = _map.GridTileToLocal(grid, gridComp, tile);
            return true;
        }

        return false;
    }

    private bool Arrived(Entity<MobRescueComponent> ent)
    {
        var here = Transform(ent).Coordinates;
        if (ent.Comp.Bed is { } bed && !TerminatingOrDeleted(bed))
            return _transform.InRange(here, Transform(bed).Coordinates, ent.Comp.BedRange + 0.3f);

        return ent.Comp.Spot is { } spot && _transform.InRange(here, spot, ent.Comp.SpotRange + 0.3f);
    }

    private bool BedFree(EntityUid bed)
    {
        return !TerminatingOrDeleted(bed) && TryComp<StrapComponent>(bed, out var strap) && strap.BuckledEntities.Count == 0;
    }

    /// <summary>Whether the body lies in a bed that heals: buckled in it, or laid on it and held there by it.</summary>
    private bool OnCareBed(EntityUid body)
    {
        return CompOrNull<BuckleComponent>(body)?.BuckledTo is { } strap && HasComp<HealOnBuckleComponent>(strap)
               || HasComp<HealOnBuckleComponent>(Transform(body).ParentUid);
    }

    /// <summary>Whether a known hostile aboard sees the spot. One on another grid is the gunfire rule's business.</summary>
    private bool Seen(MobSensesComponent senses, MapCoordinates position, EntityUid? grid)
    {
        foreach (var entry in senses.Known)
        {
            if (_transform.GetGrid(entry.Position) == grid && _senses.CanSee(_ai.ToMap(entry.Position), position))
                return true;
        }

        return false;
    }

    private bool Tows(EntityUid mob, EntityUid body)
    {
        return CompOrNull<PullableComponent>(body)?.Puller == mob;
    }

    private void LetGo(EntityUid mob, EntityUid body)
    {
        if (TryComp<PullableComponent>(body, out var pullable) && pullable.Puller == mob)
            _pulling.TryStopPull(body, pullable, mob);
    }

    private string Destination(MobRescueComponent comp)
    {
        return comp.Bed is { } bed ? $"bed {GetNetEntity(bed).Id}" : comp.Spot is { } spot ? $"floor {spot.Position}" : "-";
    }

    /// <summary>Lets go of the ally and drops the job, and with <paramref name="leave"/> passes it over a while.</summary>
    private void Clear(Entity<MobRescueComponent> ent, bool leave)
    {
        if (ent.Comp.Body is not { } body)
            return;

        LetGo(ent, body);
        _errands.Release(ent, body);
        if (leave)
            _errands.Reject(ent, body, ent.Comp.LeaveTime, LeftKind);

        ent.Comp.Body = null;
        ent.Comp.Misses = 0;
        ent.Comp.Bed = null;
        ent.Comp.Spot = null;
        ent.Comp.Revision++;
        _jobs.Invalidate(ent);
    }
}

/// <summary>Raised on a mob about to take on or keep a body to move; cancel it to keep the mob where it is.</summary>
[ByRefEvent]
public record struct MobRescueVetoEvent(bool Cancelled = false);
