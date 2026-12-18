using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Checks whether the worker is on a break (<see cref="MobWorkBoardSystem"/>, the one break scheduler).</summary>
[NumobRequires(typeof(MobWorkerComponent))]
public sealed partial class MobOffDutyPrecondition : HTNPrecondition
{
    private MobWorkBoardSystem _board = default!;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _board = sysManager.GetEntitySystem<MobWorkBoardSystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        return _board.OnBreak(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner));
    }
}
