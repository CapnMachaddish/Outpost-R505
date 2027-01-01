using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Checks the current squad order.</summary>
public sealed partial class MobSquadOrderPrecondition : HTNPrecondition, INumobRequirements
{
    private MobSquadSystem _squad = default!;

    /// <summary>The order to match.</summary>
    [DataField(required: true)]
    public MobSquadOrderKind Kind;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _squad = sysManager.GetEntitySystem<MobSquadSystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        return _squad.GetOrder(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner)) == Kind;
    }

    public void GetRequirements(List<Type> required)
    {
        if (Kind != MobSquadOrderKind.None)
            required.Add(typeof(MobSquadComponent));
    }
}
