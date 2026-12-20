using System.Diagnostics.CodeAnalysis;
using Content.Client.Guidebook.Richtext;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Guidebook.Tags;

/// <summary>
/// <c>&lt;Collapsible Title="..."&gt;...&lt;/Collapsible&gt;</c>: a header button that shows or hides its children. It
/// starts closed; <c>Open="true"</c> starts it open.
/// </summary>
[UsedImplicitly]
public sealed class Collapsible : BoxContainer, IDocumentTag
{
    private Button? _header;
    private string _title = string.Empty;
    private bool _open;

    /// <summary>Whether the children show.</summary>
    public bool Open
    {
        get => _open;
        set
        {
            _open = value;
            if (_header != null)
            {
                _header.Pressed = value;
                _header.Text = HeaderText();
            }

            foreach (var child in Children)
            {
                if (child != _header)
                    child.Visible = value;
            }
        }
    }

    public bool TryParseTag(Dictionary<string, string> args, [NotNullWhen(true)] out Control? control)
    {
        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;
        Margin = new Thickness(0, 2, 0, 8);

        _title = args.TryGetValue("Title", out var title) ? title : string.Empty;
        _open = args.TryGetValue("Open", out var open) && bool.TryParse(open, out var startOpen) && startOpen;

        _header = new Button
        {
            ToggleMode = true,
            Pressed = _open,
            HorizontalExpand = true,
        };
        _header.Label.HorizontalAlignment = HAlignment.Left;
        _header.Text = HeaderText();
        _header.OnToggled += toggled => Open = toggled.Pressed;
        AddChild(_header);

        control = this;
        return true;
    }

    protected override void ChildAdded(Control newChild)
    {
        base.ChildAdded(newChild);
        if (newChild == _header)
            return;

        newChild.Visible = _open;
        var margin = newChild.Margin;
        newChild.Margin = new Thickness(margin.Left + 12, margin.Top + 4, margin.Right, margin.Bottom);
    }

    private string HeaderText()
    {
        return Loc.GetString(_open ? "wg-guidebook-collapsible-open" : "wg-guidebook-collapsible-closed", ("title", _title));
    }
}
