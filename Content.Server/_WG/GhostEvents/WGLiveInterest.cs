using Content.Shared._WG.GhostEvents;

namespace Content.Server._WG.GhostEvents;

/// <summary>What a live event involves, as its source counted it anyway, and only what a ghost could see.</summary>
public readonly record struct WGLiveEventStakes(int People = 0, int Downed = 0, int Ships = 0);

/// <summary>One number for how much a live event is worth watching.</summary>
public static class WGLiveInterest
{
    private const float Quiet = 6f;
    private const float Notable = 40f;
    private const float Urgent = 70f;
    private const float Nuclear = 30f;

    /// <summary>What is left of an event's interest once it is no news. An old notable event still beats any quiet one.</summary>
    private const float Stale = 0.6f;

    /// <summary>Minutes in which an event loses half of what it loses with age.</summary>
    private const float HalfLife = 4f;

    /// <param name="age">How long it has gone on, or null when nobody knows.</param>
    public static float Of(WGLiveEventUrgency urgency, WGLiveEventKind kind, WGLiveEventStakes stakes, TimeSpan? age)
    {
        var people = MathF.Sqrt(Math.Max(0, stakes.People));
        var fresh = age is { } known
            ? Stale + (1f - Stale) * MathF.Pow(2f, -(float) Math.Max(0d, known.TotalMinutes) / HalfLife)
            : Stale;

        // A crowd that does nothing is only as good as its size, and never as good as something happening.
        if (urgency == WGLiveEventUrgency.Quiet)
            return (Quiet + MathF.Min(14f, 2f * people)) * fresh;

        var worth = (urgency == WGLiveEventUrgency.Urgent ? Urgent : Notable)
            + MathF.Min(16f, 4f * people)
            + MathF.Min(18f, 6f * Math.Max(0, stakes.Downed))
            + MathF.Min(12f, 4f * Math.Max(0, stakes.Ships - 1));

        // A bomb gets no less interesting while it counts down.
        return kind == WGLiveEventKind.Nuclear ? worth + Nuclear : worth * fresh;
    }
}
