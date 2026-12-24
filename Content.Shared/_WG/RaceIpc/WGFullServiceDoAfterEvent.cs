using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceIpc;

/// <summary>Raised on an IPC once a mechanic has finished its full service.</summary>
[Serializable, NetSerializable]
public sealed partial class WGFullServiceDoAfterEvent : SimpleDoAfterEvent;
