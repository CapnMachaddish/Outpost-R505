namespace Content.Shared._WG.RaceDiona;

/// <summary>
/// Raised on a body before a step of surgery on it, or before an autosurgeon puts something in it. Whoever cancels it tells the user why.
/// </summary>
/// <param name="Part">The part or organ worked on.</param>
/// <param name="Step">The surgery step, or null for an autosurgeon.</param>
[ByRefEvent]
public record struct WGOperationAttemptEvent(EntityUid User, EntityUid Part, EntityUid? Step, bool Cancelled = false);
