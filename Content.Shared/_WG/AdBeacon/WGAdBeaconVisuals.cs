using Robust.Shared.Serialization;

namespace Content.Shared._WG.AdBeacon;

/// <summary>Appearance keys of an ad beacon.</summary>
[Serializable, NetSerializable]
public enum WGAdBeaconVisuals : byte
{
    Screen,
}

/// <summary>What an ad beacon's screen shows.</summary>
[Serializable, NetSerializable]
public enum WGAdBeaconScreen : byte
{
    NoPower,
    Off,
    On,
    Sending,
    OutOfFunds,
}

/// <summary>Sprite layers of an ad beacon.</summary>
public enum WGAdBeaconVisualLayers : byte
{
    NoPower,
    Screen,
}
