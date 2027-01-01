using Content.Shared._WG.GhostEvents;

namespace Content.Client._WG.GhostEvents;

/// <summary>
/// Which live event an auto-observer watches. It stays a while, goes on to the next when that is worth more than what is left
/// here, and doesn't come straight back.
/// </summary>
public sealed class WGGhostWatchPicker
{
    /// <summary>How long it stays before it looks for something else, unless something far better comes up.</summary>
    public static readonly TimeSpan LeastStay = TimeSpan.FromSeconds(25);

    /// <summary>How long until it has had its fill, and leaves for something worth <see cref="Fill"/> of this.</summary>
    public static readonly TimeSpan FullStay = TimeSpan.FromSeconds(90);

    /// <summary>How long until something it left is worth as much as before.</summary>
    public static readonly TimeSpan Forget = TimeSpan.FromMinutes(3);

    /// <summary>How long something it couldn't get to is left out.</summary>
    public static readonly TimeSpan Shun = TimeSpan.FromMinutes(1);

    private const float Fill = 0.4f;
    private const float JustSeen = 0.3f;

    /// <summary>How many times the interest of what is watched something urgent needs to cut the stay short.</summary>
    private const float FarBetter = 1.6f;

    private readonly Dictionary<string, TimeSpan> _left = new();
    private readonly Dictionary<string, TimeSpan> _shunned = new();
    private TimeSpan _since;

    /// <summary>The key of what is watched, or null.</summary>
    public string? Key { get; private set; }

    /// <summary>The event to watch now, which may be the one watched already, or null when there is none.</summary>
    /// <param name="categories">A bit for each <see cref="WGLiveEventKind"/> the player wants.</param>
    public WGGhostWatchRow? Pick(IReadOnlyList<WGGhostWatchRow> rows, int categories, TimeSpan now)
    {
        // Quiet things are for when nothing else goes on, however lately the rest was seen.
        var eventful = false;
        foreach (var row in rows)
        {
            eventful |= Wanted(row, categories, now) && row.Urgency != WGLiveEventUrgency.Quiet;
        }

        WGGhostWatchRow? current = null;
        WGGhostWatchRow? best = null;
        var most = 0f;
        foreach (var row in rows)
        {
            if (!Wanted(row, categories, now) || eventful && row.Urgency == WGLiveEventUrgency.Quiet)
                continue;

            if (row.Key == Key)
            {
                current = row;
                continue;
            }

            var worth = Worth(row, now);
            if (best is { } known && (worth < most || worth.Equals(most) && string.CompareOrdinal(row.Key, known.Key) > 0))
                continue;

            best = row;
            most = worth;
        }

        if (current is { } here && (best is not { } next || !Leaves(here, next, most, now)))
            return here;

        Leave(now);
        if (best is not { } chosen)
            return null;

        Key = chosen.Key;
        _since = now;
        return chosen;
    }

    /// <summary>What is watched couldn't be reached: it is left out for a while.</summary>
    public void Fail(TimeSpan now)
    {
        if (Key is { } key)
            _shunned[key] = now;

        Key = null;
    }

    public void Reset()
    {
        Key = null;
        _left.Clear();
        _shunned.Clear();
    }

    private bool Leaves(WGGhostWatchRow here, WGGhostWatchRow next, float worth, TimeSpan now)
    {
        var stay = now - _since;
        if (stay < LeastStay)
            return next.Urgency == WGLiveEventUrgency.Urgent && worth >= here.Interest * FarBetter;

        var full = Math.Clamp((float) ((stay - LeastStay) / (FullStay - LeastStay)), 0f, 1f);
        return worth >= here.Interest * (1f - (1f - Fill) * full);
    }

    /// <summary>An event's interest, less if it was watched a moment ago.</summary>
    private float Worth(WGGhostWatchRow row, TimeSpan now)
    {
        if (!_left.TryGetValue(row.Key, out var at))
            return row.Interest;

        return row.Interest * (JustSeen + (1f - JustSeen) * Math.Clamp((float) ((now - at) / Forget), 0f, 1f));
    }

    private bool Wanted(WGGhostWatchRow row, int categories, TimeSpan now)
    {
        return (categories & 1 << (int) row.Kind) != 0 && !(_shunned.TryGetValue(row.Key, out var at) && now - at < Shun);
    }

    private void Leave(TimeSpan now)
    {
        if (Key is { } key)
            _left[key] = now;

        Key = null;
    }
}
