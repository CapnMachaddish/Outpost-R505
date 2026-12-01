using Content.Shared.Input;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.ChatInput;

/// <summary>The chat input and its text, for its events.</summary>
public sealed class WGChatInputEventArgs(WGChatInputEdit control, string text) : EventArgs
{
    public WGChatInputEdit Control { get; } = control;
    public string Text { get; } = text;
}

/// <summary>
/// The chat input: a text box that grows to a few lines as you type, then scrolls. Enter sends, Shift+Enter starts a
/// new line, and Up/Down recall earlier messages while the text fits on one line. It keeps the parts of LineEdit's API
/// the chat code uses, so that code drives it as before.
/// </summary>
public sealed class WGChatInputEdit : Control
{
    /// <summary>The most lines the box grows to before it scrolls.</summary>
    public const int MaxVisibleLines = 4;

    private const int HistoryCapacity = 100;

    /// <summary>The least room around one line of text, split above and below it.</summary>
    private const float MinPadding = 6;

    private readonly TextEdit _edit;
    private readonly List<string> _history = new();

    /// <summary>Where Up/Down are in the history; the history's count means the unsent draft.</summary>
    private int _historyIndex;

    private string _draft = string.Empty;
    private bool _hadFocus;
    private int _shownLines;
    private float _rowHeight;

    private readonly IGameTiming _timing;

    /// <summary>The text before a key focused the box, and the frame it did so in, to undo that key's character.</summary>
    private Rope.Node? _ignoreSnapshot;
    private uint _ignoreFrame;

    public event Action<WGChatInputEventArgs>? OnTextEntered;
    public event Action<WGChatInputEventArgs>? OnTextChanged;
    public event Action<WGChatInputEventArgs>? OnFocusEnter;
    public event Action<WGChatInputEventArgs>? OnFocusExit;

    /// <summary>Key presses the box doesn't handle itself, such as Escape or the channel cycle keys.</summary>
    public new event Action<GUIBoundKeyEventArgs>? OnKeyBindDown;

    /// <summary>
    /// Set before grabbing focus from a key press, so the key's own character isn't typed into the box: the focus is
    /// taken after this frame's text input.
    /// </summary>
    public bool IgnoreNext { get; set; }

    public WGChatInputEdit()
    {
        _timing = IoCManager.Resolve<IGameTiming>();
        MouseFilter = MouseFilterMode.Pass;
        _edit = new TextEdit
        {
            HorizontalExpand = true,
            VerticalExpand = true,
        };
        AddChild(_edit);

        _edit.OnKeyBindDown += EditKeyBindDown;
        _edit.OnTextChanged += _ => TextChangedInner();
    }

    /// <summary>The text box inside, for styling.</summary>
    public TextEdit Edit => _edit;

    /// <summary>
    /// The height of the buttons beside the box. One line of text is as tall and sits level with their labels; more
    /// lines grow the box upwards from there.
    /// </summary>
    public float RowHeight
    {
        get => _rowHeight;
        set
        {
            if (MathHelper.CloseTo(_rowHeight, value))
                return;

            _rowHeight = value;
            _shownLines = 0;
        }
    }

    /// <summary>The typed text. Setting it puts the cursor at the end and raises <see cref="OnTextChanged"/>.</summary>
    public string Text
    {
        get => Rope.Collapse(_edit.TextRope);
        set => SetText(value);
    }

    public int TextLength => _edit.TextLength;

    public string? PlaceHolder
    {
        set => _edit.Placeholder = value == null ? null : new Rope.Leaf(value);
    }

    public int CursorPosition
    {
        get => _edit.CursorPosition.Index;
        set => _edit.CursorPosition = new TextEdit.CursorPos(Math.Clamp(value, 0, _edit.TextLength), TextEdit.LineBreakBias.Top);
    }

    public int SelectionStart
    {
        set => _edit.SelectionStart = new TextEdit.CursorPos(Math.Clamp(value, 0, _edit.TextLength), TextEdit.LineBreakBias.Top);
    }

    /// <summary>Replaces the text, puts the cursor at its end and raises <see cref="OnTextChanged"/>.</summary>
    public void SetText(string text)
    {
        _ignoreSnapshot = null; // only a typed character is ever undone
        _edit.TextRope = new Rope.Leaf(text);
        _edit.CursorPosition = new TextEdit.CursorPos(text.Length, TextEdit.LineBreakBias.Top);
        TextChangedInner();
    }

    public void Clear()
    {
        SetText(string.Empty);
    }

    /// <summary>Sends the text, as Enter does.</summary>
    public void ForceSubmitText()
    {
        Submit();
    }

