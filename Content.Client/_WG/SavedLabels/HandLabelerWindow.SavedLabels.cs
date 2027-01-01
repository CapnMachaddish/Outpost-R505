using System.Linq;
using Content.Client._WG.FontAwesome;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Labels.UI;

public sealed partial class HandLabelerWindow
{
    public event Action? WgOnSave;
    public event Action<string>? WgOnForget;

    private List<string>? _wgSaved;

    /// <summary>Shows the save button and the saved labels.</summary>
    public void WgSetSaved(List<string> labels, bool canSave)
    {
        SaveRow.Visible = true;
        SaveLabelButton.Disabled = !canSave;

        if (_wgSaved != null && _wgSaved.SequenceEqual(labels))
            return;

        _wgSaved = labels.ToList();
        SavedLabels.RemoveAllChildren();
        foreach (var label in _wgSaved)
        {
            var load = new Button { Text = label, HorizontalExpand = true, ClipText = true, ToolTip = label };
            load.OnPressed += _ => WgLoad(label);

            var forget = new Button { ToolTip = Loc.GetString("wg-saved-labels-forget") };
            forget.AddChild(WGFontAwesome.Label("xmark"));
            forget.OnPressed += _ => WgOnForget?.Invoke(label);

            var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 4 };
            row.AddChild(load);
            row.AddChild(forget);
            SavedLabels.AddChild(row);
        }
    }

    /// <summary>Sets a saved label as if it had been typed.</summary>
    private void WgLoad(string label)
    {
        _label = label;
        LabelLineEdit.Text = label;
        OnLabelChanged?.Invoke(label);
    }
}
