namespace Content.Server._WG.Moyo;

/// <summary>
/// Eyes made for a world without light: a flash blinds and slows a Moyo for longer. The dark sight that pays for it
/// is the NightVision component on the mob. Driven by WGMoyoAbyssalSightSystem.
/// </summary>
[RegisterComponent]
public sealed partial class WGMoyoAbyssalSightComponent : Component
{
    /// <summary>Multiplier on how long a flash blinds and slows the body.</summary>
    [DataField]
    public float FlashMultiplier = 1.5f;

    /// <summary>
    /// Where the last stretch left the end of the Flashed effect. A flash that did not outlast what was left sets no new
    /// end and adds nothing, and nor does the second event of a self-flash, whose end this stretch set.
    /// </summary>
    [ViewVariables]
    public TimeSpan ExtendedUntil;
}
