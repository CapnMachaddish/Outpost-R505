using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Checks whether the squad allows another attacker.</summary>
public sealed partial class MobHasSlotPrecondition : HTNPrecondition, INumobRequirements
{
    [Dependency] private IEntityManager _entManager = default!;
    private MobCombatSystem _combat = default!;
    private MobSensesSystem _senses = default!;
    private MobSquadSystem _squad = default!;

    /// <summary>Met when the mob is held back instead.</summary>
    [DataField]
    public bool Invert;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _combat = sysManager.GetEntitySystem<MobCombatSystem>();
        _senses = sysManager.GetEntitySystem<MobSensesSystem>();
        _squad = sysManager.GetEntitySystem<MobSquadSystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        var met = !_entManager.TryGetComponent<MobSquadComponent>(owner, out var squad)
            || _senses.Sense(owner) is not { Allies: > 0, Hostile: { } target } senses
            || _senses.IsRushed(owner)
            || (squad.Melee
                ? senses.HostileDistance > squad.CloseRange || _squad.Holds((owner, squad), target)
                : senses.HostileDistance <= squad.CloseRange || !_combat.HasGun(owner) || _squad.CanHold((owner, squad), target));
        return met != Invert;
    }

    public void GetRequirements(List<Type> required)
    {
        // Met for a mob in no squad, so only the inverted check needs one.
        if (!Invert)
            return;

        required.Add(typeof(MobSquadComponent));
        required.Add(typeof(MobSensesComponent));
    }
}
