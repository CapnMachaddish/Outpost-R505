using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Checks the target's weapon type.</summary>
public sealed partial class MobThreatWeaponPrecondition : HTNPrecondition, INumobRequirements
{
    private MobSensesSystem _senses = default!;

    /// <summary>The kind of weapon to match.</summary>
    [DataField(required: true)]
    public MobThreatWeapon Weapon;

    /// <summary>Met instead when the hostile does not hold that kind of weapon.</summary>
    [DataField]
    public bool Invert;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _senses = sysManager.GetEntitySystem<MobSensesSystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        var met = _senses.Sense(owner) is { Hostile: not null } senses && senses.HostileWeapon == Weapon;
        return met != Invert;
    }

    public void GetRequirements(List<Type> required)
    {
        if (!Invert)
            required.Add(typeof(MobSensesComponent));
    }
}
