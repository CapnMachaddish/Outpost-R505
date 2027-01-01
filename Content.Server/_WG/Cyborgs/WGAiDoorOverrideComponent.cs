namespace Content.Server._WG.Cyborgs;

/// <summary>On another ship's door while an AI forces its emergency access. Not saved.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGAiDoorOverrideComponent : Component
{
    /// <summary>The AI brain forcing the door.</summary>
    [ViewVariables]
    public EntityUid Ai;

    /// <summary>The crewmate the AI was watching when it started.</summary>
    [ViewVariables]
    public EntityUid Watched;

    [ViewVariables]
    public TimeSpan Ends;

    [ViewVariables]
    public TimeSpan NextBeep;
}
