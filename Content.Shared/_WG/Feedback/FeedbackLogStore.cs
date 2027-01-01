using System.Text;

namespace Content.Shared._WG.Feedback;

/// <summary>One line of a log for the time that was asked about: how often it came, and the first and last time.</summary>
public readonly record struct FeedbackLogEntry(string Level, string Sawmill, string Message, int Repeats, DateTime First, DateTime Last)
{
    /// <summary>Whether this is an error or worse, which a report keeps longer than a warning.</summary>
    public bool IsError => Level != FeedbackLogStore.Warning;
}

/// <summary>What a log holds for a report's window, oldest line first.</summary>
/// <param name="From">Where the window starts.</param>
/// <param name="CoveredFrom">The earliest time the log can answer for. Later than <paramref name="From"/> when older lines are gone.</param>
public sealed record FeedbackLogSlice(DateTime From, DateTime To, DateTime CoveredFrom, List<FeedbackLogEntry> Entries);

/// <summary>
/// Keeps the warnings and errors of the last two hours, within a number of different lines and a size. Lines that are
/// the same but for their numbers are one entry with a count for each minute. Any thread may add to it.
/// </summary>
public sealed class FeedbackLogStore
{
    public const string Warning = "warning";
    public const string Error = "error";
    public const string Fatal = "fatal";

    /// <summary>How long a line is kept.</summary>
    public static readonly TimeSpan Keep = TimeSpan.FromHours(2);

    private const int LineOverhead = 200;
    private const int MinuteSize = 32;

    private readonly object _lock = new();
    // Apart, so that a flood of warnings doesn't push the errors out.
    private readonly Shelf _warnings;
    private readonly Shelf _errors;
    // Lines before this are gone, or were never seen.
    private DateTime _since;
    private DateTime _latest;

    /// <param name="maxLines">Most different warnings kept, and most different errors.</param>
    /// <param name="maxBytes">Most memory the warnings take, and the errors.</param>
    /// <param name="started">When the log began.</param>
    public FeedbackLogStore(int maxLines, int maxBytes, DateTime started)
    {
        _warnings = new Shelf(maxLines, maxBytes);
        _errors = new Shelf(maxLines, maxBytes);
        _since = started;
        _latest = started;
    }

    /// <summary>How many different lines are kept.</summary>
    public int Count
    {
        get
        {
            lock (_lock)
            {
                return _warnings.Lines.Count + _errors.Lines.Count;
            }
        }
    }

    /// <summary>About how much memory the lines take.</summary>
    public int Bytes
    {
        get
        {
            lock (_lock)
            {
                return _warnings.Bytes + _errors.Bytes;
            }
        }
    }

    public void Add(string level, string sawmill, string message, DateTime time)
    {
        if (message.Length > FeedbackRules.MaxLogLine)
            message = message.Substring(0, FeedbackRules.MaxLogLine);

        if (sawmill.Length > FeedbackRules.MaxLogSawmill)
            sawmill = sawmill.Substring(0, FeedbackRules.MaxLogSawmill);

        var key = new LineKey(level, sawmill, WithoutNumbers(message));
        lock (_lock)
        {
            // Two threads can come in the wrong order, and a clock can be set back.
            if (time < _latest)
                time = _latest;
            _latest = time;

            Expire(time);
            var shelf = level == Warning ? _warnings : _errors;
            var gone = shelf.Add(key, message, time, FloorMinute(time - Keep));
            if (gone > _since)
                _since = gone;
        }
    }

    /// <summary>What was logged in the window of a report.</summary>
    /// <param name="moment">When the player opened the form, or null for the end of the window if that isn't known.</param>
    /// <param name="when">When the player says it happened.</param>
    /// <param name="minutes">How long before <paramref name="moment"/> the window starts.</param>
    /// <param name="clock">Tells the time, which is where the window ends. Asked while nothing can be logged, so that all that is counted came before it.</param>
    public FeedbackLogSlice Read(DateTime? moment, FeedbackWhen when, int minutes, Func<DateTime> clock)
    {
        DateTime now;
        var entries = new List<FeedbackLogEntry>();
        DateTime from;
        DateTime covered;
        lock (_lock)
        {
            now = clock();
            Expire(now);
            covered = FloorMinute(now - Keep);
            if (covered < _since)
                covered = _since;

            from = WindowStart(moment ?? now, when, minutes, covered);
            _warnings.Read(from, now, entries);
            _errors.Read(from, now, entries);
        }

        entries.Sort((a, b) => a.Last.CompareTo(b.Last));
        if (covered < from)
            covered = from;
        return new FeedbackLogSlice(from, now, covered < now ? covered : now, entries);
    }

    /// <summary>
    /// Where a report's window starts, on a whole minute: lines are counted by the minute, so no occurrence from before
    /// the window counts as in it.
    /// </summary>
    /// <param name="covered">The earliest time the log answers for, which is how far "earlier" goes back.</param>
    public static DateTime WindowStart(DateTime moment, FeedbackWhen when, int minutes, DateTime covered)
    {
        var from = moment - TimeSpan.FromMinutes(FeedbackRules.WindowMinutes(when, minutes));
        if (when == FeedbackWhen.Earlier && covered < from)
            from = covered;

        return FloorMinute(from);
    }

