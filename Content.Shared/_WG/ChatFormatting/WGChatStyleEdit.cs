using System.Linq;
using System.Text;
using Content.Shared._WG.ChatInput;

namespace Content.Shared._WG.ChatFormatting;

/// <summary>
/// What the composer's colour and effect buttons do to its text: they put a style tag around the selection, change the
/// one already there, or take it off. Colours replace colours and motions replace motions; the other kind is left alone.
/// </summary>
public static class WGChatStyleEdit
{
    /// <summary>A pair of tags around the selection: where the open tag starts, and where the close tag ends.</summary>
    private readonly record struct Around(int Start, int OpenEnd, int CloseStart, int End);

    /// <summary>A tag left open before the selection: its name, the tag as typed, and where it is.</summary>
    private readonly record struct Opened(string Name, string Tag, int Start, int End);

    /// <summary>
    /// Puts the tag <paramref name="name"/> around the selection, with <paramref name="value"/> after an equals sign if
    /// it has one. The same tag already there comes off instead, and another of its kind is changed to it. With nothing
    /// selected it adds a pair to type between.
    /// </summary>
    public static WGChatFormatResult Toggle(string text, int start, int end, string name, string? value = null)
    {
        Trim(text, ref start, ref end);
        var open = value == null ? $"[{name}]" : $"[{name}={value}]";
        var colors = WGChatStyle.Colors(name);
        if (FindAround(text, ref start, ref end, colors) is not { } around)
        {
            // Part of a longer stretch that has this very tag, with no other of its kind inside: it comes off that part.
            return start < end
                   && OpenAt(text, start, colors) is { Count: > 0 } outer && outer[^1].Tag == open
                   && TakeOut(text, start, end, colors).Inner.Length == end - start
                ? Remove(text, start, end, colors)
                : Wrap(text, start, end, name, open);
        }

        var same = text.Substring(around.Start, around.OpenEnd - around.Start) == open;
        return Replace(text, around, start, end, same ? string.Empty : open, same ? string.Empty : $"[/{name}]");
    }

    /// <summary>
    /// Takes the colour, or the motion, off the selection. A stretch that reaches past it is closed before it and opened
    /// again after it, so the words outside keep theirs; a gradient starts over there.
    /// </summary>
    public static WGChatFormatResult Remove(string text, int start, int end, bool colors)
    {
        Trim(text, ref start, ref end);
        if (FindAround(text, ref start, ref end, colors) is { } around)
            return Replace(text, around, start, end, string.Empty, string.Empty);

        if (start == end)
            return new WGChatFormatResult(text, start, end);

        var (closed, inner, after) = TakeOut(text, start, end, colors);
        var outer = OpenAt(text, start, colors);
        var before = new StringBuilder();
        var from = start;
        for (var level = outer.Count - 1; level >= 0; level--)
        {
            // One opened right before the selection has nothing left in it, so it goes instead of closing.
            if (before.Length == 0 && outer[level].End == from)
                from = outer[level].Start;
            else
                before.Append($"[/{outer[level].Name}]");
        }

        foreach (var name in closed)
        {
            var match = outer.FindLastIndex(opened => opened.Name == name);
            if (match >= 0)
                outer.RemoveAt(match);
        }

        // In the same way, one that closes right after the selection isn't opened again.
        var to = end;
        while (after.Length == 0 && outer.Count > 0 && CloseStartingAt(text, to, outer[^1].Name) is { } closeEnd)
        {
            to = closeEnd;
            outer.RemoveAt(outer.Count - 1);
        }

        if (to < text.Length)
            after = string.Concat(outer.Select(opened => opened.Tag)) + after;

        return Join(text, from, to, before.ToString(), inner, after);
    }

