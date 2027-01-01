using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Content.Shared._White.Standing;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>Lies flat where it stopped running while its wary hold lasts, then gets up.</summary>
[NumobRequires(typeof(MobWaryComponent))]
public sealed partial class MobCowerOperator : MobOperator
{
    private MobWarySystem _wary = default!;
    private SharedLayingDownSystem _laying = default!;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _wary = sysManager.GetEntitySystem<MobWarySystem>();
        _laying = sysManager.GetEntitySystem<SharedLayingDownSystem>();
    }

    public override void Startup(NPCBlackboard blackboard)
    {
        base.Startup(blackboard);
        _laying.TryLieDown(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner));
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        return _wary.GetActingState(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner)) == MobWaryState.Hold
            ? HTNOperatorStatus.Continuing
            : HTNOperatorStatus.Finished;
    }

    public override void TaskShutdown(NPCBlackboard blackboard, HTNOperatorStatus status)
    {
        base.TaskShutdown(blackboard, status);
        _laying.TryStandUp(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner));
    }

    public override void PlanShutdown(NPCBlackboard blackboard)
    {
        base.PlanShutdown(blackboard);
        _laying.TryStandUp(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner));
    }
}
