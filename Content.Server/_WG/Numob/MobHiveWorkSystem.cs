using System.Numerics;
using Content.Server._WG.Xenonids.Weeds;
using Content.Server.NPC.HTN;
using Content.Shared._WG.Xenonids;
using Content.Shared._WG.Xenonids.Construction;
using Content.Shared._WG.Xenonids.Construction.Nest;
using Content.Shared._WG.Xenonids.Plasma;
using Content.Shared._WG.Xenonids.Rest;
using Content.Shared._WG.Xenonids.Weeds;
using Content.Shared.Damage;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC;
using Content.Shared.Physics;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>
/// The job "HiveWork" (<see cref="MobHiveWorkComponent"/>): a calm mob keeps its hive with its own player actions.
/// Each task is picked in this system's update and done as a player would: walk there, use the action, wait out its
/// do-after.
/// </summary>
public sealed partial class MobHiveWorkSystem : EntitySystem, IMobJob
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MobErrandSystem _errands = default!;
    [Dependency] private MobJobSystem _jobs = default!;
    [Dependency] private MobPlayerActionsSystem _playerActions = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private NumobSystem _ai = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedXenoWeedsSystem _weeds = default!;
    [Dependency] private XenoPlasmaSystem _plasma = default!;
    [Dependency] private XenoRestSystem _rest = default!;

    private const string FailKey = "MobHiveWork";

    private static readonly IReadOnlyCollection<string> JobStages = MobJobSystem.StagesOf<MobHiveTask>();

    private readonly HashSet<Entity<RepairableXenoStructureComponent>> _repairs = new();
    private readonly HashSet<Entity<XenoPlasmaComponent>> _xenos = new();
    private readonly HashSet<Entity<XenoNestSurfaceComponent>> _walls = new();
    private readonly HashSet<Entity<WGXenoWeedNodeComponent>> _nodes = new();
    private int _nodeLimit;

    string IMobJob.JobName => "HiveWork";
    int IMobJob.Priority => 20;
    MobJobCategory IMobJob.Category => MobJobCategory.Routine;
    IReadOnlyCollection<string> IMobJob.Stages => JobStages;
    string IMobJob.Stage(EntityUid mob) => (CompOrNull<MobHiveWorkComponent>(mob)?.Task ?? MobHiveTask.None).ToString();
    int IMobJob.Revision(EntityUid mob) => CompOrNull<MobHiveWorkComponent>(mob)?.Revision ?? 0;
    bool IMobJob.CanActInPlace(EntityUid mob, string stage) => stage == nameof(MobHiveTask.Rest);

    bool IMobJob.Goal(EntityUid mob, out EntityCoordinates goal, out float? range)
    {
        goal = default;
        range = null;
        if (!TryComp<MobHiveWorkComponent>(mob, out var comp))
            return false;

        switch (comp.Task)
        {
            case MobHiveTask.Repair:
            case MobHiveTask.Plasma:
                if (comp.Target is not { } target || TerminatingOrDeleted(target))
                    return false;

                goal = Transform(target).Coordinates;
                range = 1.4f;
                return true;
            case MobHiveTask.Weeds:
                goal = comp.Spot;
                range = 0.3f;
                return goal.IsValid(EntityManager);
            case MobHiveTask.Wall:
                goal = comp.Spot;
                range = 1.4f;
                return goal.IsValid(EntityManager);
            default:
                return false;
        }
    }

    HTNOperatorStatus IMobJob.Act(EntityUid mob, string stage)
    {
        if (!TryComp<MobHiveWorkComponent>(mob, out var comp) || comp.Task.ToString() != stage)
            return HTNOperatorStatus.Finished;

        Entity<MobHiveWorkComponent> ent = (mob, comp);
        var now = _timing.CurTime;
        if (comp.Started)
        {
            if (now < comp.BusyUntil && StillGoing(ent))
                return HTNOperatorStatus.Continuing;

            Finish(ent, comp.Task == MobHiveTask.Rest);
            return HTNOperatorStatus.Finished;
        }

        if (!Start(ent))
        {
            Fail(ent);
            return HTNOperatorStatus.Finished;
        }

        comp.Started = true;
        return HTNOperatorStatus.Continuing;
    }

    void IMobJob.GoalUnreachable(EntityUid mob, MobJobFailure failure)
    {
        if (TryComp<MobHiveWorkComponent>(mob, out var comp))
            Fail((mob, comp));
    }

    void IMobJob.GoalEnded(EntityUid mob, MobJobEnd end)
    {
        if (end == MobJobEnd.Failed && TryComp<MobHiveWorkComponent>(mob, out var comp))
            Fail((mob, comp));
    }

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, WGXenoCVars.WildNodeLimit, value => _nodeLimit = value, true);
        SubscribeLocalEvent<MobHiveWorkComponent, PlayerAttachedEvent>((Entity<MobHiveWorkComponent> ent, ref PlayerAttachedEvent _) =>
            Drop(ent));
        SubscribeLocalEvent<MobHiveWorkComponent, MobTraitsRemovedEvent>((Entity<MobHiveWorkComponent> ent, ref MobTraitsRemovedEvent _) =>
            Drop(ent));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_ai.Running)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<MobHiveWorkComponent, ActiveNPCComponent, NumobComponent>();
        while (query.MoveNext(out var uid, out var comp, out _, out var ai))
        {
            if (!ai.Live || now < comp.NextCheck)
                continue;

            comp.NextCheck = now + _ai.Pace(uid, comp.CheckInterval);
            Entity<MobHiveWorkComponent> ent = (uid, comp);
            if (!_mobState.IsAlive(uid) || HasComp<ActorComponent>(uid))
            {
                Drop(ent);
                continue;
            }

            // A hostile ends the work: a resting xeno gets up to fight.
            if (!Calm(uid))
            {
                Drop(ent);
                continue;
            }

            if (comp.Task == MobHiveTask.None)
                Pick(ent);
        }
    }

    /// <summary>No hostile known, no alert and no hit taken a moment ago.</summary>
    private bool Calm(EntityUid mob)
    {
        var now = _timing.CurTime;
        return _senses.Sense(mob) is not { } senses
               || senses.Hostile == null && now >= senses.AlertUntil && now >= senses.ThreatUntil;
    }

    /// <summary>Takes the first task that applies: rest, repair, plasma, a wall, weeds.</summary>
    private void Pick(Entity<MobHiveWorkComponent> ent)
    {
        var comp = ent.Comp;
        if (_ai.Hurt(ent) >= comp.RestAbove && HasComp<XenoComponent>(ent) && _weeds.IsOnFriendlyWeeds(ent.Owner))
        {
            Assign(ent, MobHiveTask.Rest, null, EntityCoordinates.Invalid);
            return;
        }

        if (FindRepair(ent) is { } repair)
        {
            Assign(ent, MobHiveTask.Repair, repair, EntityCoordinates.Invalid);
            return;
        }

        if (_playerActions.HasAction(ent, comp.PlasmaAction) && Spare(ent, 0f) && FindLowPlasma(ent) is { } low)
        {
            Assign(ent, MobHiveTask.Plasma, low, EntityCoordinates.Invalid);
            return;
        }

        if (!TryHome(ent, out var home, out var grid))
            return;

        if (_playerActions.HasAction(ent, comp.WallAction) && Spare(ent, comp.WallCost)
            && FindWallSpot(ent, home, grid) is { } wall)
        {
            Assign(ent, MobHiveTask.Wall, null, wall);
            return;
        }

        if (_playerActions.HasAction(ent, comp.WeedsAction) && Spare(ent, comp.WeedsCost)
            && HasRoomForNode(home, comp.WeedRange) && FindWeedSpot(ent, home, grid) is { } weeds)
            Assign(ent, MobHiveTask.Weeds, null, weeds);
    }

    /// <summary>Uses the task's action where the mob stands. False when it didn't take.</summary>
    private bool Start(Entity<MobHiveWorkComponent> ent)
    {
        var comp = ent.Comp;
        var now = _timing.CurTime;
        switch (comp.Task)
        {
            case MobHiveTask.Rest:
                comp.BusyUntil = TimeSpan.MaxValue;
                return HasComp<XenoRestingComponent>(ent) || _rest.TryRestAction(ent.Owner);
            case MobHiveTask.Repair:
                if (comp.Target is not { } structure || !_interaction.InteractHand(ent, structure))
                    return false;

                comp.BusyUntil = now + comp.RepairTime;
                return true;
            case MobHiveTask.Plasma:
                if (comp.Target is not { } xeno || !_playerActions.Use(ent, comp.PlasmaAction, xeno))
                    return false;

                comp.BusyUntil = now + comp.PlasmaTime;
                return true;
            case MobHiveTask.Weeds:
                comp.BusyUntil = now;
                return _playerActions.Use(ent, comp.WeedsAction);
            case MobHiveTask.Wall:
                // The choice a player makes in the structure menu, then the secrete action at the spot.
                var choose = new XenoChooseStructureBuiMsg(comp.Wall) { Actor = ent.Owner, UiKey = XenoChooseStructureUI.Key };
                RaiseLocalEvent(ent.Owner, (object) choose, true);
                if (!_playerActions.UseAt(ent, comp.WallAction, comp.Spot))
                    return false;

                comp.BusyUntil = now + comp.BuildTime;
                return true;
            default:
                return false;
        }
    }

    /// <summary>Whether the task the mob started still has something to do.</summary>
    private bool StillGoing(Entity<MobHiveWorkComponent> ent)
    {
        var comp = ent.Comp;
        return comp.Task switch
        {
            MobHiveTask.Rest => HasComp<XenoRestingComponent>(ent) && _ai.Hurt(ent) > comp.RestUntil,
            MobHiveTask.Repair => comp.Target is { } target && Damaged(target),
            _ => true,
        };
    }

    private EntityUid? FindRepair(Entity<MobHiveWorkComponent> ent)
    {
        _repairs.Clear();
        _lookup.GetEntitiesInRange(Transform(ent).Coordinates, ent.Comp.SearchRange, _repairs);
        foreach (var (structure, _) in _repairs)
        {
            if (Damaged(structure) && MayTry(ent, structure) && !_errands.ClaimedByOther(ent, structure))
                return structure;
        }

        return null;
    }

    private EntityUid? FindLowPlasma(Entity<MobHiveWorkComponent> ent)
    {
        _xenos.Clear();
        _lookup.GetEntitiesInRange(Transform(ent).Coordinates, ent.Comp.SearchRange, _xenos);
        foreach (var (xeno, plasma) in _xenos)
        {
            if (xeno != ent.Owner && plasma.MaxPlasma > 0 && plasma.Plasma < plasma.MaxPlasma * ent.Comp.PlasmaLow
                && _mobState.IsAlive(xeno) && _ai.IsAlly(ent, xeno) && MayTry(ent, xeno))
                return xeno;
        }

        return null;
    }

    /// <summary>A free tile on weeds in the ring round home, while the ring holds fewer walls than the cap.</summary>
    private EntityCoordinates? FindWallSpot(Entity<MobHiveWorkComponent> ent, EntityCoordinates home, Entity<MapGridComponent> grid)
    {
        var comp = ent.Comp;
        _walls.Clear();
        _lookup.GetEntitiesInRange(home, comp.WallMax + 0.5f, _walls);
        if (_walls.Count >= comp.WallCap)
            return null;

        for (var i = 0; i < comp.Samples; i++)
        {
            var spot = Sample(home, comp.WallMin, comp.WallMax);
            if (Usable(ent, grid, spot) && _weeds.IsOnWeeds(grid, spot))
                return spot;
        }

        return null;
    }

    /// <summary>
    /// The bare tile nearest home among the samples within the weed range that weeds could grow on, so gaps in the hive
    /// floor are filled before it spreads.
    /// </summary>
    private EntityCoordinates? FindWeedSpot(Entity<MobHiveWorkComponent> ent, EntityCoordinates home, Entity<MapGridComponent> grid)
    {
        var comp = ent.Comp;
        EntityCoordinates? best = null;
        var bestDistance = float.MaxValue;
        for (var i = 0; i < comp.Samples; i++)
        {
            var spot = Sample(home, 0f, comp.WeedRange);
            if (!spot.TryDistance(EntityManager, home, out var distance) || distance >= bestDistance)
                continue;

            if (Usable(ent, grid, spot) && !_weeds.IsOnWeeds(grid, spot) && CanWeed(grid, spot))
            {
                best = spot;
                bestDistance = distance;
            }
        }

        return best;
    }

    /// <summary>Whether the weed nodes within a range of a home are fewer than <c>wg.xeno_wild_node_limit</c>.</summary>
    public bool HasRoomForNode(EntityCoordinates home, float range)
    {
        if (_nodeLimit <= 0)
            return true;

        _nodes.Clear();
        _lookup.GetEntitiesInRange(home, range, _nodes);
        return _nodes.Count < _nodeLimit;
    }

    /// <summary>Whether weeds can grow on the tile, by the weeds' own rule.</summary>
    private bool CanWeed(Entity<MapGridComponent> grid, EntityCoordinates spot)
    {
        var tile = _map.TileIndicesFor(grid, grid.Comp, spot);
        return _weeds.CanSpreadWeedsPopup(grid, new Vector2(tile.X, tile.Y), null, null);
    }

    /// <summary>A tile centre on the home grid that no task failed on lately and nothing blocks.</summary>
    private bool Usable(Entity<MobHiveWorkComponent> ent, Entity<MapGridComponent> grid, EntityCoordinates spot)
    {
        var tile = _map.TileIndicesFor(grid, grid.Comp, spot);
        return _map.TryGetTileRef(grid, grid.Comp, tile, out var tileRef) && !tileRef.Tile.IsEmpty
               && _errands.MayRetry(ent, (FailKey, tile))
               && !_lookup.AnyEntitiesIntersecting(_map.ToCenterCoordinates(grid, tile, grid.Comp),
                   LookupFlags.Static);
    }

    private EntityCoordinates Sample(EntityCoordinates home, float min, float max)
    {
        var angle = _random.NextAngle();
        var distance = _random.NextFloat(min, max);
        var offset = angle.ToVec() * distance;
        var at = home.Offset(offset);
        return new EntityCoordinates(at.EntityId, new Vector2(MathF.Floor(at.X) + 0.5f, MathF.Floor(at.Y) + 0.5f));
    }

    /// <summary>The mob's home and the grid under it.</summary>
    private bool TryHome(EntityUid mob, out EntityCoordinates home, out Entity<MapGridComponent> grid)
    {
        home = CompOrNull<MobLeashComponent>(mob)?.Home ?? EntityCoordinates.Invalid;
        if (!home.IsValid(EntityManager))
            home = Transform(mob).Coordinates;

        grid = default;
        if (_transform.GetGrid(home) is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var gridComp))
            return false;

        grid = (gridUid, gridComp);
        home = new EntityCoordinates(gridUid, Vector2.Transform(_transform.ToMapCoordinates(home).Position,
            _transform.GetInvWorldMatrix(gridUid)));
        return true;
    }

    /// <summary>Whether the mob has the plasma for a task and its fight reserve.</summary>
    private bool Spare(Entity<MobHiveWorkComponent> ent, float cost)
    {
        return TryComp<XenoPlasmaComponent>(ent, out var plasma)
               && _plasma.HasPlasma((ent.Owner, plasma), cost + ent.Comp.PlasmaReserve);
    }

    private bool Damaged(EntityUid uid)
    {
        return !TerminatingOrDeleted(uid) && CompOrNull<DamageableComponent>(uid)?.TotalDamage > 0;
    }

    private bool MayTry(EntityUid mob, EntityUid target)
    {
        return _errands.MayRetry(mob, (FailKey, target));
    }

    private void Assign(Entity<MobHiveWorkComponent> ent, MobHiveTask task, EntityUid? target, EntityCoordinates spot)
    {
        var comp = ent.Comp;
        if (target is { } claimed && !_errands.TryClaim(ent, claimed, MobClaimPurpose.Workplace))
            return;

        comp.Task = task;
        comp.Target = target;
        comp.Spot = spot;
        comp.Started = false;
        comp.Revision++;
        _jobs.Invalidate(ent);
    }

    /// <summary>The task failed: the thing or spot is left alone a while.</summary>
    private void Fail(Entity<MobHiveWorkComponent> ent)
    {
        var comp = ent.Comp;
        if (comp.Target is { } target)
            _errands.HoldRetry(ent, (FailKey, target), comp.FailWait);
        else if (comp.Spot.IsValid(EntityManager) && _transform.GetGrid(comp.Spot) is { } gridUid
                 && TryComp<MapGridComponent>(gridUid, out var grid))
            _errands.HoldRetry(ent, (FailKey, _map.TileIndicesFor(gridUid, grid, comp.Spot)), comp.FailWait);

        Finish(ent, false);
    }

    /// <summary>Ends the task. With <paramref name="standUp"/>, a resting mob gets up.</summary>
    private void Finish(Entity<MobHiveWorkComponent> ent, bool standUp)
    {
        var comp = ent.Comp;
        if (standUp && HasComp<XenoRestingComponent>(ent))
            _rest.TryRestAction(ent.Owner);
        if (comp.Target is { } target)
            _errands.Release(ent, target);

        comp.Task = MobHiveTask.None;
        comp.Target = null;
        comp.Spot = EntityCoordinates.Invalid;
        comp.Started = false;
        comp.Revision++;
        _jobs.Invalidate(ent);
    }

    /// <summary>Drops the task at once, as a fight starts or a player takes the mob.</summary>
    private void Drop(Entity<MobHiveWorkComponent> ent)
    {
        if (ent.Comp.Task != MobHiveTask.None)
            Finish(ent, true);
    }
}
