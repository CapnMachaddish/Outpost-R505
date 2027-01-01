using Content.Shared._Starlight.CollectiveMind;
using Content.Shared._WG.ChatFormatting;
using Content.Shared.Chat;
using Content.Shared.Radio;

namespace Content.Client.UserInterface.Systems.Chat;

public sealed partial class ChatUIController
{
    /// <summary>The channels that take typed colours.</summary>
    private const ChatSelectChannel WgStyledChannels = ChatSelectChannel.Local
                                                       | ChatSelectChannel.Whisper
                                                       | ChatSelectChannel.Radio
                                                       | ChatSelectChannel.Emotes
                                                       | ChatSelectChannel.Subtle
                                                       | ChatSelectChannel.CollectiveMind;

    /// <summary>
    /// Splits a message that opens with style tags by the prefix after them, so its first [ isn't taken for OOC's. One
    /// that was meant as a tag but isn't finished stays on the selected channel as well.
    /// </summary>
    private bool WgTrySplitStyled(
        string text,
        out (ChatSelectChannel chatChannel, string text, RadioChannelPrototype? radioChannel, CollectiveMindPrototype? collectiveMind) split)
    {
        split = (ChatSelectChannel.None, text, null, null);
        var tags = WGChatStyle.LeadingTags(text);
        if (tags == 0)
            return WGChatStyle.OpensLikeTag(text);

        var rest = SplitInputContents(text.Substring(tags));
        if (rest.chatChannel != ChatSelectChannel.None && (rest.chatChannel & ~WgStyledChannels) == 0)
            split = (rest.chatChannel, text.Substring(0, tags) + rest.text, rest.radioChannel, rest.collectiveMind);

        return true;
    }
}
