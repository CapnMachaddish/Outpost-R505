namespace Content.Shared._WG.Cyborgs;

/// <summary>
/// Marks the eye or hologram an AI core looks through, so the core hears when it is deleted. Set by the server only.
/// </summary>
[RegisterComponent]
public sealed partial class WGAiEyeComponent : Component
{
    /// <summary>The core this eye belongs to.</summary>
    [ViewVariables]
    public EntityUid Core;
}
