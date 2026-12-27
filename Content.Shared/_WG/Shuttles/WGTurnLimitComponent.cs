using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Shuttles;

/// <summary>
/// The turn rate a ship's helm holds it to, for every pilot and for the autopilot. It sits on the grid, so the helms aboard
/// show it, and it is only sent when it changes.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, UnsavedComponent]
public sealed partial class WGTurnLimitComponent : Component
{
    /// <summary>The slowest limit a helm accepts; anything lower clears the limit.</summary>
    public const float MinDegrees = 1f;

    /// <summary>The fastest the ship may turn itself, in degrees a second.</summary>
    [ViewVariables, AutoNetworkedField]
    public float Degrees = 360f;
}

/// <summary>Sent by a pilot to limit how fast the ship turns, in degrees a second, or null for no limit.</summary>
[Serializable, NetSerializable]
public sealed class WGSetTurnLimitMessage(float? degrees) : BoundUserInterfaceMessage
{
    public readonly float? Degrees = degrees;
}
