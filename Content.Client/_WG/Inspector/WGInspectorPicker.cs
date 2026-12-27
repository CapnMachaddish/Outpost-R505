using System.Globalization;
using System.Linq;
using System.Numerics;
using Content.Client._WG.PlayerPanel;
using Content.Client.UserInterface.Controls;
using Content.Shared._WG.Inspector;
using Content.Shared.Chemistry.Reagent;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Inspector;

/// <summary>Something the picker offers.</summary>
/// <param name="Id">What is picked.</param>
/// <param name="Name">What it is called; empty if it has only its id.</param>
/// <param name="Entity">The entity prototype to show a picture of.</param>
public sealed record WGInspectorChoice(string Id, string Name, EntityPrototype? Entity = null);

/// <summary>A window to pick a prototype or a component from by searching. It closes once something is picked.</summary>
public sealed partial class WGInspectorPicker : FancyWindow
{
    /// <summary>How many results are listed; more would only be scrolled past.</summary>
    private const int MaxListed = 60;

    [Dependency] private IEntityManager _entities = default!;

    private readonly List<WGInspectorChoice> _choices;
    private readonly Action<string> _picked;
    private readonly LineEdit _search;
    private readonly BoxContainer _list = new() { Orientation = BoxContainer.LayoutOrientation.Vertical, HorizontalExpand = true };
    private readonly Label _count = WGInspectorUi.Line(string.Empty, "LabelSubText");

    public WGInspectorPicker(string title, List<WGInspectorChoice> choices, Action<string> picked)
    {
        IoCManager.InjectDependencies(this);
        Title = title;
        MinSize = new Vector2(360, 300);
        SetSize = new Vector2(480, 560);
        _choices = choices;
        _picked = picked;
        _search = new LineEdit { PlaceHolder = Loc.GetString("wg-inspector-pick-search"), HorizontalExpand = true };
        _search.OnTextChanged += _ => Fill();
        WGInspectorUi.Fill(this, WGInspectorUi.Column(
            _search,
            new ScrollContainer { HScrollEnabled = false, VerticalExpand = true, Children = { _list } },
            _count));
        OnOpen += () => _search.GrabKeyboardFocus();
        Fill();
    }

    /// <summary>Every prototype of a kind, by name.</summary>
    public static List<WGInspectorChoice> Prototypes(IPrototypeManager prototypes, string kind)
    {
        var choices = new List<WGInspectorChoice>();
        if (!prototypes.HasKind(kind))
            return choices;

        foreach (var prototype in prototypes.EnumeratePrototypes(kind))
        {
            choices.Add(prototype switch
            {
                EntityPrototype entity => new WGInspectorChoice(entity.ID, entity.Name, entity),
                ReagentPrototype reagent => new WGInspectorChoice(reagent.ID, reagent.LocalizedName),
                _ => new WGInspectorChoice(prototype.ID, string.Empty),
            });
        }

        return choices;
    }

    private void Fill()
    {
        _list.RemoveAllChildren();
        var search = _search.Text.Trim();
        var found = _choices.Where(choice => Matches(choice, search)).ToList();

        // What starts with the search comes first, then the shortest.
        found.Sort((a, b) =>
        {
            var order = Starts(b, search).CompareTo(Starts(a, search));
            if (order == 0 && search.Length > 0)
                order = a.Id.Length.CompareTo(b.Id.Length);

            return order != 0 ? order : string.Compare(a.Id, b.Id, StringComparison.OrdinalIgnoreCase);
        });

        foreach (var choice in found.Take(MaxListed))
        {
            _list.AddChild(MakeRow(choice));
        }

        WGInspectorUi.Say(_count, Loc.GetString("wg-inspector-pick-count",
            ("shown", Math.Min(found.Count, MaxListed)),
            ("total", found.Count.ToString("N0", CultureInfo.InvariantCulture))));
    }

    private static bool Matches(WGInspectorChoice choice, string search)
    {
        return search.Length == 0
            || choice.Id.Contains(search, StringComparison.OrdinalIgnoreCase)
            || choice.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
            || WGInspectorFormat.Words(choice.Id).Contains(search, StringComparison.OrdinalIgnoreCase);
    }

    private static bool Starts(WGInspectorChoice choice, string search)
    {
        return choice.Id.StartsWith(search, StringComparison.OrdinalIgnoreCase)
            || choice.Name.StartsWith(search, StringComparison.OrdinalIgnoreCase);
    }

    private Button MakeRow(WGInspectorChoice choice)
    {
        var row = WGInspectorUi.Row();
        if (choice.Entity != null)
        {
            row.AddChild(new TextureRect
            {
                Texture = _entities.System<SpriteSystem>().Frame0(choice.Entity),
                SetSize = new Vector2(28, 28),
                Stretch = TextureRect.StretchMode.KeepAspectCentered,
            });
        }

        row.AddChild(WGInspectorUi.Line(choice.Name.Length > 0 ? choice.Name : choice.Id, onButton: true));
        if (choice.Name.Length > 0)
            row.AddChild(WGInspectorUi.Line(choice.Id, "LabelSubText", true));

        var button = new Button { HorizontalExpand = true, ToolTip = choice.Name.Length > 0 ? $"{choice.Name}\n{choice.Id}" : choice.Id, Children = { row } };
        WGPanelToolTip.Use(button, false);
        button.OnPressed += _ =>
        {
            Close();
            _picked(choice.Id);
        };
        return button;
    }
}
