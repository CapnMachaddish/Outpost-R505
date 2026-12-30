using Content.Shared.Actions;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceResomi.AlarmCall;

/// <summary>Raised on a Resomi that points at danger and shrieks.</summary>
public sealed partial class WGAlarmCallActionEvent : WorldTargetActionEvent;

/// <summary>
/// Sent to someone who heard an alarm call: the tile it came from, a spot next to it on the side that was pointed to, and
/// for how long to show them.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGAlarmCallHeardEvent(NetCoordinates spot, NetCoordinates aim, TimeSpan time) : EntityEventArgs
{
    public readonly NetCoordinates Spot = spot;
    public readonly NetCoordinates Aim = aim;
    public readonly TimeSpan Time = time;
}
