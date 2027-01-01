using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Met when an ally is down or dead, the mob has what treats it and going to it is safe.</summary>
[NumobRequires(typeof(MobAidComponent))]
public sealed partial class MobAidPrecondition : HTNPrecondition
{
    private MobAidSystem _aid = default!;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _aid = sysManager.GetEntitySystem<MobAidSystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        return _aid.CanAid(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner));
    }
}
