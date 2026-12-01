using System.Text;

namespace Content.Shared._WG.ChatInput;

/// <summary>The text after a formatting button was pressed, and the selection to leave in it.</summary>
public readonly record struct WGChatFormatResult(string Text, int SelectionStart, int SelectionEnd);

/// <summary>
/// What the composer's formatting buttons do to its text: they put emphasis delimiters around the selection, take
/// them off again, or start an empty pair at the caret.
/// </summary>
public static class WGChatFormatEdit
{
    public const char Italic = '|';
    public const char Bold = '+';
    public const char Small = '^';

    private const char Escape = '~';

    /// <summary>
    /// Toggles one kind of emphasis on the selection from <paramref name="start"/> to <paramref name="end"/>. With
    /// nothing selected it starts an empty pair with the caret inside, or removes the empty pair the caret is in.
    /// </summary>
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

        while (end > start && (char.IsWhiteSpace(text[end - 1]) || text[end - 1] == Escape))
        {
            end--;
        }

        if (start == end)
            return TogglePair(text, caret, delimiter);

        // Already emphasised, with the delimiters just outside the selection or just inside it.
        if (IsDelimiter(text, start - 1, delimiter) && IsDelimiter(text, end, delimiter))
            return new WGChatFormatResult(text.Remove(end, 1).Remove(start - 1, 1), start - 1, end - 1);

        if (end - start >= 2 && IsDelimiter(text, start, delimiter) && IsDelimiter(text, end - 1, delimiter))
            return new WGChatFormatResult(text.Remove(end - 1, 1).Remove(start, 1), start, end - 2);

        var inner = EscapeDelimiter(text.Substring(start, end - start), delimiter);
        var result = new StringBuilder(text.Length + inner.Length - (end - start) + 2);
        result.Append(text, 0, start);
        result.Append(delimiter);
        result.Append(inner);
        result.Append(delimiter);
        result.Append(text, end, text.Length - end);
        return new WGChatFormatResult(result.ToString(), start + 1, start + 1 + inner.Length);
    }

    private static WGChatFormatResult TogglePair(string text, int caret, char delimiter)
    {
        if (IsDelimiter(text, caret - 1, delimiter) && IsDelimiter(text, caret, delimiter))
            return new WGChatFormatResult(text.Remove(caret - 1, 2), caret - 1, caret - 1);

        return new WGChatFormatResult(text.Insert(caret, new string(delimiter, 2)), caret + 1, caret + 1);
    }

    /// <summary>Whether the character at <paramref name="index"/> is the delimiter and not an escaped, literal one.</summary>
    private static bool IsDelimiter(string text, int index, char delimiter)
    {
        return index >= 0
               && index < text.Length
               && text[index] == delimiter
               && (index == 0 || text[index - 1] != Escape);
    }

    /// <summary>Escapes the delimiter inside the text, so it shows as itself instead of ending the emphasis early.</summary>
    private static string EscapeDelimiter(string text, char delimiter)
    {
        if (!text.Contains(delimiter))
            return text;

        var escaped = new StringBuilder(text.Length + 2);
        for (var i = 0; i < text.Length; i++)
        {
            if (IsDelimiter(text, i, delimiter))
                escaped.Append(Escape);

            escaped.Append(text[i]);
        }

        return escaped.ToString();
    }
}
