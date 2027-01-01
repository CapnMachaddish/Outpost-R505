using Content.Shared._WG.ChatInput;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Utility;

namespace Content.Client._WG.ChatInput;

/// <summary>
/// Makes Ctrl+Backspace work at the end of the text in every multi-line box. The engine's box deletes nothing there but
/// does delete a selection, so the word before the caret is selected for it.
/// </summary>
public sealed partial class WGWordBackspaceUIController : UIController
{
    [Dependency] private IInputManager _input = default!;

    /// <summary>The multi-line box last typed in, the only one listened to.</summary>
    private TextEdit? _edit;

    public override void Initialize()
    {
        base.Initialize();
        _input.FirstChanceOnKeyEvent += OnKey;
    }

    /// <summary>Runs before the key reaches the focused box, so its first Ctrl+Backspace is heard too.</summary>
    private void OnKey(KeyEventArgs args, KeyEventType type)
    {
        if (type == KeyEventType.Up || UIManager.KeyboardFocused is not TextEdit edit || edit == _edit)
            return;

        if (_edit != null)
            _edit.OnKeyBindDown -= OnKeyBindDown;

        _edit = edit;
        edit.OnKeyBindDown += OnKeyBindDown;
    }

    private void OnKeyBindDown(GUIBoundKeyEventArgs args)
    {
        if (args.Handled || args.Function != EngineKeyFunctions.TextWordBackspace || _edit is not { Editable: true } edit)
            return;

        var caret = edit.CursorPosition.Index;
        if (caret == 0 || caret != edit.TextLength || edit.SelectionStart.Index != caret)
            return;

        var start = WGTextWords.PrevWordStart(Rope.Collapse(edit.TextRope), caret);
        edit.SelectionStart = new TextEdit.CursorPos(start, TextEdit.LineBreakBias.Top);
    }
}
