using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.AsteroidMining;

/// <summary>
/// Ore an ore magnet has locked onto, or an item a tidy magnet holds. It glows while the magnet draws an arc to it,
/// then flies to the magnet's storage or target at <see cref="End"/>. Never saved, so a ship put away mid-pull
/// doesn't come back with things held by nothing.
/// </summary>
[RegisterComponent, NetworkedComponent, UnsavedComponent, AutoGenerateComponentState]
public sealed partial class WGOreMagnetPulledComponent : Component
{
    [DataField, AutoNetworkedField] public EntityUid Magnet;

    [DataField, AutoNetworkedField] public TimeSpan Start;

    [DataField, AutoNetworkedField] public TimeSpan End;
}

[Serializable, NetSerializable]
public enum WGOreMagnetVisuals : byte
{
    /// <summary>The magnet is switched on and powered.</summary>
    Active,
}

[Serializable, NetSerializable]
public enum WGOreMagnetVisualLayers : byte
{
    Base,
    Glow,
}
