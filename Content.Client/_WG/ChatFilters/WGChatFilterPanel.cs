using Content.Client.Stylesheets;
using Content.Shared._WG.ChatFilters;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.ChatFilters;

/// <summary>
/// The chat filters as the filter popup shows them: a checkbox for each quick filter, saying what it looks for with
/// the character being played, and the player's own words with a box to add one. Every change applies at once.
/// </summary>
public sealed class WGChatFilterPanel : BoxContainer
{
    private readonly WGChatFiltersUIController _filters;
    private readonly Dictionary<WGChatQuickFilter, CheckBox> _quick = new();
    private readonly BoxContainer _terms;
    private readonly LineEdit _add;

    /// <summary>The quick filter checkboxes, for tests.</summary>
    public IReadOnlyDictionary<WGChatQuickFilter, CheckBox> Quick => _quick;

    /// <summary>The box a new term is typed in, for tests.</summary>
    public LineEdit AddEdit => _add;

    /// <summary>The rows of the player's own terms, for tests.</summary>
    public BoxContainer TermRows => _terms;

    public WGChatFilterPanel()
    {
        _filters = UserInterfaceManager.GetUIController<WGChatFiltersUIController>();
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 2;
        MinWidth = 230;

        AddChild(new Label { Text = Loc.GetString("wg-chat-filter-title"), StyleClasses = { StyleNano.StyleClassLabelKeyText } });
        foreach (var filter in WGChatQuickFilters.All)
        {
            var box = new CheckBox { ToolTip = Loc.GetString("wg-chat-filter-quick-tooltip") };
            var captured = filter;
            box.OnToggled += args => _filters.SetQuick(captured, args.Pressed);
            _quick[filter] = box;
            AddChild(box);
        }

        AddChild(new Label
        {
            Text = Loc.GetString("wg-chat-filter-terms-title"),
            StyleClasses = { StyleNano.StyleClassLabelKeyText },
            Margin = new Thickness(0, 6, 0, 0),
        });

        _add = new LineEdit { PlaceHolder = Loc.GetString("wg-chat-filter-add-placeholder"), HorizontalExpand = true };
        var addButton = new Button { Text = Loc.GetString("wg-chat-filter-add") };
        _add.OnTextEntered += _ => AddTyped();
        addButton.OnPressed += _ => AddTyped();
        AddChild(new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 4,
            Children = { _add, addButton },
        });

        _terms = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 1 };
        AddChild(_terms);

        AddChild(new Label
        {
            Text = Loc.GetString("wg-chat-filter-hint"),
            StyleClasses = { StyleNano.StyleClassLabelSubText },
            Margin = new Thickness(0, 4, 0, 0),
        });

        Refresh();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _filters.Changed += Refresh;
        // The popup is opening: the job, company or ship may have changed since the last look.
        _filters.RefreshIdentity();
        Refresh();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        _filters.Changed -= Refresh;
    }

    private void AddTyped()
    {
        if (_filters.AddTerm(_add.Text))
            _add.Clear();
    }

    private void Refresh()
    {
        foreach (var (filter, box) in _quick)
        {
            var name = Loc.GetString($"wg-chat-filter-quick-{filter}");
            var words = WGChatQuickFilters.Terms(filter, _filters.Identity);
            box.Text = words.Count == 0
                ? Loc.GetString("wg-chat-filter-quick-row-none", ("filter", name))
                : Loc.GetString("wg-chat-filter-quick-row", ("filter", name), ("words", string.Join(", ", words)));
            box.Pressed = _filters.IsOn(filter);
        }

        _terms.RemoveAllChildren();
        foreach (var term in _filters.Terms)
        {
            var remove = new Button
            {
                Text = Loc.GetString("wg-chat-filter-remove"),
                ToolTip = Loc.GetString("wg-chat-filter-remove-tooltip", ("term", term)),
            };
            var captured = term;
            remove.OnPressed += _ => _filters.RemoveTerm(captured);
            _terms.AddChild(new BoxContainer
            {
                Orientation = LayoutOrientation.Horizontal,
                SeparationOverride = 4,
                Children =
                {
                    new Label { Text = term, HorizontalExpand = true, ClipText = true },
                    remove,
                },
            });
        }
    }
}
