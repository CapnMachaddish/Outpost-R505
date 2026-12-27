using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceSlime;

/// <summary>A slime firms its body up, or lets it go soft.</summary>
public sealed partial class WGFirmUpActionEvent : InstantActionEvent;

/// <summary>Raised on a firm body when a window onto what it carries was refused to someone.</summary>
[ByRefEvent]
public readonly record struct WGReachBlockedEvent(EntityUid Actor);

/// <summary>Raised on a firm body once someone has worked a hand into it, or stopped trying.</summary>
[Serializable, NetSerializable]
public sealed partial class WGReachInsideDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Raised on a slime once it has drunk a puddle through its hand, or let go of it.</summary>
[Serializable, NetSerializable]
public sealed partial class WGSoakUpDoAfterEvent : SimpleDoAfterEvent;

/// <summary>A slime opens the window where it reshapes itself.</summary>
public sealed partial class WGReshapeActionEvent : InstantActionEvent;
