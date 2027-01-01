using Content.Shared._Common.Consent;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Nutrition;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Scents;

/// <summary>Something a body can smell of.</summary>
[Prototype("wgScentNote")]
public sealed partial class WGScentNotePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>How it finishes "She smells of ...".</summary>
    [DataField(required: true)]
    public LocId Name;

    /// <summary>How long the strongest there is takes to fade.</summary>
    [DataField]
    public TimeSpan Lasts = TimeSpan.FromMinutes(10);

    /// <summary>A strong one of this hides weaker notes from any but a keen nose.</summary>
    [DataField]
    public bool Covers;

    /// <summary>People close by notice a strong one without looking.</summary>
    [DataField]
    public bool Carries;

    /// <summary>Reagents that leave this on a body they are swallowed by or splashed on.</summary>
    [DataField]
    public List<ProtoId<ReagentPrototype>> Reagents = new();

    /// <summary>Flavors that do the same, for reagents no note names.</summary>
    [DataField]
    public List<ProtoId<FlavorPrototype>> Flavors = new();

    /// <summary>Strength each unit adds, where 1 is the strongest.</summary>
    [DataField]
    public float PerUnit = 0.05f;

    /// <summary>Species that always smell of this, for keen noses only.</summary>
    [DataField]
    public List<ProtoId<SpeciesPrototype>> Species = new();

    /// <summary>For an adult note: the opt-in needed both to smell of it and to notice it.</summary>
    [DataField]
    public ProtoId<ConsentTogglePrototype>? Consent;
}
