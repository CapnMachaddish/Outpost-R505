using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Robust.Shared.Map;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Points;

/// <summary>Walk to the current configured stop in grid space.</summary>
[NumobRequires(typeof(MobPatrolComponent))]
public sealed partial class MobRouteOperator : MobPointOperator
{
    private MobPatrolSystem _patrol = default!;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _patrol = sysManager.GetEntitySystem<MobPatrolSystem>();
    }

    protected override Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        var patrol = EntManager.GetComponent<MobPatrolComponent>(owner);
        return Task.FromResult<(bool, Dictionary<string, object>?)>(
            patrol.Index < patrol.Route.Count && patrol.Origin.IsValid(EntManager)
                ? Target(new EntityCoordinates(patrol.Origin.EntityId, patrol.Origin.Position + patrol.Route[patrol.Index].Offset))
                : (false, null));
    }

    public override void PlanShutdown(NPCBlackboard blackboard)
    {
        base.PlanShutdown(blackboard);
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!PlanFailed(blackboard) || !EntManager.TryGetComponent<MobPatrolComponent>(owner, out var patrol))
            return;

        _patrol.Advance(patrol, true);
        HoldRetry(owner, TimeSpan.FromSeconds(1));
    }
}
