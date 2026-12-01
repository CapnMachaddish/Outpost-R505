using System.Text;
using Content.Shared._WG.ChatFormatting;

namespace Content.Shared._WG.ChatInput;

/// <summary>The text after a formatting button was pressed, and the selection to leave in it.</summary>
public readonly record struct WGChatFormatResult(string Text, int SelectionStart, int SelectionEnd);

/// <summary>
/// What the composer's formatting buttons do to its text: they put emphasis delimiters around the selection, take
/// them off again, or start an empty pair at the caret. The result always reads as the selection shows: emphasis
/// inside other emphasis nests whole, and is never cut in two by a delimiter.
/// </summary>
public static class WGChatFormatEdit
{
    public const char Italic = WGChatEmphasis.ItalicDelimiter;
    public const char Bold = WGChatEmphasis.BoldDelimiter;
    public const char Small = WGChatEmphasis.SmallDelimiter;

    private const char Escape = '~';

    /// <summary>
    /// Toggles one kind of emphasis on the selection from <paramref name="start"/> to <paramref name="end"/>. With
    /// nothing selected it starts an empty pair with the caret inside, or removes the empty pair the caret is in.
    /// </summary>
    /// <remarks>
    /// A selection that cuts through an emphasised stretch grows to take all of it. Inside a stretch of the same
    /// emphasis, the selection is taken out of it and the rest keeps it. The one case left alone is a selection
    /// inside another emphasis that is itself inside this one, where taking it off would mean rewriting both.
    /// </remarks>
    public static WGChatFormatResult Toggle(string text, int start, int end, char delimiter)
    {
        start = Math.Clamp(start, 0, text.Length);
        end = Math.Clamp(end, 0, text.Length);
        if (start > end)
            (start, end) = (end, start);

        var caret = start;

        // Spaces around the selection stay outside the emphasis, and a trailing ~ would escape the closing delimiter.
        while (start < end && char.IsWhiteSpace(text[start]))
        {
            start++;
        }

        while (end > start && IsGap(text[end - 1]))
        {
            end--;
        }

        if (start == end)
            return TogglePair(text, caret, delimiter);

        var spans = WGChatEmphasis.Spans(text);
        Grow(spans, ref start, ref end);

        WGEmphasisSpan? around = null;
        foreach (var span in spans)
        {
            if (span.Delimiter != delimiter)
                continue;

            // The selection is the stretch with its delimiters: they come off.
            if (span.Open == start && span.Close == end - 1)
                return new WGChatFormatResult(text.Remove(span.Close, 1).Remove(span.Open, 1), start, end - 2);

            if (span.Open < start && end <= span.Close)
                around = span;
        }

        if (around is not { } outer)
            return Wrap(text, spans, start, end, delimiter);

        foreach (var span in spans)
        {
            if (span.Delimiter != delimiter && span.Open > outer.Open && span.Open < start && end <= span.Close)
                return new WGChatFormatResult(text, start, end);
        }

        return TakeOut(text, outer, start, end);
    }

    /// <summary>Grows the selection until it cuts through no emphasised stretch: each is wholly in it or wholly around it.</summary>
    private static void Grow(List<WGEmphasisSpan> spans, ref int start, ref int end)
    {
        var grew = true;
        while (grew)
        {
            grew = false;
            foreach (var span in spans)
            {
                var disjoint = end <= span.Open || start > span.Close;
                var holds = start <= span.Open && span.Close < end;
                var inside = span.Open < start && end <= span.Close;
                if (disjoint || holds || inside)
                    continue;

                start = Math.Min(start, span.Open);
                end = Math.Max(end, span.Close + 1);
                grew = true;
            }
        }
    }

    /// <summary>Puts the delimiters around the selection. The same emphasis already inside it is absorbed.</summary>
    private static WGChatFormatResult Wrap(string text, List<WGEmphasisSpan> spans, int start, int end, char delimiter)
    {
        var inner = new StringBuilder(end - start + 2);
        for (var i = start; i < end; i++)
        {
            if (IsEndOfSame(spans, i, delimiter))
                continue;

            // A stray one is escaped, so it shows as itself instead of ending the emphasis early.
            if (IsDelimiter(text, i, delimiter))
                inner.Append(Escape);

            inner.Append(text[i]);
        }

        var result = new StringBuilder(text.Length + 4);
        result.Append(text, 0, start);
        result.Append(delimiter);
        result.Append(inner);
        result.Append(delimiter);
        result.Append(text, end, text.Length - end);
        return new WGChatFormatResult(result.ToString(), start + 1, start + 1 + inner.Length);
    }

    /// <summary>
    /// Takes the selection out of the stretch around it: what comes before and after in the stretch keeps the
    /// emphasis, each in its own pair, and the spaces next to the selection go outside them.
    /// </summary>
    private static WGChatFormatResult TakeOut(string text, WGEmphasisSpan outer, int start, int end)
    {
        var beforeEnd = start;
        while (beforeEnd > outer.Open + 1 && IsGap(text[beforeEnd - 1]))
        {
            beforeEnd--;
        }

        var afterStart = end;
        while (afterStart < outer.Close && char.IsWhiteSpace(text[afterStart]))
        {
            afterStart++;
        }

        var result = new StringBuilder(text.Length + 2);
        result.Append(text, 0, outer.Open);
        if (beforeEnd > outer.Open + 1)
        {
            result.Append(outer.Delimiter);
            result.Append(text, outer.Open + 1, beforeEnd - outer.Open - 1);
            result.Append(outer.Delimiter);
        }

        result.Append(text, beforeEnd, start - beforeEnd);
        var selection = result.Length;
        result.Append(text, start, end - start);
        result.Append(text, end, afterStart - end);
        if (afterStart < outer.Close)
        {
            result.Append(outer.Delimiter);
            result.Append(text, afterStart, outer.Close - afterStart);
            result.Append(outer.Delimiter);
        }

        result.Append(text, outer.Close + 1, text.Length - outer.Close - 1);
        return new WGChatFormatResult(result.ToString(), selection, selection + end - start);
    }

    private static WGChatFormatResult TogglePair(string text, int caret, char delimiter)
    {
        if (IsDelimiter(text, caret - 1, delimiter) && IsDelimiter(text, caret, delimiter))
            return new WGChatFormatResult(text.Remove(caret - 1, 2), caret - 1, caret - 1);

        return new WGChatFormatResult(text.Insert(caret, new string(delimiter, 2)), caret + 1, caret + 1);
    }

    /// <summary>Whether <paramref name="index"/> is either delimiter of a stretch of this emphasis.</summary>
    private static bool IsEndOfSame(List<WGEmphasisSpan> spans, int index, char delimiter)
    {
        foreach (var span in spans)
        {
            if (span.Delimiter == delimiter && (span.Open == index || span.Close == index))
                return true;
        }

        return false;
    }

    /// <summary>A space, or a ~ that would escape a delimiter put after it.</summary>
    private static bool IsGap(char character)
    {
        return char.IsWhiteSpace(character) || character == Escape;
    }

    /// <summary>Whether the character at <paramref name="index"/> is the delimiter and not an escaped, literal one.</summary>
    private static bool IsDelimiter(string text, int index, char delimiter)
    {
        return index >= 0
               && index < text.Length
               && text[index] == delimiter
               && (index == 0 || text[index - 1] != Escape);
    }
}
