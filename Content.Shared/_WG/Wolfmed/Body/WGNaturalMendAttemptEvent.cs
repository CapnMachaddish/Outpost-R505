namespace Content.Shared._WG.Wolfmed.Body;

/// <summary>
/// Raised on a body before it recovers by itself: a bed, organs that mend on their own, a concussion fading, blood coming
/// back. Cancelled, it doesn't. Medicine and treatment don't ask.
/// </summary>
[ByRefEvent]
public record struct WGNaturalMendAttemptEvent(bool Cancelled = false);