    /// <summary>The tags of this kind still open at <paramref name="at"/>, the innermost last.</summary>
    private static List<Opened> OpenAt(string text, int at, bool colors)
    {
        var open = new List<Opened>();
        for (var i = 0; i < at;)
        {
            if (!ReadTag(text, i, out var name, out var closes, out var tagEnd))
            {
                i++;
                continue;
            }

            if (WGChatStyle.Colors(name) == colors)
            {
                if (!closes)
                    open.Add(new Opened(name, text.Substring(i, tagEnd - i), i, tagEnd));
                else if (open.FindLastIndex(opened => opened.Name == name) is >= 0 and var match)
                    open.RemoveAt(match);
            }

            i = tagEnd;
        }

        return open;
    }

    /// <summary>
    /// Reads the style tag at <paramref name="start"/> as the parser does: one a backslash escapes is text, and isn't
    /// matched, changed or taken off.
    /// </summary>
    private static bool ReadTag(string text, int start, out string name, out bool closes, out int end)
    {
        if (AfterEscape(text, start))
        {
            (name, closes, end) = (string.Empty, false, start);
            return false;
        }

        return WGChatStyle.TryReadTag(text, start, out name, out closes, out end);
    }

    /// <summary>Whether a backslash right before <paramref name="at"/> would escape a tag put there.</summary>
    private static bool AfterEscape(string text, int at)
    {
        var slashes = 0;
        for (var i = at - 1; i >= 0 && text[i] == '\\'; i--)
        {
            slashes++;
        }

        return slashes % 2 == 1;
    }

    /// <summary>Moves an end of the selection that falls inside a tag to the edge of that tag, so no tag is cut in two.</summary>
    private static int OutsideTag(string text, int at, bool toStart)
    {
        var open = at > 0 ? text.LastIndexOf('[', at - 1) : -1;
        if (open < 0 || !ReadTag(text, open, out _, out _, out var end) || end <= at)
            return at;

        return toStart ? open : end;
    }

    /// <summary>
    /// Puts the selection in order and leaves the spaces at its ends out. An end right after a backslash moves before it,
    /// since a tag put there would be escaped.
    /// </summary>
    private static void Trim(string text, ref int start, ref int end)
    {
        start = Math.Clamp(start, 0, text.Length);
        end = Math.Clamp(end, 0, text.Length);
        if (start > end)
            (start, end) = (end, start);

        start = OutsideTag(text, start, toStart: true);
        end = OutsideTag(text, end, toStart: false);
        var caret = start;
        while (start < end && char.IsWhiteSpace(text[start]))
        {
            start++;
        }

        while (end > start && (char.IsWhiteSpace(text[end - 1]) || AfterEscape(text, end)))
        {
            end--;
        }

        var empty = start == end;
        if (empty)
            start = caret;

        if (AfterEscape(text, start))
            start--;

        if (empty)
            end = start;
    }

    /// <summary>
    /// The pair of this kind that holds exactly the selection, whether the selection has the tags in it or not and with
    /// any other style tags between. The selection is moved inside every pair passed on the way in.
    /// </summary>
    private static Around? FindAround(string text, ref int start, ref int end, bool colors)
    {
        while (start < end
               && ReadTag(text, start, out var opens, out var closes, out var openEnd) && !closes
               && CloseEndingAt(text, end, opens) is { } closeStart && closeStart >= openEnd
               && Balanced(text, openEnd, closeStart))
        {
            start = openEnd;
            end = closeStart;
        }

        int outerStart = start, outerEnd = end;
        // The pair has to hold the selection whole: [color=red]a[/color] [color=blue]b[/color] selected from a to b isn't one.
        while (OpenEndingAt(text, outerStart) is { } open
               && CloseStartingAt(text, outerEnd, open.Name) is { } closeEnd
               && Balanced(text, outerStart, outerEnd))
        {
            if (WGChatStyle.Colors(open.Name) == colors)
                return new Around(open.Start, outerStart, outerEnd, closeEnd);

            outerStart = open.Start;
            outerEnd = closeEnd;
        }

        return null;
    }

