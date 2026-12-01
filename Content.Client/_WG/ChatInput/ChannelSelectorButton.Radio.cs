using System.Numerics;
using Content.Shared.Chat;
using Content.Shared.Radio;
using Robust.Client.UserInterface;

namespace Content.Client.UserInterface.Systems.Chat.Controls;

public sealed partial class ChannelSelectorButton
{
    /// <summary>The radio channel picked under Radio; messages on Radio go to it until another channel is chosen.</summary>
    public RadioChannelPrototype? WgSelectedRadio { get; private set; }

    /// <summary>Selects Radio, sending on <paramref name="channel"/>.</summary>
    public void WgSelectRadio(RadioChannelPrototype channel)
    {
        WgSelectedRadio = channel;
        if (SelectedChannel == ChatSelectChannel.Radio)
        {
            if (Popup.Visible)
                Popup.Close();
            OnChannelSelect?.Invoke(ChatSelectChannel.Radio);
            return;
        }

        Select(ChatSelectChannel.Radio);
    }

    /// <summary>The key to put before a message sent on Radio with no prefix: the picked channel's, or the headset's main one.</summary>
    public string WgRadioPrefix()
    {
        return WgSelectedRadio is { } picked ? $":{picked.KeyCode} " : ";";
    }

    /// <summary>Marks the button when what's typed goes somewhere other than the selected channel.</summary>
    private void WgMarkOverride(ChatSelectChannel channel, RadioChannelPrototype? radio)
    {
        var overridden = channel != SelectedChannel || radio != null && WgSelectedRadio != null && radio != WgSelectedRadio;
        if (!overridden)
        {
            ToolTip = null;
            return;
        }

        Text = Loc.GetString("wg-chat-selector-override", ("name", Text ?? string.Empty));
        ToolTip = Loc.GetString("wg-chat-selector-override-tooltip", ("selected", ChannelSelectorName(SelectedChannel)));
    }

    /// <summary>Below the button, as tall as the list, or above it when that would run off the screen.</summary>
    private UIBox2 WgPopupBox()
    {
        Popup.Measure(new Vector2(float.PositiveInfinity, float.PositiveInfinity));
        var size = new Vector2(Math.Max(SizeBox.Width, Popup.DesiredSize.X), Popup.DesiredSize.Y);
        var below = new Vector2(GlobalPosition.X, GlobalPosition.Y + Height);
        var screen = UserInterfaceManager.RootControl.Size;
        if (below.Y + size.Y > screen.Y)
            below.Y = GlobalPosition.Y - size.Y;

        return UIBox2.FromDimensions(below, size);
    }
}
