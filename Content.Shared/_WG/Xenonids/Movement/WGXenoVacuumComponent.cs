using Content.Shared.Alert;
using Content.Shared.Damage;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Xenonids.Movement;

/// <summary>
/// Vacuum hurts the xeno: after a short grace, low pressure takes it to critical in about the same time whatever its
/// caste, since the damage is a share of its own critical threshold.
/// </summary>
[RegisterComponent]
public sealed partial class WGXenoVacuumComponent : Component
{
    /// <summary>Time in low pressure before the damage starts.</summary>
    [DataField]
    public TimeSpan Grace = TimeSpan.FromSeconds(5);

    /// <summary>Time from the first damage to critical.</summary>
    [DataField]
    public TimeSpan TimeToCritical = TimeSpan.FromSeconds(25);

    /// <summary>The damage type dealt; its amount comes from the threshold.</summary>
    [DataField]
    public DamageSpecifier Damage = new() { DamageDict = { ["Blunt"] = 1 } };

    [DataField]
    public ProtoId<AlertPrototype> Alert = "LowPressure";

    /// <summary>When the xeno entered low pressure, or null while it breathes easy.</summary>
    [ViewVariables]
    public TimeSpan? ExposedSince;
}
