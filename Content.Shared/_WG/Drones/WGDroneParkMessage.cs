using Robust.Shared.Serialization;

namespace Content.Shared._WG.Drones;

/// <summary>Sent by a drone control console to park the selected drones: engines cut until another order comes.</summary>
[Serializable, NetSerializable]
public sealed class WGDroneParkMessage(HashSet<NetEntity> selectedDrones) : BoundUserInterfaceMessage
{
    /// <summary>The control servers of the drones to park.</summary>
    public HashSet<NetEntity> SelectedDrones = selectedDrones;

    /// <summary>The device network command, beside those in <c>DroneConsoleConstants</c>.</summary>
    public const string Command = "wg_drone_cmd_park";
}