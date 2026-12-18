using System.Numerics;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.Subtle;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Systems.Chat;
using Content.Client.UserInterface.Systems.Chat.Controls;
using Content.Shared._WG.ChatInput;
using Content.Shared._WG.ChatLimits;
using Content.Shared._WG.Subtle;
using Content.Shared.Chat;
using Content.Shared.Input;
using Content.Shared.Radio;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Configuration;
using Robust.Shared.Input;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.ChatInput;

/// <summary>
/// How the composer was set when it sent a message: its channel, the subtle reach if it was a subtle emote, and the
/// radio channel's id if one was picked under Radio.
/// </summary>
public readonly record struct WGComposeDraft(ChatSelectChannel Channel, WGSubtleChoice? Subtle, string? Radio = null);

/// <summary>Text left in a closed composer, with the channel and radio channel's id it was set to.</summary>
public sealed record WGComposerDraft(string Text, ChatSelectChannel Channel, string? Radio);

/// <summary>
/// A larger editor for long messages, opened from beside the chat input. It picks its own channel, buttons apply the
/// emphasis, and a preview shows the message as the chat log will. For a subtle emote the channel list gives way to a
/// target list: a Subtle, or an AGS for the people around, on the same tile, or one person in view.
/// </summary>
public sealed partial class WGChatComposeWindow : DefaultWindow
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    /// <summary>The chat log allows every tag, as its wraps use more than the default ones; the preview does the same.</summary>
    private static readonly Type[]? AllTags = null;

    /// <summary>The target list's entry that goes back to the channel list.</summary>
    private const int LeaveSubtleId = 100000;

    /// <summary>The target list's heading over the people in view, and the line under it when there are none.</summary>
    private const int PeopleHeaderId = 100001;
    private const int NobodyId = 100002;

    /// <summary>How often an open Subtle composer asks the server who is in view, in seconds.</summary>
    private const float TargetRefreshInterval = 3f;

    private static readonly Color RefusedTint = Color.FromHex("#ff5a5a");

    private readonly ChatInputBox _box;
    private readonly ChatUIController _chat;
    private readonly WGSubtleClientSystem? _subtleSystem;
    private readonly TextEdit _text;
    private readonly PanelContainer _textPanel;
    private readonly WGIconOptionButton _channelPicker;
    private readonly WGIconOptionButton _reachPicker;
    private readonly Button _refresh;
    private readonly Label _override;
    private readonly Label _note;
    private readonly Label _refusal;
    private readonly Label _remaining;
    private readonly RichTextLabel _preview;
    private readonly Button _send;
    private readonly List<WGFormatButton> _formatButtons = new();

    /// <summary>The target list's entries, by their id in it.</summary>
    private readonly List<WGSubtleChoice> _reaches = new();

    /// <summary>The channel list's entries, by their id in it, and the radio channels among them.</summary>
    private readonly List<WGChannelEntry> _channels = new();
    private readonly Dictionary<string, RadioChannelPrototype> _radios = new();

    private ChatSelectChannel _picked;
    private RadioChannelPrototype? _pickedRadio;
    private float _sinceTargets;
    private WGSubtleChoice _reach = WGSubtleChoice.Subtle;
    private bool _subtle;
    private bool _sent;

    /// <summary>The frame around the editor, drawn in the AGS colour while an AGS is picked.</summary>
    private readonly StyleBoxFlat _agsFrame = new() { BorderThickness = new Thickness(2) };

    /// <summary>Whether this window has told the typing indicator the player is writing here.</summary>
    private bool _typingShown;

    /// <summary>
    /// Enter was down when the window opened, as when a Subtle sent from the chat box opens it. Its key repeats would
    /// type new lines here, so they are ignored until it is let go.
    /// </summary>
    private bool _enterHeld;

    /// <summary>The colour of an AGS, in the chat log and around the editor.</summary>
    public static readonly Color AgsColor = Color.FromHex("#e3a3c7");

    /// <summary>The frame the window opened in; the text box takes the focus a frame later, after the key that opened it.</summary>
    private uint? _openedFrame;

    /// <summary>Seconds since a refused message began its flash; negative while there is none.</summary>
    private float _flash = -1;

    /// <summary>The text box, for tests.</summary>
    public TextEdit Editor => _text;

    /// <summary>The toolbar's formatting buttons, in order, for tests.</summary>
    public IReadOnlyList<WGFormatButton> FormatButtons => _formatButtons;

    /// <summary>The markup the preview last showed; empty while there is nothing to show.</summary>
    public string PreviewMarkup { get; private set; } = string.Empty;

    /// <summary>Whether this is a subtle emote, with the target list in place of the channel list.</summary>
    public bool Subtle => _subtle;

    /// <summary>The channel picked in the channel list; a prefix typed at the start of the message still wins over it.</summary>
    public ChatSelectChannel PickedChannel => _picked;

    /// <summary>The radio channel picked under Radio; null for the headset's main channel, or off Radio.</summary>
    public RadioChannelPrototype? PickedRadio => _pickedRadio;

    /// <summary>The channel list's entries, in order, for tests.</summary>
    public IReadOnlyList<WGChannelEntry> Channels => _channels;

    /// <summary>The target list, for tests.</summary>
    public OptionButton ReachPicker => _reachPicker;

    /// <summary>The entry picked in the target list.</summary>
    public WGSubtleChoice Reach => _reach;

    /// <summary>The target list's entries, in order, for tests.</summary>
    public IReadOnlyList<WGSubtleChoice> Reaches => _reaches;

    /// <summary>Why the last try to send didn't go out; empty once the text changes.</summary>
    public string Refusal => _refusal.Visible ? _refusal.Text ?? string.Empty : string.Empty;

    /// <summary>Whether the editor is flashing at a refused message.</summary>
    public bool Flashing => _flash >= 0;

    public WGChatComposeWindow(ChatInputBox box, bool subtle = false, string? text = null, WGComposeDraft? draft = null)
    {
        IoCManager.InjectDependencies(this);

        _box = box;
        _chat = UserInterfaceManager.GetUIController<ChatUIController>();
        _entities.EntitySysManager.TryGetEntitySystem(out _subtleSystem);
        MinSize = new Vector2(560, 400);
        SetSize = new Vector2(640, 540);

        _text = new TextEdit
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            MinHeight = 120,
            Placeholder = new Rope.Leaf(Loc.GetString("wg-chat-compose-placeholder")),
        };

        _channelPicker = new WGIconOptionButton { ToolTip = Loc.GetString("wg-chat-compose-channel-tooltip"), MinWidth = 140 };
        _reachPicker = new WGIconOptionButton { ToolTip = Loc.GetString("wg-subtle-reach-tooltip"), MinWidth = 220, Visible = false };
        _refresh = new Button
        {
            Text = Loc.GetString("wg-subtle-refresh"),
            ToolTip = Loc.GetString("wg-subtle-refresh-tooltip"),
            Visible = false,
        };
        _override = new Label { Visible = false, VerticalAlignment = VAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
        _note = new Label { Visible = false, ClipText = true, StyleClasses = { StyleNano.StyleClassLabelSubText } };
        _refusal = new Label { Visible = false, ClipText = true, FontColorOverride = StyleNano.DangerousRedFore };
        _preview = new RichTextLabel { HorizontalExpand = true, Margin = new Thickness(8, 6) };
        _remaining = new Label { VerticalAlignment = VAlignment.Center, StyleClasses = { StyleNano.StyleClassLabelSubText } };
        _send = new Button { Text = Loc.GetString("wg-chat-compose-send"), MinWidth = 80 };
        _textPanel = new PanelContainer
        {
            VerticalExpand = true,
            SizeFlagsStretchRatio = 3,
            StyleClasses = { StyleNano.StyleClassChatSubPanel },
            Children = { _text },
        };

        var toolbar = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            Children =
            {
                ToolButton("bold", WGFontAwesome.Label("bold"), StyleBase.ButtonOpenRight, _ => Format(WGChatFormatEdit.Bold)),
                ToolButton("italic", WGFontAwesome.Label("italic"), StyleBase.ButtonOpenBoth, _ => Format(WGChatFormatEdit.Italic)),
                ToolButton("small", WGFormatButton.SmallIcon(), StyleBase.ButtonOpenBoth, _ => Format(WGChatFormatEdit.Small)),
                ToolButton("color", WGFormatButton.ColorIcon(_colorSwatch), StyleBase.ButtonOpenBoth, _ => ShowColors()),
                ToolButton("gradient", _gradientSwatch, StyleBase.ButtonOpenBoth, _ => ShowGradients()),
                ToolButton("effect", WGFontAwesome.Label("wand-magic-sparkles"), StyleBase.ButtonOpenLeft, ShowEffects),
                new Control { HorizontalExpand = true },
                _override,
                new Label
                {
                    Text = Loc.GetString("wg-chat-compose-to"),
                    VerticalAlignment = VAlignment.Center,
                    Margin = new Thickness(0, 0, 6, 0),
                },
                _channelPicker,
                _reachPicker,
                _refresh,
            },
        };

        var layout = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Children =
            {
                toolbar,
                new PanelContainer
                {
                    VerticalExpand = true,
                    SizeFlagsStretchRatio = 3,
                    PanelOverride = _agsFrame,
                    Children = { _textPanel },
                },
                _refusal,
                _note,
                new Label { Text = Loc.GetString("wg-chat-compose-preview"), StyleClasses = { StyleNano.StyleClassLabelSubText } },
                new PanelContainer
                {
                    VerticalExpand = true,
                    SizeFlagsStretchRatio = 2,
                    MinHeight = 80,
                    StyleClasses = { StyleNano.StyleClassChatPanel },
                    Children =
                    {
                        new ScrollContainer
                        {
                            HScrollEnabled = false,
                            HorizontalExpand = true,
                            VerticalExpand = true,
                            Children = { _preview },
                        },
                    },
                },
                new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Horizontal,
                    SeparationOverride = 8,
                    Children =
                    {
                        new Label
                        {
                            Text = Loc.GetString("wg-chat-compose-hint"),
                            HorizontalExpand = true,
                            ClipText = true,
                            VerticalAlignment = VAlignment.Center,
                            StyleClasses = { StyleNano.StyleClassLabelSubText },
                        },
                        _remaining,
                        _send,
                    },
                },
            },
        };
        Contents.AddChild(layout);

        // The channel starts as the chat box's, and is the composer's own from there. A chat box on Subtle opens a
        // subtle emote.
        var boxOnSubtle = box.ChannelSelector.SelectedChannel == ChatSelectChannel.Subtle;
        if (draft == null && boxOnSubtle)
            subtle = true;

        // A draft left in the composer comes back with its channel, and the chat box keeps what it holds.
        if (!subtle && text == null && draft == null && _chat.WgComposerDraft is { } kept)
        {
            text = kept.Text;
            draft = new WGComposeDraft(kept.Channel, null, kept.Radio);
            _chat.WgComposerDraft = null;
        }

        _picked = draft?.Channel ?? box.ChannelSelector.SelectedChannel;
        if (draft == null)
            _pickedRadio = _picked == ChatSelectChannel.Radio ? box.ChannelSelector.WgSelectedRadio : null;
        else if (draft.Value.Radio is { } radioId && _prototypes.TryIndex<RadioChannelPrototype>(radioId, out var draftRadio))
            _pickedRadio = draftRadio;

        FillChannels();
        if (draft?.Subtle is { } reach)
            _reach = reach;
        else if (_chat.WgLastSubtleChoice is { } last)
            _reach = RememberedReach(last);

        // With no draft of its own, the composer takes the chat box's, which is the composer's from then on. A subtle
        // emote only takes it from a chat box on Subtle: any other draft is bound for another channel, and stays put.
        if (text == null && (!subtle || boxOnSubtle))
        {
            text = box.Input.Text;
            box.Input.Clear();
        }

        if (subtle && string.IsNullOrEmpty(text))
        {
            text = _chat.WgSubtleDraft;
            _chat.WgSubtleDraft = string.Empty;
        }

        _text.TextRope = new Rope.Leaf(text ?? string.Empty);

        _text.OnTextChanged += _ =>
        {
            _refusal.Visible = false;
            Refresh();
            ShowTyping();
        };
        _enterHeld = EnterDown();
        _text.OnKeyBindDown += args =>
        {
            if (_enterHeld && args.Function == EngineKeyFunctions.TextNewline)
            {
                args.Handle();
                return;
            }

            // Shift+Enter starts a new line here too, as it does in the chat box.
            if (args.Function == ContentKeyFunctions.WGChatNewline)
            {
                _text.InsertAtCursor("\n");
                args.Handle();
                return;
            }

            if (args.Function == EngineKeyFunctions.TextWordBackspace && WGChatInputEdit.WordBackspace(_text))
            {
                _refusal.Visible = false;
                Refresh();
                args.Handle();
                return;
            }

            if (args.Function != EngineKeyFunctions.MultilineTextSubmit)
                return;

            Send();
            args.Handle();
        };
        _send.OnPressed += _ => Send();
        _channelPicker.OnItemSelected += args => PickEntry(args.Id);
        _reachPicker.OnItemSelected += args => PickReach(args.Id);
        _refresh.OnPressed += _ => _subtleSystem?.RequestTargets();
        if (_subtleSystem != null)
            _subtleSystem.TargetsChanged += FillReaches;
        OnClose += KeepDraft;
        OnClose += CloseStyleWindows;

        SetSubtle(subtle);
    }

    protected override void Opened()
    {
        base.Opened();
        _openedFrame = _timing.CurFrame;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (_enterHeld && !EnterDown())
            _enterHeld = false;

        // Clicking away from the editor stops the typing indicator; the next key starts it again. Moving to the chat
        // box leaves it to the chat box, which has just said it is focused.
        if (_typingShown && !_text.HasKeyboardFocus())
        {
            _typingShown = false;
            if (!InChatBox(UserInterfaceManager.KeyboardFocused))
                _chat.NotifyChatFocus(false);
        }

        // A key that opened the window types its own character this frame, so the text box is focused after it.
        if (_openedFrame is { } opened && _timing.CurFrame != opened)
        {
            _openedFrame = null;
            _text.GrabKeyboardFocus();
            _text.CursorPosition = new TextEdit.CursorPos(_text.TextLength, TextEdit.LineBreakBias.Top);
        }

        // People walk in and out of view while an emote is written.
        if (_subtle && _subtleSystem != null)
        {
            _sinceTargets += args.DeltaSeconds;
            if (_sinceTargets >= TargetRefreshInterval)
            {
                _sinceTargets = 0;
                _subtleSystem.RequestTargets();
            }
        }

        if (_flash < 0)
            return;

        _flash += args.DeltaSeconds;
        var strength = WGChatFlash.Strength(_flash);
        if (strength <= 0)
        {
            _flash = -1;
            _textPanel.Modulate = Color.White;
            _text.Margin = default;
            return;
        }

        _textPanel.Modulate = Color.InterpolateBetween(Color.White, RefusedTint, strength);
        // The text keeps its width while it shakes: what the left margin adds, the right one takes back.
        var offset = WGChatFlash.Offset(_flash);
        _text.Margin = new Thickness(offset, 0, -offset, 0);
    }

    private string Text => Rope.Collapse(_text.TextRope);

    /// <summary>A formatting button of the toolbar. It shows only an icon, so its tooltip starts with its name.</summary>
    private WGFormatButton ToolButton(string key, Control icon, string styleClass, Action<Control> pressed)
    {
        var button = new WGFormatButton(icon, styleClass) { ToolTip = Loc.GetString($"wg-chat-compose-{key}-tooltip") };
        button.OnPressed += _ => pressed(button);
        _formatButtons.Add(button);
        return button;
    }

    /// <summary>Puts one kind of emphasis on the selection, or takes it off; see <see cref="WGChatFormatEdit"/>.</summary>
    public void Format(char delimiter)
    {
        SetText(WGChatFormatEdit.Toggle(Text, _text.SelectionLower.Index, _text.SelectionUpper.Index, delimiter));
    }

    /// <summary>
    /// Lists the channels the player can send on and their radio channels under Radio, in the order the chat box's
    /// channel list has them (<see cref="WGChatChannelOrder"/>), and shows the picked one.
    /// </summary>
    private void FillChannels()
    {
        _channelPicker.Clear();
        _channels.Clear();
        _radios.Clear();

        var radioIds = new List<string>();
        foreach (var radio in _chat.WgRadioChannels())
        {
            _radios[radio.ID] = radio;
            radioIds.Add(radio.ID);
        }

        // A radio channel the headset no longer has falls back to its main one.
        if (_pickedRadio != null && !_radios.ContainsKey(_pickedRadio.ID))
            _pickedRadio = null;

        // The chat box's channel is listed even if it can't be used now, as the chat box shows it too.
        // Each entry looks as its row in the chat box's channel list does: its icon, colours and description.
        foreach (var entry in WGChatChannelOrder.Build(_chat.SelectableChannels | _picked, radioIds))
        {
            if (entry.Radio != null && _radios.TryGetValue(entry.Radio, out var radio))
            {
                var radioName = Loc.GetString(radio.Name);
                _channelPicker.AddItem(
                    Loc.GetString("wg-chat-selector-radio-row", ("key", radio.KeyCode), ("name", radioName)),
                    _channels.Count,
                    new WGOptionLook(
                        Loc.GetString("wg-chat-selector-radio-row-tooltip", ("name", radioName)),
                        radio.Color,
                        new Control[] { WGChatChannelIcons.Glyph(WGChatChannelIcons.Get(radio)) }));
            }
            else
            {
                Loc.TryGetString($"wg-chat-channel-desc-{entry.Channel}", out var description);
                _channelPicker.AddItem(
                    ChannelSelectorButton.ChannelSelectorName(entry.Channel),
                    _channels.Count,
                    new WGOptionLook(
                        description,
                        Icons: new Control[] { WGChatChannelIcons.Glyph(WGChatChannelIcons.Get(entry.Channel)) },
                        IconColor: ((ChatChannel) entry.Channel).TextColor()));
            }

            _channels.Add(entry);
        }

        // Subtle has the target list instead, so the channel list never rests on it.
        var picked = _picked == ChatSelectChannel.Subtle ? -1 : FindEntry(_picked, _pickedRadio?.ID);
        if (picked < 0)
        {
            picked = _channels.FindIndex(entry => entry.Channel != ChatSelectChannel.Subtle);
            if (picked < 0)
                return;

            _picked = _channels[picked].Channel;
            _pickedRadio = null;
        }

        _channelPicker.SelectId(picked);
    }

    private int FindEntry(ChatSelectChannel channel, string? radio)
    {
        return _channels.FindIndex(entry => entry.Channel == channel && entry.Radio == radio);
    }

    /// <summary>Picks where the message goes. Subtle swaps the channel list for the target list.</summary>
    public void PickChannel(ChatSelectChannel channel)
    {
        if (channel == ChatSelectChannel.Subtle)
            SetSubtle(true);
        else
            PickEntry(FindEntry(channel, null));
    }

    /// <summary>Picks Radio on one of the player's radio channels, by its prototype id.</summary>
    public void PickRadio(string radio)
    {
        PickEntry(FindEntry(ChatSelectChannel.Radio, radio));
    }

    private void PickEntry(int id)
    {
        if (id < 0 || id >= _channels.Count)
            return;

        var entry = _channels[id];
        if (entry.Channel == ChatSelectChannel.Subtle)
        {
            SetSubtle(true);
            return;
        }

        _channelPicker.SelectId(id);
        _picked = entry.Channel;
        _pickedRadio = entry.Radio != null ? _radios.GetValueOrDefault(entry.Radio) : null;
        Refresh();
    }

    /// <summary>
    /// Lists who a subtle emote can go to: a Subtle, an AGS for the tiles around or the sender's own, and under
    /// their own heading an AGS for each person the server says is in view, or a line saying there is nobody. A
    /// person picked earlier stays listed after walking out of view, so the choice never slides to a wider one; the
    /// server refuses the message if they are still gone when it is sent.
    /// </summary>
    private void FillReaches()
    {
        _reaches.Clear();
        _reaches.Add(WGSubtleChoice.Subtle);
        _reaches.Add(new WGSubtleChoice(true, WGAgsReach.Near, NetEntity.Invalid, null));
        _reaches.Add(new WGSubtleChoice(true, WGAgsReach.SameTile, NetEntity.Invalid, null));
        if (_subtleSystem != null)
        {
            foreach (var target in _subtleSystem.Targets)
            {
                _reaches.Add(new WGSubtleChoice(true, WGAgsReach.Person, target.Entity, target.Name));
            }
        }

        var picked = _reaches.FindIndex(choice => choice.SameAs(_reach));
        if (picked < 0)
        {
            _reaches.Add(_reach);
            picked = _reaches.Count - 1;
        }

        // The ranges first, then the people under a heading of their own, so picking one person is easy to find.
        _reachPicker.Clear();
        for (var i = 0; i < _reaches.Count; i++)
        {
            if (i == WGSubtleChoice.Ranges)
                AddReachLabel("wg-subtle-reach-people", PeopleHeaderId);

            _reachPicker.AddItem(ReachName(_reaches[i]), i, ReachLook(_reaches[i]));
        }

        if (_reaches.Count == WGSubtleChoice.Ranges)
        {
            AddReachLabel("wg-subtle-reach-people", PeopleHeaderId);
            AddReachLabel("wg-subtle-reach-nobody", NobodyId);
        }

        _reachPicker.AddItem(Loc.GetString("wg-subtle-reach-leave"), LeaveSubtleId, new WGOptionLook(Loc.GetString("wg-subtle-reach-leave-tooltip")));
        _reachPicker.SelectId(picked);
        _reach = _reaches[picked];
    }

    /// <summary>A line of the target list that only says something, and can't be picked.</summary>
    private void AddReachLabel(string locId, int id)
    {
        _reachPicker.AddItem(Loc.GetString(locId), id);
        _reachPicker.SetItemDisabled(_reachPicker.GetIdx(id), true);
    }

    /// <summary>
    /// How an entry of the target list looks: a Subtle with Subtle's icon, an AGS with a crossed-out sign and a ghost
    /// in the AGS colour, as no ghost sees it; each says who does in its tooltip.
    /// </summary>
    private static WGOptionLook ReachLook(WGSubtleChoice choice)
    {
        if (!choice.Ags)
        {
            return new WGOptionLook(
                Loc.GetString("wg-subtle-reach-subtle-tooltip"),
                Icons: new Control[] { WGChatChannelIcons.Glyph(WGChatChannelIcons.Get(ChatSelectChannel.Subtle)) },
                IconColor: ChatChannelExtensions.SubtleColor);
        }

        var tooltip = choice.Reach switch
        {
            WGAgsReach.SameTile => Loc.GetString("wg-subtle-reach-tile-tooltip"),
            WGAgsReach.Person => Loc.GetString("wg-subtle-reach-person-tooltip", ("name", choice.Name ?? string.Empty)),
            _ => Loc.GetString("wg-subtle-reach-near-tooltip"),
        };

        return new WGOptionLook(
            tooltip,
            Icons: new Control[] { new WGCrossOutGlyph(), WGChatChannelIcons.Glyph(WGChatChannelIcons.Get(WGChatChannelIcons.Ghost)) },
            IconColor: AgsColor);
    }

    /// <summary>Tints each list's face as the chat box's channel selector would be for what it shows.</summary>
    private void TintPickers()
    {
        _channelPicker.Modulate = _pickedRadio?.Color ?? _box.ChannelSelector.ChannelSelectColor(_picked);
        _reachPicker.Modulate = _reach.Ags ? AgsColor : ChatChannelExtensions.SubtleColor;
    }

    private static string ReachName(WGSubtleChoice choice)
    {
        if (!choice.Ags)
            return Loc.GetString("wg-subtle-reach-subtle");

        return choice.Reach switch
        {
            WGAgsReach.SameTile => Loc.GetString("wg-subtle-reach-tile"),
            WGAgsReach.Person => Loc.GetString("wg-subtle-reach-person", ("name", choice.Name ?? string.Empty)),
            _ => Loc.GetString("wg-subtle-reach-near"),
        };
    }

    /// <summary>Picks an entry of the target list by its id; the last entry goes back to the channel list.</summary>
    public void PickReach(int id)
    {
        if (id == LeaveSubtleId)
        {
            SetSubtle(false);
            return;
        }

        if (id < 0 || id >= _reaches.Count)
            return;

        _reachPicker.SelectId(id);
        _reach = _reaches[id];
        _chat.WgLastSubtleChoice = _reach;
        Refresh();
    }

    /// <summary>
    /// Turns the composer to an AGS, as the AGS key does: an AGS already picked stays, anything else becomes an AGS
    /// for the tiles around.
    /// </summary>
    public void PickAgs()
    {
        if (!_subtle)
            SetSubtle(true);

        if (_reach.Ags)
            return;

        _reach = new WGSubtleChoice(true, WGAgsReach.Near, NetEntity.Invalid, null);
        FillReaches();
        Refresh();
    }

    /// <summary>
    /// The target the last subtle emote was set to, for a new one. A person no longer in view gives way to an AGS for
    /// the tiles around, so the emote stays hidden from ghosts.
    /// </summary>
    private WGSubtleChoice RememberedReach(WGSubtleChoice last)
    {
        if (!last.Ags || last.Reach != WGAgsReach.Person)
            return last;

        if (_subtleSystem != null)
        {
            foreach (var target in _subtleSystem.Targets)
            {
                if (target.Entity == last.Target)
                    return last;
            }
        }

        return new WGSubtleChoice(true, WGAgsReach.Near, NetEntity.Invalid, null);
    }

    /// <summary>Whether Enter is down, by either of the functions bound to it.</summary>
    private bool EnterDown()
    {
        foreach (var function in new[] { EngineKeyFunctions.TextNewline, EngineKeyFunctions.TextSubmit })
        {
            foreach (var binding in _input.GetKeyBindings(function))
            {
                if (binding.State == BoundKeyState.Down)
                    return true;
            }
        }

        return false;
    }

    /// <summary>Whether <paramref name="control"/> is part of the chat box this window writes for.</summary>
    private bool InChatBox(Control? control)
    {
        for (var at = control; at != null; at = at.Parent)
        {
            if (at == _box)
                return true;
        }

        return false;
    }

    /// <summary>Shows the typing indicator while the player writes here, as the chat box does.</summary>
    private void ShowTyping()
    {
        if (!_typingShown)
        {
            _typingShown = true;
            _chat.NotifyChatFocus(true);
        }

        _chat.NotifyChatTextChange();
    }

    /// <summary>Turns the composer into a subtle emote's, with the target list where the channel list was, or back.</summary>
    public void SetSubtle(bool subtle)
    {
        _subtle = subtle;
        _channelPicker.Visible = !subtle;
        _reachPicker.Visible = subtle;
        _refresh.Visible = subtle;
        if (subtle)
        {
            FillReaches();
            _sinceTargets = 0;
            _subtleSystem?.RequestTargets();
        }
        else
        {
            FillChannels();
        }

        Refresh();
    }

    /// <summary>
    /// Takes a request to open the composer while it is open: it becomes a subtle emote's if asked, and text sent
    /// along is added on a new line.
    /// </summary>
    public void Adopt(bool subtle, string? text)
    {
        if (subtle && !_subtle)
            SetSubtle(true);

        if (string.IsNullOrEmpty(text))
            return;

        var current = Text;
        _text.TextRope = new Rope.Leaf(current.Length == 0 ? text : $"{current}\n{text}");
        _text.CursorPosition = new TextEdit.CursorPos(_text.TextLength, TextEdit.LineBreakBias.Top);
        Refresh();
    }

    /// <summary>The channel the message will go to and its text without a prefix; a subtle emote takes no prefix.</summary>
    private ChatSelectChannel EffectiveChannel(string text, out string body, out bool overridden, out RadioChannelPrototype? radio)
    {
        overridden = false;
        radio = null;
        if (_subtle)
        {
            body = text.Trim();
            return ChatSelectChannel.Subtle;
        }

        var (prefixChannel, stripped, prefixRadio, _) = _chat.SplitInputContents(text);
        body = stripped;
        if (prefixChannel == ChatSelectChannel.None)
        {
            radio = _picked == ChatSelectChannel.Radio ? _pickedRadio : null;
            return _picked;
        }

        radio = prefixRadio;
        overridden = prefixChannel != _picked || prefixRadio != null && prefixRadio != _pickedRadio;
        return prefixChannel;
    }

    private void Refresh()
    {
        var text = Text;
        var channel = EffectiveChannel(text, out var body, out var overridden, out var radio);
        var remaining = WGChatLimits.MaxFor(_cfg, channel) - body.Length;
        _remaining.Text = Loc.GetString("wg-chat-compose-remaining", ("remaining", remaining));
        _remaining.FontColorOverride = remaining < 0 ? StyleNano.DangerousRedFore : null;

        var channelName = radio != null ? Loc.GetString(radio.Name) : ChannelSelectorButton.ChannelSelectorName(channel);
        _override.Visible = overridden;
        if (overridden)
        {
            _override.Text = Loc.GetString("wg-chat-selector-override", ("name", channelName));
            _override.FontColorOverride = radio?.Color ?? _box.ChannelSelector.ChannelSelectColor(channel);
        }

        var emphasis = WGChatPreview.TakesEmphasis(channel);
        foreach (var button in _formatButtons)
        {
            button.Disabled = !emphasis;
        }

        var folded = !WGChatPreview.KeepsNewlines(channel) && body.Contains('\n');
        _note.Visible = _subtle || !emphasis || folded;
        // An AGS says so in the title and in a frame of its colour around the editor.
        var ags = _subtle && _reach.Ags;
        Title = Loc.GetString(ags ? "wg-ags-compose-title" : _subtle ? "wg-subtle-compose-title" : "wg-chat-compose-title");
        _agsFrame.BorderColor = ags ? AgsColor : Color.Transparent;
        TintPickers();
        _note.FontColorOverride = ags ? AgsColor : null;

        if (_subtle)
        {
            _note.Text = Loc.GetString(_reach.Ags ? "wg-subtle-note" : "wg-subtle-note-ghosts");
        }
        else if (_note.Visible)
        {
            var id = emphasis ? "wg-chat-compose-note-folded" : folded ? "wg-chat-compose-note-plain-folded" : "wg-chat-compose-note-plain";
            _note.Text = Loc.GetString(id, ("channel", channelName));
        }

        ShowPreview(channel, body, radio);
    }

    private void ShowPreview(ChatSelectChannel channel, string body, RadioChannelPrototype? radio)
    {
        var preview = new FormattedMessage();
        if (string.IsNullOrWhiteSpace(body))
        {
            PreviewMarkup = string.Empty;
            preview.PushColor(Color.Gray);
            preview.AddText(Loc.GetString("wg-chat-compose-preview-empty"));
            preview.Pop();
            _preview.SetMessage(preview, AllTags);
            return;
        }

        // Laid out as the chat log lays a line out: the channel's colour around the wrapped message.
        var color = radio?.Color ?? WGChatPreview.ChannelColor(channel);
        try
        {
            PreviewMarkup = WGChatPreview.Markup(channel, body, _entities, _player, _prototypes, _cfg);
            preview.PushColor(color);
            preview.AddMarkupOrThrow(PreviewMarkup);
            preview.Pop();
        }
        catch (Exception)
        {
            PreviewMarkup = FormattedMessage.EscapeText(body);
            preview = new FormattedMessage();
            preview.PushColor(color);
            preview.AddText(body);
            preview.Pop();
        }

        _preview.SetMessage(preview, AllTags);
    }

    /// <summary>
    /// Sends the message and closes. One the client can tell won't go out stays, with the reason under the editor,
    /// which flashes; one the server refuses comes back the same way, see <see cref="ChatUIController.WgOnRefused"/>.
    /// </summary>
    public void Send()
    {
        if (!_chat.WgSendComposed(_box, Text, _picked, _subtle ? _reach : null, out var refusal, _pickedRadio))
        {
            _refusal.Text = refusal;
            _refusal.Visible = true;
            FlashRefused();
            return;
        }

        _sent = true;
        if (_subtle)
            _chat.WgLastSubtleChoice = _reach;

        Close();
    }

    /// <summary>Flashes the editor red and shakes its text for a moment: the message wasn't sent, and is still here.</summary>
    public void FlashRefused()
    {
        _flash = 0;
        _textPanel.Modulate = RefusedTint;
    }

    /// <summary>
    /// Closing without sending keeps the draft in the composer, apart from the chat box: with the channel it was
    /// written for (<see cref="ChatUIController.WgComposerDraft"/>), or aside for the next subtle emote.
    /// </summary>
    private void KeepDraft()
    {
        if (_subtleSystem != null)
            _subtleSystem.TargetsChanged -= FillReaches;

        if (_typingShown)
        {
            _typingShown = false;
            if (!InChatBox(UserInterfaceManager.KeyboardFocused))
                _chat.NotifyChatFocus(false);
        }

        var text = Text;
        if (_sent || text.Length == 0)
            return;

        if (_subtle)
        {
            _chat.WgSubtleDraft = text;
            return;
        }

        // Kept for the next composer, never put back in the chat box. One left by an earlier composer, as when a
        // refused message reopened this one, is kept above it rather than lost.
        if (_chat.WgComposerDraft is { Text.Length: > 0 } earlier)
            text = $"{earlier.Text}\n{text}";

        _chat.WgComposerDraft = new WGComposerDraft(text, _picked, _picked == ChatSelectChannel.Radio ? _pickedRadio?.ID : null);
    }
}
