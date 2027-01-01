using Content.Client._WG.FontAwesome;
using Content.Client._WG.Stylesheets;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.CharacterStudio.UI;

/// <summary>The settings of a panel that few need, put away under a line that says how many of them were changed.</summary>
public sealed class StudioFold : BoxContainer
{
    private const int ChevronSize = 9;

    /// <summary>What it is remembered as, open or closed.</summary>
    public readonly string Id;

    private readonly List<(Control Row, Func<bool> Changed)> _counted = new();
    private readonly BoxContainer _content;
    private readonly Button _header;
    private readonly Label _chevron;
    private readonly StudioText _title;
    private readonly Label _count;

    /// <summary>The player opened or closed it.</summary>
    public event Action<bool>? Toggled;

    /// <summary>Whether what it holds is about what is worked on now.</summary>
    public Func<bool>? When;

    public StudioFold(string id)
    {
        Id = id;
        Name = $"Fold{id}";
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 4;
        _chevron = WGFontAwesome.Label("chevron-right", ChevronSize);
        _chevron.MinWidth = 14;
        _title = new StudioText { HorizontalExpand = true };
        _count = new Label { StyleClasses = { StyleWolfgate.StyleClassCreatorFieldLabel } };
        _header = new Button
        {
            ToggleMode = true,
            HorizontalExpand = true,
            ToolTip = Loc.GetString("wg-studio-more-tooltip"),
            Children =
            {
                new BoxContainer { SeparationOverride = 4, HorizontalExpand = true, Children = { _chevron, _title, _count } },
            },
        };
        _header.OnToggled += args =>
        {
            Open = args.Pressed;
            Toggled?.Invoke(args.Pressed);
        };
        _content = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 4, Visible = false };
        AddChild(_header);
        AddChild(_content);
    }

    public bool Open
    {
        get => _content.Visible;
        set
        {
            _content.Visible = value;
            _header.Pressed = value;
            WGFontAwesome.SetIcon(_chevron, value ? "chevron-down" : "chevron-right", ChevronSize);
        }
    }

    /// <summary>How many of the settings in it are not as they start.</summary>
    public int Changed { get; private set; }

    public void Put(params Control[] rows)
    {
        foreach (var row in rows)
        {
            _content.AddChild(row);
        }
    }

    /// <summary>Counts a setting in the fold once it isn't as it starts.</summary>
    public void Count(Control row, Func<bool> changed)
    {
        _counted.Add((row, changed));
    }

    /// <summary>Whether a control is in the fold.</summary>
    public bool Holds(Control control)
    {
        for (var at = control; at != null; at = at.Parent)
        {
            if (at == _content)
                return true;
        }

        return false;
    }

    /// <summary>Hides the fold while nothing in it applies, and counts what was changed.</summary>
    /// <param name="title">What it says on the line.</param>
    public void Refresh(string title)
    {
        _title.Text = title;
        _header.ToolTip = $"{title}\n{Loc.GetString("wg-studio-more-tooltip")}";
        var any = false;
        foreach (var row in _content.Children)
        {
            any |= row.Visible;
        }

        Visible = any && When?.Invoke() != false;
        Changed = 0;
        foreach (var (row, changed) in _counted)
        {
            if (Applies(row) && changed())
                Changed++;
        }

        _count.Text = Changed == 0 ? string.Empty : Loc.GetString("wg-studio-more-changed", ("count", Changed));
    }

    private bool Applies(Control row)
    {
        for (var at = row; at != null && at != _content; at = at.Parent)
        {
            if (!at.Visible)
                return false;
        }

        return true;
    }
}