using System.Text;
using System.Text.RegularExpressions;
using Content.Client._WG.Guidebook.Glossary;

namespace Content.Client._WG.Guidebook.Links;

/// <summary>
/// Finds the plain text in guide page markup, the part text filters such as the glossary and automatic links may
/// rewrite. Comments, XML tags, escapes, heading lines, markup tags and the text of links are left out.
/// </summary>
public static class WGGuideMarkupScan
{
    /// <summary>Tags whose text up to their closing tag is left alone, such as a link's label.</summary>
    private static readonly HashSet<string> SpanTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "textlink", "lorelink", "wgguide", WGTermTag.TagName, "head", "keybind", "protodata", "cmdlink",
    };

    private static readonly Regex TagNamePattern = new(@"^\s*([A-Za-z][A-Za-z0-9]*)");

    /// <summary>
    /// The markup with every stretch of plain text passed through <paramref name="rewrite"/>, in page order.
    /// <paramref name="kept"/> is told each stretch left as it is, by start and length, in the same order.
    /// </summary>
    public static string RewritePlain(string markup, Func<string, string> rewrite, Action<int, int>? kept = null)
    {
        var builder = new StringBuilder(markup.Length + 256);
        var position = 0;
        foreach (var (start, end) in ProtectedRanges(markup))
        {
            if (start > position)
                builder.Append(rewrite(markup.Substring(position, start - position)));

            builder.Append(markup, start, end - start);
            position = end;
            kept?.Invoke(start, end - start);
        }

        if (position < markup.Length)
            builder.Append(rewrite(markup.Substring(position)));

        return builder.ToString();
    }

    /// <summary>
    /// The stretches of markup no filter may rewrite, in order and not overlapping: comments, XML tags, escapes,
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
}
