using System.Numerics;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Systems.Chat.Controls;
using Content.Shared._WG.ChatInput;
using Content.Shared.Chat;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Input;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._WG.ChatInput;

/// <summary>
/// A larger editor for long messages, opened from beside the chat input. Buttons apply the emphasis, and a preview
/// shows the message as the chat log will, for the channel it is going to. It sends through the chat input it came
/// from, so the channel and prefixes work the same way.
/// </summary>
public sealed class WGChatComposeWindow : DefaultWindow
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    /// <summary>The chat log allows every tag, as its wraps use more than the default ones; the preview does the same.</summary>
    private static readonly Type[]? AllTags = null;

    private readonly ChatInputBox _box;
    private readonly TextEdit _text;
    private readonly Label _channel;
    private readonly Label _note;
    private readonly Label _remaining;
    private readonly RichTextLabel _preview;
    private readonly Button _send;
    private readonly List<Button> _formatButtons = new();
    private bool _sent;

    /// <summary>The text box, for tests.</summary>
    public TextEdit Editor => _text;

    /// <summary>The markup the preview last showed; empty while there is nothing to show.</summary>
    public string PreviewMarkup { get; private set; } = string.Empty;

    public WGChatComposeWindow(ChatInputBox box)
    {
        IoCManager.InjectDependencies(this);

        _box = box;
        Title = Loc.GetString("wg-chat-compose-title");
        MinSize = new Vector2(480, 400);
        SetSize = new Vector2(640, 540);

        _text = new TextEdit
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            MinHeight = 120,
            Placeholder = new Rope.Leaf(Loc.GetString("wg-chat-compose-placeholder")),
        };
        _text.TextRope = new Rope.Leaf(box.Input.Text);

        _channel = new Label { VerticalAlignment = VAlignment.Center };
        _note = new Label { Visible = false, ClipText = true, StyleClasses = { StyleNano.StyleClassLabelSubText } };
        _preview = new RichTextLabel { HorizontalExpand = true, Margin = new Thickness(8, 6) };
        _remaining = new Label { VerticalAlignment = VAlignment.Center, StyleClasses = { StyleNano.StyleClassLabelSubText } };
        _send = new Button { Text = Loc.GetString("wg-chat-compose-send"), MinWidth = 80 };

        var toolbar = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            Children =
            {
                FormatButton("bold", WGChatFormatEdit.Bold, StyleBase.ButtonOpenRight),
                FormatButton("italic", WGChatFormatEdit.Italic, StyleBase.ButtonOpenBoth),
                FormatButton("small", WGChatFormatEdit.Small, StyleBase.ButtonOpenLeft),
                new Control { HorizontalExpand = true },
                _channel,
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
                    StyleClasses = { StyleNano.StyleClassChatSubPanel },
                    Children = { _text },
                },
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

        _text.OnTextChanged += _ => Refresh();
        _text.OnKeyBindDown += args =>
        {
            if (args.Function != EngineKeyFunctions.MultilineTextSubmit)
                return;

            Send();
            args.Handle();
        };
        _send.OnPressed += _ => Send();
        _box.ChannelSelector.OnChannelSelect += OnChannelSelect;
        OnClose += KeepDraft;

        Refresh();
    }

    protected override void Opened()
    {
        base.Opened();
        _text.GrabKeyboardFocus();
        _text.CursorPosition = new TextEdit.CursorPos(_text.TextLength, TextEdit.LineBreakBias.Top);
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

    private void OnChannelSelect(ChatSelectChannel channel)
    {
        Refresh();
    }

    private void Refresh()
    {
        var text = Text;
        var remaining = _box.WgRemaining(text);
        _remaining.Text = Loc.GetString("wg-chat-compose-remaining", ("remaining", remaining));
        _remaining.FontColorOverride = remaining < 0 ? StyleNano.DangerousRedFore : null;
        _send.Disabled = remaining < 0 || string.IsNullOrWhiteSpace(text);

        var channel = _box.WgEffectiveChannel(text, out var body);
        var channelName = ChannelSelectorButton.ChannelSelectorName(channel);
        _channel.Text = Loc.GetString("wg-chat-compose-channel", ("channel", channelName));
        _channel.FontColorOverride = _box.ChannelSelector.ChannelSelectColor(channel);

        var emphasis = WGChatPreview.TakesEmphasis(channel);
        foreach (var button in _formatButtons)
        {
            button.Disabled = !emphasis;
        }

        var folded = !WGChatPreview.KeepsNewlines(channel) && body.Contains('\n');
        _note.Visible = !emphasis || folded;
        if (_note.Visible)
        {
            var id = emphasis ? "wg-chat-compose-note-folded" : folded ? "wg-chat-compose-note-plain-folded" : "wg-chat-compose-note-plain";
            _note.Text = Loc.GetString(id, ("channel", channelName));
        }

        ShowPreview(channel, body);
    }

    private void ShowPreview(ChatSelectChannel channel, string body)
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
        var color = WGChatPreview.ChannelColor(channel);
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

    private void Send()
    {
        if (_send.Disabled)
            return;

        _sent = true;
        _box.Input.SetText(Text);
        _box.Input.ForceSubmitText();
        Close();
    }

    /// <summary>Closing without sending keeps the draft in the chat input.</summary>
    private void KeepDraft()
    {
        _box.ChannelSelector.OnChannelSelect -= OnChannelSelect;
        if (!_sent)
            _box.Input.SetText(Text);
    }
}
