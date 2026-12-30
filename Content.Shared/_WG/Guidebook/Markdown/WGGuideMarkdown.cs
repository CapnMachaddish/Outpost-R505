using System.Text;
using Robust.Shared.Utility;

namespace Content.Shared._WG.Guidebook.Markdown;

/// <summary>
/// Turns a guide Markdown page into the document markup the guidebook parser reads. A port of <c>to_document</c> in
/// <c>Tools/_WG/Guidebook/pages_md.py</c>, checked against its vectors; the format is in
/// <c>Docs/_WG/Guidebook/page-format.md</c>.
/// </summary>
public static class WGGuideMarkdown
{
    private const string Escapes = "*`(!";
    private const string LabelStop = "[]\"\\";
    private const string PathStop = " \t()\"\\[]<>";
    private const string RunStop = "\\`![*";
    private const string DocumentTag = "<Document";

    private static readonly string[] CalloutMarks = { "> [!TIP]", "> [!WARNING]", "> [!NOTE]" };
    private static readonly string[] CalloutKinds = { "tip", "warning", "note" };
    private static readonly string[] OpenTags = { "", "[italic]", "[bold]", "[bolditalic]" };
    private static readonly string[] CloseTags = { "", "[/italic]", "[/bold]", "[/bolditalic]" };

    private enum State
    {
        Normal,
        Comment,
        Tag,
        TagQuote,
    }

    /// <summary>Output text: a copy of <c>Start</c> to <c>End</c> of the source, or <c>Text</c> when set.</summary>
    private struct Piece
    {
        public int Start;
        public int End;
        public string? Text;
    }

    private struct Star
    {
        public int Piece;
        public int Count;
        public bool Open;
        public bool Close;
    }

    /// <summary>Lists reused across the runs of one page.</summary>
    private sealed class Scratch
    {
        public readonly List<Piece> Pieces = new();
        public readonly List<Star> Stars = new();
        public readonly List<int> Stack = new();
    }

