using Content.Server.NPC;
using Content.Server.NPC.HTN;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>
/// Ends the worker's break and starts its next shift. Every break branch ends with it, which is also how
/// <see cref="MobWorkBoardSystem.EndBreak"/> tells a break plan to drop. A mob with no shifts passes through it.
/// </summary>
[NumobRequires]
public sealed partial class MobEndBreakOperator : MobOperator, IMobPlanPurpose
{
    MobPlanPurpose IMobPlanPurpose.Purpose => MobPlanPurpose.Break;

    private MobWorkBoardSystem _board = default!;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _board = sysManager.GetEntitySystem<MobWorkBoardSystem>();
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        _board.FinishBreak(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner));
        return HTNOperatorStatus.Finished;
    }
}
