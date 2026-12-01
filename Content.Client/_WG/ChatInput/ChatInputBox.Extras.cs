using System.Numerics;
using Content.Client._WG.ChatInput;
using Content.Client.Stylesheets;
using Content.Shared._WG.ChatLimits;
using Content.Shared.Chat;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;

namespace Content.Client.UserInterface.Systems.Chat.Controls;

public partial class ChatInputBox
{
    /// <summary>The counter shows once a message passes this share of its channel's limit.</summary>
    private const float WgCounterShowShare = 0.5f;

    /// <summary>Within this many characters of the limit, the counter turns to a warning.</summary>
    private const int WgCounterWarnRemaining = 200;

    private Label _wgCounter = default!;
    private Button[] _wgIconButtons = default!;
    private WGChatComposeWindow? _wgComposer;

    /// <summary>The size the icon buttons share; its height is the selector's and a one-line input's too.</summary>
    private Vector2 _wgIconSize;

    /// <summary>The formatting and prefix help.</summary>
    public WGChatHelpButton WgHelpButton { get; private set; } = default!;

    /// <summary>
    /// Adds the remaining-length counter, the composer button and the formatting help button, and lines the row up:
    /// everything beside the input sits at the bottom, so the buttons stay where they are while the input grows upwards.
    /// </summary>
    private void WgBuildInputExtras()
    {
        _wgCounter = new Label
        {
            Name = "WGChatCounter",
            Visible = false,
            VAlign = Label.VAlignMode.Center,
            MouseFilter = MouseFilterMode.Pass,
            ToolTip = Loc.GetString("wg-chat-input-counter-tooltip"),
        };

        // The composer and help buttons take the filter button's look, so the three read as one set.
        var compose = new Button
        {
            Name = "WGChatCompose",
            Text = Loc.GetString("wg-chat-input-compose-button"),
            ToolTip = Loc.GetString("wg-chat-input-compose-tooltip"),
            StyleClasses = { StyleNano.StyleClassChatFilterOptionButton },
        };
        compose.OnPressed += _ => WgOpenComposer();

        WgHelpButton = new WGChatHelpButton
        {
            Name = "WGChatHelp",
            StyleClasses = { StyleNano.StyleClassChatFilterOptionButton },
        };

        // Between the input and the filter button.
        var at = FilterButton.GetPositionInParent();
        Container.AddChild(_wgCounter);
        _wgCounter.SetPositionInParent(at);
        Container.AddChild(compose);
        compose.SetPositionInParent(at + 1);
        Container.AddChild(WgHelpButton);
        WgHelpButton.SetPositionInParent(at + 2);

        _wgIconButtons = new Button[] { compose, WgHelpButton, FilterButton };
        ChannelSelector.VerticalAlignment = VAlignment.Bottom;
        _wgCounter.VerticalAlignment = VAlignment.Bottom;
        foreach (var button in _wgIconButtons)
        {
            button.VerticalAlignment = VAlignment.Bottom;
        }

        Input.OnTextChanged += _ => WgUpdateCounter();
        ChannelSelector.OnChannelSelect += _ => WgUpdateCounter();
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var size = base.MeasureOverride(availableSize);
        WgEvenRow();
        return size;
    }

    protected override void StylePropertiesChanged()
    {
        base.StylePropertiesChanged();

        // The shared size only grows, so a new stylesheet starts it over.
        if (_wgIconButtons != null)
            WgSetRowSize(Vector2.Zero);
    }

    /// <summary>
    /// Gives the icon buttons the size of the largest of them, and the selector, the counter and a one-line input the
    /// same height. The sizes come from the buttons as styled, so this holds under any stylesheet.
    /// </summary>
    private void WgEvenRow()
    {
        var size = _wgIconSize;
        foreach (var button in _wgIconButtons)
        {
            size = Vector2.Max(size, button.DesiredSize);
        }

        size.Y = MathF.Max(size.Y, ChannelSelector.DesiredSize.Y);
        if (size != _wgIconSize)
            WgSetRowSize(size);
    }

    private void WgSetRowSize(Vector2 size)
    {
        _wgIconSize = size;
        foreach (var button in _wgIconButtons)
        {
            button.MinSize = size;
        }

        ChannelSelector.MinHeight = size.Y;
        _wgCounter.MinHeight = size.Y;
        Input.RowHeight = size.Y;
    }

    /// <summary>The channel the typed text will go to, a typed prefix winning over the selected channel, and the text without the prefix.</summary>
    public ChatSelectChannel WgEffectiveChannel(string text, out string body)
    {
        var controller = UserInterfaceManager.GetUIController<ChatUIController>();
        var (prefixChannel, stripped, _, _) = controller.SplitInputContents(text);
        body = stripped;
        return prefixChannel != ChatSelectChannel.None ? prefixChannel : ChannelSelector.SelectedChannel;
    }

    /// <summary>How many more characters the text may have on the channel it will go to; negative when over.</summary>
    public int WgRemaining(string text)
    {
        var channel = WgEffectiveChannel(text, out var body);
        return WGChatLimits.MaxFor(IoCManager.Resolve<IConfigurationManager>(), channel) - body.Length;
    }

    /// <summary>Shows how many characters are left once a message is past half its channel's limit.</summary>
    public void WgUpdateCounter()
    {
        var channel = WgEffectiveChannel(Input.Text, out var body);
        var limit = WGChatLimits.MaxFor(IoCManager.Resolve<IConfigurationManager>(), channel);
        var remaining = limit - body.Length;

        _wgCounter.Visible = body.Length >= limit * WgCounterShowShare;
        if (!_wgCounter.Visible)
            return;

        _wgCounter.Text = remaining.ToString();
        _wgCounter.FontColorOverride = remaining < 0
            ? StyleNano.DangerousRedFore
            : remaining <= WgCounterWarnRemaining ? StyleNano.ConcerningOrangeFore : Color.Gray;
    }

    /// <summary>Opens the composer on the current draft; what it sends or keeps comes back to the input.</summary>
    private void WgOpenComposer()
    {
        if (_wgComposer != null)
        {
            _wgComposer.MoveToFront();
            return;
        }

        _wgComposer = new WGChatComposeWindow(this);
        _wgComposer.OnClose += () => _wgComposer = null;
        _wgComposer.OpenCentered();
    }
}
