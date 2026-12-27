using System.Linq;

namespace Content.Server._WG.Guidebook.Signals;

/// <summary>
/// Each page's views, reading time and readers per UTC day, kept in memory until the next database write. Readers are
/// kept as a set per page and day only to count them once; nothing records who read what. A restart forgets the sets,
/// so a player who reads a page before and after a restart on the same day is counted twice for it.
/// </summary>
public sealed class WGGuidePageTally
{
    private readonly Dictionary<DateTime, Dictionary<string, PageDay>> _days = new();

    private sealed class PageDay
    {
        public int Views;
        public long Seconds;
        public readonly HashSet<Guid> Readers = new();

        /// <summary>How many of <see cref="Readers"/> earlier writes already counted.</summary>
        public int Counted;
    }

    /// <summary>Whether anything is waiting to be written.</summary>
    public bool Dirty => _days.Values.Any(pages => pages.Values.Any(p => p.Views > 0 || p.Seconds > 0 || p.Readers.Count > p.Counted));

    /// <summary>Counts one view of a page on the UTC day of <paramref name="time"/>.</summary>
    public void Add(DateTime time, string page, Guid reader, int seconds)
    {
        var day = Day(time);
        if (!_days.TryGetValue(day, out var pages))
        {
            pages = new Dictionary<string, PageDay>();
            _days[day] = pages;
        }

        if (!pages.TryGetValue(page, out var stats))
        {
            stats = new PageDay();
            pages[page] = stats;
        }

        stats.Views++;
        stats.Seconds += seconds;
        stats.Readers.Add(reader);
    }

    /// <summary>
    /// What each day gained since the last take, and marks it written. Readers count once: a reader already counted by
    /// an earlier take is not counted again. Days before the UTC day of <paramref name="now"/> are dropped once taken.
    /// </summary>
    public List<(DateTime Day, List<WGGuidePageStatDelta> Deltas)> Take(DateTime now)
    {
        var today = Day(now);
        var result = new List<(DateTime, List<WGGuidePageStatDelta>)>();
        foreach (var (day, pages) in _days.OrderBy(d => d.Key))
        {
            var deltas = new List<WGGuidePageStatDelta>();
            foreach (var (page, stats) in pages)
            {
                var readers = stats.Readers.Count - stats.Counted;
                if (stats.Views == 0 && stats.Seconds == 0 && readers == 0)
                    continue;

                deltas.Add(new WGGuidePageStatDelta(page, stats.Views, readers, stats.Seconds));
                stats.Views = 0;
                stats.Seconds = 0;
                stats.Counted = stats.Readers.Count;
            }

            if (deltas.Count > 0)
                result.Add((day, deltas));
        }

        foreach (var day in _days.Keys.Where(d => d < today).ToList())
        {
            _days.Remove(day);
        }

        return result;
    }

    /// <summary>Puts back what a failed write took, so the next take sends it again.</summary>
    public void Return(DateTime day, IEnumerable<WGGuidePageStatDelta> deltas)
    {
        day = Day(day);
        if (!_days.TryGetValue(day, out var pages))
        {
            // The day was dropped: its reader sets are gone, so the readers go back as a plain count.
            pages = new Dictionary<string, PageDay>();
            _days[day] = pages;
        }

        foreach (var delta in deltas)
        {
            if (!pages.TryGetValue(delta.Page, out var stats))
            {
                stats = new PageDay();
                pages[delta.Page] = stats;
            }

            stats.Views += delta.Views;
            stats.Seconds += delta.Seconds;
            stats.Counted -= delta.UniquePlayers;
        }
    }

    private static DateTime Day(DateTime time)
    {
        if (time.Kind == DateTimeKind.Local)
            time = time.ToUniversalTime();

        return DateTime.SpecifyKind(time.Date, DateTimeKind.Utc);
    }
}
