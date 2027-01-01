namespace Content.Shared._WG.AiCores;

/// <summary>An AI core that can be destroyed, and warns its AI when it is damaged.</summary>
[RegisterComponent]
public sealed partial class WGBreakableAiCoreComponent : Component
{
    /// <summary>The shortest time between two warnings.</summary>
    [DataField]
    public TimeSpan WarningInterval = TimeSpan.FromSeconds(30);

    [ViewVariables]
    public TimeSpan NextWarning;
}
