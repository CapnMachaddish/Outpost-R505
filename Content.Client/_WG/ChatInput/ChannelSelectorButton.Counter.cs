using System.Numerics;
using Content.Client._WG.ChatInput;
using Content.Client.Stylesheets;
using Content.Shared._Starlight.CollectiveMind;
using Content.Shared._WG.ChatInput;
using Content.Shared.Chat;
using Content.Shared.Radio;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;

namespace Content.Client.UserInterface.Systems.Chat.Controls;

/// <summary>
/// The selector's face: the channel's icon, a divider, its name, and along the foot a bar of the characters left. Below a
/// fifth of the limit the name gives way to the count (<see cref="WGChatInputCVars.ShowRemaining"/>).
/// </summary>
public sealed partial class ChannelSelectorButton
{
    /// <summary>The bar's height and the room between it and the label, in virtual pixels.</summary>
    private const float WgBarHeight = 3;
    private const float WgBarGap = 2;

    /// <summary>The widest the channel's name may be, in virtual pixels.</summary>
    private const float WgLabelWidth = 120;

    /// <summary>What the button shows while nothing is typed: the channel's name, colour and tooltip.</summary>
    private string? _wgLabel;
    private Color _wgLabelColor = Color.White;
    private string? _wgLabelTip;
    private bool _wgHasLabel;

    private TextureRect _wgIcon = default!;
    private WGRemainingBar _wgBar = default!;
    private IConfigurationManager _wgCfg = default!;

    /// <summary>The characters left that the button is counting down; null while nothing is typed.</summary>
    public int? WgRemaining { get; private set; }

    /// <summary>The limit of the channel the message will go to, which the bar is a share of.</summary>
    public int WgLimit { get; private set; } = 1;

    /// <summary>The icon on show, for tests.</summary>
    public Texture? WgIconTexture => _wgIcon.Texture;

    /// <summary>How much of the bar is filled, for tests.</summary>
    public float WgBarFill => _wgBar.Fill;

    /// <summary>Subtle was picked from the list. A Subtle is written in the composer, so the selection stays as it was.</summary>
    public event Action? WgSubtleRequested;

    /// <summary>Puts the icon and divider before the button's label, and the bar under them.</summary>
    private void WgBuildFace()
    {
        // The setting is read each time the label changes, so a change shows from the next key typed.
        _wgCfg = IoCManager.Resolve<IConfigurationManager>();

        var label = Label;
        RemoveChild(label);
        label.HorizontalExpand = true;
        // A long channel name is cut short rather than widening the whole chat.
        label.MaxWidth = WgLabelWidth;
        label.RectClipContent = true;

        _wgIcon = new TextureRect
        {
            Stretch = TextureRect.StretchMode.KeepCentered,
            TextureScale = new Vector2(0.5f),
            MinSize = new Vector2(16, 16),
            VerticalAlignment = VAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0),
        };
        var divider = new PanelContainer
        {
            MinWidth = 1,
            Margin = new Thickness(0, 1, 7, 1),
            PanelOverride = new StyleBoxFlat { BackgroundColor = Color.White.WithAlpha(0.3f) },
        };

        var row = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 0,
            VerticalExpand = true,
        };
        row.AddChild(_wgIcon);
        row.AddChild(divider);
        row.AddChild(label);

        // The bar is laid out inside the button's content, so it shows wherever the label does.
        _wgBar = new WGRemainingBar { MinHeight = WgBarHeight };
        var face = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = (int) WgBarGap,
        };
        face.AddChild(row);
        face.AddChild(_wgBar);
        AddChild(face);
        WgSetIcon(SelectedChannel, null, null);
    }

    /// <summary>Shows the icon of what the button names: a radio channel, a collective mind, or a chat channel.</summary>
    private void WgSetIcon(ChatSelectChannel channel, RadioChannelPrototype? radio, CollectiveMindPrototype? collectiveMind)
    {
        if (_wgIcon == null)
            return;

        radio ??= channel == ChatSelectChannel.Radio ? WgSelectedRadio : null;
        _wgIcon.Texture = radio != null
            ? WGChatChannelIcons.Get(radio)
            : WGChatChannelIcons.Get(collectiveMind != null ? ChatSelectChannel.CollectiveMind : channel);
    }

    /// <summary>
    /// Counts down <paramref name="remaining"/> characters of <paramref name="limit"/> for the message being typed:
    /// the bar shrinks, and the label turns to the count when the setting says so. Null is an empty box.
    /// </summary>
    public void WgSetRemaining(int? remaining, int limit)
    {
        if (WgRemaining == remaining && WgLimit == limit)
            return;

        WgRemaining = remaining;
        WgLimit = Math.Max(1, limit);
        // An empty box has the whole limit left, so the bar is always there and full until something is typed.
        _wgBar.Fill = remaining is { } left ? WGChatRemaining.BarFill(left, WgLimit) : 1;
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
        var mode = (WGChatRemainingMode) (_wgCfg?.GetCVar(WGChatInputCVars.ShowRemaining) ?? 0);

        if (WgRemaining is not { } left)
        {
            Text = label;
            Modulate = color;
            ToolTip = _wgLabelTip;
            return;
        }

        var low = WGChatRemaining.IsLow(left, WgLimit);
        Modulate = left < 0 ? StyleNano.DangerousRedFore : low ? StyleNano.ConcerningOrangeFore : color;
        ToolTip = Loc.GetString("wg-chat-selector-remaining-tooltip", ("remaining", left), ("channel", label ?? string.Empty));
        Text = WGChatRemaining.ShowsCount(mode, left, WgLimit) ? left.ToString() : label;
    }
}
