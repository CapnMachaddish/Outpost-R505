using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Met when the mob has posted a need it has to fetch for (<see cref="MobNeedSystem"/>).</summary>
[NumobRequires(typeof(MobNeedsComponent))]
public sealed partial class MobNeedPrecondition : HTNPrecondition
{
    private MobNeedSystem _needs = default!;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _needs = sysManager.GetEntitySystem<MobNeedSystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        return _needs.HasPosted(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner));
    }
}
