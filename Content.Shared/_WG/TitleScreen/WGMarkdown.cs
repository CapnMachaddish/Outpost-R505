using System.Linq;
using System.Text;
using Robust.Shared.Utility;

namespace Content.Shared._WG.TitleScreen;

/// <summary>Turns a pull request's GitHub-flavoured Markdown into the game's rich text markup.</summary>
/// <remarks>
/// Covers headings, emphasis, inline and fenced code, links, lists, task boxes, quotes, rules and simple tables;
/// HTML comments and tags are dropped. Anything else shows as plain text.
/// </remarks>
public static class WGMarkdown
{
    /// <summary>Colours the markup uses, so the caller can match its skin.</summary>
    public sealed record Palette(string Link, string Code, string Muted);

    /// <summary>Aphelion's cyan links, gold code and grey asides.</summary>
    public static readonly Palette Default = new("#56d4dc", "#e5c25b", "#9aa3ad");

    /// <summary>The whole description as markup.</summary>
    public static string ToMarkup(string markdown, Palette? palette = null)
    {
        palette ??= Default;
        var output = new StringBuilder();
        var fences = new Fences();
        var blank = true;
        foreach (var raw in Lines(markdown))
        {
            var line = raw.TrimEnd();
            if (fences.Step(line))
                continue;

            if (fences.Open)
            {
                Append(output, $"[mono][color={palette.Code}]{FormattedMessage.EscapeText(line)}[/color][/mono]");
                blank = false;
                continue;
            }

            line = StripTags(line);
            if (line.Trim().Length == 0)
            {
                if (!blank)
                    output.Append('\n');
                blank = true;
                continue;
            }

            Append(output, Block(line, palette));
            blank = false;
        }

        return output.ToString().TrimEnd('\n');
    }

    /// <summary>The text under the named heading, up to the next heading at its level or above; null when empty or absent.</summary>
    /// <remarks>
    /// Any heading level matches, ignoring case and a trailing colon, and a bold line on its own ("**How to test**")
    /// counts as a heading. Lines inside fenced code are never headings, so a "# build" comment in a shell block stays.
    /// </remarks>
    public static string? Section(string markdown, string heading)
    {
        var lines = Lines(markdown).ToList();
        var code = CodeLines(lines);
        for (var i = 0; i < lines.Count; i++)
        {
            if (code[i] || HeadingOf(lines[i]) is not { } found || !SameName(found.Text, heading))
                continue;

            var body = new List<string>();
            for (var j = i + 1; j < lines.Count; j++)
            {
                if (!code[j] && HeadingOf(lines[j]) is { } next && next.Level <= found.Level)
                    break;
                body.Add(lines[j]);
            }

            var text = string.Join("\n", body).Trim();
            return StripTags(text).Trim().Length == 0 ? null : text;
        }

        return null;
    }

    /// <summary>Which lines are fences or inside fenced code.</summary>
    private static bool[] CodeLines(IReadOnlyList<string> lines)
    {
        var code = new bool[lines.Count];
        var fences = new Fences();
        for (var i = 0; i < lines.Count; i++)
            code[i] = fences.Step(lines[i]) || fences.Open;
        return code;
    }

    /// <summary>Follows fenced code blocks line by line: a block closes only on its own fence, as long or longer.</summary>
    private sealed class Fences
    {
        private char _mark;
        private int _length;

        /// <summary>How far in the text of each list item being read starts, outermost first.</summary>
        private readonly List<int> _items = new();

        /// <summary>How far in the block's surroundings start: its list item's text, or 0.</summary>
        private int _base;

        /// <summary>Whether the lines being read are inside a block.</summary>
        public bool Open => _length > 0;

        /// <summary>Whether the line is a fence, opening or closing the block as it does.</summary>
        public bool Step(string line)
        {
            var indent = line.Length - line.TrimStart().Length;
            var trimmed = line.Trim();
            if (!Open && trimmed.Length > 0)
                FollowLists(trimmed, indent);
            if (trimmed.Length < 3 || trimmed[0] is not ('`' or '~'))
                return false;
            var mark = trimmed[0];
            var run = trimmed.TakeWhile(c => c == mark).Count();
            if (run < 3)
                return false;

            if (!Open)
            {
                // A backtick fence's info string can't hold a backtick, or it is inline code instead.
                if (mark == '`' && trimmed[run..].Contains('`'))
                    return false;

                // Four or more spaces in from the text round it, a fence is a line of indented code instead.
                var surroundings = _items.Count > 0 ? _items[^1] : 0;
                if (indent > surroundings + 3)
                    return false;
                _mark = mark;
                _length = run;
                _base = surroundings;
                return true;
            }

            // The same goes for closing one: past three spaces in, it is a line of the code.
            if (mark != _mark || run < _length || trimmed.Length > run || indent > _base + 3)
                return false;
            _length = 0;
            return true;
        }