    public void InsertAtCursor(string text)
    {
        _edit.InsertAtCursor(text);
    }

    public new void GrabKeyboardFocus()
    {
        if (IgnoreNext)
        {
            // The key that focused the box types its own character later this frame; that one change is undone.
            IgnoreNext = false;
            _ignoreFrame = _timing.CurFrame;
            _ignoreSnapshot = _edit.TextRope;
        }

        _edit.GrabKeyboardFocus();
    }

    public new void ReleaseKeyboardFocus()
    {
        _edit.ReleaseKeyboardFocus();
    }

    public new bool HasKeyboardFocus()
    {
        return _edit.HasKeyboardFocus();
    }

    private void Submit()
    {
        var text = Text;
        if (!string.IsNullOrWhiteSpace(text) && (_history.Count == 0 || _history[^1] != text))
        {
            _history.Add(text);
            if (_history.Count > HistoryCapacity)
                _history.RemoveAt(0);
        }

        _historyIndex = _history.Count;
        _draft = string.Empty;
        OnTextEntered?.Invoke(new WGChatInputEventArgs(this, text));
    }

    private void EditKeyBindDown(GUIBoundKeyEventArgs args)
    {
        // Return raises both of these; neither puts a newline in a chat message.
        if (args.Function == EngineKeyFunctions.TextSubmit)
        {
            Submit();
            args.Handle();
            return;
        }

        if (args.Function == EngineKeyFunctions.TextNewline)
        {
            args.Handle();
            return;
        }

        if (args.Function == ContentKeyFunctions.WGChatNewline)
        {
            _edit.InsertAtCursor("\n");
            args.Handle();
            return;
        }

        // History only while the text is one line, so Up and Down still move between lines of a long message.
        if (_edit.GetLineCount() <= 1)
        {
            if (args.Function == EngineKeyFunctions.TextHistoryPrev || args.Function == EngineKeyFunctions.TextCursorUp)
            {
                StepHistory(-1);
                args.Handle();
                return;
            }

            if (args.Function == EngineKeyFunctions.TextHistoryNext || args.Function == EngineKeyFunctions.TextCursorDown)
            {
                StepHistory(1);
                args.Handle();
                return;
            }
        }

        OnKeyBindDown?.Invoke(args);
    }

    private void StepHistory(int step)
    {
        if (_history.Count == 0)
            return;

        if (_historyIndex == _history.Count)
            _draft = Text;

        var index = Math.Clamp(_historyIndex + step, 0, _history.Count);
        if (index == _historyIndex)
            return;

        _historyIndex = index;
        SetText(index == _history.Count ? _draft : _history[index]);
    }

    private void TextChangedInner()
    {
        if (_ignoreSnapshot is { } snapshot)
        {
            _ignoreSnapshot = null;
            if (_ignoreFrame == _timing.CurFrame && _edit.TextLength == Rope.CalcTotalLength(snapshot) + 1)
            {
                _edit.TextRope = snapshot;
                _edit.CursorPosition = new TextEdit.CursorPos(_edit.TextLength, TextEdit.LineBreakBias.Top);
                return;
            }
        }

        OnTextChanged?.Invoke(new WGChatInputEventArgs(this, Text));
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        var focused = _edit.HasKeyboardFocus();
        if (focused != _hadFocus)
        {
            _hadFocus = focused;
            var focusArgs = new WGChatInputEventArgs(this, Text);
            if (focused)
                OnFocusEnter?.Invoke(focusArgs);
            else
                OnFocusExit?.Invoke(focusArgs);
        }

        // Line breaks are worked out as the text box lays out, so the height follows a frame behind.
        var lines = Math.Clamp(_edit.GetLineCount(), 1, MaxVisibleLines);
        if (lines == _shownLines)
            return;

        _shownLines = lines;
        var font = _edit.TryGetStyleProperty<Font>("font", out var styled) ? styled : UserInterfaceManager.ThemeDefaults.DefaultFont;
        var lineHeight = font.GetLineHeight(UIScale) / UIScale;
        var oneLine = MathF.Max(_rowHeight, lineHeight + MinPadding);
        // The text starts where a single line is centred, so the last line stays level with the buttons below it.
        _edit.Margin = new Thickness(0, MathF.Floor((oneLine - lineHeight) / 2), 0, 0);
        MinHeight = oneLine + (lines - 1) * lineHeight;
        SetHeight = MinHeight;
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);

        // The strip above the text is part of the box: a click there focuses it too.
        if (args.Handled || args.Function != EngineKeyFunctions.UIClick)
            return;

        _edit.GrabKeyboardFocus();
        args.Handle();
    }
}
