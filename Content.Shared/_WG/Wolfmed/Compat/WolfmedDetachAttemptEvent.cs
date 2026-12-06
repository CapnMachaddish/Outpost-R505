namespace Content.Shared._WG.Wolfmed.Compat;

/// <summary>
/// Raised on a body before a part of it comes off, by whatever means but surgery. For parts that never do; what worn
/// armour holds on is asked with <see cref="Wounds.WolfmedSeverAttemptEvent"/>.
/// </summary>
[ByRefEvent]
public record struct WolfmedDetachAttemptEvent(EntityUid Part)
{
    public bool Cancelled;
}
