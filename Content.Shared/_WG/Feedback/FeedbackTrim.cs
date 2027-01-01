using System.Linq;

namespace Content.Shared._WG.Feedback;

/// <summary>Cuts a report's logs to the size they may have.</summary>
public static class FeedbackTrim
{
    /// <summary>
    /// The items that fit, in the order they came. The ones furthest from the moment go first, and none that is
    /// <paramref name="important"/> goes while another is left.
    /// </summary>
    /// <param name="span">The first and last time of an item.</param>
    /// <param name="cost">The size of an item. Only asked for until the room is used up.</param>
    public static List<T> Fit<T>(
        List<T> items,
        DateTime moment,
        Func<T, bool> important,
        Func<T, (DateTime First, DateTime Last)> span,
        Func<T, int> cost,
        int maxItems,
        int maxCost)
    {
        var order = Enumerable.Range(0, items.Count)
            .OrderByDescending(i => important(items[i]))
            .ThenBy(i => Distance(span(items[i]), moment))
            .ThenByDescending(i => i);

        var kept = new List<int>();
        var room = maxCost;
        foreach (var index in order)
        {
            if (kept.Count >= maxItems)
                break;

            room -= cost(items[index]);
            if (room < 0)
                break;

            kept.Add(index);
        }

        kept.Sort();
        var result = new List<T>(kept.Count);
        foreach (var index in kept)
        {
            result.Add(items[index]);
        }

        return result;
    }

    /// <summary>The entries of a log that fit.</summary>
    public static List<FeedbackLogEntry> Fit(List<FeedbackLogEntry> entries, DateTime moment, Func<FeedbackLogEntry, int> cost, int maxItems, int maxCost)
    {
        return Fit(entries, moment, entry => entry.IsError, entry => (entry.First, entry.Last), cost, maxItems, maxCost);
    }

    private static TimeSpan Distance((DateTime First, DateTime Last) span, DateTime moment)
    {
        if (moment < span.First)
            return span.First - moment;
        return moment > span.Last ? moment - span.Last : TimeSpan.Zero;
    }
}
