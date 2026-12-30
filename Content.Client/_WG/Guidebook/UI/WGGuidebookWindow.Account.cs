using System.Linq;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.Guidebook.Account;
using Content.Client.UserInterface.Controls.FancyTree;
using Content.Shared._WG.Guidebook.Account;
using Content.Shared.Guidebook;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Guidebook.UI;

public sealed partial class WGGuidebookWindow
{
    /// <summary>How many New and Updated pages the home page lists.</summary>
    public const int HomeChangedLimit = 10;

    private static readonly Color AccountNewColor = Color.LimeGreen;
    private static readonly Color AccountUpdatedColor = Color.Gold;

    private WGGuideAccountClientSystem _account = default!;
    private readonly Dictionary<string, Label> _accountMarks = new();

    private readonly BoxContainer _accountSidebar = new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        HorizontalExpand = true,
        Visible = false,
        Margin = new Thickness(2, 2, 2, 6),
    };

    private readonly BoxContainer _accountSidebarRows = new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        HorizontalExpand = true,
    };

    /// <summary>The star in the toolbar that adds the open page to the favourites or takes it out.</summary>
    public Button FavoriteButton { get; private set; } = default!;

    /// <summary>Wires the favourites star and lists, read tracking, and the New and Updated marks.</summary>
    partial void InitAccount()
    {
        _account = _entMan.System<WGGuideAccountClientSystem>();

        FavoriteButton = new Button
        {
            ToggleMode = true,
            Disabled = true,
            Margin = new Thickness(0, 0, 4, 0),
        };
        FavoriteButton.OnPressed += _ => OnAccountStarPressed();
        ToolbarExtras.AddChild(FavoriteButton);
        FavoriteButton.SetPositionInParent(0);

        _accountSidebar.AddChild(new Label
        {
            Text = Loc.GetString("wg-guide-account-favorites"),
            StyleClasses = { "LabelHeading" },
        });
        _accountSidebar.AddChild(_accountSidebarRows);
        SidebarTop.AddChild(_accountSidebar);

        TreeBuilder.RowBuilt += OnAccountRowBuilt;
        TreeRebuilt += OnAccountTreeRebuilt;
        PageShown += OnAccountPageShown;
        HomeShown += UpdateAccountStar;
        WindowDisposed += OnAccountDisposed;

        _account.StateChanged += UpdateAccountStar;
        _account.FavoritesChanged += OnAccountFavoritesChanged;
        _account.MarksChanged += OnAccountMarksChanged;

        if (!_account.HasState)
            _account.Request();

        _account.EnsureScan();
        OnAccountFavoritesChanged();
        UpdateAccountChanged();
        InitTreeStars();
        AddAccountLegend();
    }

    /// <summary>Explains the favourite star and the New and Updated marks in the home page legend.</summary>
    private void AddAccountLegend()
    {
        var star = WGFontAwesome.Label(WGGuideTreeStars.Icon, TreeStarSize, WGFontAwesomeStyle.Solid);
        star.FontColorOverride = FavoriteStarColor;
        star.HorizontalAlignment = HAlignment.Left;
        AddLegendRow(star, Loc.GetString("wg-guide-legend-favorite-desc"));
        AddLegendRow(Loc.GetString("wg-guide-account-mark-new"), AccountNewColor, Loc.GetString("wg-guide-legend-new-desc"));
        AddLegendRow(Loc.GetString("wg-guide-account-mark-updated"), AccountUpdatedColor,
            Loc.GetString("wg-guide-legend-updated-desc"));
    }

    private void OnAccountDisposed()
    {
        _account.StateChanged -= UpdateAccountStar;
        _account.FavoritesChanged -= OnAccountFavoritesChanged;
        _account.MarksChanged -= OnAccountMarksChanged;
    }

    private void OnAccountStarPressed()
    {
        if (Current is { } current)
            _account.ToggleFavorite(current.Id);

        UpdateAccountStar();
    }

    private void UpdateAccountStar()
    {
        var favorite = Current is { } current && _account.IsFavorite(current.Id);
        FavoriteButton.Disabled = Current == null || !_account.HasState;
        FavoriteButton.Pressed = favorite;
        SetToolbarIcon(FavoriteButton, WGGuideTreeStars.Icon, "wg-guide-account-star",
            !_account.HasState ? "wg-guide-account-star-waiting" : WGGuideTreeStars.TooltipKey(favorite));

        // The toolbar draws the solid style; a page that isn't a favourite gets the outline.
        WGFontAwesome.SetIcon(FavoriteButton.Label, WGGuideTreeStars.Icon, ToolbarIconSize,
            favorite ? WGFontAwesomeStyle.Solid : WGFontAwesomeStyle.Regular);
    }

    private void OnAccountPageShown(GuideEntry entry, WGGuidePage page, string? anchor)
    {
        if (!page.Missing)
            _account.MarkRead(entry.Id, page.HashHex);

        UpdateAccountStar();
    }

    private void OnAccountRowBuilt(TreeItem item, GuideEntry entry)
    {
        if (item.Label.Parent is not { } row)
            return;

        var mark = new Label
        {
            Visible = false,
            VerticalAlignment = VAlignment.Center,
            Margin = new Thickness(4, 0, 2, 0),
        };
        row.AddChild(mark);
        _accountMarks[entry.Id] = mark;
        SetAccountMark(mark, _account.MarkFor(entry.Id));
    }

    private void OnAccountTreeRebuilt()
    {
        foreach (var (id, label) in _accountMarks.ToArray())
        {
            if (label.Disposed)
                _accountMarks.Remove(id);
        }

        // Icons the tree resolved meanwhile show in the lists now.
        OnAccountFavoritesChanged();
    }

    private void OnAccountMarksChanged(IReadOnlyCollection<string>? ids)
    {
        if (ids == null)
        {
            foreach (var (id, label) in _accountMarks)
            {
                SetAccountMark(label, _account.MarkFor(id));
            }
        }
        else
        {
            foreach (var id in ids)
            {
                if (_accountMarks.TryGetValue(id, out var label))
                    SetAccountMark(label, _account.MarkFor(id));
            }
        }

        UpdateAccountChanged();
    }

    private static void SetAccountMark(Label label, WGGuideMark mark)
    {
        if (label.Disposed)
            return;

        label.Visible = mark != WGGuideMark.None;
        if (mark == WGGuideMark.None)
            return;

        label.Text = Loc.GetString(mark == WGGuideMark.New ? "wg-guide-account-mark-new" : "wg-guide-account-mark-updated");
        label.FontColorOverride = mark == WGGuideMark.New ? AccountNewColor : AccountUpdatedColor;
    }

    private void OnAccountFavoritesChanged()
    {
        UpdateAccountStar();
        UpdateTreeStars();

        _accountSidebarRows.RemoveAllChildren();
        HomeFavorites.RemoveAllChildren();

        var favorites = _account.Data?.Favorites ?? new List<string>();
        var shown = new List<(string Id, GuideEntry Entry)>();
        foreach (var id in favorites)
        {
            if (TryGetEntry(id, out var entry))
                shown.Add((id, entry));
        }

        _accountSidebar.Visible = shown.Count > 0;
        if (shown.Count == 0)
            return;

        HomeFavorites.AddChild(new Label
        {
            Text = Loc.GetString("wg-guide-account-favorites"),
            StyleClasses = { "LabelHeading" },
        });

        for (var i = 0; i < shown.Count; i++)
        {
            var (id, entry) = shown[i];
            var name = Loc.GetString(entry.Name);
            var icon = AccountIcon(entry);
            var target = id;

            _accountSidebarRows.AddChild(new WGGuideAccountPageRow(id, name, icon, () => Navigate(target)));

            var row = new WGGuideAccountPageRow(id, name, icon, () => Navigate(target));
            var index = favorites.IndexOf(id);
            if (i > 0)
            {
                row.AddButton(Loc.GetString("wg-guide-account-move-up"), Loc.GetString("wg-guide-account-move-up-tooltip"),
                    () => _account.MoveFavorite(target, index - 1));
            }

            if (i < shown.Count - 1)
            {
                row.AddButton(Loc.GetString("wg-guide-account-move-down"), Loc.GetString("wg-guide-account-move-down-tooltip"),
                    () => _account.MoveFavorite(target, index + 1));
            }

            row.AddButton(Loc.GetString("wg-guide-account-remove"), Loc.GetString("wg-guide-account-remove-tooltip"),
                () => _account.ToggleFavorite(target));
            HomeFavorites.AddChild(row);
        }

        HomeFavorites.AddChild(new Control { MinHeight = 10 });
    }

    /// <summary>Lists up to <see cref="HomeChangedLimit"/> New and Updated pages on the home page, Updated first.</summary>
    private void UpdateAccountChanged()
    {
        HomeChanged.RemoveAllChildren();

        var marked = new List<(string Id, WGGuideMark Mark, string Name, GuideEntry Entry)>();
        foreach (var (id, mark) in _account.Marked())
        {
            if (TryGetEntry(id, out var entry))
                marked.Add((id, mark, Loc.GetString(entry.Name), entry));
        }

        if (marked.Count == 0)
            return;

        marked.Sort((a, b) => a.Mark != b.Mark
            ? b.Mark.CompareTo(a.Mark)
            : string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));

        HomeChanged.AddChild(new Label
        {
            Text = Loc.GetString("wg-guide-account-changed"),
            StyleClasses = { "LabelHeading" },
        });

        foreach (var (id, mark, name, entry) in marked.Take(HomeChangedLimit))
        {
            var target = id;
            var row = new WGGuideAccountPageRow(id, name, AccountIcon(entry), () => Navigate(target));
            row.AddTag(Loc.GetString(mark == WGGuideMark.New ? "wg-guide-account-mark-new" : "wg-guide-account-mark-updated"),
                mark == WGGuideMark.New ? AccountNewColor : AccountUpdatedColor);
            HomeChanged.AddChild(row);
        }

        if (marked.Count > HomeChangedLimit)
        {
            HomeChanged.AddChild(new Label
            {
                Text = Loc.GetString("wg-guide-account-changed-more", ("count", marked.Count - HomeChangedLimit)),
                FontColorOverride = Color.DarkGray,
            });
        }

        var markAll = new Button
        {
            Text = Loc.GetString("wg-guide-account-mark-all"),
            ToolTip = Loc.GetString("wg-guide-account-mark-all-tooltip"),
            HorizontalAlignment = HAlignment.Left,
            Margin = new Thickness(0, 4, 0, 10),
        };
        markAll.OnPressed += _ => _account.MarkAllRead();
        HomeChanged.AddChild(markAll);
    }

    /// <summary>The page's icon if the tree has one for it, without waiting for one to be looked up.</summary>
    private Texture? AccountIcon(GuideEntry entry)
    {
        return TreeBuilder.IconFor?.Invoke(entry) is { } sprite ? _entMan.System<SpriteSystem>().Frame0(sprite) : null;
    }
}
