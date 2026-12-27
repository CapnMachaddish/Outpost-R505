using Robust.Shared.Serialization;

namespace Content.Shared._WG.Wolfmed.Medical;

/// <summary>Asks a crew monitor to mark a sensor's last known position on the radars of the ship it stands on.</summary>
[Serializable, NetSerializable]
public sealed class WolfmedCrewWaypointMessage(NetEntity sensor) : BoundUserInterfaceMessage
{
    public readonly NetEntity Sensor = sensor;
}
