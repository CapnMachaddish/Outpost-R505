namespace Content.Server._WG.RaceOni.OneArm;

/// <summary>Someone being picked up or carried on one arm by choice.</summary>
[RegisterComponent]
public sealed partial class WGOnOneArmComponent : Component
{
    /// <summary>Who chose to.</summary>
    [ViewVariables]
    public EntityUid Carrier;

    /// <summary>Whether they are up. Once they are set down again, the choice no longer counts.</summary>
    [ViewVariables]
    public bool Lifted;
}
