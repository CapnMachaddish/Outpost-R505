using Robust.Shared.Prototypes;

namespace Content.Server._WG.Moyo;

/// <summary>
/// The deep-core as a generator: a Moyo opens it over whatever it holds that has a battery and charges it, and every
/// unit of charge is heat in the body and a little water. The core only opens as far as the body is cool, so the
/// surroundings set the pace: a trickle in station air, far more wherever the heat is carried off. Driven by
/// WGMoyoCoreChargeSystem.
/// </summary>
[RegisterComponent]
public sealed partial class WGMoyoCoreChargeComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionMoyoCharge";

    [DataField]
    public EntityUid? ActionEntity;

    /// <summary>Charge a second with the core wide open.</summary>
    [DataField]
    public float MaxChargePerSecond = 15f;

    /// <summary>Kelvin from the body's normal temperature at or under which the core is wide open: half a kelvin cool.</summary>
    [DataField]
    public float ThrottleStart = -0.5f;

    /// <summary>Kelvin over that at which the core is fully banked and nothing flows.</summary>
    // Station air holds a resting Moyo between half a kelvin and a kelvin over normal, so this leaves it a trickle.
    [DataField]
    public float ThrottleSpan = 1.5f;

    /// <summary>Joules of heat left in the body per unit of charge.</summary>
    [DataField]
    public float HeatPerCharge = 600f;

    /// <summary>Thirst spent per unit of charge.</summary>
    [DataField]
    public float ThirstPerCharge = 0.05f;

    /// <summary>Whether the core is open now.</summary>
    [ViewVariables]
    public bool Charging;

    /// <summary>Thirst the open core spent over the last second.</summary>
    [ViewVariables]
    public float Spent;
}
