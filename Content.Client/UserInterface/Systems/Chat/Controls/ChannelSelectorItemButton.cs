using Content.Client._WG.ChatInput; // WOLFGATE(ChatInput)
using Content.Client.Stylesheets;
using Content.Shared.Chat;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.UserInterface.Systems.Chat.Controls;

public sealed class ChannelSelectorItemButton : Button
{
    public readonly ChatSelectChannel Channel;

    public bool IsHidden => Parent == null;

    public ChannelSelectorItemButton(ChatSelectChannel selector)
    {
        Channel = selector;
        AddStyleClass(StyleNano.StyleClassChatChannelSelectorButton);

        Text = ChannelSelectorButton.ChannelSelectorName(selector);

        var prefix = ChatUIController.ChannelPrefixes[selector];

        if (prefix != default)
            Text = Loc.GetString("hud-chatbox-select-name-prefixed", ("name", Text), ("prefix", prefix));

        // WOLFGATE(ChatInput) START: a list reads down its left edge, and each channel says what it's for
        Label.HorizontalAlignment = HAlignment.Left;
        if (Loc.TryGetString($"wg-chat-channel-desc-{selector}", out var description))
            ToolTip = description;
        WGChatChannelIcons.AddIcon(this, WGChatChannelIcons.Get(selector), ((ChatChannel) selector).TextColor());
        // WOLFGATE END
    }
}
