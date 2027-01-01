using System.Diagnostics;
using Content.Shared._WG.Feedback;
using Robust.Client.Console;

namespace Content.Client._WG.Feedback;

/// <summary>
/// Keeps the client's warnings and errors for a bug report. The sandbox keeps content away from the log handlers, so
/// this reads the lines the engine writes to the debug console instead.
/// </summary>
public sealed class FeedbackClientLog
{
    private const int MaxLines = 500;
    private const int MaxBytes = 1024 * 1024;
    // "[WARN] ", as long for every level.
    private const int PrefixLength = 7;

    // The clock of the system can be set while the game runs; this one only goes forward.
    private readonly DateTime _started = DateTime.UtcNow;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly FeedbackLogStore _store;

    public FeedbackClientLog()
    {
        _store = new FeedbackLogStore(MaxLines, MaxBytes, _started);
    }

    /// <summary>The time as the lines are dated.</summary>
    public DateTime Now => _started + _clock.Elapsed;

    // Raised from whichever thread logged.
    public void OnLine(object? sender, AddFormattedMessageArgs args)
    {
        Add(args.Message.ToString(), Now);
    }

    /// <summary>Keeps a line of the debug console if it is a warning or worse.</summary>
    public void Add(string text, DateTime time)
    {
        if (LevelOf(text) is not { } level)
            return;

        var colon = text.IndexOf(": ", PrefixLength, StringComparison.Ordinal);
        if (colon < 0)
            _store.Add(level, string.Empty, text.Substring(PrefixLength), time);
        else
            _store.Add(level, text.Substring(PrefixLength, colon - PrefixLength), text.Substring(colon + 2), time);
    }

    /// <summary>What a report sent now says of the log.</summary>
    /// <param name="moment">When the form was opened, or null for now.</param>
    public FeedbackClientLogData Read(DateTime? moment, FeedbackWhen when, int minutes)
    {
        return Read(moment, when, minutes, () => Now);
    }

    /// <summary>What a report says of the log that is sent at the time <paramref name="clock"/> tells.</summary>
    public FeedbackClientLogData Read(DateTime? moment, FeedbackWhen when, int minutes, Func<DateTime> clock)
    {
        var slice = _store.Read(moment, when, minutes, clock);
        var now = slice.To;
        var kept = FeedbackTrim.Fit(slice.Entries, moment ?? now, Cost, FeedbackRules.MaxClientLogLines, FeedbackRules.MaxClientLogSize);
        var data = new FeedbackClientLogData
        {
            FromAge = now - slice.From,
            CoveredAge = now - slice.CoveredFrom,
            Dropped = slice.Entries.Count - kept.Count,
        };

        foreach (var entry in kept)
        {
            data.Lines.Add(new FeedbackLogLine
            {
                Level = entry.Level,
                Sawmill = entry.Sawmill,
                Message = entry.Message,
                Repeats = entry.Repeats,
                FirstAge = now - entry.First,
                LastAge = now - entry.Last,
            });
        }

        return data;
    }

    private static int Cost(FeedbackLogEntry entry)
    {
        return FeedbackRules.LogLineOverhead + entry.Sawmill.Length + entry.Message.Length;
    }

    private static string? LevelOf(string text)
    {
        if (text.StartsWith("[WARN] ", StringComparison.Ordinal))
            return FeedbackLogStore.Warning;
        if (text.StartsWith("[ERRO] ", StringComparison.Ordinal))
            return FeedbackLogStore.Error;
        return text.StartsWith("[FATL] ", StringComparison.Ordinal) ? FeedbackLogStore.Fatal : null;
    }
}