    /// <summary>Whether every style tag between the two opens and closes there.</summary>
    private static bool Balanced(string text, int start, int end)
    {
        var open = new List<string>();
        for (var i = start; i < end;)
        {
            if (!ReadTag(text, i, out var name, out var closes, out var tagEnd))
            {
                i++;
                continue;
            }

            i = tagEnd;
            if (!closes)
                open.Add(name);
            else if (!open.Remove(name))
                return false;
        }

        return open.Count == 0;
    }

    private static (int Start, string Name)? OpenEndingAt(string text, int end)
    {
        var start = end > 0 && text[end - 1] == ']' ? text.LastIndexOf('[', end - 1) : -1;
        return start >= 0 && ReadTag(text, start, out var name, out var closes, out var tagEnd) && !closes && tagEnd == end
            ? (start, name)
            : null;
    }

    private static int? CloseStartingAt(string text, int start, string name)
    {
        return ReadTag(text, start, out var closed, out var closes, out var end) && closes && closed == name
            ? end
            : null;
    }

    private static int? CloseEndingAt(string text, int end, string name)
    {
        var start = end > 0 && text[end - 1] == ']' ? text.LastIndexOf('[', end - 1) : -1;
        return start >= 0 && CloseStartingAt(text, start, name) == end ? start : null;
    }

    private static WGChatFormatResult Replace(string text, Around around, int start, int end, string open, string close)
    {
        var result = new StringBuilder(text.Length + open.Length + close.Length);
        result.Append(text, 0, around.Start);
        result.Append(open);
        result.Append(text, around.OpenEnd, around.CloseStart - around.OpenEnd);
        result.Append(close);
        result.Append(text, around.End, text.Length - around.End);

        var moved = around.Start + open.Length - around.OpenEnd;
        return new WGChatFormatResult(result.ToString(), start + moved, end + moved);
    }

    private static WGChatFormatResult Wrap(string text, int start, int end, string name, string open)
    {
        var (closed, inner, after) = TakeOut(text, start, end, WGChatStyle.Colors(name));
        var before = string.Concat(closed.Select(other => $"[/{other}]"));
        return Join(text, start, end, before + open, inner, $"[/{name}]" + after);
    }

    /// <summary>
    /// The selection without the tags of this kind in it: the names of those that only end in it, to close before it, and
    /// the tags that only start in it, to open again after it, so what lies outside keeps its style.
    /// </summary>
    private static (List<string> Closed, string Inner, string After) TakeOut(string text, int start, int end, bool colors)
    {
        var closed = new List<string>();
        var inner = new StringBuilder(end - start);
        var open = new List<(string Name, string Tag)>();
        for (var i = start; i < end;)
        {
            if (!ReadTag(text, i, out var name, out var closes, out var tagEnd)
                || tagEnd > end
                || WGChatStyle.Colors(name) != colors)
            {
                inner.Append(text[i]);
                i++;
                continue;
            }

            var tag = text.Substring(i, tagEnd - i);
            i = tagEnd;
            if (!closes)
            {
                open.Add((name, tag));
                continue;
            }

            var match = open.FindLastIndex(opened => opened.Name == name);
            if (match >= 0)
                open.RemoveAt(match);
            else
                closed.Add(name);
        }

        var after = new StringBuilder();
        foreach (var (_, tag) in open)
        {
            after.Append(tag);
        }

        return (closed, inner.ToString(), after.ToString());
    }

    private static WGChatFormatResult Join(string text, int start, int end, string before, string inner, string after)
    {
        var result = new StringBuilder(text.Length + before.Length + after.Length);
        result.Append(text, 0, start);
        result.Append(before);
        var selection = result.Length;
        result.Append(inner);
        result.Append(after);
        result.Append(text, end, text.Length - end);
        return new WGChatFormatResult(result.ToString(), selection, selection + inner.Length);
    }
}
