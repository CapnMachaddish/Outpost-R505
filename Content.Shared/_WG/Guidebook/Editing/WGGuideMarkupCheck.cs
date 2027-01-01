using System.Text;
using Robust.Shared.Utility;

namespace Content.Shared._WG.Guidebook.Editing;

/// <summary>What keeps a page's document markup from parsing.</summary>
public enum WGGuideMarkupProblem : byte
{
    None,

    /// <summary>A comment that never closes.</summary>
    Comment,

    /// <summary>A component tag that is malformed, never closes or closes out of order.</summary>
    Tag,

    /// <summary>A component tag the guidebook has no control for.</summary>
    UnknownTag,

    /// <summary>Rich text with a broken bracket tag.</summary>
    Text,
}

/// <summary>
/// Checks document markup as the guidebook parser reads it, without building controls or logging: comments close,
/// component tags are well formed and nest, and the rich text between them parses. Where the parser's reading depends
/// on context it is lenient (every line starting with <c>#</c> counts as a heading), so markup the parser reads passes.
/// </summary>
public static class WGGuideMarkupCheck
{
    /// <summary>
    /// The first problem in <paramref name="document"/>. <paramref name="knownTag"/> names the component tags the reader
    /// has controls for; null skips that check, as on the server, which has no controls.
    /// </summary>
    public static WGGuideMarkupProblem Check(string document, Func<string, bool>? knownTag = null)
    {
        var stack = new List<string>();
        var text = new StringBuilder(document.Length);
        var lineStart = true;
        var i = 0;
        while (i < document.Length)
        {
            var c = document[i];
            if (lineStart)
            {
                lineStart = false;
                var j = i;
                while (j < document.Length && document[j] is ' ' or '\t' or '\r')
                {
                    j++;
                }

                if (j < document.Length && document[j] == '#')
                {
                    var lineEnd = document.IndexOf('\n', j);
                    i = lineEnd < 0 ? document.Length : lineEnd;
                    continue;
                }
            }

            switch (c)
            {
                case '\n':
                    text.Append(c);
                    lineStart = true;
                    i++;
                    continue;
                case '\\':
                    text.Append(c);
                    if (i + 1 < document.Length)
                        text.Append(document[i + 1]);
                    i += 2;
                    continue;
                case '<':
                    break;
                default:
                    text.Append(c);
                    i++;
                    continue;
            }

            if (string.CompareOrdinal(document, i, "<!--", 0, 4) == 0)
            {
                var close = document.IndexOf("-->", i + 4, StringComparison.Ordinal);
                if (close < 0)
                    return WGGuideMarkupProblem.Comment;

                i = close + 3;
            }
            else
            {
                if (!ScanTag(document, i, out var end, out var name, out var closing, out var selfClosing))
                    return WGGuideMarkupProblem.Tag;

                if (closing)
                {
                    if (stack.Count == 0 || stack[^1] != name)
                        return WGGuideMarkupProblem.Tag;

                    stack.RemoveAt(stack.Count - 1);
                }
                else
                {
                    if (knownTag != null && !knownTag(name))
                        return WGGuideMarkupProblem.UnknownTag;

                    if (!selfClosing)
                        stack.Add(name);
                }

                i = end;
            }

            // A control follows a tag or a comment, so a heading may start right after one.
            text.Append('\n');
            lineStart = true;
        }

        if (stack.Count > 0)
            return WGGuideMarkupProblem.Tag;

        return FormattedMessage.ValidMarkup(Unescape(text.ToString())) ? WGGuideMarkupProblem.None : WGGuideMarkupProblem.Text;
    }

    /// <summary>The Fluent id that tells a writer about a problem, or null for none.</summary>
    public static string? ErrorId(WGGuideMarkupProblem problem)
    {
        return problem switch
        {
            WGGuideMarkupProblem.Comment => "wg-guidebook-edit-error-markup-comment",
            WGGuideMarkupProblem.Tag => "wg-guidebook-edit-error-markup-tag",
            WGGuideMarkupProblem.UnknownTag => "wg-guidebook-edit-error-markup-unknown",
            WGGuideMarkupProblem.Text => "wg-guidebook-edit-error-markup-text",
            _ => null,
        };
    }

    /// <summary>
    /// Reads one component tag from the <c>&lt;</c> at <paramref name="start"/> by the parser's rules: an optional
    /// <c>/</c>, a name, then <c>key="value"</c> arguments up to <c>&gt;</c> or <c>/&gt;</c>.
    /// </summary>
    private static bool ScanTag(string d, int start, out int end, out string name, out bool closing, out bool selfClosing)
    {
        end = start;
        name = string.Empty;
        closing = false;
        selfClosing = false;

        var j = SkipSpace(d, start + 1);
        if (j < d.Length && d[j] == '/')
        {
            closing = true;
            j = SkipSpace(d, j + 1);
            var nameStart = j;
            while (j < d.Length && !char.IsWhiteSpace(d[j]) && d[j] != '>')
            {
                j++;
            }

            name = d.Substring(nameStart, j - nameStart);
            j = SkipSpace(d, j);
            if (name.Length == 0 || j >= d.Length || d[j] != '>')
                return false;

            end = j + 1;
            return true;
        }

        var openStart = j;
        while (j < d.Length && !char.IsWhiteSpace(d[j]) && d[j] != '>' && !IsSelfClose(d, j))
        {
            j++;
        }

        name = d.Substring(openStart, j - openStart);
        if (name.Length == 0)
            return false;

        while (true)
        {
            j = SkipSpace(d, j);
            if (j >= d.Length)
                return false;

            if (d[j] == '>')
            {
                end = j + 1;
                return true;
            }

            if (IsSelfClose(d, j))
            {
                selfClosing = true;
                end = j + 2;
                return true;
            }

            var keyStart = j;
            while (j < d.Length && char.IsLetterOrDigit(d[j]))
            {
                j++;
            }

            if (j == keyStart || j + 1 >= d.Length || d[j] != '=' || d[j + 1] != '"')
                return false;

            j += 2;
            while (j < d.Length && d[j] != '"')
            {
                j += d[j] == '\\' ? 2 : 1;
            }

            if (j >= d.Length)
                return false;

            j++;
        }
    }

    private static bool IsSelfClose(string d, int i)
    {
        return d[i] == '/' && i + 1 < d.Length && d[i + 1] == '>';
    }

    private static int SkipSpace(string d, int i)
    {
        while (i < d.Length && char.IsWhiteSpace(d[i]))
        {
            i++;
        }

        return i;
    }

    /// <summary>The text with the guidebook parser's own escapes applied, as the rich text parser then gets it.</summary>
    private static string Unescape(string text)
    {
        if (text.IndexOf('\\') < 0)
            return text;

        var builder = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c != '\\' || i + 1 >= text.Length)
            {
                builder.Append(c);
                continue;
            }

            var next = text[i + 1];
            switch (next)
            {
                case '<' or '>' or '\\' or '-' or '=' or '"' or ' ':
                    builder.Append(next);
                    break;
                case 'n':
                    builder.Append('\n');
                    break;
                case 't':
                    builder.Append('\t');
                    break;
                default:
                    builder.Append(c);
                    continue;
            }

            i++;
        }

        return builder.ToString();
    }
}
