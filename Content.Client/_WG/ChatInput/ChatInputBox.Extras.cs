using System.Numerics;
using Content.Client._WG.ChatInput;
using Content.Client._WG.NanoChat;
using Content.Client.Resources;
using Content.Client.Stylesheets;
using Content.Shared._WG.ChatInput;
using Content.Shared._WG.ChatLimits;
using Content.Shared.Chat;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Client.UserInterface.Systems.Chat.Controls;

public partial class ChatInputBox
{
    /// <summary>The room between an icon and the edge of its button, to each side.</summary>
    private const float WgIconMargin = 5;

    /// <summary>A row narrower than this drops the composer and help buttons, so the text keeps some room.</summary>
    private const float WgNarrowRow = 220;

    /// <summary>What the whole row is tinted towards when a message is refused.</summary>
    private static readonly Color WgRefusedTint = Color.FromHex("#ff5a5a");

    private Button[] _wgIconButtons = default!;
    private WGChatComposeWindow? _wgComposer;

    /// <summary>The size the icon buttons share; its height is the selector's and a one-line input's too.</summary>
    private Vector2 _wgIconSize;

    /// <summary>Seconds since a refused message began its flash; negative while there is none.</summary>
    private float _wgFlash = -1;

    /// <summary>The formatting and prefix help.</summary>
    public WGChatHelpButton WgHelpButton { get; private set; } = default!;

    /// <summary>The ✎ button: it opens the composer, shows as pressed while one is open, and closes it when pressed again.</summary>
    public Button WgComposeButton { get; private set; } = default!;

    /// <summary>The emoji button: it opens the emoji picker, and shows only while the message goes to LOOC or OOC.</summary>
    public Button WgEmojiButton { get; private set; } = default!;

    /// <summary>The ✎, emoji, ? and filter buttons, joined into one strip at the end of the row.</summary>
    public BoxContainer WgButtons { get; private set; } = default!;

    /// <summary>The composer, while it is open.</summary>
    public WGChatComposeWindow? WgComposer => _wgComposer;

    /// <summary>Whether the box is flashing at a refused message.</summary>
    public bool WgFlashing => _wgFlash >= 0;

    /// <summary>
    /// Adds the composer button and the formatting help button, joins them and the filter button into one strip, and
    /// lines the row up: everything beside the input sits at the bottom, so the buttons stay where they are while the
    /// input grows upwards.
    /// </summary>
    private void WgBuildInputExtras()
    {
        // The composer and help buttons take the filter button's look, so the three read as one set.
        var compose = new Button
        {
            Name = "WGChatCompose",
            ToolTip = Loc.GetString("wg-chat-input-compose-tooltip"),
            StyleClasses = { StyleNano.StyleClassChatFilterOptionButton },
            // Held down while a composer is open.
            ToggleMode = true,
        };
        compose.OnPressed += _ => WgToggleComposer();
        WgComposeButton = compose;
        FilterButton.ToolTip = Loc.GetString("wg-chat-input-filter-tooltip");

        // Emoji go to LOOC and OOC as they do to ColoTalk; other game chat strips them, so the button hides there.
        var emoji = new Button
        {
            Name = "WGChatEmoji",
            ToolTip = Loc.GetString("wg-chat-input-emoji-tooltip"),
            StyleClasses = { StyleNano.StyleClassChatFilterOptionButton },
            Text = WGEmojiPicker.ButtonGlyph,
            Visible = false,
        };
        emoji.Label.FontOverride = WGEmojiFontSystem.Stack(12);
        emoji.OnPressed += _ => WgOpenEmojiPicker();
        WgEmojiButton = emoji;

        WgHelpButton = new WGChatHelpButton
        {
            Name = "WGChatHelp",
            StyleClasses = { StyleNano.StyleClassChatFilterOptionButton },
        };

        // One strip with no gaps, where the filter button stood: the row's own spacing stays between the strip and
        // the input.
        WgButtons = new BoxContainer
        {
            Name = "WGChatButtons",
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 0,
            VerticalAlignment = VAlignment.Bottom,
        };
        FilterButton.Orphan();
        WgButtons.AddChild(compose);
        WgButtons.AddChild(emoji);
        WgButtons.AddChild(WgHelpButton);
        WgButtons.AddChild(FilterButton);
        Container.AddChild(WgButtons);

        // Each button is its icon and a small margin, drawn as a piece of one bar: only the ends are rounded.
        var texture = IoCManager.Resolve<IResourceCache>().GetTexture("/Textures/Interface/Nano/button.svg.96dpi.png");
        compose.StyleBoxOverride = WgStripBox(texture, false, true);
        emoji.StyleBoxOverride = WgStripBox(texture, true, true);
        WgHelpButton.StyleBoxOverride = WgStripBox(texture, true, true);
        FilterButton.StyleBoxOverride = WgStripBox(texture, true, false);

        // Font Awesome glyphs in place of the ✎ and ? characters and the stock funnel, inside the same strip.
        compose.AddChild(WGChatChannelIcons.Glyph(WGChatChannelIcons.Get(WGChatChannelIcons.Compose)));
        WgHelpButton.Text = null;
        WgHelpButton.AddChild(WGChatChannelIcons.Glyph(WGChatChannelIcons.Get(WGChatChannelIcons.Help)));
        foreach (var child in FilterButton.Children)
        {
            if (child is not TextureRect funnel)
                continue;

            funnel.Texture = WGChatChannelIcons.Get(WGChatChannelIcons.Filter);
            funnel.TextureScale = new Vector2(0.5f);
        }

        _wgIconButtons = new Button[] { compose, emoji, WgHelpButton, FilterButton };
        ChannelSelector.VerticalAlignment = VAlignment.Bottom;
        foreach (var button in _wgIconButtons)
        {
            button.VerticalAlignment = VAlignment.Bottom;
        }

        Input.OnTextChanged += _ => WgUpdateCounter();
        ChannelSelector.OnChannelSelect += _ => WgUpdateCounter();
        Input.OnTextChanged += _ => WgUpdateEmojiButton();
        ChannelSelector.OnChannelSelect += _ => WgUpdateEmojiButton();
        ChannelSelector.WgSubtleRequested += () => WgOpenComposer(subtle: true);
        // The selector picked its first channel before anything listened to it.
        WgUpdateEmojiButton();
    }

