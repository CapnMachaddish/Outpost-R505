using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Whether an ally is treating the mob, so it waits instead of walking off.</summary>
[NumobRequires]
public sealed partial class MobBeingTreatedPrecondition : HTNPrecondition
{
    private MobAidSystem _aid = default!;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _aid = sysManager.GetEntitySystem<MobAidSystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        return _aid.BeingTreated(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner));
    }
}