    /// <summary>The message with each run of digits as one #, which is what makes two lines the same.</summary>
    public static string WithoutNumbers(string message)
    {
        StringBuilder? builder = null;
        var copied = 0;
        for (var i = 0; i < message.Length; i++)
        {
            if (!IsDigit(message[i]))
                continue;

            builder ??= new StringBuilder(message.Length);
            builder.Append(message, copied, i - copied).Append('#');
            while (i + 1 < message.Length && IsDigit(message[i + 1]))
            {
                i++;
            }

            copied = i + 1;
        }

        return builder == null ? message : builder.Append(message, copied, message.Length - copied).ToString();
    }

    private static bool IsDigit(char c)
    {
        return c >= '0' && c <= '9';
    }

    private static DateTime FloorMinute(DateTime time)
    {
        return new DateTime(time.Ticks - time.Ticks % TimeSpan.TicksPerMinute, time.Kind);
    }

    private void Expire(DateTime now)
    {
        var oldest = FloorMinute(now - Keep);
        _warnings.Expire(oldest);
        _errors.Expire(oldest);
    }

    private readonly record struct LineKey(string Level, string Sawmill, string Text);

    /// <summary>What came of one line in one minute.</summary>
    private struct Minute
    {
        public DateTime Start;
        public DateTime First;
        public DateTime Last;
        public int Count;
    }

    private sealed class Line
    {
        public LineKey Key;
        public string Message = string.Empty;
        public readonly List<Minute> Minutes = new();

        public DateTime Last => Minutes[Minutes.Count - 1].Last;
    }

    /// <summary>The lines of a kind, the one logged longest ago first.</summary>
    private sealed class Shelf
    {
        private readonly int _maxLines;
        private readonly int _maxBytes;
        private readonly Dictionary<LineKey, LinkedListNode<Line>> _byKey = new();

        public readonly LinkedList<Line> Lines = new();
        public int Bytes;

        public Shelf(int maxLines, int maxBytes)
        {
            _maxLines = maxLines;
            _maxBytes = maxBytes;
        }

        /// <summary>Counts a line, and lets the oldest go when there are too many. Returns the time from which all are here.</summary>
        public DateTime Add(LineKey key, string message, DateTime time, DateTime oldest)
        {
            if (_byKey.TryGetValue(key, out var node))
            {
                Lines.Remove(node);
                TrimMinutes(node.Value, oldest);
            }
            else
            {
                var line = new Line { Key = key, Message = message };
                node = new LinkedListNode<Line>(line);
                _byKey[key] = node;
                Bytes += LineSize(line);
            }

            Lines.AddLast(node);
            Count(node.Value.Minutes, time);

            var gone = DateTime.MinValue;
            while (Lines.Count > 1 && (Lines.Count > _maxLines || Bytes > _maxBytes))
            {
                var first = Lines.First!.Value;
                gone = first.Last.AddTicks(1);
                Remove(Lines.First!);
            }

            return gone;
        }

        private void Count(List<Minute> minutes, DateTime time)
        {
            var start = FloorMinute(time);
            if (minutes.Count > 0 && minutes[minutes.Count - 1].Start == start)
            {
                var last = minutes[minutes.Count - 1];
                last.Last = time;
                last.Count++;
                minutes[minutes.Count - 1] = last;
                return;
            }

            minutes.Add(new Minute { Start = start, First = time, Last = time, Count = 1 });
            Bytes += MinuteSize;
        }

        public void Expire(DateTime oldest)
        {
            while (Lines.First is { } node && node.Value.Last < oldest)
            {
                Remove(node);
            }
        }

        public void Read(DateTime from, DateTime to, List<FeedbackLogEntry> entries)
        {
            foreach (var line in Lines)
            {
                var repeats = 0;
                var first = DateTime.MinValue;
                foreach (var minute in line.Minutes)
                {
                    if (minute.Start < from)
                        continue;

                    if (repeats == 0)
                        first = minute.First;
                    repeats += minute.Count;
                }

                if (repeats == 0)
                    continue;

                // Only later than the end when the clock was set back.
                var last = line.Last;
                entries.Add(new FeedbackLogEntry(line.Key.Level, line.Key.Sawmill, line.Message, repeats,
                    first < to ? first : to, last < to ? last : to));
            }
        }

        private void TrimMinutes(Line line, DateTime oldest)
        {
            var gone = 0;
            while (gone < line.Minutes.Count && line.Minutes[gone].Start < oldest)
            {
                gone++;
            }

            line.Minutes.RemoveRange(0, gone);
            Bytes -= gone * MinuteSize;
        }

        private void Remove(LinkedListNode<Line> node)
        {
            Lines.Remove(node);
            _byKey.Remove(node.Value.Key);
            Bytes -= LineSize(node.Value) + node.Value.Minutes.Count * MinuteSize;
        }

        private static int LineSize(Line line)
        {
            var text = line.Message.Length + (ReferenceEquals(line.Message, line.Key.Text) ? 0 : line.Key.Text.Length);
            return LineOverhead + 2 * (text + line.Key.Sawmill.Length);
        }
    }
}
