using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceArachnid.SignalThreads;

/// <summary>Raised on an Arachnid that lays a signal web where it stands.</summary>
public sealed partial class WGLaySignalWebEvent : InstantActionEvent;

/// <summary>The web is laid.</summary>
[Serializable, NetSerializable]
public sealed partial class WGSignalWebDoAfterEvent : SimpleDoAfterEvent;
