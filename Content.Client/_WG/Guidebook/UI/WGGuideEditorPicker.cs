using System.Numerics;
using Content.Client.UserInterface.Controls;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Guidebook.UI;

/// <summary>
/// A search box over a list, for the editor's toolbar: pick a page to link to, or an entity for an item card. Each
/// result is a value (an entry or prototype ID) and the label shown for it.
/// </summary>
public sealed class WGGuideEditorPicker : FancyWindow
{
    /// <summary>At most this many results are listed.</summary>
    public const int MaxResults = 40;

    private readonly Func<string, IEnumerable<(string Value, string Label)>> _search;
    private readonly LineEdit _query;
    private readonly BoxContainer _results;
    private readonly Label _empty;

    /// <summary>Raised with the picked value and its label, before the window closes.</summary>
    public event Action<string, string>? Picked;

    public WGGuideEditorPicker(string title, string placeholder, Func<string, IEnumerable<(string Value, string Label)>> search)
    {
        _search = search;
        Title = title;
        SetSize = new Vector2(380, 420);
        MinSize = new Vector2(280, 240);
        Resizable = true;

        _query = new LineEdit { HorizontalExpand = true, PlaceHolder = placeholder, Margin = new Thickness(6) };
        _results = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, HorizontalExpand = true };
        _empty = new Label { Text = Loc.GetString("wg-guidebook-edit-picker-none"), FontColorOverride = Color.DarkGray, Margin = new Thickness(6) };

        _query.OnTextChanged += _ => Refresh();
        _query.OnTextEntered += _ =>
        {
            foreach (var (value, label) in _search(_query.Text.Trim()))
            {
                Pick(value, label);
                return;
            }
        };

        ContentsContainer.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            VerticalExpand = true,
            Children =
            {
                _query,
                _empty,
                new ScrollContainer
                {
                    HScrollEnabled = false,
                    HorizontalExpand = true,
                    VerticalExpand = true,
                    Children = { _results },
                },
            },
        });

        Refresh();
    }

    protected override void Opened()
    {
        base.Opened();
        _query.GrabKeyboardFocus();
    }

    private void Refresh()
    {
        _results.RemoveAllChildren();
        var count = 0;
        foreach (var (value, label) in _search(_query.Text.Trim()))
        {
            if (count++ >= MaxResults)
                break;

            var picked = value;
            var shown = label;
            var button = new Button { Text = label, ToolTip = value, HorizontalExpand = true, ClipText = true };
            button.OnPressed += _ => Pick(picked, shown);
            _results.AddChild(button);
        }

        _empty.Visible = count == 0;
    }

    private void Pick(string value, string label)
    {
        Picked?.Invoke(value, label);
        Close();
    }
}
