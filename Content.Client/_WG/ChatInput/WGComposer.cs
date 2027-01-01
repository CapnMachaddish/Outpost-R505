using Content.Client._WG.FontAwesome;
using Content.Client.Stylesheets;
using Content.Shared._WG.ChatInput;
using Content.Shared.Input;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.ChatInput;

/// <summary>
/// A multi-line message editor: emphasis buttons over the text, an optional preview under it, a letters-left counter
/// and Send. Ctrl+Enter sends and Shift+Enter starts a new line; with <see cref="EnterSends"/>, Enter sends too.
/// </summary>
public sealed partial class WGComposer : Control
{
    [Dependency] private IInputManager _input = default!;

    /// <summary>The chat log allows every tag, as its wraps use more than the default ones; the preview does the same.</summary>
    private static readonly Type[]? AllTags = null;

    private static readonly Color RefusedTint = Color.FromHex("#ff5a5a");

    private readonly BoxContainer _layout;
    private readonly TextEdit _text;
    private readonly PanelContainer _textPanel;
    private readonly PanelContainer _frame;
    private readonly Label _previewHeader;
    private readonly PanelContainer _previewPanel;
    private readonly RichTextLabel _preview;
    private readonly Label _hint;
    private readonly Label _remaining;
    private readonly Button _send;

    /// <summary>Controls added under the editor, so the next one goes below them.</summary>
    private int _underEditor;

    private int _maxLength;
    private bool _showPreview = true;
    private Color? _previewColor;
    private Func<string, string>? _markupFor;
    private Func<string, int>? _measure;
    private bool _refreshing;

    /// <summary>
    /// Enter was down when the composer was made, as when a Subtle sent from the chat box opens one. Its key repeats
    /// would type new lines here, so they are ignored until it is let go.
    /// </summary>
    private bool _enterHeld;

    /// <summary>Seconds since a refused message began its flash; negative while there is none.</summary>
    private float _flash = -1;

    /// <summary>Raised when the player changes the text, by typing or with a button; not when <see cref="Text"/> is set.</summary>
    public event Action? OnTextChanged;

    /// <summary>Raised with the text when the player sends it. The composer keeps the text; the host clears it.</summary>
    public event Action<string>? OnSend;

    /// <summary>Raised at the start of each <see cref="Refresh"/>, so a host can set the limit and preview colour for the text.</summary>
    public event Action? OnRefresh;

    /// <summary>The text box.</summary>
    public TextEdit Editor => _text;

    /// <summary>The frame around the text box; a host can give it a <see cref="PanelContainer.PanelOverride"/>.</summary>
    public PanelContainer Frame => _frame;

    /// <summary>The row over the text box: <see cref="FormatButtons"/>, then a gap, then whatever a host adds.</summary>
    public BoxContainer Toolbar { get; }

    /// <summary>
    /// The emphasis buttons, then any a host adds with <see cref="AddFormatButton"/>. A host disables them where
    /// formatting doesn't apply.
    /// </summary>
    public List<WGFormatButton> FormatButtons { get; } = new();

    /// <summary>Whether plain Enter sends, as in a one-line chat box. Ctrl+Enter always does.</summary>
    public bool EnterSends { get; set; }

    /// <summary>The markup the preview last showed; empty while there is nothing to show.</summary>
    public string PreviewMarkup { get; private set; } = string.Empty;

    /// <summary>Whether the editor is flashing at a refused message.</summary>
    public bool Flashing => _flash >= 0;

    /// <summary>The text; setting it puts the cursor at the end.</summary>
    public string Text
    {
        get => Rope.Collapse(_text.TextRope);
        set
        {
            _text.TextRope = new Rope.Leaf(value);
            _text.CursorPosition = new TextEdit.CursorPos(_text.TextLength, TextEdit.LineBreakBias.Top);
            Refresh();
        }
    }

    /// <summary>The most letters a message may have; the counter shows how many are left. Zero hides the counter.</summary>
    public int MaxLength
    {
        get => _maxLength;
        set
        {
            _maxLength = value;
            Changed();
        }
    }

    /// <summary>How many letters of the text count against <see cref="MaxLength"/>; null counts them all.</summary>
    public Func<string, int>? CountLetters
    {
        get => _measure;
        set
        {
            _measure = value;
            Changed();
        }
    }

