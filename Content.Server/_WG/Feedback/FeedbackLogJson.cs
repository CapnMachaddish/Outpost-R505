using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Content.Shared._WG.Feedback;
using Content.Shared.Administration.Logs;

namespace Content.Server._WG.Feedback;

/// <summary>Writes the logs of a report as the context holds them, each cut to its share of the size.</summary>
public static class FeedbackLogJson
{
    /// <summary>Most the server's log, the client's and the admin log take in the context: 256 KiB together.</summary>
    public const int MaxServerSize = 96 * 1024;
    public const int MaxClientSize = 96 * 1024;
    public const int MaxAdminSize = 64 * 1024;

    public const int MaxAdminLines = 150;

    /// <summary>Most lines read from the admin log for a report. Past it, the log answers only for the newest.</summary>
    public const int MaxAdminRead = 5000;

    private const int MaxServerLines = 400;
    private const int MaxAdminMessage = 1000;
    private const int MaxRepeats = 1_000_000;

    /// <summary>A log's lines, and the entry in log_window that says what they cover.</summary>
    public readonly record struct Part(JsonObject Window, JsonArray Lines);

    /// <summary>The server's own log.</summary>
    /// <param name="moment">When the form was opened, or when the report came if that isn't known.</param>
    public static Part Server(FeedbackLogSlice slice, DateTime moment)
    {
        return Write(slice, moment, MaxServerLines, MaxServerSize, 0);
    }

    /// <summary>
    /// The log the client sent. Nothing in it is trusted: text and counts are cut, and its times, which only order its own
    /// lines, are held within the window it names.
    /// </summary>
    public static Part Client(FeedbackClientLogData log, DateTime moment, DateTime submitted)
    {
        var from = Before(submitted, log.FromAge, submitted - FeedbackLogStore.Keep);
        var covered = Before(submitted, log.CoveredAge, from);
        var entries = new List<FeedbackLogEntry>();
        foreach (var line in log.Lines.Take(FeedbackRules.MaxClientLogLines))
        {
            var message = FeedbackSystem.Clean(line?.Message, FeedbackRules.MaxLogLine);
            if (line == null || message.Length == 0)
                continue;

            var level = line.Level is FeedbackLogStore.Error or FeedbackLogStore.Fatal ? line.Level : FeedbackLogStore.Warning;
            var sawmill = FeedbackSystem.Clean(line.Sawmill, FeedbackRules.MaxLogSawmill, false);
            var first = Before(submitted, line.FirstAge, from);
            entries.Add(new FeedbackLogEntry(level, sawmill, message, Math.Clamp(line.Repeats, 1, MaxRepeats), first,
                Before(submitted, line.LastAge, first)));
        }

        // Its order decides nothing: the lines are put in the order of the times it gave.
        entries = entries.OrderBy(entry => entry.Last).ToList();
        var over = Math.Max(0, log.Lines.Count - FeedbackRules.MaxClientLogLines);
        var dropped = Math.Clamp(log.Dropped, 0, MaxRepeats) + over;
        return Write(new FeedbackLogSlice(from, submitted, covered, entries), moment, FeedbackRules.MaxClientLogLines, MaxClientSize, dropped);
    }

    /// <summary>What the admin log holds on the player.</summary>
    public static Part Admin(List<SharedAdminLog> logs, DateTime from, DateTime covered, DateTime moment, DateTime submitted)
    {
        logs = logs.OrderBy(log => log.Date).ToList();
        var kept = FeedbackTrim.Fit(logs, moment, _ => false, log => (Utc(log.Date), Utc(log.Date)),
            log => FeedbackRules.LogLineOverhead + SizeOf(FeedbackSystem.Clean(log.Message, MaxAdminMessage)),
            MaxAdminLines, MaxAdminSize);

        var lines = new JsonArray();
        foreach (var log in kept)
        {
            lines.Add(new JsonObject
            {
                ["time_utc"] = Time(Utc(log.Date)),
                ["type"] = log.Type.ToString(),
                ["impact"] = log.Impact.ToString(),
                ["message"] = FeedbackSystem.Clean(log.Message, MaxAdminMessage),
            });
        }

        return new Part(Window(from, submitted, covered, logs.Count - kept.Count), lines);
    }

    /// <summary>A time as the context writes it.</summary>
    public static string Time(DateTime time)
    {
        return time.ToString("o");
    }

    private static Part Write(FeedbackLogSlice slice, DateTime moment, int maxLines, int maxSize, int dropped)
    {
        var kept = FeedbackTrim.Fit(slice.Entries, moment,
            entry => FeedbackRules.LogLineOverhead + SizeOf(FeedbackSystem.Clean(entry.Sawmill, FeedbackRules.MaxLogSawmill, false)) + SizeOf(FeedbackSystem.Clean(entry.Message, FeedbackRules.MaxLogLine)),
            maxLines, maxSize);

        var lines = new JsonArray();
        foreach (var entry in kept)
        {
            lines.Add(new JsonObject
            {
                ["level"] = entry.Level,
                ["sawmill"] = FeedbackSystem.Clean(entry.Sawmill, FeedbackRules.MaxLogSawmill, false),
                ["message"] = FeedbackSystem.Clean(entry.Message, FeedbackRules.MaxLogLine),
                ["repeats"] = entry.Repeats,
                ["first_utc"] = Time(entry.First),
                ["time_utc"] = Time(entry.Last),
            });
        }

        return new Part(Window(slice.From, slice.To, slice.CoveredFrom, dropped + slice.Entries.Count - kept.Count), lines);
    }

    private static JsonObject Window(DateTime from, DateTime to, DateTime covered, int dropped)
    {
        return new JsonObject
        {
            ["from_utc"] = Time(from),
            ["to_utc"] = Time(to),
            ["covered_from_utc"] = Time(covered),
            ["dropped"] = dropped,
        };
    }

    /// <summary>The time an age says, held between <paramref name="earliest"/> and <paramref name="now"/>.</summary>
    private static DateTime Before(DateTime now, TimeSpan age, DateTime earliest)
    {
        if (age <= TimeSpan.Zero)
            return now;
        return age >= now - earliest ? earliest : now - age;
    }

    // SQLite gives dates back without saying that they are UTC.
    private static DateTime Utc(DateTime time)
    {
        return DateTime.SpecifyKind(time, DateTimeKind.Utc);
    }

    /// <summary>The size of a text once it is written as JSON.</summary>
    private static int SizeOf(string text)
    {
        return JsonEncodedText.Encode(text).EncodedUtf8Bytes.Length;
    }
}
