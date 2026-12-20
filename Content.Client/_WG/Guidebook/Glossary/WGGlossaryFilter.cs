using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Content.Client._WG.Guidebook.Glossary;

/// <summary>
/// Marks the first use of each glossary term on a page with <c>[wgterm="word" key="term"/]</c>. Only plain text is
/// touched: markup tags, the text of links and headings, escapes, comments and XML tags and their attributes are left as
/// they are.
/// </summary>
public static class WGGlossaryFilter
{
    /// <summary>Tags whose text up to their closing tag is left alone, such as a link's label.</summary>
    private static readonly HashSet<string> SpanTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "textlink", "lorelink", "wgguide", WGTermTag.TagName, "head", "keybind", "protodata", "cmdlink",
    };

    private static readonly Regex TagNamePattern = new(@"^\s*([A-Za-z][A-Za-z0-9]*)");

    private static readonly Regex Spaces = new(@"\s+");

    private static readonly Regex MarkedTerm = new(
        string.Concat(@"^\[\s*", WGTermTag.TagName, "\\b[^\\]]*?\\bkey\\s*=\\s*\"([^\"]*)\""),
        RegexOptions.IgnoreCase);

    // One reference, swapped whole, so clients in one test process never see half of another's cache.
    private static Compiled? _compiled;

    private sealed record Compiled(IReadOnlyList<WGGlossaryTerm> Terms, Regex Pattern, Dictionary<string, string> Keys);

    /// <summary>The markup with the first use of each term marked. Terms already marked keep their first use.</summary>
    public static string Apply(string markup, IReadOnlyList<WGGlossaryTerm> terms)
    {
        if (terms.Count == 0 || markup.Length == 0)
            return markup;

        var pattern = Pattern(terms, out var keys);
        var used = new HashSet<string>();
        var builder = new StringBuilder(markup.Length + 256);
        var position = 0;
        foreach (var (start, end) in ProtectedRanges(markup))
        {
            if (start > position)
                builder.Append(Mark(markup.Substring(position, start - position), pattern, keys, used));

            builder.Append(markup, start, end - start);
            position = end;

            // A term the page marked itself counts as its first use.
            var marked = MarkedTerm.Match(markup, start, end - start);
            if (marked.Success)
                used.Add(marked.Groups[1].Value);
        }

        if (position < markup.Length)
            builder.Append(Mark(markup.Substring(position), pattern, keys, used));

        return builder.ToString();
    }

    /// <summary>
    /// The stretches of markup no term may be marked in, in order and not overlapping: comments, XML tags, escapes,
    /// heading lines, markup tags, and the text of links and other <see cref="SpanTags"/>.
    /// </summary>
    public static List<(int Start, int End)> ProtectedRanges(string text)
    {
        var ranges = new List<(int Start, int End)>();
        var lineStart = true;
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (c == '\n')
            {
                lineStart = true;
                i++;
                continue;
            }

            if (lineStart && (c == ' ' || c == '\t' || c == '\r'))
            {
                i++;
                continue;
            }

            if (lineStart && c == '#')
            {
                var lineEnd = text.IndexOf('\n', i);
                if (lineEnd < 0)
                    lineEnd = text.Length;

                ranges.Add((i, lineEnd));
                i = lineEnd;
                continue;
            }

            var end = -1;
            var keepsLineStart = false;
            if (c == '\\')
            {
                end = Math.Min(i + 2, text.Length);
            }
            else if (c == '<')
            {
                // A heading may start right after a tag, wherever the tag sits on its line. A marker comment before a
                // heading leaves it a heading.
                keepsLineStart = true;
                if (string.CompareOrdinal(text, i, "<!--", 0, 4) == 0)
                {
                    keepsLineStart = lineStart;
                    var close = text.IndexOf("-->", i + 4, StringComparison.Ordinal);
                    end = close < 0 ? text.Length : close + 3;
                }
                else
                {
                    var close = TagClose(text, i + 1, '>');
                    end = close < 0 ? text.Length : close + 1;
                }
            }
            else if (c == '[')
            {
                end = MarkupTagEnd(text, i);
            }

            lineStart = keepsLineStart;
            if (end < 0)
            {
                i++;
                continue;
            }

            ranges.Add((i, end));
            i = end;
        }

        return ranges;
    }

    /// <summary>
    /// Where a tag closes: the first <paramref name="close"/> that isn't inside a quoted value on its line, such as a
    /// link label holding a bracket. With none, the first <paramref name="close"/> of any kind, or -1.
    /// </summary>
    private static int TagClose(string text, int from, char close)
    {
        var quoted = false;
        for (var i = from; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted && c == '\n')
                break;

            if (quoted && c == '\\')
                i++;
            else if (c == '"')
                quoted = !quoted;
            else if (c == close && !quoted)
                return i;
        }

        return text.IndexOf(close, from);
    }

    private static int MarkupTagEnd(string text, int start)
    {
        var close = TagClose(text, start + 1, ']');
        if (close < 0)
            return text.Length;

        var end = close + 1;
        if (text[close - 1] == '/')
            return end;

        var name = TagNamePattern.Match(text, start + 1, close - start - 1);
        if (!name.Success || !SpanTags.Contains(name.Groups[1].Value))
            return end;

        var closing = string.Concat("[/", name.Groups[1].Value, "]");
        var closeTag = text.IndexOf(closing, end, StringComparison.OrdinalIgnoreCase);
        return closeTag < 0 ? end : closeTag + closing.Length;
    }

    private static string Mark(string plain, Regex pattern, Dictionary<string, string> keys, HashSet<string> used)
    {
        return pattern.Replace(plain, match =>
        {
            var word = match.Groups["t"].Value;
            if (!keys.TryGetValue(Spaces.Replace(word, " ").ToLowerInvariant(), out var key) || !used.Add(key))
                return match.Value;

            return string.Concat(new[] { "[", WGTermTag.TagName, "=\"", match.Value, "\" key=\"", key, "\"/]" });
        });
    }

    /// <summary>
    /// One pattern for every name, longest first, matched as whole words with an optional plural <c>s</c>. Names written
    /// in capitals, such as <c>FTL</c>, match only in capitals; the rest ignore case.
    /// </summary>
    private static Regex Pattern(IReadOnlyList<WGGlossaryTerm> terms, out Dictionary<string, string> keys)
    {
        if (_compiled is { } compiled && ReferenceEquals(compiled.Terms, terms))
        {
            keys = compiled.Keys;
            return compiled.Pattern;
        }

        keys = new Dictionary<string, string>();
        foreach (var term in terms)
        {
            foreach (var name in term.Names)
            {
                keys.TryAdd(name.ToLowerInvariant(), term.Key);
            }
        }

        var names = terms.SelectMany(t => t.Names).Distinct().OrderByDescending(n => n.Length).ThenBy(n => n, StringComparer.Ordinal);
        var alternatives = new List<string>();
        foreach (var name in names)
        {
            var escaped = Regex.Escape(name).Replace("\\ ", "[ \\t]+");
            alternatives.Add(IsAcronym(name) ? string.Concat("(?-i:", escaped, ")") : escaped);
        }

        var pattern = new Regex(
            string.Concat(@"(?<![\w'])(?<t>", string.Join("|", alternatives), @")(?:s)?(?![\w'])"),
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        _compiled = new Compiled(terms, pattern, keys);
        return pattern;
    }

    private static bool IsAcronym(string name)
    {
        var letters = 0;
        foreach (var c in name)
        {
            if (char.IsLower(c))
                return false;

            if (char.IsLetter(c))
                letters++;
        }

        return letters > 0;
    }
}
