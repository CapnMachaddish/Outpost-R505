using Content.Client._WG.FontAwesome;
using Content.Client.UserInterface.Controls.FancyTree;
using Content.Shared.Guidebook;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;

namespace Content.Client._WG.Guidebook.UI;

public sealed partial class WGGuidebookWindow
{
    /// <summary>The size of the favourite stars at the end of contents rows.</summary>
    public const int TreeStarSize = 11;

    /// <summary>The width kept free for a row's star, shown or not, so rows don't shift.</summary>
    private const float TreeStarWidth = 16f;

    /// <summary>The colour of a favourite's filled star.</summary>
    public static readonly Color FavoriteStarColor = Color.Gold;

    private static readonly Color HollowStarColor = Color.LightGray;

    private readonly Dictionary<TreeItem, (string Id, Label Star)> _treeStars = new();
    private WGGuideTreeStarTicker _treeStarTicker = default!;
    private TreeItem? _treeStarHovered;

    /// <summary>Adds a favourite star to every row of a page that can be a favourite.</summary>
    private void InitTreeStars()
    {
        _treeStarTicker = new WGGuideTreeStarTicker();
        Toolbar.AddChild(_treeStarTicker);
        _treeStarTicker.Ticked += UpdateTreeStarHover;

        TreeBuilder.RowBuilt += OnTreeStarRowBuilt;
        TreeRebuilt += OnTreeStarsRebuilt;
    }

    private void OnTreeStarRowBuilt(TreeItem item, GuideEntry entry)
    {
        if (!_account.IsBookEntry(entry.Id) || item.Label.Parent is not { } row)
            return;

        var star = new Label
        {
            MouseFilter = MouseFilterMode.Stop,
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
        };
        var id = entry.Id;
        star.OnKeyBindDown += args => OnTreeStarDown(star, id, args);

        // The holder keeps the star's width when it is hidden.
        var holder = new Control { MinWidth = TreeStarWidth, Margin = new Thickness(2, 0, 2, 0) };
        holder.AddChild(star);
        row.AddChild(new Control { HorizontalExpand = true });
        row.AddChild(holder);

        _treeStars[item] = (id, star);
        SetTreeStar(star, id, false);
    }

    /// <summary>A click on a star changes the favourite without selecting, opening or expanding the row.</summary>
    private void OnTreeStarDown(Label star, string id, GUIBoundKeyEventArgs args)
    {
        if (args.Function != EngineKeyFunctions.UIClick)
            return;

        args.Handle();
        star.HideTooltip();
        _account.ToggleFavorite(id);
    }

    private void OnTreeStarsRebuilt()
    {
        foreach (var item in new List<TreeItem>(_treeStars.Keys))
        {
            if (item.Disposed)
                _treeStars.Remove(item);
        }

        if (_treeStarHovered is { Disposed: true })
            _treeStarHovered = null;
    }

    /// <summary>Redraws every row's star, after the favourites or the player's data changed.</summary>
    private void UpdateTreeStars()
    {
        foreach (var (item, row) in _treeStars)
        {
            SetTreeStar(row.Star, row.Id, item == _treeStarHovered);
        }
    }

    /// <summary>
    /// Finds the row under the cursor once a frame. The engine hovers only the topmost control that takes the mouse, so
    /// the row button's own enter and exit fire whenever the cursor moves onto its arrow or star; the nearest row
    /// above the hovered control is the same row on all of them.
    /// </summary>
    private void UpdateTreeStarHover()
    {
        var hovered = RowUnder(UserInterfaceManager.CurrentlyHovered);
        if (hovered == _treeStarHovered)
            return;

        var old = _treeStarHovered;
        _treeStarHovered = hovered;
        if (old != null && _treeStars.TryGetValue(old, out var left))
            SetTreeStar(left.Star, left.Id, false);

        if (hovered != null && _treeStars.TryGetValue(hovered, out var entered))
            SetTreeStar(entered.Star, entered.Id, true);
    }

    /// <summary>The nearest contents row above a control, which is its own row: child rows are rows of their own.</summary>
    private static TreeItem? RowUnder(Control? control)
    {
        for (var current = control; current != null; current = current.Parent)
        {
            if (current is TreeItem item)
                return item;
        }

        return null;
    }

    private void SetTreeStar(Label star, string id, bool hovered)
    {
        if (star.Disposed)
            return;

        var favorite = _account.IsFavorite(id);
        var state = WGGuideTreeStars.StateFor(_account.HasState, favorite, hovered);
        star.Visible = state != WGGuideStarState.Hidden;
        if (state == WGGuideStarState.Hidden)
            return;

        WGFontAwesome.SetIcon(star, WGGuideTreeStars.Icon, TreeStarSize, WGGuideTreeStars.StyleFor(state));
        star.FontColorOverride = state == WGGuideStarState.Filled ? FavoriteStarColor : HollowStarColor;
        star.ToolTip = Loc.GetString(WGGuideTreeStars.TooltipKey(favorite));
    }
}
