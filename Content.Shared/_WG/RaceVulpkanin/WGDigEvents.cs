using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceVulpkanin;

/// <summary>The Dig action: work the ground underfoot with bare paws.</summary>
public sealed partial class WGDigActionEvent : InstantActionEvent;

/// <summary>The Sniff the ground action: stop and look for what is buried close by.</summary>
public sealed partial class WGSniffGroundActionEvent : InstantActionEvent;

/// <summary>Raised on a digger when it has sniffed the ground for long enough.</summary>
[Serializable, NetSerializable]
public sealed partial class WGSniffGroundDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Raised on a digger when it has dug a hole for a cache.</summary>
[Serializable, NetSerializable]
public sealed partial class WGCacheDigDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Raised on an open hole when its digger has covered it.</summary>
[Serializable, NetSerializable]
public sealed partial class WGCacheCoverDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Raised on a buried cache when someone has dug it up.</summary>
[Serializable, NetSerializable]
public sealed partial class WGCacheOpenDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Raised on a truffle nose when it has dug up what it smelled.</summary>
[Serializable, NetSerializable]
public sealed partial class WGTruffleDigDoAfterEvent : SimpleDoAfterEvent;
