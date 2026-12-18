using Content.Server.NPC;
using Content.Server.NPC.HTN;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>Strikes off the need the mob fetched for, once the item is in hand.</summary>
[NumobRequires(typeof(MobNeedsComponent))]
public sealed partial class MobNeedMetOperator : MobOperator
{
    private MobNeedSystem _needs = default!;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _needs = sysManager.GetEntitySystem<MobNeedSystem>();
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        _needs.Met(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner));
        return HTNOperatorStatus.Finished;
    }
}
