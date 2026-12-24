using Content.Shared.Actions;
using Content.Shared.Alert;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceFelinid;

/// <summary>A Felinid finished climbing onto furniture.</summary>
[Serializable, NetSerializable]
public sealed partial class WGClimbPerchDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Grabs at whatever stirs in the hole a Felinid waits by.</summary>
public sealed partial class WGMouseGrabAlertEvent : BaseAlertEvent;

/// <summary>Curls up for a catnap.</summary>
public sealed partial class WGCatnapActionEvent : InstantActionEvent;

/// <summary>Whoever a Felinid naps on lets it down.</summary>
public sealed partial class WGLapEndAlertEvent : BaseAlertEvent;
