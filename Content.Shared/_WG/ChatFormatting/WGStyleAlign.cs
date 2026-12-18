namespace Content.Shared._WG.ChatFormatting;

/// <summary>Moves per-character styles from the words as typed to the words as heard, after something changed them.</summary>
public static class WGStyleAlign
{
    /// <summary>The most word pairs compared; a longer message spreads its styles evenly instead.</summary>
    private const int MaxCells = 1_000_000;

    /// <summary>With fewer than one word in this many shared, the words are taken as replaced altogether.</summary>
    private const int MinSharedWords = 5;

    /// <summary>A word, and where the letters inside the punctuation around it start and end.</summary>
    private readonly record struct Word(int Start, int First, int Last, int End, string Key);

    /// <summary>
    /// A style for every character of <paramref name="to"/>, from the styles of <paramref name="from"/>. Words both have
    /// keep their letters' styles; whatever lies between them stretches or squeezes its styles to fit.
    /// </summary>
    public static WGCharStyle[] Map(string from, WGCharStyle[] styles, string to)
    {
        var result = new WGCharStyle[to.Length];
        if (from.Length == 0 || SameLetters(from, to))
        {
            Array.Copy(styles, result, Math.Min(styles.Length, result.Length));
            return result;
        }

        var before = Words(from);
        var after = Words(to);
        var shared = Shared(before, after);
        if (shared.Count * MinSharedWords < Math.Min(before.Count, after.Count))
            shared.Clear();

        var fromAt = 0;
        var toAt = 0;
        foreach (var (a, b) in shared)
        {
            Stretch(fromAt, before[a].Start, toAt, after[b].Start);
            // The punctuation apart from the letters, so a prefix taken off doesn't shift them.
            Stretch(before[a].Start, before[a].First, after[b].Start, after[b].First);
            Stretch(before[a].First, before[a].Last, after[b].First, after[b].Last);
            Stretch(before[a].Last, before[a].End, after[b].Last, after[b].End);
            fromAt = before[a].End;
            toAt = after[b].End;
        }

        Stretch(fromAt, from.Length, toAt, to.Length);
        return result;

        // Fits the styles of from[fromStart, fromEnd) to to[toStart, toEnd); both ends are exclusive. Letters the two
        // stretches start and end with keep their styles, and the rest are spread evenly between.
        void Stretch(int fromStart, int fromEnd, int toStart, int toEnd)
        {
            while (fromStart < fromEnd && toStart < toEnd && SameLetter(from[fromStart], to[toStart]))
            {
                result[toStart++] = styles[fromStart++];
            }

            while (fromStart < fromEnd && toStart < toEnd && SameLetter(from[fromEnd - 1], to[toEnd - 1]))
            {
                result[--toEnd] = styles[--fromEnd];
            }

            for (var i = toStart; i < toEnd; i++)
            {
                // Something added where nothing was takes the style before it.
                result[i] = fromEnd > fromStart
                    ? styles[fromStart + (int) ((long) (i - toStart) * (fromEnd - fromStart) / (toEnd - toStart))]
                    : styles[Math.Max(fromStart - 1, 0)];
            }
        }
    }

    /// <summary>Whether the words are the same, or the same muffled: each letter kept or turned into a ~.</summary>
    private static bool SameLetters(string from, string to)
    {
        if (from.Length != to.Length)
            return false;

        for (var i = 0; i < from.Length; i++)
        {
            if (to[i] != '~' && !SameLetter(from[i], to[i]))
                return false;
        }

        return true;
    }

    private static bool SameLetter(char a, char b)
    {
        return a == b || char.ToLowerInvariant(a) == char.ToLowerInvariant(b);
    }

    /// <summary>The words of a text: each run of characters between spaces, with where its letters start and end.</summary>
    private static List<Word> Words(string text)
    {
        var words = new List<Word>();
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsWhiteSpace(text[i]))
                continue;

            var start = i;
            while (i < text.Length && !char.IsWhiteSpace(text[i]))
            {
                i++;
            }

            words.Add(Read(text, start, i));
        }

        return words;
    }

    /// <summary>A word, known by its letters in lower case, or by all of it when it has no letters.</summary>
    private static Word Read(string text, int start, int end)
    {
        var first = start;
        var last = end;
        while (first < last && !char.IsLetterOrDigit(text[first]))
        {
            first++;
        }

        while (last > first && !char.IsLetterOrDigit(text[last - 1]))
        {
            last--;
        }

        return first < last
            ? new Word(start, first, last, end, text.Substring(first, last - first).ToLowerInvariant())
            : new Word(start, start, end, end, text.Substring(start, end - start));
    }
    /// <summary>The longest run of words both have in the same order, as pairs of indices.</summary>
    private static List<(int Before, int After)> Shared(List<Word> before, List<Word> after)
    {
        var pairs = new List<(int, int)>();
        var head = 0;
        while (head < before.Count && head < after.Count && before[head].Key == after[head].Key)
        {
            pairs.Add((head, head));
            head++;
        }

        var tail = 0;
        while (tail < before.Count - head && tail < after.Count - head
               && before[before.Count - 1 - tail].Key == after[after.Count - 1 - tail].Key)
        {
            tail++;
        }

        var rows = before.Count - head - tail;
        var columns = after.Count - head - tail;
        if (rows > 0 && columns > 0 && (long) rows * columns <= MaxCells)
        {
            // best[r * width + c] is how many words the rest of the two share from row r and column c on.
            var width = columns + 1;
            var best = new int[(rows + 1) * width];
            for (var r = rows - 1; r >= 0; r--)
            {
                for (var c = columns - 1; c >= 0; c--)
                {
                    best[r * width + c] = before[head + r].Key == after[head + c].Key
                        ? best[(r + 1) * width + c + 1] + 1
                        : Math.Max(best[(r + 1) * width + c], best[r * width + c + 1]);
                }
            }

            for (int r = 0, c = 0; r < rows && c < columns;)
            {
                if (before[head + r].Key == after[head + c].Key)
                {
                    pairs.Add((head + r, head + c));
                    r++;
                    c++;
                }
                else if (best[(r + 1) * width + c] >= best[r * width + c + 1])
                {
                    r++;
                }
                else
                {
                    c++;
                }
            }
        }

        for (; tail > 0; tail--)
        {
            pairs.Add((before.Count - tail, after.Count - tail));
        }

        return pairs;
    }
}
