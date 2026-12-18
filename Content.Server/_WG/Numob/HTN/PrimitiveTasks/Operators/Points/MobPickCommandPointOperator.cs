using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;
using Content.Server.NPC.Pathfinding;
using Content.Server.NPC.HTN;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Points;

/// <summary>Find the next waypoint for the current order.</summary>
[NumobRequires]
public sealed partial class MobPickCommandPointOperator : MobPointOperator
{
    private MobCommandSystem _commands = default!;

    /// <summary>Blackboard key the range that counts as there goes in.</summary>
    [DataField, NumobKey(true)]
    public string RangeKey = "CommandRange";

    public MobPickCommandPointOperator()
    {
        TargetKey = "CommandCoordinates";
    }

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _commands = sysManager.GetEntitySystem<MobCommandSystem>();
    }

    public override void Startup(NPCBlackboard blackboard)
    {
        base.Startup(blackboard);
        _commands.SetReachable(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner), true);
    }

    protected override async Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_commands.TryGetGoal(owner, out var goal, out var range) || _commands.AtGoal(owner))
            return (false, null);

        var effects = new Dictionary<string, object>
        {
            { TargetKey, goal },
            { RangeKey, range },
        };

        var xform = EntManager.GetComponent<TransformComponent>(owner);
        var kind = _commands.Kind(owner);
        var fixedPoint = kind is MobCommandKind.Move or MobCommandKind.Retreat or MobCommandKind.Hold;

        // A point on a grid docked to the mob's is walked to leg by leg through the ports, each leg pathed below.
        var destination = goal;
        void Reject()
        {
            if (TryGetPlanningJob(owner, cancelToken, out var plan))
                plan.WgCommandFailure = new MobCommandFailure(kind, destination);
        }

        var waypoint = Navigation.PlanLeg(owner, goal, WaypointReach, out var route);
        if (route is { } crossing)
        {
            goal = waypoint;
            effects[RouteKey] = crossing;
            effects[TargetKey] = goal;
            range = WaypointRange;
            effects[RangeKey] = range;
            fixedPoint = true;
        }
        else if (Disconnected(owner, goal))
        {
            Reject();
            return (false, null);
        }

        // Off-grid travel and the actual crossing use direct steering.
        if (fixedPoint && (xform.GridUid is not { } here || TransformSystem.GetGrid(goal) != here))
        {
            effects[DockDirectKey] = true;
        }

        // A follow or attack chases a target that moves.
        if (!fixedPoint
            || xform.GridUid is not { } grid
            || TransformSystem.GetGrid(goal) != grid)
            return (true, effects);

        // Already walking a path there.
        if (WalkingTo(owner, goal))
            return (true, effects);

        var path = await PathTo(owner, xform.Coordinates, goal, range, Pathfinding.GetFlags(blackboard), cancelToken);
        if (cancelToken.IsCancellationRequested || EntManager.Deleted(owner) || _commands.Kind(owner) != kind
            || !_commands.TryGetGoal(owner, out var current, out _) || !current.Equals(destination)
            || route is { } leg && !Navigation.Connected(leg))
            return (false, null);

        if (path.Result != PathResult.Path)
        {
            Reject();
            return (false, null);
        }

        // The walk after takes this path rather than finding it again.
        effects[PathfindKey] = path;
        return (true, effects);
    }
}
