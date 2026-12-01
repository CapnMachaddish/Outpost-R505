using Content.Shared.Chat;

namespace Content.Client.UserInterface.Systems.Chat;

public sealed partial class ChatUIController
{
    /// <summary>
    /// Keeps the new lines of an emote, subtle emote or LOOC, which read as paragraphs, and joins every other channel's
    /// lines with spaces, since speech and radio are one line said aloud.
    /// </summary>
    public static string WgFoldNewlines(ChatSelectChannel channel, string text)
    {
        text = text.Replace("\r", string.Empty);
        if (channel is ChatSelectChannel.Emotes or ChatSelectChannel.Subtle or ChatSelectChannel.LOOC)
            return text;

        return text.Replace('\n', ' ');
    }
}
