using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Met when a hurt ally stands where walking to it is unsafe and the mob has an item to throw to it.</summary>
[NumobRequires(typeof(MobAidComponent))]
public sealed partial class MobThrowAidPrecondition : HTNPrecondition
{
    private MobAidSystem _aid = default!;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _aid = sysManager.GetEntitySystem<MobAidSystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        return _aid.CanThrowAid(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner));
    }
}
