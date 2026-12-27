using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Checks whether the mob is hiding from its target.</summary>
[NumobRequires(typeof(MobLurkComponent))]
public sealed partial class MobLurkPrecondition : HTNPrecondition
{
    private MobLurkSystem _lurk = default!;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _lurk = sysManager.GetEntitySystem<MobLurkSystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        return _lurk.ShouldLurk(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner));
    }
}
