using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Met while a group ambusher still has to reach the place where its target came in.</summary>
[NumobRequires(typeof(MobLurkComponent))]
public sealed partial class MobBlockPrecondition : HTNPrecondition
{
    private MobLurkSystem _lurk = default!;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _lurk = sysManager.GetEntitySystem<MobLurkSystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        return _lurk.TryGetBlock(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner), out _);
    }
}
