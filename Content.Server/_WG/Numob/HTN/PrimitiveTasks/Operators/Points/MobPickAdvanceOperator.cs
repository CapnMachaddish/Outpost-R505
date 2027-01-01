using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;
using Content.Server.NPC.Pathfinding;
using Robust.Shared.Map;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Points;

/// <summary>Find a path to the target.</summary>
[NumobRequires(typeof(MobSensesComponent))]
public sealed partial class MobPickAdvanceOperator : MobPointOperator
{
    /// <summary>Blackboard key that tells the move to go straight at the point, for a mob moving off a grid.</summary>
    [DataField]
    public string DirectMoveKey = NumobBlackboard.DirectMoveTarget;

    /// <summary>How long the pick waits after it found no safe path to the hostile.</summary>
    [DataField]
    public TimeSpan NoPathHold = TimeSpan.FromSeconds(2);

    protected override async Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (Senses.Sense(owner) is not { Hostile: not null } senses)
            return (false, null);

        var position = Ai.ToMap(senses.HostilePosition);
        if (position.MapId == MapId.Nullspace || !Ai.CanReach(owner, position))
            return (false, null);

        var hostile = senses.Hostile;
        var noPath = Ai.ToMap(senses.NoPathPosition);
        if (senses.NoPath == hostile
            && noPath.MapId == position.MapId
            && (noPath.Position - position.Position).Length() <= 1f)
            return (false, null);

        var target = senses.HostilePosition;
        var xform = EntManager.GetComponent<TransformComponent>(owner);
        // Already where the hostile was last known: a move there ends at once and would be planned again and again.
        var own = TransformSystem.GetMapCoordinates(owner, xform);
        if (own.MapId == position.MapId
            && (position.Position - own.Position).Length()
            <= blackboard.GetValueOrDefault<float>(MoveRangeKey, EntManager))
            return (false, null);

        if (Ai.CanMoveInSpace(owner) && (xform.GridUid is not { } ownGrid || TransformSystem.GetGrid(target) != ownGrid))
        {
            Senses.ReportAdvancePath(owner, hostile, target, senses.HostileVisible, true);
            return (true, new Dictionary<string, object>
            {
                { TargetKey, target },
                { DirectMoveKey, true },
            });
        }

        var leg = Navigation.PlanLeg(owner, target, WaypointReach, out var route);
        if (route is { } crossing)
            return await DockLeg(owner, leg, crossing, blackboard, cancelToken);

        var start = xform.Coordinates;
        var path = await PathTo(owner, start, target, 1.5f, Pathfinding.GetFlags(blackboard), cancelToken);
        if (cancelToken.IsCancellationRequested)
            return (false, null);

        var pathed = path.Result == PathResult.Path;
        var found = pathed && Tactics.Safe(owner, path, target);
        Senses.ReportAdvancePath(owner, hostile, target, senses.HostileVisible, found);
        if (found)
            return Result(path, target);

        if (Ai.Tracing)
            Ai.TraceNote(owner, "advance", pathed ? $"unsafe path to {target}" : $"no path to {target}: {path.Result}");
        HoldRetry(owner, NoPathHold);
        return (false, null);
    }
}
