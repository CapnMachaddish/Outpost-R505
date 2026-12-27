namespace Content.Server._WG.Cyborgs;

/// <summary>On a door an AI is about to shock, while it buzzes.</summary>
[RegisterComponent, Access(typeof(WGAiShockSystem))]
public sealed partial class WGAiShockWarningComponent : Component
{
    [ViewVariables]
    public EntityUid Ai;

    /// <summary>When the door is live.</summary>
    [ViewVariables]
    public TimeSpan At;
}