        /// <summary>Keeps track of which list items a line outside code is in, and of the one it starts.</summary>
        private void FollowLists(string trimmed, int indent)
        {
            while (_items.Count > 0 && indent < _items[^1])
                _items.RemoveAt(_items.Count - 1);

            var surroundings = _items.Count > 0 ? _items[^1] : 0;
            if (indent > surroundings + 3)
                return;

            var marker = 0;
            if (trimmed[0] is '-' or '*' or '+')
            {
                marker = 1;
            }
            else
            {
                while (marker < trimmed.Length && trimmed[marker] is >= '0' and <= '9')
                    marker++;
                marker = marker is > 0 and < 10 && marker < trimmed.Length && trimmed[marker] is '.' or ')' ? marker + 1 : 0;
            }

            if (marker > 0 && marker < trimmed.Length && trimmed[marker] == ' ')
                _items.Add(indent + marker + 1);
        }
    }

    /// <summary>The lines of the text with HTML comments removed, however many lines they span, outside code only.</summary>
    /// <remarks>
    /// A comment marker inside fenced code or a code span is part of an example and stays; dropping everything after
    /// it would lose the rest of the description, a "How to test" section included.
    /// </remarks>
    private static List<string> Lines(string markdown)
    {
        var lines = markdown.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var result = new List<string>(lines.Length);
        var fences = new Fences();
        var inComment = false;
        var clean = new StringBuilder();
        // The backticks of a code span still open from an earlier line of the paragraph, or 0.
        var openSpan = 0;
        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index];
            // A line that ends the paragraph ends any code span left open in it.
            if (EndsParagraph(line) && openSpan > 0)
            {
                result.Add(clean.ToString());
                clean.Clear();
                openSpan = 0;
            }

            if (!inComment && openSpan == 0 && (fences.Step(line) || fences.Open))
            {
                result.Add(line);
                continue;
            }

            // A line break inside a code span is a space, so the span's lines join into one for the later passes.
            if (openSpan > 0)
                clean.Append(' ');
            else
                clean.Clear();
            var at = 0;
            while (at < line.Length)
            {
                if (inComment)
                {
                    var close = line.IndexOf("-->", at, StringComparison.Ordinal);
                    if (close < 0)
                        break;
                    inComment = false;
                    at = close + 3;
                    continue;
                }

                if (openSpan > 0)
                {
                    // Still inside a code span from an earlier line: copy up to its closing run, or the whole line.
                    var closing = FindRun(line, at, openSpan);
                    var stop = closing < 0 ? line.Length : closing + openSpan;
                    clean.Append(line, at, stop - at);
                    at = stop;
                    if (closing >= 0)
                        openSpan = 0;
                    continue;
                }

                if (IsEscape(line, at))
                {
                    // An escaped character, a backtick included, is plain text and opens nothing.
                    clean.Append(line, at, 2);
                    at += 2;
                    continue;
                }

                if (line[at] == '`')
                {
                    // A code span, or an unclosed run of backticks, is copied whole and never read for comments.
                    // One that closes on a later line of the paragraph stays open until it does.
                    var run = BacktickRun(line, at);
                    var skip = CodeSpan(line, at) is { } span ? span.End : at + run;
                    if (skip == at + run && ClosesLater(lines, index + 1, run))
                        openSpan = run;
                    clean.Append(line, at, skip - at);
                    at = skip;
                    continue;
                }

                if (string.CompareOrdinal(line, at, "<!--", 0, 4) == 0)
                {
                    inComment = true;
                    at += 4;
                    continue;
                }

                clean.Append(line[at]);
                at++;
            }

