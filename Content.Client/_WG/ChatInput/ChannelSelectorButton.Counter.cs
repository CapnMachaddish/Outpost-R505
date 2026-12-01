using Content.Client.Stylesheets;
using Content.Shared.Chat;

namespace Content.Client.UserInterface.Systems.Chat.Controls;

public sealed partial class ChannelSelectorButton
{
    /// <summary>With this many characters left or fewer, the count turns to a warning.</summary>
    public const int WgWarnRemaining = 200;

    /// <summary>What the button shows while nothing is typed: the channel's name, colour and tooltip.</summary>
    private string? _wgLabel;
    private Color _wgLabelColor = Color.White;
    private string? _wgLabelTip;
    private bool _wgHasLabel;

    /// <summary>The characters left that the button is showing in place of the channel's name; null while it shows the name.</summary>
    public int? WgRemaining { get; private set; }

    /// <summary>Subtle was picked from the list. A Subtle is written in the composer, so the selection stays as it was.</summary>
    public event Action? WgSubtleRequested;

    /// <summary>
    /// Shows <paramref name="remaining"/>, the characters left for the message being typed, in place of the channel's
    /// name: in the channel's colour, a warning near the limit and red past it. Null brings the name back.
    /// </summary>
    public void WgSetRemaining(int? remaining)
    {
        if (WgRemaining == remaining)
            return;

        WgRemaining = remaining;
        WgShowLabel();
    }

    /// <summary>Hands a pick of Subtle to whoever opens the composer for it; true when that was done.</summary>
    private bool WgTakeSubtle(ChatSelectChannel channel)
    {
        if (channel != ChatSelectChannel.Subtle || WgSubtleRequested == null)
            return false;

        if (Popup.Visible)
            Popup.Close();

        WgSubtleRequested.Invoke();
        return true;
    }

    private void WgKeepLabel()
    {
        _wgLabel = Text;
        _wgLabelColor = Modulate;
        _wgLabelTip = ToolTip;
        _wgHasLabel = true;
        WgShowLabel();
    }

    private void WgShowLabel()
    {
        // Nothing has set the button up yet, as in a chat input with no chat box around it.
        var label = _wgHasLabel ? _wgLabel : ChannelSelectorName(SelectedChannel);
        var color = _wgHasLabel ? _wgLabelColor : ChannelSelectColor(SelectedChannel);

        if (WgRemaining is not { } left)
        {
            Text = label;
            Modulate = color;
            ToolTip = _wgLabelTip;
            return;
        }

        Text = left.ToString();
        Modulate = left < 0
            ? StyleNano.DangerousRedFore
            : left <= WgWarnRemaining ? StyleNano.ConcerningOrangeFore : color;
        ToolTip = Loc.GetString("wg-chat-selector-remaining-tooltip", ("remaining", left), ("channel", label ?? string.Empty));
    }
}
