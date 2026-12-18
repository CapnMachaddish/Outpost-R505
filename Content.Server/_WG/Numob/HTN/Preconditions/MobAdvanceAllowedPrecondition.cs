using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Checks whether the mob can advance on an unseen target.</summary>
[NumobRequires]
public sealed partial class MobAdvanceAllowedPrecondition : HTNPrecondition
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

    public override bool IsMet(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (_senses.Sense(owner) is not { HostileVisible: false } || !_combat.HasGun(owner))
            return true;

        return _squad.CanAdvance(owner);
    }
}
