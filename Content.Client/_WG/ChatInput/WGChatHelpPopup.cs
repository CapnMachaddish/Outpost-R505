using System.Numerics;
using System.Text;
using Content.Client.UserInterface.Systems.Chat;
using Content.Client.UserInterface.Systems.Chat.Controls;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._WG.ChatInput;

/// <summary>The "?" beside the chat input: opens a short guide to prefixes, keys and formatting.</summary>
public sealed class WGChatHelpButton : ChatPopupButton<WGChatHelpPopup>
{
    public WGChatHelpButton()
    {
        Text = "?";
        ToolTip = Loc.GetString("wg-chat-input-help-tooltip");
    }

    protected override UIBox2 GetPopupPosition()
    {
        Popup.Measure(new Vector2(float.PositiveInfinity, float.PositiveInfinity));
        var size = Popup.DesiredSize;
        // Right-aligned to the button and above it, since the chat sits at the edge of the screen.
        return UIBox2.FromDimensions(GlobalPosition + new Vector2(Size.X - size.X, -size.Y), size);
    }
}

/// <summary>A short guide to the chat: channel prefixes, radio keys, emphasis and the input's keys.</summary>
public sealed class WGChatHelpPopup : Popup
{
    public WGChatHelpPopup()
    {
        var label = new RichTextLabel { Margin = new Thickness(10, 8) };
        label.SetMessage(FormattedMessage.FromMarkupOrThrow(BuildText()));

        AddChild(new PanelContainer
        {
            StyleClasses = { "BorderedWindowPanel" },
            MinWidth = 340,
            Children = { label },
        });
    }

    private static string BuildText()
    {
        var prefixes = new StringBuilder();
        foreach (var (channel, prefix) in ChatUIController.ChannelPrefixes)
        {
            if (prefix == default)
                continue;

            prefixes.Append(Loc.GetString("wg-chat-help-prefix-line",
                ("prefix", FormattedMessage.EscapeText(prefix.ToString())),
                ("channel", FormattedMessage.EscapeText(ChannelSelectorButton.ChannelSelectorName(channel)))));
            prefixes.Append('\n');
        }

        return Loc.GetString("wg-chat-help-text", ("prefixes", prefixes.ToString().TrimEnd()));
    }
}
