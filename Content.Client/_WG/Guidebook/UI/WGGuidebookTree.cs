using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Content.Client.UserInterface.Controls.FancyTree;
using Content.Client.UserInterface.Systems.Info;
using Content.Shared.Guidebook;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._WG.Guidebook.UI;

/// <summary>
/// Builds the guidebook's contents into a <see cref="FancyTree"/>. The tree's shape, row icons and which entries show
/// are hooks other features set: <see cref="AddShaper"/>, <see cref="IconFor"/>, <see cref="Visibility"/>.
/// </summary>
public sealed partial class WGGuidebookTree
{
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    private readonly FancyTree _tree;
    private readonly List<Action<WGGuideTreeShape>> _shapers = new();
    private readonly Dictionary<ProtoId<GuideEntryPrototype>, TreeItem> _items = new();
    private readonly Dictionary<ProtoId<GuideEntryPrototype>, ProtoId<GuideEntryPrototype>> _parents = new();
    private string _coreRule = string.Empty;

    public WGGuidebookTree(FancyTree tree)
    {
        IoCManager.InjectDependencies(this);
        _tree = tree;
    }

    /// <summary>Which entries get a row. Null uses <see cref="StockVisible"/>. A hidden entry hides its children too.</summary>
    public Func<GuideEntry, bool>? Visibility { get; set; }

    /// <summary>The icon drawn before an entry's name, or null for none. Unset, no row has an icon.</summary>
    public Func<GuideEntry, SpriteSpecifier?>? IconFor { get; set; }

    /// <summary>Raised for each row once it holds its entry, label and icon, before its children are added.</summary>
    public event Action<TreeItem, GuideEntry>? RowBuilt;

    /// <summary>The shape of the last build, after every shaper ran.</summary>
    public WGGuideTreeShape? Shape { get; private set; }

    /// <summary>Every entry with a row, by ID.</summary>
    public IReadOnlyDictionary<ProtoId<GuideEntryPrototype>, TreeItem> Items => _items;

    /// <summary>Adds a step that edits the shape before rows are built. Shapers run in the order they were added.</summary>
    public void AddShaper(Action<WGGuideTreeShape> shaper)
    {
        _shapers.Add(shaper);
    }

    /// <summary>Removes a shaper added before.</summary>
    public bool RemoveShaper(Action<WGGuideTreeShape> shaper)
    {
        return _shapers.Remove(shaper);
    }

    /// <summary>The stock rule: single rules stay out of the tree and only the core ruleset shows.</summary>
    public bool StockVisible(GuideEntry entry)
    {
        return !entry.RuleEntry || entry.Id == _coreRule;
    }

    /// <summary>Clears the tree and builds it again from these entries.</summary>
    public void Build(
        IReadOnlyDictionary<ProtoId<GuideEntryPrototype>, GuideEntry> entries,
        List<ProtoId<GuideEntryPrototype>>? rootEntries = null,
        ProtoId<GuideEntryPrototype>? forceRoot = null)
    {
        _tree.Clear();
        _items.Clear();
        _parents.Clear();
        _coreRule = _ui.GetUIController<InfoUIController>().GetCoreRuleEntry().ID;

        var shape = WGGuideTreeShape.FromChildren(entries, rootEntries, forceRoot);
        foreach (var shaper in _shapers)
        {
            shaper(shape);
        }

        Shape = shape;

        var seen = new HashSet<ProtoId<GuideEntryPrototype>>();
        foreach (var root in shape.Roots)
        {
            MapParents(shape, root, seen);
        }

        foreach (var root in shape.Roots)
        {
            AddRow(shape, root, null);
        }
    }

    /// <summary>The row for an entry, if it has one.</summary>
    public bool TryGetItem(ProtoId<GuideEntryPrototype> id, [NotNullWhen(true)] out TreeItem? item)
    {
        return _items.TryGetValue(id, out item);
    }

    /// <summary>The entry's parent in the last build, hidden entries included.</summary>
    public bool TryGetParent(ProtoId<GuideEntryPrototype> id, out ProtoId<GuideEntryPrototype> parent)
    {
        return _parents.TryGetValue(id, out parent);
    }

    /// <summary>The entries from the root down to this one, itself last. Just itself when it isn't in the tree.</summary>
    public List<ProtoId<GuideEntryPrototype>> PathTo(ProtoId<GuideEntryPrototype> id)
    {
        var path = new List<ProtoId<GuideEntryPrototype>> { id };
        var current = id;
        while (_parents.TryGetValue(current, out var parent) && !path.Contains(parent))
        {
            path.Insert(0, parent);
            current = parent;
        }

        return path;
    }

    private void MapParents(WGGuideTreeShape shape, ProtoId<GuideEntryPrototype> id, HashSet<ProtoId<GuideEntryPrototype>> seen)
    {
        if (!seen.Add(id) || !shape.Children.TryGetValue(id, out var children))
            return;

        foreach (var child in children)
        {
            if (seen.Contains(child))
                continue;

            _parents[child] = id;
            MapParents(shape, child, seen);
        }
    }

    private void AddRow(WGGuideTreeShape shape, ProtoId<GuideEntryPrototype> id, TreeItem? parent)
    {
        if (_items.ContainsKey(id) || !shape.Entries.TryGetValue(id, out var entry))
            return;

        if (!(Visibility?.Invoke(entry) ?? StockVisible(entry)))
            return;

        var item = _tree.AddItem(parent);
        item.Metadata = entry;
        item.Label.Text = Loc.GetString(entry.Name);
        item.Icon.MouseFilter = Control.MouseFilterMode.Pass;
        item.Icon.OnKeyBindDown += args => OnArrowDown(item, args);
        _items[id] = item;
        AddIcon(item, entry);
        RowBuilt?.Invoke(item, entry);

        if (!shape.Children.TryGetValue(id, out var children))
            return;

        foreach (var child in children)
        {
            AddRow(shape, child, item);
        }
    }

    /// <summary>
    /// A click on a row's arrow opens or closes it without selecting it. The stock tree only toggles a row that is
    /// already selected, so the first click on an arrow would open the page instead.
    /// </summary>
    private static void OnArrowDown(TreeItem item, GUIBoundKeyEventArgs args)
    {
        if (args.Function != EngineKeyFunctions.UIClick || item.Body.ChildCount == 0)
            return;

        args.Handle();
        item.SetExpanded(!item.Expanded);
    }

    private void AddIcon(TreeItem item, GuideEntry entry)
    {
        if (IconFor?.Invoke(entry) is not { } icon || item.Label.Parent is not { } row)
            return;

        var rect = new TextureRect
        {
            Texture = _entMan.System<SpriteSystem>().Frame0(icon),
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            SetSize = new Vector2(16, 16),
            VerticalAlignment = Control.VAlignment.Center,
            Margin = new Thickness(0, 0, 3, 0),
        };
        row.AddChild(rect);
        rect.SetPositionInParent(item.Label.GetPositionInParent());
    }
}
