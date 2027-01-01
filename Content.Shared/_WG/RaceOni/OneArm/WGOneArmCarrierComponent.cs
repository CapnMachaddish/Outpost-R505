namespace Content.Shared._WG.RaceOni.OneArm;

/// <summary>Someone who can choose to carry a person of about human size on one arm, short of the usual size rule.</summary>
[RegisterComponent]
public sealed partial class WGOneArmCarrierComponent : Component
{
    /// <summary>How many times a person's mass the carrier needs. A stock Oni weighs 1.7 times a stock human.</summary>
    [DataField]
    public float Ratio = 1.4f;

    /// <summary>What a one-arm carry multiplies the usual carrying speed by.</summary>
    [DataField]
    public float Speed = 0.9f;
}
