using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Pathfinding;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Points;

/// <summary>A numob operator that picks a point for the mob to move to, and the path there.</summary>
public abstract partial class MobPointOperator : MobOperator
{
    [Dependency] protected IEntityManager EntManager = default!;
    [Dependency] private IGameTiming _pointTiming = default!;
    protected NumobSystem Ai = default!;
    protected MobSensesSystem Senses = default!;
    protected MobTacticsSystem Tactics = default!;
    protected PathfindingSystem Pathfinding = default!;
    protected SharedTransformSystem TransformSystem = default!;
    protected MobNavigationSystem Navigation = default!;
    private MobDoorSystem _doors = default!;

    /// <summary>How far past the other grid's port a leg through a dock ends.</summary>
    protected const float WaypointReach = 1f;

    /// <summary>How close to a port or past it counts as there.</summary>
    protected const float WaypointRange = 0.6f;

    /// <summary>How close to the open tile outside a hull airlock counts as there, to head in through the airlock.</summary>
    protected const float HullEntryReach = 1.5f;

    /// <summary>MoveToOperator's blackboard key for a walk straight at the point, without a path.</summary>
    protected const string DockDirectKey = NumobBlackboard.DirectMoveTarget;
    internal const string RouteKey = "MobDockRoute";

    /// <summary>The blackboard key the stock move task reads its arrival range from.</summary>
    protected const string MoveRangeKey = NumobBlackboard.MovementRange;

    /// <summary>Blackboard key the picked point goes in.</summary>
    [DataField]
    public string TargetKey = NumobBlackboard.TacticalCoordinates;

