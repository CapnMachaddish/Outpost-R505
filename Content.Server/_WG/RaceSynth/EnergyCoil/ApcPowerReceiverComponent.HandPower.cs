namespace Content.Server.Power.Components;

public sealed partial class ApcPowerReceiverComponent
{
    /// <summary>A Synth runs this on its coil. Never saved, so no machine keeps it: see PowerNetSystem.WgSetHandPowered.</summary>
    [ViewVariables]
    public bool WgHandPowered;
}