using System.Text;

namespace Content.Shared._WG.ChatFilters;

/// <summary>
/// Reads what the old highlight box saved in <c>chat.words_highlights</c>, so its keywords carry over as custom
/// terms. It kept a list for each character, one line each as <c>Name||keywords</c>, the keywords joined by an escaped
/// new line; before that, one bare list.
/// </summary>
public static class WGChatFilterMigration
{
    private const string Separator = "||";

    /// <summary>
    /// The keywords of every character in <paramref name="saved"/>, in order and without doubles. The old markers are
    /// dropped: quotes asked for a whole word and @ skipped the player's own lines, and both are how every term works
    /// now.
    /// </summary>
    public static List<string> Terms(string saved)
    {
        var lists = new List<string>();
        if (!saved.Contains(Separator))
        {
            lists.Add(saved);
        }
        else
        {
            foreach (var line in saved.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var at = line.IndexOf(Separator, StringComparison.Ordinal);
                if (at >= 0)
                    lists.Add(Decode(line[(at + Separator.Length)..]));
            }
        }

        var terms = new List<string>();
        foreach (var list in lists)
        {
            foreach (var raw in list.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var term = Unmark(raw);
                if (term.Length > 0)
                    terms.Add(term);
            }
        }

        return WGChatFilterTerms.Merge(new List<string>(), terms);
    }

    /// <summary>A keyword without its leading @ and the quotes around it.</summary>
    public static string Unmark(string keyword)
    {
        var term = keyword.Trim();
        if (term.StartsWith('@'))
            term = term[1..].Trim();

        if (term.Length >= 2 && term[0] == '"' && term[^1] == '"')
            term = term[1..^1].Trim();

        return term;
    }

    /// <summary>Undoes the old box's escaping: \n for a new line, \| for a pipe, \\ for a backslash.</summary>
    private static string Decode(string encoded)
    {
        var decoded = new StringBuilder(encoded.Length);
        for (var i = 0; i < encoded.Length; i++)
        {
            if (encoded[i] != '\\' || i + 1 >= encoded.Length)
            {
                decoded.Append(encoded[i]);
                continue;
            }

            switch (encoded[i + 1])
            {
                case 'n':
                    decoded.Append('\n');
                    i++;
                    break;
                case '|':
                    decoded.Append('|');
                    i++;
                    break;
                case '\\':
                    decoded.Append('\\');
                    i++;
                    break;
                default:
                    decoded.Append(encoded[i]);
                    break;
            }
        }

        return decoded.ToString();
    }
}

/// <summary>The player's custom terms as a list, and as the one string they are saved in.</summary>
public static class WGChatFilterTerms
{
    /// <summary>The saved terms as a list: one to a line.</summary>
    public static List<string> Parse(string saved)
    {
        return Merge(new List<string>(), saved.Replace("\r", string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>The terms as they are saved.</summary>
    public static string Format(IEnumerable<string> terms)
    {
        return string.Join("\n", terms);
    }

    /// <summary>
    /// <paramref name="terms"/> with <paramref name="added"/> after them, each trimmed, skipping the empty, the
    /// overlong and any already there in another case, up to <see cref="WGChatFilterMatcher.MaxTerms"/>.
    /// </summary>
    public static List<string> Merge(IEnumerable<string> terms, IEnumerable<string> added)
    {
        var merged = new List<string>();
        var seen = new HashSet<string>();
        foreach (var source in new[] { terms, added })
        {
            foreach (var raw in source)
            {
                var term = raw.Replace('\r', ' ').Replace('\n', ' ').Trim();
                if (term.Length == 0
                    || term.Length > WGChatFilterMatcher.MaxTermLength
                    || merged.Count >= WGChatFilterMatcher.MaxTerms
                    || !seen.Add(term.ToLowerInvariant()))
                    continue;

                merged.Add(term);
            }
        }

        return merged;
    }
}