    /// <summary>Blackboard key the path to the point goes in.</summary>
    [DataField]
    public string PathfindKey = NPCBlackboard.PathfindKey;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        Ai = sysManager.GetEntitySystem<NumobSystem>();
        Senses = sysManager.GetEntitySystem<MobSensesSystem>();
        Tactics = sysManager.GetEntitySystem<MobTacticsSystem>();
        Pathfinding = sysManager.GetEntitySystem<PathfindingSystem>();
        TransformSystem = sysManager.GetEntitySystem<SharedTransformSystem>();
        Navigation = sysManager.GetEntitySystem<MobNavigationSystem>();
        _doors = sysManager.GetEntitySystem<MobDoorSystem>();
    }

    /// <summary>The stat each pick this node plans counts toward.</summary>
    protected virtual NumobStat PickStat => NumobStat.PointPicks;

    /// <summary>A mob that cannot move plans no walk. It can still turn.</summary>
    protected override bool MayPlan(EntityUid owner)
    {
        if (!Ai.CanWalk(owner))
            return false;

        Ai.Tally(PickStat);
        return true;
    }

    /// <summary>A plan that fails this soon after the pick started counts as failing at once.</summary>
    [DataField]
    public TimeSpan QuickFail = TimeSpan.FromSeconds(1);

    /// <summary>How long the pick waits after its plan failed at once, so the same walk is not planned every tick.</summary>
    [DataField]
    public TimeSpan QuickFailHold = TimeSpan.FromSeconds(2);

    private const string StartedKey = "NumobPointStarted";

    public override void Startup(NPCBlackboard blackboard)
    {
        base.Startup(blackboard);
        blackboard.SetValue(StartedKey, _pointTiming.CurTime);
        if (blackboard.TryGetValue<MobNavigationSystem.DockRoute>(RouteKey, out var route, EntManager))
            Navigation.Started(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner), route);
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        return blackboard.TryGetValue<MobNavigationSystem.DockRoute>(RouteKey, out var route, EntManager)
            && !Navigation.Connected(route) ? HTNOperatorStatus.Failed : HTNOperatorStatus.Finished;
    }

    public override void PlanShutdown(NPCBlackboard blackboard)
    {
        base.PlanShutdown(blackboard);
        if (blackboard.TryGetValue<TimeSpan>(StartedKey, out var started, EntManager))
        {
            blackboard.Remove<TimeSpan>(StartedKey);
            if (PlanFailed(blackboard) && _pointTiming.CurTime - started < QuickFail)
                HoldRetry(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner), QuickFailHold);
        }

        if (!blackboard.TryGetValue<MobNavigationSystem.DockRoute>(RouteKey, out var route, EntManager))
            return;

        Navigation.Ended(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner), route);
        blackboard.Remove<MobNavigationSystem.DockRoute>(RouteKey);
    }

    /// <summary>A replan to the same point can keep the path already in use.</summary>
    protected bool WalkingTo(EntityUid owner, EntityCoordinates point)
    {
        return EntManager.TryGetComponent<NPCSteeringComponent>(owner, out var steering)
            && steering is { DirectMove: false, Status: SteeringStatus.Moving, CurrentPath.Count: > 0 }
            && steering.Coordinates.Equals(point);
    }

    /// <summary>Ground walkers cannot cross between two disconnected grids.</summary>
    protected bool Disconnected(EntityUid owner, EntityCoordinates goal)
    {
        return EntManager.GetComponent<TransformComponent>(owner).GridUid is { } here
            && TransformSystem.GetGrid(goal) is { } there && here != there && !Ai.CanMoveInSpace(owner);
    }

    /// <summary>The point and the path to it, or no plan when there is no path.</summary>
    protected (bool Valid, Dictionary<string, object>? Effects) Result(PathResultEvent? path, EntityCoordinates target)
    {
        if (path == null)
            return (false, null);

        return (true, new Dictionary<string, object>
        {
            { TargetKey, target },
            { PathfindKey, path },
        });
    }

    /// <summary>The point alone, with no path: where the mob stands, or a point the move paths to itself.</summary>
    protected (bool Valid, Dictionary<string, object>? Effects) Target(EntityCoordinates target)
    {
        return (true, new Dictionary<string, object>
        {
            { TargetKey, target },
        });
    }

    /// <summary>A safe path to the mob's leash home, through the docks when home is on a ship docked to the mob's.</summary>
    protected async Task<(bool Valid, Dictionary<string, object>? Effects)> GoHome(EntityUid owner,
        NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var home = EntManager.GetComponent<MobLeashComponent>(owner).Home;
        if (!home.IsValid(EntManager))
            return (false, null);

        // No path leads home from open space, so a mob that can fly goes straight at it.
        if (Ai.IsAdrift(owner) && Ai.CanMoveInSpace(owner))
            return FlyHome(owner, home);

        var leg = Navigation.PlanLeg(owner, home, WaypointReach, out var route);
        if (route is { } crossing)
            return await DockLeg(owner, leg, crossing, blackboard, cancelToken);

        if (Disconnected(owner, home))
            return (false, null);

        var path = await Tactics.PathHome(owner, blackboard, cancelToken);
        if (cancelToken.IsCancellationRequested || EntManager.Deleted(owner) || !home.IsValid(EntManager))
            return (false, null);

        if (path != null)
            return Result(path, home);

        // On the hull outside, where no walk leads in: one that can fly goes round to an airlock.
        return Ai.InVacuum(owner) && Ai.CanMoveInSpace(owner) ? FlyHome(owner, home) : (false, null);
    }

    /// <summary>Flies straight at home, through the hull's nearest airlock.</summary>
    private (bool Valid, Dictionary<string, object>? Effects) FlyHome(EntityUid owner, EntityCoordinates home)
    {
        // Through the hull's nearest airlock: first to open space just outside it, then onto the airlock itself,
        // from where the walk home is pathed, round the hull where it stands in the way.
        var target = home;
        // Standing on the hull outside: first a step off it into open space, from where the flight round goes.
        if (!Ai.IsAdrift(owner) && Ai.TryNearestOpenSpace(owner, 4, out var open))
            target = open;
        else if (TransformSystem.GetGrid(home) is { } homeGrid
            && Navigation.TryHullEntry(homeGrid, TransformSystem.GetWorldPosition(owner), out var door, out var outside))
        {
            var near = TransformSystem.InRange(EntManager.GetComponent<TransformComponent>(owner).Coordinates, outside,
                HullEntryReach);
            target = near ? door : Navigation.OpenSpaceStep(owner, homeGrid, outside);
            // At its own airlock: it opens, as a crewman's keycard would open it.
            if (near)
                _doors.OpenHomeDoorAt(owner, door);
        }

        if (Ai.Tracing)
            Ai.TraceNote(owner, "home", $"flies to {TransformSystem.ToMapCoordinates(target).Position:0.0}");

        return (true, new Dictionary<string, object>
        {
            { TargetKey, target },
            { DockDirectKey, true },
        });
    }

    /// <summary>
    /// One leg of a walk through a dock (<see cref="MobNavigationSystem.Waypoint"/>): to this grid's port it is pathed,
    /// across onto the other grid it is walked straight.
    /// </summary>
    private protected async Task<(bool Valid, Dictionary<string, object>? Effects)> DockLeg(EntityUid owner,
        EntityCoordinates leg, MobNavigationSystem.DockRoute route, NPCBlackboard blackboard, CancellationToken cancelToken)
    {
        var xform = EntManager.GetComponent<TransformComponent>(owner);
        if (xform.GridUid is not { } grid || TransformSystem.GetGrid(leg) != grid)
        {
            return (true, new Dictionary<string, object>
            {
                { TargetKey, leg },
                { RouteKey, route },
                { DockDirectKey, true },
            });
        }

        var effects = new Dictionary<string, object> { { TargetKey, leg }, { RouteKey, route } };
        if (WalkingTo(owner, leg))
            return (true, effects);

        var path = await PathTo(owner, xform.Coordinates, leg, WaypointRange, Pathfinding.GetFlags(blackboard),
            cancelToken);
        if (cancelToken.IsCancellationRequested || path.Result != PathResult.Path || !Navigation.Connected(route)
            || EntManager.Deleted(owner) || !Tactics.Safe(owner, path, leg))
            return (false, null);

        effects[PathfindKey] = path;
        return (true, effects);
    }

    /// <summary>Finds a path for the mob, counted in the path stat.</summary>
    protected Task<PathResultEvent> PathTo(EntityUid owner, EntityCoordinates from, EntityCoordinates to, float range,
        PathFlags flags, CancellationToken cancelToken)
    {
        Ai.Tally(NumobStat.Paths);
        return Pathfinding.GetPath(owner, from, to, range, cancelToken, flags);
    }

    /// <summary>The plan <see cref="SampleHeadings"/> found, whether it stopped early, and the paths it tried and got.</summary>
    protected readonly record struct HeadingSample(
        bool Valid,
        Dictionary<string, object>? Effects,
        bool Stopped,
        int Tried,
        int Pathed);

    /// <summary>
    /// Tries each heading off <paramref name="direction"/>, at <paramref name="step"/> then half that, and takes the first
    /// point <paramref name="usable"/> allows whose path is safe and does not close on <paramref name="threat"/>.
    /// </summary>
    protected async Task<HeadingSample> SampleHeadings(EntityUid owner, EntityCoordinates from, MapCoordinates own,
        Vector2 direction, List<float> angles, float step, Func<MapCoordinates, bool> usable, MapCoordinates threat,
        float distance, PathFlags flags, CancellationToken cancelToken)
    {
        var tried = 0;
        var pathed = 0;
        foreach (var degrees in angles)
        {
            var heading = Angle.FromDegrees(degrees).RotateVec(direction);
            for (var length = step; length >= step / 2f; length /= 2f)
            {
                var point = new MapCoordinates(own.Position + heading * length, own.MapId);
                if (!usable(point))
                    continue;

                var target = Ai.ToGridCoordinates(point);
                if (!target.IsValid(EntManager))
                    return new HeadingSample(false, null, true, tried, pathed);

                var path = await PathTo(owner, from, target, 1f, flags, cancelToken);
                if (cancelToken.IsCancellationRequested)
                    return new HeadingSample(false, null, true, tried, pathed);

                tried++;
                if (path.Result != PathResult.Path || path.Path.Count == 0)
                    continue;

                pathed++;
                if (!Senses.PathApproaches(path, threat, distance - 1.5f) && Tactics.Safe(owner, path, target))
                {
                    var (valid, effects) = Result(path, target);
                    return new HeadingSample(valid, effects, true, tried, pathed);
                }
            }
        }

        return new HeadingSample(false, null, false, tried, pathed);
    }

    /// <summary>The end of a random walk from the mob, kept when its path is safe and ends inside the leash.</summary>
    protected async Task<(PathResultEvent Path, EntityCoordinates End, MapCoordinates EndMap, EntityUid? Grid)?>
        RandomPathEnd(EntityUid owner, int limit, PathFlags flags, CancellationToken cancelToken)
    {
        Ai.Tally(NumobStat.Paths);
        var path = await Pathfinding.GetRandomPath(owner, 0f, cancelToken, limit, flags);
        if (path.Result != PathResult.Path || path.Path.Count == 0)
            return null;

        var end = path.Path[^1].Coordinates;
        if (!Tactics.Safe(owner, path, end))
            return null;

        var endMap = TransformSystem.ToMapCoordinates(end);
        var grid = TransformSystem.GetGrid(end);
        if (!Ai.IsInsideLeash(owner, grid, endMap))
            return null;

        return (path, end, endMap, grid);
    }

    /// <summary>The planning job this plan runs in, when it is still the mob's current one.</summary>
    protected bool TryGetPlanningJob(EntityUid owner, CancellationToken cancelToken,
        [NotNullWhen(true)] out HTNPlanJob? job)
    {
        job = null;
        if (!EntManager.TryGetComponent<HTNComponent>(owner, out var htn)
            || htn.PlanningJob is not { } plan || htn.PlanningToken?.Token != cancelToken)
            return false;

        job = plan;
        return true;
    }
}
