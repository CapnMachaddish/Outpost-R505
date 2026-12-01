using System.Numerics;
using Content.Client._WG.Subtle;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Systems.Chat;
using Content.Client.UserInterface.Systems.Chat.Controls;
using Content.Shared._WG.ChatInput;
using Content.Shared._WG.ChatLimits;
using Content.Shared._WG.Subtle;
using Content.Shared.Chat;
using Content.Shared.Radio;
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

/// <summary>
/// A larger editor for long messages, opened from beside the chat input. It picks its own channel, buttons apply the
/// emphasis, and a preview shows the message as the chat log will. For a subtle emote the channel list gives way to a
/// target list: a Subtle, or a Subtler for the people around, on the same tile, or one person in view.
/// </summary>
public sealed partial class WGChatComposeWindow : DefaultWindow
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IGameTiming _timing = default!;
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
    private readonly OptionButton _channelPicker;
    private readonly OptionButton _reachPicker;
    private readonly Button _refresh;
    private readonly Label _override;
    private readonly Label _note;
    private readonly Label _refusal;
    private readonly Label _remaining;
    private readonly RichTextLabel _preview;
    private readonly Button _send;
    private readonly List<Button> _formatButtons = new();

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

    /// <summary>The frame the window opened in; the text box takes the focus a frame later, after the key that opened it.</summary>
    private uint? _openedFrame;

    /// <summary>Seconds since a refused message began its flash; negative while there is none.</summary>
    private float _flash = -1;

    /// <summary>The text box, for tests.</summary>
    public TextEdit Editor => _text;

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
        MinSize = new Vector2(480, 400);
        SetSize = new Vector2(640, 540);

        _text = new TextEdit
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            MinHeight = 120,
            Placeholder = new Rope.Leaf(Loc.GetString("wg-chat-compose-placeholder")),
        };

        _channelPicker = new OptionButton { ToolTip = Loc.GetString("wg-chat-compose-channel-tooltip"), MinWidth = 140 };
        _reachPicker = new OptionButton { ToolTip = Loc.GetString("wg-subtle-reach-tooltip"), MinWidth = 220, Visible = false };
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
                FormatButton("bold", WGChatFormatEdit.Bold, StyleBase.ButtonOpenRight),
                FormatButton("italic", WGChatFormatEdit.Italic, StyleBase.ButtonOpenBoth),
                FormatButton("small", WGChatFormatEdit.Small, StyleBase.ButtonOpenLeft),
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
                _textPanel,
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

        _picked = draft?.Channel ?? box.ChannelSelector.SelectedChannel;
        if (draft == null)
            _pickedRadio = _picked == ChatSelectChannel.Radio ? box.ChannelSelector.WgSelectedRadio : null;
        else if (draft.Value.Radio is { } radioId && _prototypes.TryIndex<RadioChannelPrototype>(radioId, out var draftRadio))
            _pickedRadio = draftRadio;

        FillChannels();
        if (draft?.Subtle is { } reach)
            _reach = reach;

        // The composer takes the chat box's draft, and closing it gives the draft back. A subtle emote only takes it
        // from a chat box on Subtle: any other draft is bound for another channel, and stays where it is.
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
        };
        _text.OnKeyBindDown += args =>
        {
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

    private Button FormatButton(string key, char delimiter, string styleClass)
    {
        var button = new Button
        {
            Text = Loc.GetString($"wg-chat-compose-{key}"),
            ToolTip = Loc.GetString($"wg-chat-compose-{key}-tooltip"),
            MinWidth = 64,
            StyleClasses = { styleClass },
        };
        button.OnPressed += _ => Format(delimiter);
        _formatButtons.Add(button);
        return button;
    }

    /// <summary>Puts one kind of emphasis on the selection, or takes it off; see <see cref="WGChatFormatEdit"/>.</summary>
    public void Format(char delimiter)
    {
        var result = WGChatFormatEdit.Toggle(Text, _text.SelectionLower.Index, _text.SelectionUpper.Index, delimiter);
        _text.TextRope = new Rope.Leaf(result.Text);
        // Setting the cursor collapses the selection onto it, so the cursor goes first.
        _text.CursorPosition = new TextEdit.CursorPos(result.SelectionEnd, TextEdit.LineBreakBias.Top);
        _text.SelectionStart = new TextEdit.CursorPos(result.SelectionStart, TextEdit.LineBreakBias.Top);
        // The button took the focus when it was clicked.
        _text.GrabKeyboardFocus();
        Refresh();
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
        foreach (var entry in WGChatChannelOrder.Build(_chat.SelectableChannels | _picked, radioIds))
        {
            var name = entry.Radio != null && _radios.TryGetValue(entry.Radio, out var radio)
                ? Loc.GetString("wg-chat-selector-radio-row", ("key", radio.KeyCode), ("name", Loc.GetString(radio.Name)))
                : ChannelSelectorButton.ChannelSelectorName(entry.Channel);
            _channelPicker.AddItem(name, _channels.Count);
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
    /// Lists who a subtle emote can go to: a Subtle, a Subtler for the tiles around or the sender's own, and under
    /// their own heading a Subtler for each person the server says is in view, or a line saying there is nobody. A
    /// person picked earlier stays listed after walking out of view, so the choice never slides to a wider one; the
    /// server refuses the message if they are still gone when it is sent.
    /// </summary>
    private void FillReaches()
    {
        _reaches.Clear();
        _reaches.Add(WGSubtleChoice.Subtle);
        _reaches.Add(new WGSubtleChoice(true, WGSubtlerReach.Near, NetEntity.Invalid, null));
        _reaches.Add(new WGSubtleChoice(true, WGSubtlerReach.SameTile, NetEntity.Invalid, null));
        if (_subtleSystem != null)
        {
            foreach (var target in _subtleSystem.Targets)
            {
                _reaches.Add(new WGSubtleChoice(true, WGSubtlerReach.Person, target.Entity, target.Name));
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

            _reachPicker.AddItem(ReachName(_reaches[i]), i);
        }

        if (_reaches.Count == WGSubtleChoice.Ranges)
        {
            AddReachLabel("wg-subtle-reach-people", PeopleHeaderId);
            AddReachLabel("wg-subtle-reach-nobody", NobodyId);
        }

        _reachPicker.AddItem(Loc.GetString("wg-subtle-reach-leave"), LeaveSubtleId);
        _reachPicker.SelectId(picked);
        _reach = _reaches[picked];
    }

    /// <summary>A line of the target list that only says something, and can't be picked.</summary>
    private void AddReachLabel(string locId, int id)
    {
        _reachPicker.AddItem(Loc.GetString(locId), id);
        _reachPicker.SetItemDisabled(_reachPicker.GetIdx(id), true);
    }

    private static string ReachName(WGSubtleChoice choice)
    {
        if (!choice.Subtler)
            return Loc.GetString("wg-subtle-reach-subtle");

        return choice.Reach switch
        {
            WGSubtlerReach.SameTile => Loc.GetString("wg-subtle-reach-tile"),
            WGSubtlerReach.Person => Loc.GetString("wg-subtle-reach-person", ("name", choice.Name ?? string.Empty)),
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
        Refresh();
    }

    /// <summary>Turns the composer into a subtle emote's, with the target list where the channel list was, or back.</summary>
    public void SetSubtle(bool subtle)
    {
        _subtle = subtle;
        _channelPicker.Visible = !subtle;
        _reachPicker.Visible = subtle;
        _refresh.Visible = subtle;
        Title = Loc.GetString(subtle ? "wg-subtle-compose-title" : "wg-chat-compose-title");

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
        if (_subtle)
        {
            _note.Text = Loc.GetString(_reach.Subtler ? "wg-subtle-note" : "wg-subtle-note-ghosts");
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
            PreviewMarkup = WGChatPreview.Markup(channel, body, _entities, _player, _prototypes);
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
        Close();
    }

    /// <summary>Flashes the editor red and shakes its text for a moment: the message wasn't sent, and is still here.</summary>
    public void FlashRefused()
    {
        _flash = 0;
        _textPanel.Modulate = RefusedTint;
    }

    /// <summary>
    /// Closing without sending keeps the draft: in the chat input, along with the channel it was written for, or
    /// aside for the next subtle emote, which must not end up on another channel.
    /// </summary>
    private void KeepDraft()
    {
        if (_subtleSystem != null)
            _subtleSystem.TargetsChanged -= FillReaches;

        var text = Text;
        if (_sent || text.Length == 0)
            return;

        if (_subtle)
        {
            _chat.WgSubtleDraft = text;
            return;
        }

        _box.Input.SetText(text);
        if ((_chat.SelectableChannels & _picked) == 0)
            return;

        var selector = _box.ChannelSelector;
        if (_picked != ChatSelectChannel.Radio)
        {
            if (_picked != selector.SelectedChannel)
                selector.Select(_picked);
        }
        else if (selector.SelectedChannel != ChatSelectChannel.Radio || selector.WgSelectedRadio != _pickedRadio)
        {
            selector.WgSelectRadio(_pickedRadio);
        }
    }
}
