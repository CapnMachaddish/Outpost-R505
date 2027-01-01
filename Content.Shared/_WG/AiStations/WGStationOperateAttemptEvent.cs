namespace Content.Shared._WG.AiStations;

/// <summary>
/// Raised on a user about to work something by activating it, through its verbs or by dragging onto it, not with what is
/// in hand.
/// </summary>
[ByRefEvent]
public record struct WGStationOperateAttemptEvent(EntityUid Target, bool Cancelled = false);