            if (openSpan == 0)
                result.Add(clean.ToString());
        }

        if (openSpan > 0)
            result.Add(clean.ToString());
        return result;
    }

    /// <summary>Whether a backslash at <paramref name="at"/> escapes the character after it, as outside code it does.</summary>
    private static bool IsEscape(string text, int at)
    {
        return text[at] == '\\' && at + 1 < text.Length && !char.IsLetterOrDigit(text[at + 1]);
    }

    /// <summary>Adds a line, starting it on a new line unless the output is empty.</summary>
    private static void Append(StringBuilder output, string line)
    {
        if (output.Length > 0 && output[^1] != '\n')
            output.Append('\n');
        output.Append(line);
    }

    /// <summary>One line outside code as markup: a heading, rule, quote, table row, list item or paragraph.</summary>
    private static string Block(string line, Palette palette)
    {
        if (HeadingOf(line) is { } heading)
            return $"[head={Math.Min(heading.Level, 3)}]{Inline(heading.Text, palette)}[/head]";

        var trimmed = line.TrimStart();
        var indent = new string(' ', (line.Length - trimmed.Length) / 2 * 3);

        if (IsRule(trimmed))
            return $"[color={palette.Muted}]{new string('—', 12)}[/color]";

        if (trimmed.StartsWith('>'))
            return $"{indent}[color={palette.Muted}]| [italic]{Inline(trimmed.TrimStart('>', ' '), palette)}[/italic][/color]";

        if (trimmed.StartsWith('|'))
            return Table(trimmed, palette);

        if (trimmed.Length > 1 && trimmed[0] is '-' or '*' or '+' && trimmed[1] == ' ')
        {
            var item = trimmed[2..];
            var box = "";
            if (item.StartsWith("[ ] ") || item.StartsWith("[x] ") || item.StartsWith("[X] "))
            {
                box = item[1] == ' ' ? "[mono]\\[ ][/mono] " : $"[mono][color={palette.Link}]\\[x][/color][/mono] ";
                item = item[4..];
            }

            return $"{indent}• {box}{Inline(item, palette)}";
        }

        var digits = trimmed.TakeWhile(char.IsDigit).Count();
        if (digits > 0 && digits + 1 < trimmed.Length && trimmed[digits] is '.' or ')' && trimmed[digits + 1] == ' ')
            return $"{indent}{trimmed[..digits]}. {Inline(trimmed[(digits + 2)..], palette)}";

        return Inline(trimmed, palette);
    }

    /// <summary>A table row with its cells split by grey bars, or a rule for the row that only sets alignment.</summary>
    private static string Table(string row, Palette palette)
    {
        var cells = Cells(row);
        // The row under the header, "|---|:--:|", only sets alignment.
        if (cells.All(cell => cell.Length > 0 && cell.All(c => c is '-' or ':' or ' ')))
            return $"[color={palette.Muted}]{new string('—', 12)}[/color]";
        return string.Join($" [color={palette.Muted}]|[/color] ", cells.Select(cell => Inline(cell, palette)));
    }

    /// <summary>A table row's cells, split on unescaped pipes; "\|" is a pipe inside its cell, code spans included.</summary>
    private static List<string> Cells(string row)
    {
        var text = row.Trim();
        if (text.StartsWith('|'))
            text = text[1..];
        if (text.EndsWith('|') && !text.EndsWith("\\|"))
            text = text[..^1];

        var cells = new List<string>();
        var cell = new StringBuilder();
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\\' && i + 1 < text.Length && text[i + 1] == '|')
            {
                cell.Append('|');
                i++;
            }
            else if (text[i] == '|')
            {
                cells.Add(cell.ToString().Trim());
                cell.Clear();
            }
            else
            {
                cell.Append(text[i]);
            }
        }

        cells.Add(cell.ToString().Trim());
        return cells;
    }

    /// <summary>Whether the line is a horizontal rule: three or more of one of -, * or _.</summary>
    private static bool IsRule(string trimmed)
    {
        var marks = trimmed.Replace(" ", "");
        return marks.Length >= 3 && (marks.All(c => c == '-') || marks.All(c => c == '*') || marks.All(c => c == '_'));
    }

    /// <summary>A heading's level, 1 to 6, and its text.</summary>
    private readonly record struct Heading(int Level, string Text);

    /// <summary>The heading the line is, or null when it is not one.</summary>
    private static Heading? HeadingOf(string line)
    {
        var trimmed = line.Trim();
        var level = trimmed.TakeWhile(c => c == '#').Count();
        if (level is > 0 and <= 6 && trimmed.Length > level && trimmed[level] == ' ')
            return new Heading(level, trimmed[level..].Trim().TrimEnd('#').Trim());

        // A paragraph that is nothing but bold text reads as a heading in many templates.
        if (trimmed.Length > 4 && trimmed.StartsWith("**") && trimmed.EndsWith("**") && trimmed.IndexOf("**", 2, StringComparison.Ordinal) == trimmed.Length - 2)
            return new Heading(4, trimmed[2..^2].Trim());

        return null;
    }

    /// <summary>Whether two heading names match, ignoring case and a trailing colon.</summary>
    private static bool SameName(string a, string b)
    {
        static string Norm(string s) => s.Trim().TrimEnd(':').Trim();
        return string.Equals(Norm(a), Norm(b), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The line without HTML tags, keeping code spans whole and autolinks as their address.</summary>
    private static string StripTags(string line)
    {
        var output = new StringBuilder(line.Length);
        var at = 0;
        while (at < line.Length)
        {
            var c = line[at];
            if (IsEscape(line, at))
            {
                // Kept for Inline to unescape; an escaped backtick or bracket opens nothing here.
                output.Append(line, at, 2);
                at += 2;
                continue;
            }

            if (c == '`')
            {
                // A code span is copied as it is, angle brackets and all; Inline escapes it later.
                var skip = CodeSpan(line, at) is { } span ? span.End : at + BacktickRun(line, at);
                output.Append(line, at, skip - at);
                at = skip;
                continue;
            }

            var close = c == '<' ? line.IndexOf('>', at + 1) : -1;
            // Only a tag-shaped run is dropped: "<" then a letter or "/", so "a < b" survives.
            if (close < 0 || !(char.IsLetter(line[at + 1]) || line[at + 1] == '/'))
            {
                output.Append(c);
                at++;
                continue;
            }

            var inner = line[(at + 1)..close];
            if (IsAutolink(inner))
                output.Append(inner);
            else if (inner.StartsWith("br", StringComparison.OrdinalIgnoreCase) && (inner.Length == 2 || !char.IsLetter(inner[2])))
                output.Append(' ');
            at = close + 1;
        }

        return output.ToString();
    }

    /// <summary>Whether the text between angle brackets is a link or e-mail address to show rather than an HTML tag.</summary>
    private static bool IsAutolink(string inner)
    {
        if (inner.Length == 0 || inner.Contains(' '))
            return false;
        return inner.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || inner.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            || inner.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)
            || inner.Contains('@');
    }

    /// <summary>How many backticks run from <paramref name="at"/>.</summary>
    private static int BacktickRun(string text, int at)
    {
        var run = 0;
        while (at + run < text.Length && text[at + run] == '`')
            run++;
        return run;
    }

    /// <summary>Whether a line can't continue a paragraph: a blank line, or the start of a heading, fence, quote, list or rule.</summary>
    /// <remarks>Erring towards ending one only means a stray backtick stays literal.</remarks>
    private static bool EndsParagraph(string line)
    {
        var trimmed = line.TrimStart();
        if (trimmed.Length == 0)
            return true;
        if (line.Length - trimmed.Length > 3)
            return false;

        var first = trimmed[0];
        var second = trimmed.Length > 1 ? trimmed[1] : ' ';
        if (first == '#')
        {
            var hashes = 0;
            while (hashes < trimmed.Length && trimmed[hashes] == '#')
                hashes++;
            return hashes <= 6 && (hashes == trimmed.Length || trimmed[hashes] == ' ');
        }

        if (trimmed.StartsWith("```") || trimmed.StartsWith("~~~") || first == '>')
            return true;
        if (first is '-' or '*' or '+' && second == ' ')
            return true;
        if (first is '-' or '*' or '_' && trimmed.Replace(" ", "").Trim(first).Length == 0 && trimmed.Replace(" ", "").Length >= 3)
            return true;

        var digits = 0;
        while (digits < trimmed.Length && trimmed[digits] is >= '0' and <= '9')
            digits++;
        return digits is > 0 and < 10 && digits + 1 < trimmed.Length
               && trimmed[digits] is '.' or ')' && trimmed[digits + 1] == ' ';
    }

    /// <summary>A code span opening at <paramref name="at"/>, closed by a run of the same number of backticks; null when it isn't closed.</summary>
    private static (int ContentStart, int ContentEnd, int End)? CodeSpan(string text, int at)
    {
        var run = BacktickRun(text, at);
        var close = FindRun(text, at + run, run);
        return close < 0 ? null : (at + run, close, close + run);
    }

    /// <summary>Where a run of exactly <paramref name="run"/> backticks starts at or after <paramref name="from"/>, or -1.</summary>
    private static int FindRun(string text, int from, int run)
    {
        var search = from;
        while (search < text.Length)
        {
            var next = text.IndexOf('`', search);
            if (next < 0)
                return -1;
            var length = BacktickRun(text, next);
            if (length == run)
                return next;
            search = next + length;
        }

        return -1;
    }

    /// <summary>Whether a run of <paramref name="run"/> backticks appears before the paragraph ends, from line <paramref name="start"/>.</summary>
    private static bool ClosesLater(string[] lines, int start, int run)
    {
        for (var i = start; i < lines.Length && !EndsParagraph(lines[i]); i++)
        {
            if (FindRun(lines[i], 0, run) >= 0)
                return true;
        }

        return false;
    }

    /// <summary>Emphasis, code spans and links in one line, with everything else escaped.</summary>
    private static string Inline(string text, Palette palette)
    {
        var output = new StringBuilder(text.Length + 16);
        var open = new List<string>();

        // Opens the tag, or closes it if it is open, keeping the markup nested.
        void Toggle(string tag)
        {
            var index = open.LastIndexOf(tag);
            if (index < 0)
            {
                open.Add(tag);
                output.Append('[').Append(tag).Append(']');
                return;
            }

            // Close down to the tag, then reopen what sat above it, so the markup stays nested.
            for (var k = open.Count - 1; k >= index; k--)
                output.Append("[/").Append(open[k]).Append(']');
            var above = open.GetRange(index + 1, open.Count - index - 1);
            open.RemoveRange(index, open.Count - index);
            foreach (var tag2 in above)
            {
                open.Add(tag2);
                output.Append('[').Append(tag2).Append(']');
            }
        }

        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];

            if (IsEscape(text, i))
            {
                output.Append(FormattedMessage.EscapeText(text[i + 1].ToString()));
                i += 2;
                continue;
            }

            if (c == '`')
            {
                if (CodeSpan(text, i) is { } span)
                {
                    var code = text[span.ContentStart..span.ContentEnd];
                    // As in CommonMark, one space each side lets a span start or end with a backtick.
                    if (code.Length > 2 && code[0] == ' ' && code[^1] == ' ' && code.Trim().Length > 0)
                        code = code[1..^1];
                    output.Append($"[mono][color={palette.Code}]{FormattedMessage.EscapeText(code)}[/color][/mono]");
                    i = span.End;
                    continue;
                }

                var run = BacktickRun(text, i);
                output.Append(text, i, run);
                i += run;
                continue;
            }

            if (c == '!' && i + 1 < text.Length && text[i + 1] == '[' && Link(text, i + 1) is { } image)
            {
                // Pictures can't be shown here; their alt text stands in when there is one.
                output.Append(Inline(image.Label, palette));
                i = image.End;
                continue;
            }

            if (c == '[' && Link(text, i) is { } link)
            {
                output.Append($"[color={palette.Link}]{Inline(link.Label, palette)}[/color]");
                i = link.End;
                continue;
            }

            if ((c == '*' || c == '_') && i + 1 < text.Length && text[i + 1] == c)
            {
                Toggle("bold");
                i += 2;
                continue;
            }

            if (c == '~' && i + 1 < text.Length && text[i + 1] == '~')
            {
                i += 2;
                continue;
            }

            if (c == '*' || c == '_' && WordEdge(text, i))
            {
                Toggle("italic");
                i++;
                continue;
            }

            output.Append(FormattedMessage.EscapeText(c.ToString()));
            i++;
        }

        for (var k = open.Count - 1; k >= 0; k--)
            output.Append("[/").Append(open[k]).Append(']');

        return output.ToString();
    }

    /// <summary>An underscore only marks emphasis at a word's edge, so snake_case names stay intact.</summary>
    private static bool WordEdge(string text, int i)
    {
        var before = i == 0 || !char.IsLetterOrDigit(text[i - 1]);
        var after = i == text.Length - 1 || !char.IsLetterOrDigit(text[i + 1]);
        return before || after;
    }

    /// <summary>A link's label and the index just past its closing bracket.</summary>
    private readonly record struct LinkMatch(string Label, int End);

    /// <summary>"[label](target)" starting at <paramref name="start"/>; the target itself isn't shown.</summary>
    /// <remarks>
    /// The label ends at its outer closing bracket and the target at its outer closing parenthesis: balanced and escaped
    /// ones inside belong to them.
    /// </remarks>
    private static LinkMatch? Link(string text, int start)
    {
        var close = Closing(text, start + 1, '[', ']');
        if (close < 0 || close + 1 >= text.Length || text[close + 1] != '(')
            return null;

        var end = Closing(text, close + 2, '(', ')');
        return end < 0 ? null : new LinkMatch(text[(start + 1)..close], end + 1);
    }

    /// <summary>Where the bracket already open before <paramref name="from"/> closes, or -1.</summary>
    private static int Closing(string text, int from, char opening, char closing)
    {
        var depth = 0;
        for (var i = from; i < text.Length; i++)
        {
            if (text[i] == '\\')
            {
                i++;
            }
            else if (text[i] == opening)
            {
                depth++;
            }
            else if (text[i] == closing && depth-- == 0)
            {
                return i;
            }
        }

        return -1;
    }
}
