using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceArachnid.Dragline;

/// <summary>Raised on an Arachnid that picked a spot of hull to fix its line to.</summary>
public sealed partial class WGFixDraglineEvent : WorldTargetActionEvent;

/// <summary>Raised on an Arachnid on its line, to start or stop reeling in.</summary>
public sealed partial class WGReelDraglineEvent : InstantActionEvent;

/// <summary>Raised on an Arachnid that lets go of its line.</summary>
public sealed partial class WGDropDraglineEvent : InstantActionEvent;

/// <summary>The line is fixed.</summary>
[Serializable, NetSerializable]
public sealed partial class WGFixDraglineDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Someone or something is clipped on.</summary>
[Serializable, NetSerializable]
public sealed partial class WGClipDraglineDoAfterEvent : SimpleDoAfterEvent;
