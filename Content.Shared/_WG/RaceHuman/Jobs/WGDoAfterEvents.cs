namespace Content.Shared._WG.RaceHuman.Jobs;

/// <summary>Raised on the user when a timed job has begun, with what the user's own speed already did to its length.</summary>
[ByRefEvent]
public readonly record struct WGDoAfterStartedEvent(Content.Shared.DoAfter.DoAfter Job, float Multiplier);

/// <summary>Raised on the user when a timed job is over, whether it was finished or cancelled.</summary>
[ByRefEvent]
public readonly record struct WGDoAfterEndedEvent(Content.Shared.DoAfter.DoAfter Job);
