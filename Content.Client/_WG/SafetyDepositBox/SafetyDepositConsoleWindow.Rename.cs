using Content.Client._WG.FontAwesome;
using Content.Client.Stylesheets;
using Content.Shared._WG.SafetyDepositBox.BUI;
using Content.Shared._WG.SafetyDepositBox.Events;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.SafetyDepositBox;

/// <summary>Renames a stored box in its row: the pen swaps the name for a text field until Enter saves it.</summary>
public sealed partial class SafetyDepositConsoleWindow
{
    public event Action<Guid, string>? OnRenamePressed;

    private (Guid Box, LineEdit Edit, Label Label)? _nameEdit;

    // What was typed so far, kept while a new state rebuilds the list.
    private (Guid Box, string Text, int Cursor, int Selection)? _keptName;

    private Button RenameButton(SafetyDepositBoxInfo box, Label label)
    {
        var button = new Button
        {
            StyleClasses = { StyleBase.ButtonOpenBoth },
            Disabled = !box.IsDeposited,
            ToolTip = Loc.GetString(box.IsDeposited ? "safety-deposit-console-rename" : "safety-deposit-console-rename-out"),
            VerticalAlignment = Control.VAlignment.Center,
            Margin = new Thickness(5, 0),
            Children = { WGFontAwesome.Label("pen") },
        };

        button.OnPressed += _ => StartNameEdit(box.BoxId, label, box.Nickname ?? string.Empty);
        return button;
    }

    private LineEdit StartNameEdit(Guid box, Label label, string text)
    {
        StopNameEdit();

        var edit = new LineEdit
        {
            Text = text,
            PlaceHolder = Loc.GetString("safety-deposit-console-rename-placeholder"),
            IsValid = name => name.Length <= SafetyDepositRenameMessage.MaxLength,
            HorizontalExpand = true,
            VerticalAlignment = Control.VAlignment.Center,
        };

        edit.OnTextEntered += args =>
        {
            if (_nameEdit?.Edit != edit)
                return;

            StopNameEdit();
            OnRenamePressed?.Invoke(box, args.Text);
        };
        edit.OnFocusExit += _ =>
        {
            if (_nameEdit?.Edit == edit)
                StopNameEdit();
        };

        var row = label.Parent!;
        row.AddChild(edit);
        edit.SetPositionInParent(label.GetPositionInParent());
        label.Visible = false;
        _nameEdit = (box, edit, label);

        edit.GrabKeyboardFocus();
        edit.CursorPosition = text.Length;
        edit.SelectionStart = 0;
        return edit;
    }

    private void StopNameEdit()
    {
        if (_nameEdit is not { } editing)
            return;

        // Cleared first: taking the field away also ends its focus.
        _nameEdit = null;
        editing.Label.Visible = true;
        editing.Edit.Orphan();
    }

    /// <summary>Before the list is rebuilt: keeps what was typed if the box can still be renamed.</summary>
    private void KeepNameEdit(SafetyDepositConsoleState state)
    {
        _keptName = null;
        if (_nameEdit is not { } editing)
            return;

        foreach (var box in state.OwnedBoxes)
        {
            if (box.BoxId == editing.Box && box.IsDeposited)
                _keptName = (box.BoxId, editing.Edit.Text, editing.Edit.CursorPosition, editing.Edit.SelectionStart);
        }

        StopNameEdit();
    }

    /// <summary>After a box's row is back: carries on with its name where the player was.</summary>
    private void RestoreNameEdit(SafetyDepositBoxInfo box, Label label)
    {
        if (_keptName is not { } kept || kept.Box != box.BoxId)
            return;

        _keptName = null;
        var edit = StartNameEdit(box.BoxId, label, kept.Text);
        edit.CursorPosition = kept.Cursor;
        edit.SelectionStart = kept.Selection;
    }
}
