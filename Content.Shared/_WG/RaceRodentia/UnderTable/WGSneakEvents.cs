using Content.Shared.Alert;

namespace Content.Shared._WG.RaceRodentia.UnderTable;

/// <summary>Raised on a body about to start or stop sneaking. Not when it is made to stop, by falling over.</summary>
[ByRefEvent]
public record struct WGSneakAttemptEvent(bool Enabled, bool Cancelled = false);

/// <summary>Raised on a body that has started or stopped sneaking.</summary>
[ByRefEvent]
public readonly record struct WGSneakChangedEvent(bool Enabled);

/// <summary>Raised on a flat body that clicks the alert to stand up.</summary>
public sealed partial class WGStandUpAlertEvent : BaseAlertEvent;
