namespace Content.Shared._WG.RaceDiona;

/// <summary>Raised on a new nymph once it has taken over an organ, and the mind if it is the head.</summary>
[ByRefEvent]
public readonly record struct WGNymphSplitEvent(EntityUid Body);

/// <summary>Raised on a nymph that is about to spend this long reforming. Cancelling costs it nothing.</summary>
[ByRefEvent]
public record struct WGReformAttemptEvent(TimeSpan Time, bool Cancelled = false);

/// <summary>Raised on the server on a nymph that has finished reforming. Set a body to use it in place of a stranger's.</summary>
[ByRefEvent]
public record struct WGReformEvent(EntityUid? Body = null, bool Cancelled = false);
