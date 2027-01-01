using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.FarCall;

/// <summary>Raised on a caller that uses its call's action.</summary>
public sealed partial class WGFarCallActionEvent : InstantActionEvent;

/// <summary>Raised on a caller that has stood still long enough to call.</summary>
[Serializable, NetSerializable]
public sealed partial class WGFarCallDoAfterEvent : SimpleDoAfterEvent;
