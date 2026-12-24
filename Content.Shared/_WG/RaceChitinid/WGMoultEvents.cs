using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceChitinid;

/// <summary>Raised on a Chitinid that wants to climb out of its shell.</summary>
public sealed partial class WGMoultActionEvent : InstantActionEvent;

/// <summary>Raised on a Chitinid once it is out of its shell, or was stopped.</summary>
[Serializable, NetSerializable]
public sealed partial class WGMoultDoAfterEvent : SimpleDoAfterEvent;
