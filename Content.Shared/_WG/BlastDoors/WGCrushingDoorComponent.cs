namespace Content.Shared._WG.BlastDoors;

/// <summary>
/// A door that closes on living bodies in its way, crushing them, and keeps trying until it is shut or told to open.
/// Anything else in the way only holds it up.
/// </summary>
[RegisterComponent]
public sealed partial class WGCrushingDoorComponent : Component
{
    /// <summary>How long after reopening from a crush it closes again.</summary>
    [DataField]
    public TimeSpan CrushRetry = TimeSpan.FromSeconds(0.1);

    /// <summary>How long it waits before trying again when something it can't crush is in the way.</summary>
    [DataField]
    public TimeSpan BlockedRetry = TimeSpan.FromSeconds(1);

    /// <summary>Whether it was last told to close and hasn't managed to yet. Kept by the server.</summary>
    [ViewVariables]
    public bool WantsShut;
}
