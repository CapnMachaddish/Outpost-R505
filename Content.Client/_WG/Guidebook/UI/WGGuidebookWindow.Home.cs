using System.Linq;
using Content.Shared.Guidebook;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Guidebook.UI;

public sealed partial class WGGuidebookWindow
{
    /// <summary>How many recent pages the home page lists.</summary>
    public const int HomeRecentLimit = 8;

    /// <summary>How wide a recent page's button may grow before its name is cut off.</summary>
    private const float HomeRecentMaxWidth = 240f;

    private readonly WrapContainer _homeTiles = new()
    {
        LayoutAxis = Axis.Horizontal,
        EqualSize = true,
        SeparationOverride = 6,
        CrossSeparationOverride = 6,
        HorizontalExpand = true,
        Margin = new Thickness(0, 4, 0, 10),
    };

    private readonly BoxContainer _homeRecentPanel = new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        HorizontalExpand = true,
        Visible = false,
    };

    private readonly WrapContainer _homeRecent = new()
    {
        LayoutAxis = Axis.Horizontal,
        SeparationOverride = 4,
        CrossSeparationOverride = 4,
        HorizontalExpand = true,
        Margin = new Thickness(0, 4, 0, 10),
    };

    /// <summary>Top of the home page, above the section tiles, such as for a new player's checklist.</summary>
    public BoxContainer HomeTop { get; } = new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        HorizontalExpand = true,
    };

    /// <summary>Favourite pages on the home page, below the section tiles. Shown only while it holds something.</summary>
    public BoxContainer HomeFavorites { get; } = new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        HorizontalExpand = true,
        Visible = false,
    };

    /// <summary>Pages changed since they were last read, below the favourites. Shown only while it holds something.</summary>
    public BoxContainer HomeChanged { get; } = new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        HorizontalExpand = true,
        Visible = false,
    };

    /// <summary>Replaces the placeholder home page with section tiles, the hosts above and the recent pages.</summary>
    partial void InitHome()
    {
        HomeDefault.Visible = false;

        HomeHost.AddChild(HomeTop);
        HomeHost.AddChild(HomeHeading("wg-guide-home-sections"));
        HomeHost.AddChild(_homeTiles);
        HomeHost.AddChild(HomeFavorites);
        HomeHost.AddChild(HomeChanged);

        _homeRecentPanel.AddChild(HomeHeading("wg-guide-home-recent"));
        _homeRecentPanel.AddChild(_homeRecent);
        HomeHost.AddChild(_homeRecentPanel);
        InitLegend();

        foreach (var host in new[] { HomeFavorites, HomeChanged })
        {
            var box = host;
            box.OnChildAdded += _ => box.Visible = box.ChildCount > 0;
            box.OnChildRemoved += _ => box.Visible = box.ChildCount > 0;
        }

        TreeRebuilt += UpdateHomeTiles;
        RecentChanged += UpdateHomeRecent;
        UpdateHomeRecent();
    }

    private static Label HomeHeading(string key)
    {
        return new Label { Text = Loc.GetString(key), StyleClasses = { "LabelHeading" } };
    }

    /// <summary>One tile per top-level row of the contents tree.</summary>
    private void UpdateHomeTiles()
    {
        _homeTiles.RemoveAllChildren();

        if (TreeBuilder.Shape is not { } shape)
            return;

        var sprites = _entMan.System<SpriteSystem>();
        foreach (var root in shape.Roots)
        {
            if (!TreeBuilder.TryGetItem(root, out var item) || item.Metadata is not GuideEntry entry)
                continue;

            var icon = TreeBuilder.IconFor?.Invoke(entry) is { } sprite ? sprites.Frame0(sprite) : null;
            var tile = new WGGuideHomeTile(root, Loc.GetString(entry.Name), CountSectionRows(shape, root), icon);
            tile.OnPressed += _ => Navigate(root);
            _homeTiles.AddChild(tile);
        }
    }

    /// <summary>How many rows a section has, itself included.</summary>
    private int CountSectionRows(WGGuideTreeShape shape, ProtoId<GuideEntryPrototype> section)
    {
        var count = 0;
        var seen = new HashSet<ProtoId<GuideEntryPrototype>>();
        var stack = new Stack<ProtoId<GuideEntryPrototype>>();
        stack.Push(section);
        while (stack.Count > 0)
        {
            var id = stack.Pop();
            if (!seen.Add(id) || !TreeBuilder.Items.ContainsKey(id))
                continue;

            count++;
            if (!shape.Children.TryGetValue(id, out var children))
                continue;

            foreach (var child in children)
            {
                stack.Push(child);
            }
        }

        return count;
    }

    private void UpdateHomeRecent()
    {
        _homeRecent.RemoveAllChildren();

        foreach (var id in RecentShown(Recent, HomeRecentLimit, HomeRecentName))
        {
            var target = id;
            var name = HomeRecentName(id)!;

            // A clipped label measures zero wide, which left the buttons as empty boxes in the wrap container. The
            // label keeps its width and is cut off at the button's edge instead.
            var button = new Button { Text = name, ToolTip = name, MaxWidth = HomeRecentMaxWidth };
            button.Label.RectClipContent = true;
            button.OnPressed += _ => Navigate(target);
            _homeRecent.AddChild(button);
        }

        _homeRecentPanel.Visible = _homeRecent.ChildCount > 0;
    }

    /// <summary>A recent page's shown name, or null when it can't be listed: unknown, lore, or with an empty name.</summary>
    private string? HomeRecentName(ProtoId<GuideEntryPrototype> id)
    {
        if (IsLoreEntry(id) || !TryGetEntry(id, out var entry))
            return null;

        var name = Loc.GetString(entry.Name);
        return string.IsNullOrWhiteSpace(name) ? null : name;
    }

    /// <summary>The first <paramref name="limit"/> recent pages that have a name to show, newest first.</summary>
    public static List<ProtoId<GuideEntryPrototype>> RecentShown(
        IEnumerable<ProtoId<GuideEntryPrototype>> recent,
        int limit,
        Func<ProtoId<GuideEntryPrototype>, string?> name)
    {
        var shown = new List<ProtoId<GuideEntryPrototype>>();
        foreach (var id in recent)
        {
            if (shown.Count >= limit)
                break;

            if (!shown.Contains(id) && name(id) != null)
                shown.Add(id);
        }

        return shown;
    }
}
