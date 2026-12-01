using Content.Shared._WG.ChatFormatting;

namespace Content.Server.Chat.Systems;

public partial class ChatSystem
{
    /// <summary>
    /// A player's words made safe to put in a chat wrap: any markup they typed is escaped, so it shows as text, and
    /// only the emphasis delimiters become tags. <paramref name="italic"/> says the wrap sets the words in italics,
    /// as an emote's does, so bold in them comes out bold italic.
    /// </summary>
    public static string WgSafeSpeech(string message, bool italic = false)
    {
        return WGChatEmphasis.Safe(message, italic);
    }

    /// <summary>Converts |italic|, +bold+ and ^small^ to BBCode; an input that times out comes back unchanged.</summary>
    public static string ConvertCustomEmphasisToBBCode(string message)
    {
        return WGChatEmphasis.Convert(message);
    }
}
