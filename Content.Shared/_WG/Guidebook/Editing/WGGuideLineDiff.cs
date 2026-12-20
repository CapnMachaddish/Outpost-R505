namespace Content.Shared._WG.Guidebook.Editing;

/// <summary>Whether a line of a diff is in both texts, only the old one or only the new one.</summary>
public enum WGGuideDiffKind : byte
{
    Same,
    Removed,
    Added,
}

/// <summary>One line of a line-by-line difference.</summary>
public readonly record struct WGGuideDiffLine(WGGuideDiffKind Kind, string Text);

/// <summary>A line diff by longest common subsequence, for reviewing a suggested page.</summary>
public static class WGGuideLineDiff
{
    /// <summary>Past this many cells the table would be too big; the diff then removes every old line and adds every new one.</summary>
    public const long MaxCells = 4_000_000;

    /// <summary>The lines of <paramref name="before"/> and <paramref name="after"/>, in order, each marked same, removed or added.</summary>
    public static List<WGGuideDiffLine> Diff(string before, string after)
    {
        var a = Lines(before);
        var b = Lines(after);

        // Lines alike at either end need no table.
        var start = 0;
        while (start < a.Length && start < b.Length && a[start] == b[start])
        {
            start++;
        }

        var endA = a.Length;
        var endB = b.Length;
        while (endA > start && endB > start && a[endA - 1] == b[endB - 1])
        {
            endA--;
            endB--;
        }

        var result = new List<WGGuideDiffLine>(a.Length + b.Length);
        for (var i = 0; i < start; i++)
        {
            result.Add(new WGGuideDiffLine(WGGuideDiffKind.Same, a[i]));
        }

        var n = endA - start;
        var m = endB - start;
        if ((long) (n + 1) * (m + 1) > MaxCells)
        {
            for (var i = start; i < endA; i++)
                result.Add(new WGGuideDiffLine(WGGuideDiffKind.Removed, a[i]));
            for (var j = start; j < endB; j++)
                result.Add(new WGGuideDiffLine(WGGuideDiffKind.Added, b[j]));
        }
        else
        {
            Middle(a, b, start, n, m, result);
        }

        for (var i = endA; i < a.Length; i++)
        {
            result.Add(new WGGuideDiffLine(WGGuideDiffKind.Same, a[i]));
        }

        return result;
    }

    /// <summary>The text split into lines on LF, line endings normalized first.</summary>
    public static string[] Lines(string text)
    {
        var normal = WGGuideTextHash.Normalize(text);
        return normal.Length == 0 ? Array.Empty<string>() : normal.Split('\n');
    }

    private static void Middle(string[] a, string[] b, int start, int n, int m, List<WGGuideDiffLine> result)
    {
        // lengths[i * (m + 1) + j]: the longest common run of a[start + i..] and b[start + j..].
        var width = m + 1;
        var lengths = new int[(n + 1) * width];
        for (var i = n - 1; i >= 0; i--)
        {
            for (var j = m - 1; j >= 0; j--)
            {
                lengths[i * width + j] = a[start + i] == b[start + j]
                    ? lengths[(i + 1) * width + j + 1] + 1
                    : Math.Max(lengths[(i + 1) * width + j], lengths[i * width + j + 1]);
            }
        }

        var x = 0;
        var y = 0;
        while (x < n && y < m)
        {
            if (a[start + x] == b[start + y])
            {
                result.Add(new WGGuideDiffLine(WGGuideDiffKind.Same, a[start + x]));
                x++;
                y++;
            }
            else if (lengths[(x + 1) * width + y] >= lengths[x * width + y + 1])
            {
                result.Add(new WGGuideDiffLine(WGGuideDiffKind.Removed, a[start + x]));
                x++;
            }
            else
            {
                result.Add(new WGGuideDiffLine(WGGuideDiffKind.Added, b[start + y]));
                y++;
            }
        }

        for (; x < n; x++)
            result.Add(new WGGuideDiffLine(WGGuideDiffKind.Removed, a[start + x]));
        for (; y < m; y++)
            result.Add(new WGGuideDiffLine(WGGuideDiffKind.Added, b[start + y]));
    }
}
