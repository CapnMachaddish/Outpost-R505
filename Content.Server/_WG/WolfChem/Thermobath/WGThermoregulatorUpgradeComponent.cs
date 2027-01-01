using Content.Shared.Construction.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.WolfChem.Thermobath;

/// <summary>Lets a machine's parts raise its thermoregulator's power, as they do a hot plate's.</summary>
[RegisterComponent, Access(typeof(WGThermoregulatorUpgradeSystem))]
public sealed partial class WGThermoregulatorUpgradeComponent : Component
{
    /// <summary>The part whose average rating sets the power.</summary>
    [DataField]
    public ProtoId<MachinePartPrototype> Part = "Capacitor";

    /// <summary>Heating power, in watts, with rating 1 parts.</summary>
    [DataField(required: true)]
    public float BaseHeatingPower;

    /// <summary>Cooling power, in watts, with rating 1 parts.</summary>
    [DataField(required: true)]
    public float BaseCoolingPower;

    /// <summary>What each rating above 1 multiplies the power by.</summary>
    [DataField]
    public float PerRating = 1.5f;

    /// <summary>The multiplier the installed parts give.</summary>
    [DataField]
    public float Scalar = 1f;
}
