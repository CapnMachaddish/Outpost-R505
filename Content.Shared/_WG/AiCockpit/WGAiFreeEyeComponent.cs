using Robust.Shared.GameStates;
using Robust.Shared.Map;

namespace Content.Shared._WG.AiCockpit;

/// <summary>
/// On an AI at the helm while its movement keys steer its view and not the ship. The server alone puts it on and takes it off;
/// its client goes by whether it is there, and is told nothing of what is in it.
/// </summary>
[RegisterComponent, NetworkedComponent, UnsavedComponent]
public sealed partial class WGAiFreeEyeComponent : Component
{
    /// <summary>The view that is steered. Server only.</summary>
    [ViewVariables]
    public EntityUid Eye;

    /// <summary>Where the view was before, on the ship. Not set if it was off it already. Server only.</summary>
    [ViewVariables]
    public EntityCoordinates Place;
}
