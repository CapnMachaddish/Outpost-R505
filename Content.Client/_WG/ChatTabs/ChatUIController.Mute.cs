using System.Linq;
using Content.Client._WG.ChatTabs;
using Content.Shared.Chat;

namespace Content.Client.UserInterface.Systems.Chat;

// The mute button on automated radio lines, and the unread radio count; see Content.Client/_WG/ChatTabs.
public sealed partial class ChatUIController
{
    private void WgAddMuteLink(ChatMessage msg)
    {
        UIManager.GetUIController<ChatTabsUIController>().AddMuteLink(msg);
    }

    /// <summary>
    /// Counts the unread radio lines again for the filter popup: a tab can show only some radio channels, and a muted
    /// speaker's lines are never unread.
    /// </summary>
    public void WgRecountRadio()
    {
        var tabs = UIManager.GetUIController<ChatTabsUIController>();
        var unread = History.Count(entry => entry.Msg is { Channel: ChatChannel.Radio, Read: false } && !tabs.IsMuted(entry.Msg));
        if (_unreadMessages.GetValueOrDefault(ChatChannel.Radio) == unread)
            return;

        _unreadMessages[ChatChannel.Radio] = unread;
        UnreadMessageCountsUpdated?.Invoke(ChatChannel.Radio, unread);
    }
}
