using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Checks the assigned squad role.</summary>
public sealed partial class MobSquadRolePrecondition : HTNPrecondition, INumobRequirements
{
    private MobSquadSystem _squad = default!;

    /// <summary>The squad role to match.</summary>
    [DataField(required: true)]
    public MobSquadRole Role;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _squad = sysManager.GetEntitySystem<MobSquadSystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        return _squad.GetRole(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner)) == Role;
    }

    public void GetRequirements(List<Type> required)
    {
        if (Role != MobSquadRole.None)
            required.Add(typeof(MobSquadComponent));
    }
}
