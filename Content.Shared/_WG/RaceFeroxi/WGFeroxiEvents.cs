using Content.Shared.Actions;
using Content.Shared.Alert;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceFeroxi;

/// <summary>Tastes the sea for blood.</summary>
public sealed partial class WGTasteWaterActionEvent : InstantActionEvent;

/// <summary>Waits in the water for a fish, and snaps at it.</summary>
public sealed partial class WGSnapFishActionEvent : InstantActionEvent;

/// <summary>Works a loose tooth out.</summary>
public sealed partial class WGShedToothActionEvent : InstantActionEvent;

/// <summary>Raised on a shark once the tooth is out.</summary>
[Serializable, NetSerializable]
public sealed partial class WGShedToothDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Raised on a tooth once it hangs on a cord.</summary>
[Serializable, NetSerializable]
public sealed partial class WGStringToothDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Raised on either end of a tow that clicks its alert to let go.</summary>
public sealed partial class WGLetGoFinAlertEvent : BaseAlertEvent;
