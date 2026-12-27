namespace Content.Server._WG.Numob;

/// <summary>
/// Lets a mob switch the lights it wears or holds as a player would: off while it lurks, on while it searches in the
/// dark.
/// </summary>
[RegisterComponent]
public sealed partial class MobLightsComponent : Component
{
    /// <summary>Seconds between looks at its lights.</summary>
    [DataField]
    public float CheckInterval = 2f;

    /// <summary>Seconds after losing its hostile that the mob still counts as searching for it.</summary>
    [DataField]
    public float LostLight = 20f;

    [ViewVariables]
    public TimeSpan NextCheck;
}
