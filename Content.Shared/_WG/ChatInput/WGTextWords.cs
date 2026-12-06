using System.Text;

namespace Content.Shared._WG.ChatInput;

/// <summary>
/// Word bounds for Ctrl+Backspace in the chat boxes. The engine's text box deletes nothing when the caret is at the end
/// of the text, so the chat input and the composer delete the word themselves, by the same rule the engine uses.
/// </summary>
public static class WGTextWords
{
    /// <summary>
    /// Where the word before <paramref name="caret"/> starts: whitespace before the caret is skipped, then a run of
    /// letters and digits, or of other characters, is taken.
    /// </summary>
    public static int PrevWordStart(string text, int caret)
    {
        caret = Math.Clamp(caret, 0, text.Length);
        var at = caret;
        if (at == 0)
            return 0;

        var kind = KindBefore(text, at);
        at = SkipBack(text, at, kind);
        if (kind == Kind.Space && at > 0)
            at = SkipBack(text, at, KindBefore(text, at));

        return at;
    }

    private static int SkipBack(string text, int at, Kind kind)
    {
        while (at > 0 && KindBefore(text, at) == kind)
        {
            at -= RuneBefore(text, at).Utf16SequenceLength;
        }

        return at;
    }

    private static Kind KindBefore(string text, int at)
    {
        var rune = RuneBefore(text, at);
        if (Rune.IsWhiteSpace(rune))
            return Kind.Space;

        return Rune.IsLetterOrDigit(rune) ? Kind.Word : Kind.Other;
    }

    private static Rune RuneBefore(string text, int at)
    {
        if (at >= 2 && char.IsLowSurrogate(text[at - 1]) && char.IsHighSurrogate(text[at - 2]))
            return new Rune(text[at - 2], text[at - 1]);

        return Rune.TryCreate(text[at - 1], out var rune) ? rune : Rune.ReplacementChar;
    }

    private enum Kind : byte
    {
        Other,
        Word,
        Space,
    }
}
