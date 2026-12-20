using System.Text;
using Content.Client._WG.Guidebook.Search;
using Content.Client._WG.LoreBook;
using Content.Shared.Guidebook;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Guidebook.UI;

public sealed partial class WGGuidebookWindow
{
    /// <summary>Seconds of no typing before a query runs.</summary>
    public const float SearchDelay = 0.15f;

    /// <summary>Seconds a query must go without results before <see cref="SearchMissed"/> is raised.</summary>
    public const float SearchMissDelay = 1.5f;

    /// <summary>Shorter queries show nothing.</summary>
    public const int SearchMinLength = 2;

    /// <summary>Shorter queries are never reported as missed.</summary>
    public const int SearchMissMinLength = 3;

    /// <summary>The most result rows drawn at once.</summary>
    public const int SearchRowLimit = 50;

    private WGGuideSearchIndex _searchIndex = default!;
    private WGGuideSearchTicker _searchTicker = default!;
    private Label _searchStatus = default!;
    private Label _searchHint = default!;
    private ScrollContainer _searchScroll = default!;
    private BoxContainer _searchList = default!;
    private readonly List<WGGuideSearchResult> _searchResults = new();
    private readonly List<WGGuideSearchRow> _searchRows = new();
    private readonly HashSet<string> _searchMissed = new();
    private string _searchQuery = string.Empty;
    private int _searchSelected = -1;
    private float? _searchWait;
    private float? _searchMissWait;
    private bool _searchDirty = true;

    /// <summary>
    /// Raised with the trimmed, lowercased query when one of at least <see cref="SearchMissMinLength"/> characters finds
    /// nothing for <see cref="SearchMissDelay"/> seconds or Enter is pressed on it. At most once per query per window open.
    /// </summary>
    public event Action<string>? SearchMissed;

    /// <summary>The search index, built on first use from the entries with a row and the rule pages.</summary>
    public WGGuideSearchIndex SearchIndex
    {
        get
        {
            EnsureSearchIndex();
            return _searchIndex;
        }
    }

    /// <summary>The query the shown results are for, trimmed, or empty when none are shown.</summary>
    public string SearchQuery => _searchQuery;

    partial void InitSearch()
    {
        _searchIndex = new WGGuideSearchIndex();
        _searchTicker = new WGGuideSearchTicker();
        Toolbar.AddChild(_searchTicker);
        _searchTicker.Ticked += SearchTick;
        _searchTicker.Attached += () => _pages.Invalidated += OnSearchPagesInvalidated;
        _searchTicker.Detached += () => _pages.Invalidated -= OnSearchPagesInvalidated;

        _searchStatus = new Label { Margin = new Thickness(6, 4), FontColorOverride = Color.DarkGray };
        _searchList = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            Margin = new Thickness(5, 0, 10, 5),
        };
        _searchScroll = new ScrollContainer { HScrollEnabled = false, HorizontalExpand = true, VerticalExpand = true };
        _searchScroll.AddChild(_searchList);
        _searchHint = new Label
        {
            Text = Loc.GetString("wg-guidebook-search-hint"),
            FontColorOverride = Color.DarkGray,
            Margin = new Thickness(6, 2),
        };
        SearchHost.AddChild(_searchStatus);
        SearchHost.AddChild(_searchScroll);
        SearchHost.AddChild(_searchHint);

        SearchBox.OnFocusEnter += _ => OnSearchFocus();
        SearchBox.OnTextChanged += _ => OnSearchTextChanged();
        SearchBox.OnTextEntered += _ => OnSearchEntered();
        SearchBox.OnKeyBindDown += OnSearchKey;

        WindowOpened += () =>
        {
            _searchMissed.Clear();
            _searchDirty = true;
        };
        TreeRebuilt += () => _searchDirty = true;

        // A query still waiting to run would put its results over the page just opened.
        PageShown += (_, _, _) => DropSearchWait();
        HomeShown += DropSearchWait;