    /// <summary>
    /// A piece of the button bar, cut from the stock button as the stylesheet cuts its joined buttons: an open side
    /// has no rounded end and no border of its own.
    /// </summary>
    public static StyleBoxTexture WgStripBox(Texture button, bool openLeft, bool openRight)
    {
        Texture slice = (openLeft, openRight) switch
        {
            (false, true) => new AtlasTexture(button, UIBox2.FromDimensions(new Vector2(0, 0), new Vector2(14, 24))),
            (true, false) => new AtlasTexture(button, UIBox2.FromDimensions(new Vector2(10, 0), new Vector2(14, 24))),
            (true, true) => new AtlasTexture(button, UIBox2.FromDimensions(new Vector2(10, 0), new Vector2(3, 24))),
            _ => button,
        };

        var box = new StyleBoxTexture { Texture = slice };
        box.SetPatchMargin(StyleBox.Margin.All, 10);
        if (openLeft)
            box.SetPatchMargin(StyleBox.Margin.Left, 0);
        if (openRight)
            box.SetPatchMargin(StyleBox.Margin.Right, 0);

        box.SetContentMarginOverride(StyleBox.Margin.Horizontal, WgIconMargin);
        box.SetContentMarginOverride(StyleBox.Margin.Vertical, 2);
        return box;
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var size = base.MeasureOverride(availableSize);
        WgEvenRow();
        return size;
    }

    protected override void Resized()
    {
        base.Resized();
        WgComposeButton.Visible = WgHelpButton.Visible = Width >= WgNarrowRow;
    }

    protected override void StylePropertiesChanged()
    {
        base.StylePropertiesChanged();

        // The shared size only grows, so a new stylesheet starts it over.
        if (_wgIconButtons != null)
            WgSetRowSize(Vector2.Zero);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (_wgFlash < 0)
            return;

        _wgFlash += args.DeltaSeconds;
        var strength = WGChatFlash.Strength(_wgFlash);
        if (strength <= 0)
        {
            _wgFlash = -1;
            Modulate = Color.White;
            Input.Shake = 0;
            return;
        }

        Modulate = Color.InterpolateBetween(Color.White, WgRefusedTint, strength);
        Input.Shake = WGChatFlash.Offset(_wgFlash);
    }

    /// <summary>Flashes the row red and shakes the text for a moment: the message wasn't sent, and is still here.</summary>
    public void WgFlashRefused()
    {
        _wgFlash = 0;
        Modulate = WgRefusedTint;
    }

