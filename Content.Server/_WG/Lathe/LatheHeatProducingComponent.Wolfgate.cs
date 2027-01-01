namespace Content.Server.Lathe.Components;

public sealed partial class LatheHeatProducingComponent
{
    /// <summary>Whether the last check found no air around the lathe.</summary>
    [ViewVariables]
    public bool WgNoAir;

    /// <summary>The average air temperature around the lathe at the last check, in kelvin.</summary>
    [ViewVariables]
    public float WgAirTemperature;
}
