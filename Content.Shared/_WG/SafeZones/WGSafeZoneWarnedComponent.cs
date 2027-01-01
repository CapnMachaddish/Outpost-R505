using Robust.Shared.GameStates;

namespace Content.Shared._WG.SafeZones;

/// <summary>On a ship a station has warned for firing in its safe zone: every radar says so on its label.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, UnsavedComponent]
public sealed partial class WGSafeZoneWarnedComponent : Component
{
    /// <summary>The station's beam has the ship and is carrying it out.</summary>
    [DataField, AutoNetworkedField]
    public bool Held;
}
