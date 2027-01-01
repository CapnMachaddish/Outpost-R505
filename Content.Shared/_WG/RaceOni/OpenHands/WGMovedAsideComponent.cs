using Robust.Shared.GameStates;
using Robust.Shared.Map;

namespace Content.Shared._WG.RaceOni.OpenHands;

/// <summary>
/// Someone who was pushed, thrown or otherwise put somewhere else a moment ago. Nobody can do it to them again until
/// <see cref="Until"/>. Clients know of it, so they don't guess a move the server refuses.
/// </summary>
[RegisterComponent, NetworkedComponent, UnsavedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGMovedAsideComponent : Component
{
    [ViewVariables, AutoNetworkedField, AutoPausedField]
    public TimeSpan Until;

    /// <summary>Who caught them by the arm, and can still throw them.</summary>
    [ViewVariables]
    public EntityUid? CaughtBy;

    /// <summary>Where they set off and where they are meant to stop; null once they have.</summary>
    [ViewVariables]
    public EntityCoordinates? From;

    [ViewVariables]
    public EntityCoordinates Spot;

    /// <summary>When the way is over at the latest.</summary>
    [ViewVariables, AutoPausedField]
    public TimeSpan Lands;

    /// <summary>Who did it, and the damage waiting at the end if something solid stops them.</summary>
    [ViewVariables]
    public EntityUid By;

    [ViewVariables]
    public float WallDamage;
}
