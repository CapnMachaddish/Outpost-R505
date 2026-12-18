using Content.Server.NPC;
using Content.Server.NPC.HTN;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Points;

/// <summary>Keep the current stop until its wait ends.</summary>
[NumobRequires(typeof(MobPatrolComponent))]
public sealed partial class MobArriveOperator : MobOperator
{
    [Dependency] private IEntityManager _entities = default!;
    private MobPatrolSystem _patrol = default!;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _patrol = sysManager.GetEntitySystem<MobPatrolSystem>();
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_entities.TryGetComponent<MobPatrolComponent>(owner, out var patrol))
            return HTNOperatorStatus.Failed;

        return _patrol.Advance(patrol, false) ? HTNOperatorStatus.Finished : HTNOperatorStatus.Continuing;
    }
}
