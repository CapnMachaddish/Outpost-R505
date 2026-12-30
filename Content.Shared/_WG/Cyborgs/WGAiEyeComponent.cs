using Robust.Shared.GameStates;

namespace Content.Shared._WG.Cyborgs;

/// <summary>
/// Marks the eye or hologram an AI core looks through, so the core hears when it is deleted. Set by the server only.
/// A client knows that something is an eye, and not whose.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGAiEyeComponent : Component
{
    /// <summary>The core this eye belongs to. Server only.</summary>
    [ViewVariables]
    public EntityUid Core;
}
