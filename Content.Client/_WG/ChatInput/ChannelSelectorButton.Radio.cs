using System.Numerics;
using Content.Client.UserInterface.Systems.Chat.Widgets;
using Content.Shared.Chat;
using Content.Shared.Radio;
using Robust.Client.UserInterface;

namespace Content.Client.UserInterface.Systems.Chat.Controls;

public sealed partial class ChannelSelectorButton
{
    /// <summary>The radio channel picked under Radio; messages on Radio go to it until another channel is chosen.</summary>
    public RadioChannelPrototype? WgSelectedRadio { get; private set; }

    /// <summary>Selects Radio, sending on <paramref name="channel"/>, or on the headset's main channel for null.</summary>
    public void WgSelectRadio(RadioChannelPrototype? channel)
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
        return WgRadioPrefix(WgSelectedRadio);
    }

    /// <summary>The key that sends a message on <paramref name="picked"/>, or on the headset's main channel for null.</summary>
    public static string WgRadioPrefix(RadioChannelPrototype? picked)
    {
        return picked != null ? $":{picked.KeyCode} " : ";";
    }

    /// <summary>
    /// Marks the button when what's typed goes somewhere other than the selected channel, then keeps what it shows so
    /// the count of characters left can take its place while there is text; see <see cref="WgSetRemaining"/>.
    /// </summary>
    private void WgMarkOverride(ChatSelectChannel channel, RadioChannelPrototype? radio)
    {
        var overridden = channel != SelectedChannel || radio != null && WgSelectedRadio != null && radio != WgSelectedRadio;
        if (overridden)
        {
            Text = Loc.GetString("wg-chat-selector-override", ("name", Text ?? string.Empty));
            ToolTip = Loc.GetString("wg-chat-selector-override-tooltip", ("selected", ChannelSelectorName(SelectedChannel)));
        }
        else
        {
            ToolTip = null;
        }

        WgKeepLabel();
    }

    /// <summary>The space between the list and the chat window it opens beside.</summary>
    public const float WgPopupGap = 4;

    /// <summary>As large as the list, beside the chat window so it covers none of the chat; see <see cref="WgPopupOrigin"/>.</summary>
    private UIBox2 WgPopupBox()
    {
        // The headset may have changed since the list was last open.
        Popup.WgLayoutColumns();
        var size = Popup.WgContentSize();
        var screen = UserInterfaceManager.RootControl.Size;

        UIBox2? window = null;
        for (var at = Parent; at != null; at = at.Parent)
        {
            if (at is not ChatBox box)
                continue;

            window = box.GlobalRect;
            break;
        }

        return UIBox2.FromDimensions(WgPopupOrigin(GlobalPosition, Height, window, size, screen), size);
    }

    /// <summary>
    /// Where a list of <paramref name="size"/> opens for a button at <paramref name="button"/>: left of the chat
    /// <paramref name="window"/>, or right of it when the left has no room, with its foot level with the button's. With
    /// no room either side, or no window, it opens below the button, or above it when below would run off the screen.
    /// It is then moved as far as it takes to stay on the screen.
    /// </summary>
    public static Vector2 WgPopupOrigin(Vector2 button, float buttonHeight, UIBox2? window, Vector2 size, Vector2 screen)
    {
        Vector2 origin;
        var foot = button.Y + buttonHeight - size.Y;
        if (window is { } chat && chat.Left - WgPopupGap - size.X >= 0)
        {
            origin = new Vector2(chat.Left - WgPopupGap - size.X, foot);
        }
        else if (window is { } other && other.Right + WgPopupGap + size.X <= screen.X)
        {
            origin = new Vector2(other.Right + WgPopupGap, foot);
        }
        else
        {
            origin = new Vector2(button.X, button.Y + buttonHeight);
            if (origin.Y + size.Y > screen.Y)
                origin.Y = button.Y - size.Y;
        }

        origin.X = MathF.Max(0, MathF.Min(origin.X, screen.X - size.X));
        origin.Y = MathF.Max(0, MathF.Min(origin.Y, screen.Y - size.Y));
        return origin;
    }
}
