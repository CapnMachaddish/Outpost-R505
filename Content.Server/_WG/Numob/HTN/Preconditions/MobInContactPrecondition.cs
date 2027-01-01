using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Checks for a hostile or recent threat. Passes without senses.</summary>
public sealed partial class MobInContactPrecondition : HTNPrecondition, INumobRequirements
{
    private MobSensesSystem _senses = default!;

    /// <summary>Ignores a recent threat and only counts a sensed hostile.</summary>
    [DataField]
    public bool SensedOnly;

    /// <summary>Also counts a hostile lost or let go of within this long.</summary>
    [DataField]
    public TimeSpan LostWithin;

    /// <summary>Met when the mob is not in contact instead.</summary>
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
        return _senses.InContact(owner, LostWithin, SensedOnly) != Invert;
    }

    public void GetRequirements(List<Type> required)
    {
        // A mob without senses counts as in contact, so only the inverted check needs them.
        if (Invert)
            required.Add(typeof(MobSensesComponent));
    }
}
