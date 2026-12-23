namespace Content.Server._WG.Shipyard;

/// <summary>On a newly bought ship whose air is still to be brought to the temperature its buyer picked.</summary>
[RegisterComponent]
public sealed partial class WGShipAirComponent : Component
{
    /// <summary>The temperature picked, in kelvin.</summary>
    [ViewVariables]
    public float Temperature;

    [ViewVariables]
    public TimeSpan At;
}
