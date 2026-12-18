using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Checks whether the pack is tracking a target without engaging.</summary>
[NumobRequires(typeof(MobPackComponent))]
public sealed partial class MobPackPrecondition : HTNPrecondition
{
    private MobPackSystem _pack = default!;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _pack = sysManager.GetEntitySystem<MobPackSystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        return _pack.ShouldShadow(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner));
    }
}
