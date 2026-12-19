using Content.Server.NPC;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>Reserve an attack slot on the visible target.</summary>
[NumobRequires]
[Virtual]
public partial class MobTakeSlotOperator : MobOperator
{
    [Dependency] protected IEntityManager EntManager = default!;
    protected MobSensesSystem Senses = default!;
    protected MobSquadSystem Squad = default!;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        Senses = sysManager.GetEntitySystem<MobSensesSystem>();
        Squad = sysManager.GetEntitySystem<MobSquadSystem>();
    }

    public override void Startup(NPCBlackboard blackboard)
    {
        base.Startup(blackboard);

        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (EntManager.TryGetComponent<MobSquadComponent>(owner, out var squad)
            && Senses.Sense(owner) is { Hostile: { } target })
            Squad.Take((owner, squad), target);
    }
}
