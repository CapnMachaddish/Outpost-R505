using System.Linq;
using System.Numerics;
using Content.Client._WG.Guidebook.UI;
using Content.Client.Guidebook.Components;
using Content.Client.UserInterface.Systems.Guidebook;
using Content.Client.UserInterface.Systems.Info;
using Content.Shared._WG.Guidebook;
using Content.Shared.Guidebook;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._WG.Guidebook.Layout;

/// <summary>
/// Hides the entries <see cref="WGGuideLayoutPrototype"/>s list from the guidebook's contents tree, shows the single
/// rules under the core ruleset, and finds each row's icon. Icons that need a page read are found a few rows per frame
/// and kept.
/// </summary>
public sealed partial class WGGuideLayoutSystem : EntitySystem
{
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private WGGuidebookPages _pages = default!;

    /// <summary>How many icons are looked up per frame.</summary>
    private const int IconsPerFrame = 12;

    // Each entry's own icon, or null for none. A section's icon is never kept: it depends on the tree asking.
    private readonly Dictionary<string, SpriteSpecifier?> _icons = new();
    private readonly Queue<(WGGuidebookTree Tree, GuideEntry Entry)> _pending = new();
    // By tree, so a window built while another's rows are still queued gets its own icons.
    private readonly HashSet<(WGGuidebookTree Tree, string Id)> _queued = new();
    private Dictionary<string, List<string>>? _helpers;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        _pages.Invalidated += OnPagesInvalidated;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _pages.Invalidated -= OnPagesInvalidated;
    }

    /// <summary>The layouts in the order they are applied.</summary>
    public IEnumerable<WGGuideLayoutPrototype> Layouts()
    {
        return _proto.EnumeratePrototypes<WGGuideLayoutPrototype>().OrderBy(l => l.ID, StringComparer.Ordinal);
    }

    /// <summary>Takes every layout's hidden entries out of a shape. A hidden entry that is the only root stays.</summary>
    public void Apply(WGGuideTreeShape shape)
    {
        foreach (var layout in Layouts())
        {
            Apply(shape, layout);
        }
    }

    /// <summary>Takes one layout's hidden entries out of a shape; see <see cref="Apply(WGGuideTreeShape)"/>.</summary>
    public static void Apply(WGGuideTreeShape shape, WGGuideLayoutPrototype layout)
    {
        foreach (var hidden in layout.Hide)
        {
            var id = new ProtoId<GuideEntryPrototype>(hidden);
            if (shape.Roots.Count == 1 && shape.Roots[0] == id)
                continue;

            shape.Roots.Remove(id);
            foreach (var children in shape.Children.Values)
            {
                children.Remove(id);
            }
        }
    }

    /// <summary>
    /// Wraps a visibility rule so the single rules listed under the core ruleset get rows too. Anything the inner rule
    /// shows stays shown.
    /// </summary>
    public Func<GuideEntry, bool> WithRules(Func<GuideEntry, bool> inner)
    {
        return entry => inner(entry) || IsCoreRule(entry);
    }

    /// <summary>Whether an entry is a single rule the core ruleset lists as its child.</summary>
    public bool IsCoreRule(GuideEntry entry)
    {
        if (!entry.RuleEntry)
            return false;

        var core = _ui.GetUIController<InfoUIController>().GetCoreRuleEntry();
        return core.Children.Contains(new ProtoId<GuideEntryPrototype>(entry.Id));
    }

    /// <summary>
    /// The icon for a row in a tree: the entry's own, a layout's, or one found before, else its section's in this tree
    /// once the entry is known to have none. Otherwise the row is queued, its icon looked up over the next frames and
    /// added to the row, and null returned for now.
    /// </summary>
    public SpriteSpecifier? IconFor(WGGuidebookTree tree, GuideEntry entry)
    {
        if (_icons.TryGetValue(entry.Id, out var known))
            return known ?? AncestorIcon(tree, entry.Id);

        if (ExplicitIcon(entry.Id, entry) is { } icon)
        {
            _icons[entry.Id] = icon;
            return icon;
        }

        if (_queued.Add((tree, entry.Id)))
            _pending.Enqueue((tree, entry));

        return null;
    }

    /// <summary>
    /// Works out an entry's icon now: the first usable one of <see cref="Candidates"/>, else the nearest ancestor in the
    /// tree with a usable icon of its own. Only the entry's own is kept; the ancestor is found again for each tree.
    /// </summary>
    public SpriteSpecifier? Resolve(WGGuidebookTree? tree, GuideEntry entry)
    {
        if (!_icons.TryGetValue(entry.Id, out var own))
        {
            own = FirstUsable(Candidates(entry), IsUsable);
            _icons[entry.Id] = own;
        }

        return own ?? AncestorIcon(tree, entry.Id);
    }

    /// <summary>
    /// An entry's own icon candidates, best first: its own icon and the layouts', then each entity its page shows, then
    /// the entities whose guidebook help opens it (first-listed help first, then by ID).
    /// </summary>
    public IEnumerable<SpriteSpecifier> Candidates(GuideEntry entry)
    {
        foreach (var icon in ExplicitCandidates(entry.Id, entry))
        {
            yield return icon;
        }

        foreach (var embed in _pages.Get(entry).EmbeddedEntities)
        {
            if (_proto.HasIndex<EntityPrototype>(embed))
                yield return new SpriteSpecifier.EntityPrototype(embed);
        }

        _helpers ??= BuildHelpers();
        if (!_helpers.TryGetValue(entry.Id, out var helpers))
            yield break;

        foreach (var helper in helpers)
        {
            yield return new SpriteSpecifier.EntityPrototype(helper);
        }
    }

    /// <summary>The first candidate <paramref name="usable"/> accepts, or null.</summary>
    public static SpriteSpecifier? FirstUsable(IEnumerable<SpriteSpecifier> candidates, Func<SpriteSpecifier, bool> usable)
    {
        foreach (var candidate in candidates)
        {
            if (usable(candidate))
                return candidate;
        }

        return null;
    }

    /// <summary>Whether an icon draws as itself rather than as the engine's error sprite.</summary>
    public bool IsUsable(SpriteSpecifier icon)
    {
        var texture = _sprite.Frame0(icon);
        return !ReferenceEquals(texture, _sprite.GetFallbackState().Frame0)
            && !ReferenceEquals(texture, _sprite.GetFallbackTexture());
    }

    /// <summary>Forgets every icon found, so the next build looks them up again.</summary>
    public void ClearIcons()
    {
        _icons.Clear();
        _pending.Clear();
        _queued.Clear();
        _helpers = null;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        for (var i = 0; i < IconsPerFrame && _pending.TryDequeue(out var next); i++)
        {
            _queued.Remove((next.Tree, next.Entry.Id));
            if (Resolve(next.Tree, next.Entry) is not { } icon)
                continue;

            if (next.Tree.TryGetItem(next.Entry.Id, out var item) && !item.Disposed && ReferenceEquals(item.Metadata, next.Entry))
                AddIcon(item.Label, icon);
        }
    }

    /// <summary>The entry's own icon, else a layout's, whichever is usable first.</summary>
    private SpriteSpecifier? ExplicitIcon(string id, GuideEntry? entry)
    {
        return FirstUsable(ExplicitCandidates(id, entry), IsUsable);
    }

    private IEnumerable<SpriteSpecifier> ExplicitCandidates(string id, GuideEntry? entry)
    {
        if (entry?.Icon is { } own)
            yield return own;

        foreach (var layout in Layouts())
        {
            if (layout.Icons.TryGetValue(id, out var icon))
                yield return icon;
        }
    }

    private SpriteSpecifier? AncestorIcon(WGGuidebookTree? tree, string id)
    {
        if (tree == null)
            return null;

        var seen = new HashSet<string> { id };
        var current = new ProtoId<GuideEntryPrototype>(id);
        while (tree.TryGetParent(current, out var parent) && seen.Add(parent.Id))
        {
            _proto.TryIndex(parent, out var parentEntry);
            if (ExplicitIcon(parent.Id, parentEntry) is { } icon)
                return icon;

            current = parent;
        }

        return null;
    }

    /// <summary>Entry ID to the entity prototypes whose guidebook help opens it: first-listed help first, then by ID.</summary>
    private Dictionary<string, List<string>> BuildHelpers()
    {
        var found = new Dictionary<string, List<(bool First, string Entity)>>();
        foreach (var proto in _proto.EnumeratePrototypes<EntityPrototype>())
        {
            if (proto.Abstract || !proto.TryComp<GuideHelpComponent>(out var help, _factory))
                continue;

            for (var i = 0; i < help.Guides.Count; i++)
            {
                var guide = help.Guides[i].Id;
                if (!found.TryGetValue(guide, out var list))
                    found[guide] = list = new List<(bool First, string Entity)>();

                list.Add((i == 0, proto.ID));
            }
        }

        return found.ToDictionary(
            p => p.Key,
            p => p.Value
                .OrderByDescending(h => h.First)
                .ThenBy(h => h.Entity, StringComparer.Ordinal)
                .Select(h => h.Entity)
                .Distinct()
                .ToList());
    }

    private void AddIcon(Label label, SpriteSpecifier icon)
    {
        if (label.Parent is not { } row)
            return;

        var rect = new TextureRect
        {
            Texture = _sprite.Frame0(icon),
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            SetSize = new Vector2(16, 16),
            VerticalAlignment = Control.VAlignment.Center,
            Margin = new Thickness(0, 0, 3, 0),
        };
        row.AddChild(rect);
        rect.SetPositionInParent(label.GetPositionInParent());
    }

    private void OnPagesInvalidated(ProtoId<GuideEntryPrototype>? id)
    {
        if (id is { } one)
            _icons.Remove(one.Id);
        else
            ClearIcons();
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        var layout = args.WasModified<WGGuideLayoutPrototype>();
        if (layout || args.WasModified<GuideEntryPrototype>() || args.WasModified<EntityPrototype>())
            ClearIcons();

        if (layout && _ui.GetUIController<GuidebookUIController>().WGWindow is { } window && window.Entries.Count > 0)
            window.RebuildTree();
    }
}
