using Robust.Shared.Serialization;

namespace Content.Shared._WG.AdBeacon;

[Serializable, NetSerializable]
public enum WGAdBeaconUiKey : byte
{
    Key,
}

/// <summary>What the window says the beacon is doing.</summary>
[Serializable, NetSerializable]
public enum WGAdBeaconStatus : byte
{
    Off,
    On,
    NoPower,
    OutOfFunds,
}

/// <summary>Everything the operator sets apart from the on/off switch. The range is in whole metres.</summary>
[Serializable, NetSerializable]
public readonly record struct WGAdBeaconSettings(
    string Text,
    int ShipRange,
    bool ShowShip);

/// <summary>What the window shows, apart from the cash, which the client reads from the machine.</summary>
[Serializable, NetSerializable]
public sealed class WGAdBeaconState(WGAdBeaconSettings settings, bool enabled, WGAdBeaconStatus status, int saves = 0)
    : BoundUserInterfaceState
{
    public readonly WGAdBeaconSettings Settings = settings;
    public readonly bool Enabled = enabled;
    public readonly WGAdBeaconStatus Status = status;

    /// <summary>How many saves the beacon has taken, so a window can tell that its own has arrived.</summary>
    public readonly int Saves = saves;
}

/// <summary>Replaces the beacon's settings.</summary>
[Serializable, NetSerializable]
public sealed class WGAdBeaconSaveMessage(WGAdBeaconSettings settings) : BoundUserInterfaceMessage
{
    public readonly WGAdBeaconSettings Settings = settings;
}

/// <summary>Switches the beacon on or off.</summary>
[Serializable, NetSerializable]
public sealed class WGAdBeaconSwitchMessage(bool enabled) : BoundUserInterfaceMessage
{
    public readonly bool Enabled = enabled;
}
