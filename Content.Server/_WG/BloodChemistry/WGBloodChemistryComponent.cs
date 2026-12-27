using Content.Shared._WG.BloodChemistry;
using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.BloodChemistry;

/// <summary>A mob whose profile picked a blood chemistry other than its own. Absent means its native blood.</summary>
[RegisterComponent, Access(typeof(WGBloodChemistrySystem))]
public sealed partial class WGBloodChemistryComponent : Component
{
    /// <summary>The picked chemistry.</summary>
    [DataField]
    public ProtoId<WGBloodChemistryPrototype> Chemistry;

    /// <summary>The blood reagent the mob had before the pick, restored when the pick is cleared.</summary>
    [DataField]
    public ProtoId<ReagentPrototype> NativeReagent = "Blood";
}
