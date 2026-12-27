using System.Text;

namespace Content.Server._WG.NanoChat;

/// <summary>
/// Strips emoji from game chat (#982): they belong to ColoTalk, LOOC and OOC. Pictographs (U+1F000 to U+1FAFF) go,
/// with the joiners, variation selectors, keycaps and tags that build them; older symbols such as ♥ and ★ stay.
/// </summary>
public static class WGEmojiFilter
{
    /// <summary>The message without emoji, or the message itself when it has none.</summary>
    public static string Strip(string message)
    {
        if (!HasEmoji(message))
            return message;

        var builder = new StringBuilder(message.Length);
        foreach (var rune in message.EnumerateRunes())
        {
            if (!IsEmoji(rune.Value))
                builder.Append(rune.ToString());
        }

        return builder.ToString();
    }

    /// <summary>
    /// Markup with each run of emoji wrapped in the Default font tag, whose emoji fallback draws them, so a ColoTalk
    /// message quoted in game chat (the PDA's notice) shows its emoji in place of the missing-glyph mark. The rest keeps
    /// the chat's own font. Expects text already escaped for markup.
    /// </summary>
    public static string WrapForDisplay(string markup)
    {
        if (!HasEmoji(markup))
            return markup;

        var builder = new StringBuilder(markup.Length + 32);
        var open = false;
        foreach (var rune in markup.EnumerateRunes())
        {
            var emoji = IsEmoji(rune.Value);
            if (emoji != open)
            {
                builder.Append(emoji ? "[font=\"Default\"]" : "[/font]");
                open = emoji;
            }

            builder.Append(rune.ToString());
        }

        if (open)
            builder.Append("[/font]");
        return builder.ToString();
    }

    private static bool HasEmoji(string message)
    {
        foreach (var rune in message.EnumerateRunes())
        {
            if (IsEmoji(rune.Value))
                return true;
        }

        return false;
    }

    private static bool IsEmoji(int code)
    {
        return code is >= 0x1F000 and <= 0x1FAFF // pictographs, faces, flags' letters, skin tones
            or 0x200D // zero-width joiner
            or 0xFE0F // emoji presentation selector
            or 0x20E3 // combining keycap
            or >= 0xE0020 and <= 0xE007F; // tag sequences
    }
}
