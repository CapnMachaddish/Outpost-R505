using System.Linq;
using System.Numerics;
using Content.Shared.Guidebook;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.AHelpTickets;

/// <summary>Picks a guidebook page, searched by title, to share in a ticket as a link the player can open.</summary>
public sealed partial class WGGuidePickerWindow : DefaultWindow
{
    [Dependency] private IPrototypeManager _proto = default!;

    private readonly LineEdit _search;
    private readonly BoxContainer _list;
    private readonly List<(string Id, string Title)> _guides;

    /// <summary>The staffer picked a page, by its prototype ID.</summary>
    public event Action<string>? Picked;

    /// <param name="hint">The line under the search box, saying what picking one does.</param>
    public WGGuidePickerWindow(string hint = "wg-ahelp-guide-hint")
    {
        IoCManager.InjectDependencies(this);
        Title = Loc.GetString("wg-ahelp-guide-title");
        SetSize = new Vector2(380, 460);

        _guides = _proto.EnumeratePrototypes<GuideEntryPrototype>()
            .Select(g => (g.ID, Loc.GetString(g.Name)))
            .OrderBy(g => g.Item2, StringComparer.OrdinalIgnoreCase)
            .ToList();

        _search = new LineEdit { PlaceHolder = Loc.GetString("wg-ahelp-guide-search"), HorizontalExpand = true };
        _search.OnTextChanged += _ => Populate();
        _list = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, HorizontalExpand = true };

        var box = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 4 };
        box.AddChild(_search);
        box.AddChild(new Label { Text = Loc.GetString(hint), StyleClasses = { "LabelSubText" } });
        box.AddChild(new ScrollContainer
        {
            VerticalExpand = true,
            HScrollEnabled = false,
            ReserveScrollbarSpace = true,
            Children = { _list },
        });
        Contents.AddChild(box);

        Populate();
        _search.GrabKeyboardFocus();
    }

    private void Populate()
    {
        _list.RemoveAllChildren();
        var search = _search.Text.Trim();
        foreach (var (id, title) in _guides)
        {
            if (search.Length > 0
                && !title.Contains(search, StringComparison.OrdinalIgnoreCase)
                && !id.Contains(search, StringComparison.OrdinalIgnoreCase))
                continue;

            var button = new Button { Text = title, ToolTip = id, ClipText = true, HorizontalExpand = true, StyleClasses = { "OpenBoth" } };
            button.OnPressed += _ =>
            {
                Picked?.Invoke(id);
                Close();
            };
            _list.AddChild(button);
        }

        if (_list.ChildCount == 0)
            _list.AddChild(new Label { Text = Loc.GetString("wg-ahelp-guide-none"), StyleClasses = { "LabelSubText" } });
    }
}
