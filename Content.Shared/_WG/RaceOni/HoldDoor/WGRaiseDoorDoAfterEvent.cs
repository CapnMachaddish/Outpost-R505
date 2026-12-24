using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceOni.HoldDoor;

/// <summary>A door has been worked up far enough to get under it.</summary>
[Serializable, NetSerializable]
public sealed partial class WGRaiseDoorDoAfterEvent : SimpleDoAfterEvent;