    /// <summary>Whether the preview shows under the text box.</summary>
    public bool ShowPreview
    {
        get => _showPreview;
        set
        {
            _showPreview = value;
            _previewHeader.Visible = value;
            _previewPanel.Visible = value;
            Changed();
        }
    }

    /// <summary>
    /// Turns the text into the preview's markup; empty for nothing to show. Null shows the text as typed, with no
    /// formatting.
    /// </summary>
    public Func<string, string>? MarkupFor
    {
        get => _markupFor;
        set
        {
            _markupFor = value;
            Changed();
        }
    }

    /// <summary>The colour of the preview's text; null leaves the panel's own.</summary>
    public Color? PreviewColor
    {
        get => _previewColor;
        set
        {
            _previewColor = value;
            Changed();
        }
    }

    /// <summary>The line beside the counter, as for how to send.</summary>
    public string? Hint
    {
        get => _hint.Text;
        set => _hint.Text = value;
    }

    /// <summary>The send button's label.</summary>
    public string SendText
    {
        get => _send.Text ?? string.Empty;
        set => _send.Text = value;
    }

    /// <summary>The grey text the empty box shows.</summary>
    public string Placeholder
    {
        get => _text.Placeholder is { } placeholder ? Rope.Collapse(placeholder) : string.Empty;
        set => _text.Placeholder = new Rope.Leaf(value);
    }

    public WGComposer()
    {
        IoCManager.InjectDependencies(this);

        HorizontalExpand = true;
        VerticalExpand = true;

        _text = new TextEdit
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            MinHeight = 120,
        };

        _preview = new RichTextLabel { HorizontalExpand = true, Margin = new Thickness(8, 6) };
        _hint = new Label
        {
            HorizontalExpand = true,
            ClipText = true,
            VerticalAlignment = VAlignment.Center,
            StyleClasses = { StyleNano.StyleClassLabelSubText },
        };
        _remaining = new Label { VerticalAlignment = VAlignment.Center, Visible = false, StyleClasses = { StyleNano.StyleClassLabelSubText } };
        _send = new Button { Text = Loc.GetString("wg-chat-compose-send"), MinWidth = 80 };
        _textPanel = new PanelContainer
        {
            VerticalExpand = true,
            SizeFlagsStretchRatio = 3,
            StyleClasses = { StyleNano.StyleClassChatSubPanel },
            Children = { _text },
        };
        _frame = new PanelContainer
        {
            VerticalExpand = true,
            SizeFlagsStretchRatio = 3,
            Children = { _textPanel },
        };

