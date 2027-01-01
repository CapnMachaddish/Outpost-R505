using Content.Shared.Actions;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceRodentia.AlarmSqueak;

/// <summary>Raised on a Rodentia that squeaks an alarm.</summary>
public sealed partial class WGAlarmSqueakActionEvent : InstantActionEvent;

/// <summary>Sent to someone who understood an alarm squeak: the tile it came from, and for how long to point there.</summary>
[Serializable, NetSerializable]
public sealed class WGAlarmArrowEvent(NetCoordinates spot, TimeSpan time) : EntityEventArgs
{
    public readonly NetCoordinates Spot = spot;
    public readonly TimeSpan Time = time;
}