        _proto.PrototypesReloaded += OnSearchPrototypesReloaded;
        WindowDisposed += () => _proto.PrototypesReloaded -= OnSearchPrototypesReloaded;
    }

    /// <summary>Item names, and the pages their help opens, come from entity prototypes.</summary>
    private void OnSearchPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (!args.WasModified<EntityPrototype>())
            return;

        _searchDirty = true;
        _searchIndex.Clear(items: true);
        if (SearchHost.Visible)
            RunSearch();
    }

    private void DropSearchWait()
    {
        _searchWait = null;
        _searchMissWait = null;
    }

    /// <summary>Runs a query now, as if typed into the search box, and shows its results.</summary>
    public void Search(string query)
    {
        SearchBox.Text = query;
        _searchWait = null;
        _searchMissWait = null;
        if (query.Trim().Length < SearchMinLength)
            CloseSearch();
        else
            RunSearch();
    }

    /// <summary>Indexes the entries with a row in the contents, and the rule pages, unless that is already done.</summary>
    private void EnsureSearchIndex()
    {
        if (!_searchDirty && _searchIndex.Built)
            return;

        var lore = _entMan.System<WGLoreBookSystem>();
        var entries = new List<GuideEntry>();
        foreach (var (id, entry) in _entries)
        {
            if (lore.IsLore(id))
                continue;

            if (TreeBuilder.Items.ContainsKey(id) || entry.RuleEntry)
                entries.Add(entry);
        }

        _searchIndex.Build(entries);
        _searchDirty = false;
    }

    private void OnSearchFocus()
    {
        EnsureSearchIndex();
        if (!SearchHost.Visible && SearchBox.Text.Trim().Length >= SearchMinLength)
            RunSearch();
    }

    private void OnSearchTextChanged()
    {
        _searchMissWait = null;
        if (SearchBox.Text.Trim().Length < SearchMinLength)
        {
            _searchWait = null;
            CloseSearch();
            return;
        }

        _searchWait = SearchDelay;
    }

    private void OnSearchEntered()
    {
        var query = SearchBox.Text.Trim();
        if (query.Length < SearchMinLength)
            return;

        if (_searchWait != null || _searchQuery != query || !SearchHost.Visible)
        {
            _searchWait = null;
            RunSearch();
        }

        if (_searchResults.Count == 0)
        {
            ReportSearchMiss(query);
            return;
        }

        OpenSearchResult(Math.Max(0, _searchSelected));
    }

    private void OnSearchKey(GUIBoundKeyEventArgs args)
    {
        if (args.Function == EngineKeyFunctions.TextReleaseFocus)
        {
            // The line edit lets go of focus itself afterwards.
            _searchWait = null;
            _searchMissWait = null;
            SearchBox.Text = string.Empty;
            CloseSearch();
            return;
        }

        if (!SearchHost.Visible || _searchRows.Count == 0)
            return;

        if (args.Function == EngineKeyFunctions.TextHistoryPrev)
        {
            SelectSearchRow(Math.Max(0, _searchSelected - 1));
            args.Handle();
        }
        else if (args.Function == EngineKeyFunctions.TextHistoryNext)
        {
            SelectSearchRow(Math.Min(_searchRows.Count - 1, _searchSelected + 1));
            args.Handle();
        }
    }

    private void SearchTick(float frameTime)
    {
        if (_searchWait is { } wait)
        {
            wait -= frameTime;
            _searchWait = wait > 0f ? wait : null;
            if (wait <= 0f)
                RunSearch();
        }

        if (_searchMissWait is { } missWait)
        {
            missWait -= frameTime;
            _searchMissWait = missWait > 0f ? missWait : null;
            if (missWait <= 0f && _searchResults.Count == 0 && _searchQuery.Length >= SearchMissMinLength)
                ReportSearchMiss(_searchQuery);
        }

        OutlineTick();
    }

    private void RunSearch()
    {
        var query = SearchBox.Text.Trim();
        if (query.Length < SearchMinLength)
            return;

        EnsureSearchIndex();
        _searchQuery = query;
        _searchResults.Clear();
        _searchResults.AddRange(_searchIndex.Search(query));
        FillSearchRows(query);

        ShowSearch(true);
        UpdateOutlineVisibility();

        _searchMissWait = _searchResults.Count == 0 && query.Length >= SearchMissMinLength ? SearchMissDelay : null;
    }

    /// <summary>Leaves the results and goes back to the page or home page underneath.</summary>
    private void CloseSearch()
    {
        _searchQuery = string.Empty;
        _searchResults.Clear();
        ClearSearchRows();
        if (!SearchHost.Visible)
            return;

        ShowSearch(false);
        UpdateOutlineVisibility();
    }

    private void FillSearchRows(string query)
    {
        ClearSearchRows();
        var words = WGGuideSearchIndex.Words(query);

        _searchStatus.Text = _searchResults.Count == 0
            ? Loc.GetString("wg-guidebook-search-none", ("query", query))
            : _searchResults.Count > SearchRowLimit
                ? Loc.GetString("wg-guidebook-search-count-capped", ("count", _searchResults.Count), ("shown", SearchRowLimit))
                : Loc.GetString("wg-guidebook-search-count", ("count", _searchResults.Count));
        _searchHint.Visible = _searchResults.Count > 0;

        var shown = Math.Min(_searchResults.Count, SearchRowLimit);
        for (var i = 0; i < shown; i++)
        {
            var result = _searchResults[i];
            var snippet = WGGuideSearchIndex.Snippet(result.Doc, result.BodyAt, words);
            var row = new WGGuideSearchRow(result.Doc.Title, SearchPath(result.Doc.Id), SearchReason(result), snippet);
            var index = i;
            row.OnPressed += _ => OpenSearchResult(index);
            _searchList.AddChild(row);
            _searchRows.Add(row);
        }

        _searchSelected = -1;
        if (shown > 0)
            SelectSearchRow(0);
        _searchScroll.SetScrollValue(default);
    }

    private void ClearSearchRows()
    {
        foreach (var row in _searchRows)
        {
            row.Orphan();
        }

        _searchRows.Clear();
        _searchSelected = -1;
    }

    private void SelectSearchRow(int index)
    {
        if (index < 0 || index >= _searchRows.Count)
            return;

        if (_searchSelected >= 0 && _searchSelected < _searchRows.Count)
            _searchRows[_searchSelected].Selected = false;

        _searchSelected = index;
        var row = _searchRows[index];
        row.Selected = true;

        // Rows are laid out by now when the keyboard moves the selection; a fresh list starts at the top anyway.
        var top = row.Position.Y;
        var bottom = top + row.Size.Y;
        var height = _searchScroll.Size.Y;
        if (top < _searchScroll.VScroll)
            _searchScroll.VScroll = top;
        else if (height > 0f && bottom > _searchScroll.VScroll + height)
            _searchScroll.VScroll = bottom - height;
    }

    private void OpenSearchResult(int index)
    {
        if (index < 0 || index >= _searchResults.Count)
            return;

        var result = _searchResults[index];
        SearchBox.ReleaseKeyboardFocus();
        Navigate(result.Doc.Id, WGGuideSearchIndex.AnchorFor(result));
    }

    private void ReportSearchMiss(string query)
    {
        _searchMissWait = null;
        var key = WGGuideSearchIndex.Lower(query.Trim());
        if (key.Length < SearchMissMinLength || !_searchMissed.Add(key))
            return;

        SearchMissed?.Invoke(key);
    }

    /// <summary>The names of the page's parents in the contents, root first, or empty for a root.</summary>
    private string SearchPath(ProtoId<GuideEntryPrototype> id)
    {
        var path = TreeBuilder.PathTo(id);
        var builder = new StringBuilder();
        var separator = Loc.GetString("wg-guidebook-breadcrumb-separator");
        for (var i = 0; i < path.Count - 1; i++)
        {
            if (i > 0)
                builder.Append(' ').Append(separator).Append(' ');

            builder.Append(TryGetEntry(path[i], out var entry) ? Loc.GetString(entry.Name) : path[i].Id);
        }

        return builder.ToString();
    }

    private static string? SearchReason(WGGuideSearchResult result)
    {
        switch (result.Field)
        {
            case WGGuideSearchField.Heading when result.Heading >= 0 && result.Heading < result.Doc.Page.Headings.Count:
                var heading = WGGuidePageText.Plain(result.Doc.Page.Headings[result.Heading].Text);
                return Loc.GetString("wg-guidebook-search-in-heading", ("heading", heading));
            case WGGuideSearchField.Keyword when result.Match != null:
                return Loc.GetString("wg-guidebook-search-keyword", ("keyword", result.Match));
            case WGGuideSearchField.Item when result.Match != null:
                return Loc.GetString("wg-guidebook-search-item", ("item", result.Match));
            default:
                return null;
        }
    }

    private void OnSearchPagesInvalidated(ProtoId<GuideEntryPrototype>? id)
    {
        _searchDirty = true;
        if (id == null)
            _searchIndex.Clear(items: true);

        if (SearchHost.Visible)
            RunSearch();
    }
}
