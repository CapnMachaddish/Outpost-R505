using Content.Shared._NF.Cloning;
using Content.Shared._WG.Traits.Effects;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Allergies;

/// <summary>How far a character's reactions go.</summary>
public enum WGAllergySeverity : byte
{
    /// <summary>Itching and sneezing.</summary>
    Mild,

    /// <summary>Vomiting as well.</summary>
    Moderate,

    /// <summary>The airway swells shut as well.</summary>
    Severe,
}

/// <summary>How far a running reaction has got.</summary>
[Serializable, NetSerializable]
public enum WGAllergyStage : byte
{
    None,
    Hives,
    Sick,
    Airway,
}

/// <summary>The reagents a character is allergic to, and the reaction they are having. Only characters with an allergy have it.</summary>
[RegisterComponent]
public sealed partial class WGAllergyComponent : Component, ITransferredByCloning
{
    /// <summary>Reagents that set a reaction off once they are in the blood.</summary>
    [DataField]
    public HashSet<ProtoId<ReagentPrototype>> Allergens = new();

    [DataField]
    public WGAllergySeverity Severity = WGAllergySeverity.Moderate;

    /// <summary>The reaction, 0 to 1. It builds while an allergen is in the blood and eases without one.</summary>
    [ViewVariables]
    public float Reaction;

    [ViewVariables]
    public WGAllergyStage Stage;

    /// <summary>Epinephrine is holding the airway open.</summary>
    [ViewVariables]
    public bool AirwayHeld;

    /// <summary>Seconds a shut airway has left before it can open by itself.</summary>
    [ViewVariables]
    public float AirwaySeconds;

    /// <summary>Units of allergen that have entered the blood during this reaction, whatever has been metabolised since.</summary>
    [ViewVariables]
    public FixedPoint2 Dose;

    /// <summary>Units of allergen the blood held at its last change, so that only what is new adds to the dose.</summary>
    [ViewVariables]
    public FixedPoint2 InBlood;
}

/// <summary>
/// Adds allergens to a character's allergies, or sets how bad they are. An effect, since a second trait's component would
/// be dropped in favour of the first one's.
/// </summary>
public sealed partial class WGAllergyEffect : BaseTraitEffect
{
    [DataField]
    public List<ProtoId<ReagentPrototype>> Allergens = new();

    [DataField]
    public WGAllergySeverity? Severity;

    /// <inheritdoc/>
    public override void Apply(TraitEffectContext ctx)
    {
        var allergy = ctx.EntMan.EnsureComponent<WGAllergyComponent>(ctx.Player);
        allergy.Allergens.UnionWith(Allergens);
        if (Severity is { } severity)
            allergy.Severity = severity;
    }
}
