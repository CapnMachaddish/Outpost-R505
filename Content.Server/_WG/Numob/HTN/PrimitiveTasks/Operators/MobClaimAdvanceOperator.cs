using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>Reserve a squad advance slot.</summary>
[NumobRequires]
public sealed partial class MobClaimAdvanceOperator : MobOperator
{
    private MobCombatSystem _combat = default!;
    private MobSquadSystem _squad = default!;
    private MobSensesSystem _senses = default!;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _combat = sysManager.GetEntitySystem<MobCombatSystem>();
        _squad = sysManager.GetEntitySystem<MobSquadSystem>();
        _senses = sysManager.GetEntitySystem<MobSensesSystem>();
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (_senses.Sense(owner) is not { HostileVisible: false } || !_combat.HasGun(owner))
            return HTNOperatorStatus.Finished;

        return _squad.MayAdvance(owner) ? HTNOperatorStatus.Finished : HTNOperatorStatus.Failed;
    }
}