    /// <summary>Whether a page path names a Markdown page (<c>.md</c>) rather than old document markup.</summary>
    public static bool IsMarkdownPath(ResPath path)
    {
        return string.Equals(path.Extension, "md", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A guide Markdown page as document markup, with LF line endings and no BOM.</summary>
    public static string ToDocument(string markdown)
    {
        var text = Normalize(markdown);
        var sb = new StringBuilder(text.Length + text.Length / 8 + 32);
        var scratch = new Scratch();

        if (IsWrapped(text))
        {
            ConvertBody(text, 0, sb, scratch);
            return sb.ToString();
        }

        var p = HoistEnd(text);
        int headLength, bodyStart;
        if (p == 0)
        {
            headLength = 0;
            bodyStart = 0;
        }
        else if (p < text.Length && text[p] == '\n')
        {
            headLength = p;
            bodyStart = p + 1;
        }
        else
        {
            headLength = p - 1;
            bodyStart = p;
        }

        sb.Append(text, 0, headLength);
        sb.Append("<Document>\n");
        ConvertBody(text, bodyStart, sb, scratch);
        var closed = bodyStart >= text.Length || text[^1] == '\n';
        sb.Append(closed ? "</Document>\n" : "\n</Document>");
        return sb.ToString();
    }

    private static string Normalize(string text)
    {
        if (text.Length > 0 && text[0] == '\uFEFF')
            text = text.Substring(1);

        return text.Contains('\r') ? text.Replace("\r\n", "\n") : text;
    }

    private static bool IsWs(char c)
    {
        return c == ' ' || c == '\t';
    }

    private static bool IsAlpha(char c)
    {
        return c is >= 'A' and <= 'Z' or >= 'a' and <= 'z';
    }

    private static bool IsDigit(char c)
    {
        return c is >= '0' and <= '9';
    }

    private static bool IsTargetChar(char c)
    {
        return IsAlpha(c) || IsDigit(c) || c is '_' or '.' or '-' or '#' or ':';
    }

    private static bool StartsAt(string s, int i, string value)
    {
        return i + value.Length <= s.Length && string.CompareOrdinal(s, i, value, 0, value.Length) == 0;
    }

    private static int SkipWs(string s, int i, int n)
    {
        while (i < n && IsWs(s[i]))
        {
            i++;
        }

        return i;
    }

    private static int LineEnd(string text, int start)
    {
        var end = text.IndexOf('\n', start);
        return end < 0 ? text.Length : end;
    }

    /// <summary>Whether a <c>&lt;Document&gt;</c> tag sits outside comments anywhere in the page.</summary>
    private static bool IsWrapped(string text)
    {
        var state = State.Normal;
        var start = 0;
        while (start <= text.Length)
        {
            var end = LineEnd(text, start);
            if (ScanLine(text, start, end, ref state, null, null))
                return true;

            start = end + 1;
        }

        return false;
    }

    /// <summary>The index just past the last of the comment-only lines at the top of the page, or 0.</summary>
    private static int HoistEnd(string text)
    {
        var end = 0;
        var pos = 0;
        var n = text.Length;
        while (pos < n)
        {
            var k = SkipWs(text, pos, n);
            if (!StartsAt(text, k, "<!--"))
                break;

            while (StartsAt(text, k, "<!--"))
            {
                var e = text.IndexOf("-->", k + 4, StringComparison.Ordinal);
                if (e < 0)
                    return end;

                k = SkipWs(text, e + 3, n);
            }

            if (k >= n || text[k] != '\n')
                break;

            end = pos = k + 1;
        }

        return end;
    }

    private static void ConvertBody(string text, int start, StringBuilder sb, Scratch scratch)
    {
        var state = State.Normal;
        string? callout = null;
        var first = true;
        var lineStart = start;
        while (lineStart <= text.Length)
        {
            var lineEnd = LineEnd(text, lineStart);
            var next = lineEnd + 1;

            if (callout != null)
            {
                var prefix = lineStart + callout.Length;
                if (prefix < lineEnd && text[prefix] == '>' && StartsAt(text, lineStart, callout))
                {
                    NewLine(sb, ref first);
                    var content = prefix + 1;
                    if (content < lineEnd)
                    {
                        if (text[content] == ' ')
                            content++;

                        sb.Append(callout);
                        sb.Append("  ");
                        ScanLine(text, content, lineEnd, ref state, sb, scratch);
                    }

                    lineStart = next;
                    continue;
                }

                NewLine(sb, ref first);
                sb.Append(callout);
                sb.Append("</Callout>");
                callout = null;
            }

            NewLine(sb, ref first);
            if (state == State.Normal && TryCallout(text, lineStart, lineEnd, out var indent, out var kind))
            {
                callout = indent;
                sb.Append(indent);
                sb.Append("<Callout Kind=\"");
                sb.Append(kind);
                sb.Append("\">");
                lineStart = next;
                continue;
            }

            ScanLine(text, lineStart, lineEnd, ref state, sb, scratch);
            lineStart = next;
        }

        if (callout == null)
            return;

        NewLine(sb, ref first);
        sb.Append(callout);
        sb.Append("</Callout>");
    }

    private static void NewLine(StringBuilder sb, ref bool first)
    {
        if (!first)
            sb.Append('\n');

        first = false;
    }

    private static bool TryCallout(string text, int start, int end, out string indent, out string kind)
    {
        indent = string.Empty;
        kind = string.Empty;
        var k = SkipWs(text, start, end);
        for (var i = 0; i < CalloutMarks.Length; i++)
        {
            var mark = CalloutMarks[i];
            if (end - k != mark.Length || !StartsAt(text, k, mark))
                continue;

            indent = text.Substring(start, k - start);
            kind = CalloutKinds[i];
            return true;
        }

        return false;
    }

    /// <summary>
    /// Walks one line from <paramref name="i"/> to <paramref name="n"/>: comments and component tags are copied,
    /// text runs converted. With no builder it only looks for a <c>&lt;Document&gt;</c> tag and returns whether it saw one.
    /// </summary>
    private static bool ScanLine(string s, int i, int n, ref State state, StringBuilder? sb, Scratch? scratch)
    {
        while (i < n)
        {
            if (state == State.Comment)
            {
                var e = s.IndexOf("-->", i, n - i, StringComparison.Ordinal);
                if (e < 0)
                {
                    sb?.Append(s, i, n - i);
                    return false;
                }

                sb?.Append(s, i, e + 3 - i);
                i = e + 3;
                state = State.Normal;
                continue;
            }

            if (state is State.Tag or State.TagQuote)
            {
                var e = TagEnd(s, i, n, state == State.TagQuote, out var quoted);
                if (sb == null && IsDocumentTag(s, i, e < 0 ? n : e))
                    return true;

                if (e < 0)
                {
                    sb?.Append(s, i, n - i);
                    state = quoted ? State.TagQuote : State.Tag;
                    return false;
                }

                sb?.Append(s, i, e - i);
                i = e;
                state = State.Normal;
                continue;
            }

            var j = i;
            while (j < n && s[j] != '<')
            {
                j += s[j] == '\\' ? 2 : 1;
            }

            if (j > n)
                j = n;

            if (j > i && sb != null)
                ConvertRun(s, i, j, sb, scratch!);

            if (j >= n)
                break;

            if (StartsAt(s, j, "<!--") && j + 4 <= n)
            {
                var e = s.IndexOf("-->", j + 4, n - j - 4, StringComparison.Ordinal);
                if (e < 0)
                {
                    sb?.Append(s, j, n - j);
                    state = State.Comment;
                    return false;
                }

                sb?.Append(s, j, e + 3 - j);
                i = e + 3;
            }
            else
            {
                var e = TagEnd(s, j + 1, n, false, out var quoted);
                if (sb == null && IsDocumentTag(s, j, e < 0 ? n : e))
                    return true;

                if (e < 0)
                {
                    sb?.Append(s, j, n - j);
                    state = quoted ? State.TagQuote : State.Tag;
                    return false;
                }

                sb?.Append(s, j, e - j);
                i = e;
            }
        }

        return false;
    }

    private static bool IsDocumentTag(string s, int start, int end)
    {
        if (end - start < DocumentTag.Length || !StartsAt(s, start, DocumentTag))
            return false;

        return end - start == DocumentTag.Length || s[start + DocumentTag.Length] is '>' or ' ' or '\t';
    }

    /// <summary>The index after a component tag's closing <c>&gt;</c>, or -1 if the line ends first.</summary>
    private static int TagEnd(string s, int i, int n, bool quoted, out bool stillQuoted)
    {
        while (i < n)
        {
            var c = s[i];
            if (quoted)
            {
                if (c == '\\' && i + 1 < n)
                {
                    i += 2;
                    continue;
                }

                if (c == '"')
                    quoted = false;
            }
            else if (c == '"')
            {
                quoted = true;
            }
            else if (c == '>')
            {
                stillQuoted = false;
                return i + 1;
            }

            i++;
        }

        stillQuoted = quoted;
        return -1;
    }

    /// <summary>One text run from Markdown to document markup.</summary>
    private static void ConvertRun(string s, int start, int end, StringBuilder sb, Scratch scratch)
    {
        var h = SkipWs(s, start, end);
        if (h < end && s[h] == '#')
        {
            sb.Append(s, start, end - start);
            return;
        }

        var pieces = scratch.Pieces;
        var stars = scratch.Stars;
        pieces.Clear();
        stars.Clear();

        var i = start;
        while (i < end)
        {
            var c = s[i];
            switch (c)
            {
                case '\\':
                    if (i + 1 < end)
                    {
                        Copy(pieces, Escapes.IndexOf(s[i + 1]) >= 0 ? i + 1 : i, i + 2);
                        i += 2;
                    }
                    else
                    {
                        Copy(pieces, i, i + 1);
                        i++;
                    }

                    break;
                case '`':
                {
                    var j = s.IndexOf('`', i + 1, end - i - 1);
                    if (j > i + 1)
                    {
                        Add(pieces, "[mono]");
                        Copy(pieces, i + 1, j);
                        Add(pieces, "[/mono]");
                        i = j + 1;
                    }
                    else
                    {
                        Copy(pieces, i, i + 1);
                        i++;
                    }

                    break;
                }
                case '!':
                    if (MatchImage(s, i, end, out var captionEnd, out var pathEnd))
                    {
                        Add(pieces, "<GuideImage Path=\"");
                        Copy(pieces, captionEnd + 2, pathEnd);
                        if (captionEnd > i + 2)
                        {
                            Add(pieces, "\" Caption=\"");
                            Copy(pieces, i + 2, captionEnd);
                        }

                        Add(pieces, "\"/>");
                        i = pathEnd + 1;
                    }
                    else
                    {
                        Copy(pieces, i, i + 1);
                        i++;
                    }

                    break;
                case '[':
                {
                    if (MatchLink(s, i, end, out var labelEnd, out var targetStart, out var targetEnd, out var lore))
                    {
                        Add(pieces, lore ? "[lorelink=\"" : "[textlink=\"");
                        Copy(pieces, i + 1, labelEnd);
                        Add(pieces, "\" link=\"");
                        Copy(pieces, lore ? targetStart + 5 : targetStart, targetEnd);
                        Add(pieces, "\"]");
                        i = targetEnd + 1;
                        break;
                    }

                    var tagEnd = MatchTag(s, i, end);
                    if (tagEnd > 0)
                    {
                        Copy(pieces, i, tagEnd);
                        i = tagEnd;
                    }
                    else
                    {
                        Copy(pieces, i, i + 1);
                        i++;
                    }

                    break;
                }
                case '*':
                {
                    var j = i;
                    while (j < end && s[j] == '*')
                    {
                        j++;
                    }

                    if (j - i <= 3)
                    {
                        stars.Add(new Star
                        {
                            Piece = pieces.Count,
                            Count = j - i,
                            Open = j < end && !IsWs(s[j]),
                            Close = i > start && !IsWs(s[i - 1]),
                        });
                    }

                    Copy(pieces, i, j);
                    i = j;
                    break;
                }
                default:
                {
                    var j = i + 1;
                    while (j < end && RunStop.IndexOf(s[j]) < 0)
                    {
                        j++;
                    }

                    Copy(pieces, i, j);
                    i = j;
                    break;
                }
            }
        }

        PairStars(scratch);

        foreach (var piece in pieces)
        {
            if (piece.Text != null)
                sb.Append(piece.Text);
            else
                sb.Append(s, piece.Start, piece.End - piece.Start);
        }
    }

    /// <summary>
    /// Pairs star runs: a run that can close takes the nearest open run of the same length (runs opened after it stay
    /// stars); otherwise a run that can open waits for one. Unpaired runs stay stars.
    /// </summary>
    private static void PairStars(Scratch scratch)
    {
        var pieces = scratch.Pieces;
        var stars = scratch.Stars;
        var stack = scratch.Stack;
        stack.Clear();
        for (var k = 0; k < stars.Count; k++)
        {
            var star = stars[k];
            if (star.Close)
            {
                var found = -1;
                for (var t = stack.Count - 1; t >= 0; t--)
                {
                    if (stars[stack[t]].Count != star.Count)
                        continue;

                    found = t;
                    break;
                }

                if (found >= 0)
                {
                    SetText(pieces, stars[stack[found]].Piece, OpenTags[star.Count]);
                    SetText(pieces, star.Piece, CloseTags[star.Count]);
                    stack.RemoveRange(found, stack.Count - found);
                    continue;
                }
            }

            if (star.Open)
                stack.Add(k);
        }
    }

    private static void Copy(List<Piece> pieces, int start, int end)
    {
        pieces.Add(new Piece { Start = start, End = end });
    }

    private static void Add(List<Piece> pieces, string text)
    {
        pieces.Add(new Piece { Text = text });
    }

    private static void SetText(List<Piece> pieces, int index, string text)
    {
        var piece = pieces[index];
        piece.Text = text;
        pieces[index] = piece;
    }

    /// <summary>A <c>[label](target)</c> link at <paramref name="i"/>; the label runs from i + 1 to labelEnd.</summary>
    private static bool MatchLink(string s, int i, int n, out int labelEnd, out int targetStart, out int targetEnd,
        out bool lore)
    {
        targetStart = targetEnd = 0;
        lore = false;
        var j = i + 1;
        while (j < n && LabelStop.IndexOf(s[j]) < 0)
        {
            j++;
        }

        labelEnd = j;
        if (j == i + 1 || j + 1 >= n || s[j] != ']' || s[j + 1] != '(')
            return false;

        // A label that reads like a closing tag or a tag parameter is not a link: [/color](...) and [color=red](...).
        if (s[i + 1] == '/' || s.IndexOf('=', i + 1, j - i - 1) >= 0)
            return false;

        var k = j + 2;
        while (k < n && IsTargetChar(s[k]))
        {
            k++;
        }

        if (k == j + 2 || k >= n || s[k] != ')')
            return false;

        targetStart = j + 2;
        targetEnd = k;
        if (StartsAt(s, targetStart, "lore:") && targetStart + 5 <= targetEnd)
        {
            if (targetEnd - targetStart == 5)
                return false;

            lore = true;
        }

        return true;
    }

    /// <summary>
    /// A <c>![caption](/path)</c> image at <paramref name="i"/>: the caption runs from i + 2 to captionEnd, the path from
    /// captionEnd + 2 to pathEnd, and the closing parenthesis sits at pathEnd.
    /// </summary>
    private static bool MatchImage(string s, int i, int n, out int captionEnd, out int pathEnd)
    {
        captionEnd = pathEnd = 0;
        if (i + 1 >= n || s[i + 1] != '[')
            return false;

        var j = i + 2;
        while (j < n && LabelStop.IndexOf(s[j]) < 0)
        {
            j++;
        }

        if (j + 2 >= n || s[j] != ']' || s[j + 1] != '(' || s[j + 2] != '/')
            return false;

        var k = j + 2;
        while (k < n && PathStop.IndexOf(s[k]) < 0)
        {
            k++;
        }

        if (k >= n || s[k] != ')')
            return false;

        captionEnd = j;
        pathEnd = k;
        return true;
    }

    /// <summary>The end of the bracket tag starting at <paramref name="i"/> (a <c>[</c>), or -1. ASCII names only.</summary>
    private static int MatchTag(string s, int i, int n)
    {
        var j = i + 1;
        if (j < n && s[j] == '/')
        {
            j = SkipWs(s, j + 1, n);
            var k = IdentEnd(s, j, n);
            if (k == j)
                return -1;

            j = SkipWs(s, k, n);
            return j < n && s[j] == ']' ? j + 1 : -1;
        }

        var first = true;
        while (true)
        {
            j = SkipWs(s, j, n);
            var k = IdentEnd(s, j, n);
            if (k == j)
            {
                if (first)
                    return -1;

                break;
            }

            first = false;
            j = SkipWs(s, k, n);
            if (j < n && s[j] == '=')
            {
                j = ParamEnd(s, SkipWs(s, j + 1, n), n);
                if (j < 0)
                    return -1;
            }
        }

        if (j < n && s[j] == '/')
            j = SkipWs(s, j + 1, n);

        return j < n && s[j] == ']' ? j + 1 : -1;
    }

    private static int IdentEnd(string s, int i, int n)
    {
        if (i >= n || !IsAlpha(s[i]))
            return i;

        i++;
        while (i < n && (IsAlpha(s[i]) || IsDigit(s[i])))
        {
            i++;
        }

        return i;
    }

    /// <summary>The end of a tag parameter value: a quoted string, a colour name or hex, or a whole number; -1 if none.</summary>
    private static int ParamEnd(string s, int i, int n)
    {
        if (i < n && s[i] == '"')
        {
            i++;
            while (i < n)
            {
                if (s[i] == '\\' && i + 1 < n)
                {
                    i += 2;
                    continue;
                }

                if (s[i] == '"')
                    return i + 1;

                i++;
            }

            return -1;
        }

        if (i < n && (s[i] == '#' || IsAlpha(s[i])))
        {
            i++;
            while (i < n && (s[i] == '#' || IsAlpha(s[i]) || IsDigit(s[i])))
            {
                i++;
            }

            return i;
        }

        var j = i < n && s[i] is '+' or '-' ? i + 1 : i;
        var k = j;
        while (k < n && IsDigit(s[k]))
        {
            k++;
        }

        return k > j ? k : -1;
    }
}