        Toolbar = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            Children = { new Control { HorizontalExpand = true } },
        };
        AddFormatButton("bold", WGFontAwesome.Label("bold"), _ => Format(WGChatFormatEdit.Bold));
        AddFormatButton("italic", WGFontAwesome.Label("italic"), _ => Format(WGChatFormatEdit.Italic));
        AddFormatButton("small", WGFormatButton.SmallIcon(), _ => Format(WGChatFormatEdit.Small));

        _previewHeader = new Label { Text = Loc.GetString("wg-chat-compose-preview"), StyleClasses = { StyleNano.StyleClassLabelSubText } };
        _previewPanel = new PanelContainer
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
        };

        _layout = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Children =
            {
                Toolbar,
                _frame,
                _previewHeader,
                _previewPanel,
                new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Horizontal,
                    SeparationOverride = 8,
                    Children =
                    {
                        _hint,
                        _remaining,
                        _send,
                    },
                },
            },
        };
        AddChild(_layout);

        _text.OnTextChanged += _ => Changed(true);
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
                Changed(true);
                args.Handle();
                return;
            }

            if (args.Function != EngineKeyFunctions.MultilineTextSubmit
                && !(EnterSends && args.Function == EngineKeyFunctions.TextNewline))
                return;

            Send();
            args.Handle();
        };
        _send.OnPressed += _ => Send();

        Refresh();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (_enterHeld && !EnterDown())
            _enterHeld = false;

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

    /// <summary>Sends the text to <see cref="OnSend"/>, as Send and the send keys do.</summary>
    public void Send()
    {
        OnSend?.Invoke(Text);
    }

    /// <summary>Empties the text box.</summary>
    public void Clear()
    {
        Text = string.Empty;
    }

    /// <summary>Gives the text box the keyboard focus, with the cursor at the end.</summary>
    public void FocusEditor()
    {
        _text.GrabKeyboardFocus();
        _text.CursorPosition = new TextEdit.CursorPos(_text.TextLength, TextEdit.LineBreakBias.Top);
    }

    /// <summary>Adds a control under the text box and over the preview, below any added before it.</summary>
    public void AddUnderEditor(Control control)
    {
        _layout.AddChild(control);
        control.SetPositionInParent(_frame.GetPositionInParent() + 1 + _underEditor);
        _underEditor++;
    }

    /// <summary>
    /// Adds a button after the last of <see cref="FormatButtons"/>. It shows only an icon, so its tooltip,
    /// <c>wg-chat-compose-(key)-tooltip</c>, starts with its name.
    /// </summary>
    public WGFormatButton AddFormatButton(string key, Control icon, Action<Control> pressed)
    {
        // The row reads as one strip, so the button that was last loses its outer edge.
        if (FormatButtons.Count > 1)
        {
            var last = FormatButtons[FormatButtons.Count - 1];
            last.RemoveStyleClass(StyleBase.ButtonOpenLeft);
            last.AddStyleClass(StyleBase.ButtonOpenBoth);
        }

        var styleClass = FormatButtons.Count == 0 ? StyleBase.ButtonOpenRight : StyleBase.ButtonOpenLeft;
        var button = new WGFormatButton(icon, styleClass) { ToolTip = Loc.GetString($"wg-chat-compose-{key}-tooltip") };
        button.OnPressed += _ => pressed(button);
        FormatButtons.Add(button);
        Toolbar.AddChild(button);
        button.SetPositionInParent(FormatButtons.Count - 1);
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
        Changed(true);
    }

    /// <summary>Flashes the editor red and shakes its text for a moment: the message wasn't sent, and is still here.</summary>
    public void FlashRefused()
    {
        _flash = 0;
        _textPanel.Modulate = RefusedTint;
    }

    /// <summary>Shows the letters left and the preview for the text as it is.</summary>
    public void Refresh()
    {
        _refreshing = true;
        try
        {
            OnRefresh?.Invoke();
        }
        finally
        {
            _refreshing = false;
        }

        var text = Text;
        _remaining.Visible = _maxLength > 0;
        if (_maxLength > 0)
        {
            var remaining = _maxLength - (_measure?.Invoke(text) ?? text.Length);
            _remaining.Text = Loc.GetString("wg-chat-compose-remaining", ("remaining", remaining));
            _remaining.FontColorOverride = remaining < 0 ? StyleNano.DangerousRedFore : null;
        }

        if (_showPreview)
            ShowPreviewOf(text);
    }

    /// <summary>Refreshes after a setting or the text changed; a change the player made is passed on.</summary>
    private void Changed(bool byPlayer = false)
    {
        if (_refreshing)
            return;

        Refresh();
        if (byPlayer)
            OnTextChanged?.Invoke();
    }

    private void ShowPreviewOf(string text)
    {
        var markup = _markupFor != null
            ? _markupFor(text)
            : string.IsNullOrWhiteSpace(text) ? string.Empty : FormattedMessage.EscapeText(text);

        var preview = new FormattedMessage();
        if (string.IsNullOrWhiteSpace(markup))
        {
            PreviewMarkup = string.Empty;
            preview.PushColor(Color.Gray);
            preview.AddText(Loc.GetString("wg-chat-compose-preview-empty"));
            preview.Pop();
            _preview.SetMessage(preview, AllTags);
            return;
        }

        try
        {
            PreviewMarkup = markup;
            if (_previewColor is { } color)
                preview.PushColor(color);
            preview.AddMarkupOrThrow(PreviewMarkup);
            if (_previewColor != null)
                preview.Pop();
        }
        catch (Exception)
        {
            PreviewMarkup = FormattedMessage.EscapeText(text);
            preview = new FormattedMessage();
            if (_previewColor is { } color)
                preview.PushColor(color);
            preview.AddText(text);
            if (_previewColor != null)
                preview.Pop();
        }

        _preview.SetMessage(preview, AllTags);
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
}
