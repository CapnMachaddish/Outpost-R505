using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceVox;

/// <summary>Raised on a nest's packed alarm when it has been hung on a wall.</summary>
[Serializable, NetSerializable]
public sealed partial class WGHangNestAlarmDoAfterEvent : SimpleDoAfterEvent;
