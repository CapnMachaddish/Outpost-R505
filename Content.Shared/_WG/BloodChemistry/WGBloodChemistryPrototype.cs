using Content.Shared.Chemistry.Reagent;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.BloodChemistry;

/// <summary>
/// A kind of blood: its reagent, the chemicals that rebuild it and the natural conditions that regenerate it. A mob's
/// chemistry is the one naming its blood reagent.
/// </summary>
[Prototype("wgBloodChemistry")]
public sealed partial class WGBloodChemistryPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    /// <summary>The blurb shown in the character editor.</summary>
    [DataField(required: true)]
    public LocId Description;

    /// <summary>One line describing the natural route, shown by the health analyzer and the editor.</summary>
    [DataField]
    public LocId? Advice;

    /// <summary>The blood reagent of this chemistry, which a pick changes the blood to; no two chemistries share one.</summary>
    [DataField(required: true)]
    public ProtoId<ReagentPrototype> Reagent;

    /// <summary>Further blood reagents that share this chemistry; no two chemistries share one.</summary>
    [DataField]
    public List<ProtoId<ReagentPrototype>> OtherReagents = new();

    /// <summary>
    /// Whether its reagents count as donor blood when injected: the patient's own blood if they share the chemistry,
    /// agglutinating blood if not. False for a blood that is an ordinary chemical too, like gingerbread's sugar.
    /// </summary>
    [DataField]
    public bool Donor = true;

    /// <summary>Whether players may pick it in the character editor.</summary>
    [DataField]
    public bool Pickable;

    /// <summary>Species this chemistry is native to.</summary>
    [DataField]
    public List<ProtoId<SpeciesPrototype>> Species = new();

    /// <summary>Species that can't pick this chemistry.</summary>
    [DataField]
    public List<ProtoId<SpeciesPrototype>> SpeciesBlacklist = new();

    /// <summary>Whether a species native to it can't switch to another.</summary>
    [DataField]
    public bool Locked;

    /// <summary>Native to every species no other chemistry lists. Exactly one chemistry sets it.</summary>
    [DataField]
    public bool Fallback;

    /// <summary>
    /// Chemicals that rebuild this blood, the primary treatment first and weaker alternatives after it; no two
    /// chemistries share one.
    /// </summary>
    [DataField]
    public List<ProtoId<ReagentPrototype>> Restoration = new();

    /// <summary>Natural conditions under which the body regenerates this blood.</summary>
    [DataField]
    public List<WGBloodRoute> Routes = new();

    /// <summary>Conditions a body of a listed species must meet before any natural route runs.</summary>
    [DataField]
    public List<WGBloodSpeciesRequirement> SpeciesRequirements = new();
}
