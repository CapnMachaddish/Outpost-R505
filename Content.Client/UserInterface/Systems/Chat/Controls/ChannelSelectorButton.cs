using System.Numerics;
using Content.Shared._Starlight.CollectiveMind; // Goobstation - Starlight collective mind port
using Content.Shared.Chat;

namespace Content.Client.UserInterface.Systems.Chat.Controls;

public sealed partial class ChannelSelectorButton : ChatPopupButton<ChannelSelectorPopup> // WOLFGATE(ChatInput): partial, for the remembered radio channel
{
    public event Action<ChatSelectChannel>? OnChannelSelect;

    public ChatSelectChannel SelectedChannel { get; private set; }

    private const int SelectorDropdownOffset = 38;

    public ChannelSelectorButton()
    {
        Name = "ChannelSelector";

        Popup.Selected += OnChannelSelected;
        Popup.WgRadioSelected += WgSelectRadio; // WOLFGATE(ChatInput): a radio channel picked under Radio
        WgBuildFace(); // WOLFGATE(ChatInput): the channel's icon and the characters-left bar

        if (Popup.FirstChannel is { } firstSelector)
        {
            Select(firstSelector);
        }
    }

    protected override UIBox2 GetPopupPosition()
    {
        // WOLFGATE(ChatInput) START: the list is as tall as its channels and opens left of the button, clear of the chat
        // var globalLeft = GlobalPosition.X;
        // var globalBot = GlobalPosition.Y + Height;
        // return UIBox2.FromDimensions(
        //     new Vector2(globalLeft, globalBot),
        //     new Vector2(SizeBox.Width, SelectorDropdownOffset));
        return WgPopupBox();
        // WOLFGATE END
    }

    private void OnChannelSelected(ChatSelectChannel channel)
    {
        if (WgTakeSubtle(channel)) // WOLFGATE(ChatInput): Subtle picked from the list opens its composer
            return;

        Select(channel);
    }

    public void Select(ChatSelectChannel channel)
    {
        if (Popup.Visible)
        {
            Popup.Close();
        }

        if (channel != ChatSelectChannel.Radio) // WOLFGATE(ChatInput): leaving Radio forgets its picked channel
            WgSelectedRadio = null;

        if (SelectedChannel == channel)
            return;
        SelectedChannel = channel;
        OnChannelSelect?.Invoke(channel);
    }

    public static string ChannelSelectorName(ChatSelectChannel channel)
    {
        return Loc.GetString($"hud-chatbox-select-channel-{channel}");
    }

    public Color ChannelSelectColor(ChatSelectChannel channel)
    {
        return channel switch
        {
            ChatSelectChannel.Radio => Color.LimeGreen,
            ChatSelectChannel.LOOC => Color.MediumTurquoise,
            ChatSelectChannel.OOC => Color.LightSkyBlue,
            ChatSelectChannel.Dead => Color.MediumPurple,
            ChatSelectChannel.Admin => Color.HotPink,
            ChatSelectChannel.Event => Color.Gold, // WOLFGATE(EventStaff)
            ChatSelectChannel.Mentor => ChatChannelExtensions.MentorColor, // WOLFGATE(Mentors)
            ChatSelectChannel.Subtle => ChatChannelExtensions.SubtleColor, // WOLFGATE(Subtle)
            ChatSelectChannel.SubtleOOC => ChatChannelExtensions.SubtleOocColor, // WOLFGATE(Subtle)
            _ => Color.DarkGray
        };
    }

    // Goobstation - Starlight collective mind port
    public void UpdateChannelSelectButton(ChatSelectChannel channel, Shared.Radio.RadioChannelPrototype? radio, CollectiveMindPrototype? collectiveMind = null)
    {
        if (radio != null)
        {
            Text = Loc.GetString(radio.Name);
            Modulate = radio?.Color ?? ChannelSelectColor(channel);
        }
        else if (collectiveMind != null)
        {
            Text = Loc.GetString(collectiveMind.Name);
            Modulate = collectiveMind.Color;
        }
        // WOLFGATE(ChatInput) START: Radio shows its picked channel, and a typed prefix that overrides the selection says so
        // else
        // {
        //     Text = ChannelSelectorName(channel);
        //     Modulate = ChannelSelectColor(channel);
        // }
        else if (channel == ChatSelectChannel.Radio && WgSelectedRadio is { } picked)
        {
            Text = Loc.GetString(picked.Name);
            Modulate = picked.Color;
        }
        else
        {
            Text = ChannelSelectorName(channel);
            Modulate = ChannelSelectColor(channel);
        }

        WgSetIcon(channel, radio, collectiveMind);
        WgMarkOverride(channel, radio);
        // WOLFGATE END
    }
}
