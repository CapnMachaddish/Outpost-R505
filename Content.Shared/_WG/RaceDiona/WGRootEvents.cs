using Content.Shared.Actions;
using Content.Shared.Alert;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceDiona;

/// <summary>The Take root action: push the roots in, or start to pull them out.</summary>
public sealed partial class WGTakeRootActionEvent : InstantActionEvent;

/// <summary>A click on the alert of someone rooted, to start pulling free.</summary>
public sealed partial class WGPullFreeAlertEvent : BaseAlertEvent;

/// <summary>Raised on a Diona that has pushed its roots in.</summary>
[Serializable, NetSerializable]
public sealed partial class WGTakeRootDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Raised on a rooted Diona that has pulled its roots out.</summary>
[Serializable, NetSerializable]
public sealed partial class WGPullFreeDoAfterEvent : SimpleDoAfterEvent;
