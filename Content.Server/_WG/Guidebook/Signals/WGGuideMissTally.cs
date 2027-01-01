using System.Linq;

namespace Content.Server._WG.Guidebook.Signals;

/// <summary>How often each search term found nothing per UTC day, kept in memory until the next database write.</summary>
public sealed class WGGuideMissTally
{
    private readonly Dictionary<DateTime, Dictionary<string, int>> _days = new();

    /// <summary>Whether anything is waiting to be written.</summary>
    public bool Dirty => _days.Count > 0;

    /// <summary>Counts a normalised term once on the UTC day of <paramref name="time"/>.</summary>
    public void Add(DateTime time, string term, int count = 1)
    {
        var day = Day(time);
        if (!_days.TryGetValue(day, out var terms))
        {
            terms = new Dictionary<string, int>();
            _days[day] = terms;
        }

        terms[term] = terms.GetValueOrDefault(term) + count;
    }

    /// <summary>Every day's counts since the last take, oldest day first, and forgets them.</summary>
    public List<(DateTime Day, Dictionary<string, int> Counts)> Take()
    {
        var result = _days.OrderBy(d => d.Key).Select(d => (d.Key, d.Value)).ToList();
        _days.Clear();
        return result;
    }

    /// <summary>Puts back what a failed write took.</summary>
    public void Return(DateTime day, IReadOnlyDictionary<string, int> counts)
    {
        foreach (var (term, count) in counts)
        {
            Add(day, term, count);
        }
    }

    private static DateTime Day(DateTime time)
    {
        if (time.Kind == DateTimeKind.Local)
            time = time.ToUniversalTime();

        return DateTime.SpecifyKind(time.Date, DateTimeKind.Utc);
    }
}
