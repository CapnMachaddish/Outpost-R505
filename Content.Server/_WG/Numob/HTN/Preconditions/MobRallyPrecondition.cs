using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Checks the squad's rally posture.</summary>
[NumobRequires(typeof(MobSquadComponent))]
public sealed partial class MobRallyPrecondition : HTNPrecondition
{
    private MobSquadSystem _squad = default!;

    /// <summary>The rally posture to match.</summary>
    [DataField]
    public MobSquadRallyPosture Posture = MobSquadRallyPosture.Hold;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _squad = sysManager.GetEntitySystem<MobSquadSystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        return _squad.GetRally(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner)) == Posture;
    }
}