    /// <summary>
    /// Gives the icon buttons the size of the largest of them, and the selector and a one-line input the same height.
    /// The sizes come from the buttons as styled, so this holds under any stylesheet.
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
        Input.RowHeight = size.Y;
    }

    /// <summary>The channel the typed text will go to, a typed prefix winning over the selected channel, and the text without the prefix.</summary>
    public ChatSelectChannel WgEffectiveChannel(string text, out string body)
    {
        var controller = UserInterfaceManager.GetUIController<ChatUIController>();
        var (prefixChannel, stripped, _, _) = controller.SplitInputContents(text);
        body = stripped;
        return controller.MapLocalIfGhost(prefixChannel != ChatSelectChannel.None ? prefixChannel : ChannelSelector.SelectedChannel);
    }

    /// <summary>How many more characters the text may have on the channel it will go to; negative when over.</summary>
    public int WgRemaining(string text)
    {
        var channel = WgEffectiveChannel(text, out var body);
        return WGChatLimits.MaxFor(IoCManager.Resolve<IConfigurationManager>(), channel) - body.Length;
    }

    /// <summary>
    /// Tells the channel selector how many characters are left for the channel the message will go to, and of what
    /// limit, for its bar and count; null while the box is empty.
    /// </summary>
    public void WgUpdateCounter()
    {
        var text = Input.Text;
        var channel = WgEffectiveChannel(text, out var body);
        var limit = WGChatLimits.MaxFor(IoCManager.Resolve<IConfigurationManager>(), channel);
        ChannelSelector.WgSetRemaining(Input.TextLength == 0 ? null : limit - body.Length, limit);
    }

    /// <summary>Shows the emoji button while the message goes to LOOC or OOC, by the selector or a prefix.</summary>
    public void WgUpdateEmojiButton()
    {
        WgEmojiButton.Visible = WgEffectiveChannel(Input.Text, out _) is ChatSelectChannel.LOOC or ChatSelectChannel.OOC;
    }

    /// <summary>Opens the emoji picker above the emoji button; a pick goes in at the cursor.</summary>
    private void WgOpenEmojiPicker()
    {
        var picker = new WGEmojiPicker();
        picker.OnPicked += emoji =>
        {
            Input.InsertAtCursor(emoji);
            Input.GrabKeyboardFocus();
        };

        UserInterfaceManager.ModalRoot.AddChild(picker);
        var size = new Vector2(WGEmojiPicker.PickerWidth, WGEmojiPicker.PickerHeight);
        var corner = WgEmojiButton.GlobalPosition;
        picker.Open(UIBox2.FromDimensions(corner - new Vector2(0, size.Y), size),
            altPos: corner + new Vector2(0, WgEmojiButton.Size.Y));
    }

    /// <summary>
    /// Opens the composer, or brings the open one forward. It starts from the draft it kept when last closed, else
    /// takes the box's, or <paramref name="text"/> when given; <paramref name="subtle"/> opens it for a subtle emote,
    /// with the target list where the channel list is.
    /// <paramref name="draft"/> sets it as it was when it sent a message that is now <paramref name="refused"/>.
    /// <paramref name="ags"/> opens a subtle emote on an AGS.
    /// </summary>
    public void WgOpenComposer(bool subtle = false, string? text = null, WGComposeDraft? draft = null, bool refused = false, bool ags = false)
    {
        subtle |= ags;
        if (_wgComposer != null)
        {
            _wgComposer.MoveToFront();
            _wgComposer.Adopt(subtle, text);
        }
        else
        {
            var composer = new WGChatComposeWindow(this, subtle, text, draft);
            _wgComposer = composer;
            composer.OnClose += () =>
            {
                // A refused message may have opened another by now.
                if (_wgComposer == composer)
                    _wgComposer = null;

                WgComposeButton.Pressed = _wgComposer != null;
            };
            composer.OpenCentered();
        }

        WgComposeButton.Pressed = true;
        if (ags)
            _wgComposer.PickAgs();

        if (refused)
            _wgComposer.FlashRefused();
    }

    /// <summary>
    /// What the ✎ button does: opens the composer, or closes the open one, which keeps its draft as closing it any
    /// other way does.
    /// </summary>
    public void WgToggleComposer()
    {
        if (_wgComposer != null)
            _wgComposer.Close();
        else
            WgOpenComposer();

        // The click toggled the button itself; it shows whether a composer is open, whatever the click did.
        WgComposeButton.Pressed = _wgComposer != null;
    }
}
