using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.BloodChemistry;

/// <summary>
/// A pack stack that holds a fluid: used on an open container, one pack empties into it, as many units as the pack's
/// Healing restores by hand. Driven by <see cref="WGGlobinPackSystem"/>.
/// </summary>
[RegisterComponent]
public sealed partial class WGGlobinPackComponent : Component
{
    /// <summary>The fluid one pack holds.</summary>
    [DataField]
    public ProtoId<ReagentPrototype> Reagent = WGBloodChemistrySystem.UniversalGlobin;
}
