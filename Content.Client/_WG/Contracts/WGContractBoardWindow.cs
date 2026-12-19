using System.Globalization;
using System.Linq;
using System.Numerics;
using Content.Client.UserInterface.Controls;
using Content.Shared._WG.Contracts;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.Contracts;

/// <summary>The contract board window: header, tabs, the rail, the sector chart or list, and the picked contract's page.</summary>
public sealed partial class WGContractBoardWindow : FancyWindow
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    private static readonly ProtoId<WGContractStandingPrototype> StandingTable = "WGContractStanding";

    public enum Tab
    {
        Offers,
        Accepted,
        Stories,
        History,
        Standing,
        Favours,
    }

    public event Action<int, bool>? OnAccept;
    public event Action<int>? OnAbandon;

    /// <summary>A favour spent: on a contract by id, or for a word from one contractor with another, by id.</summary>
    public event Action<WGContractFavour, int, string?, string?>? OnFavour;

    /// <summary>A call-in asked for on the Favours tab, by its prototype id.</summary>
    public event Action<string>? OnCallIn;

    /// <summary>The map view, for pointing it at a spot.</summary>
    public WGContractMapControl Map => _map;

    private readonly Dictionary<Tab, WGContractTabButton> _tabs = new();
    private readonly WGContractLetters _location;
    private readonly WGContractLetters _lattice;
    private readonly Label _character;
    private readonly WGContractTheme.ClipRow _chips;
    private readonly WGContractSwitch _view;
    private readonly BoxContainer _rail;
    private readonly ScrollContainer _inviteScroll;
    private readonly BoxContainer _invites;
    private readonly Control _listColumn;
    private readonly BoxContainer _list;
    private readonly WGContractDetails _details;
    private readonly ScrollContainer _standingScroll;
    private readonly WGContractStandingList _standing;
    private readonly ScrollContainer _storiesScroll;
    private readonly WGContractStoryList _stories;
    private readonly ScrollContainer _favoursScroll;
    private readonly WGContractFavourList _favours;
    private readonly List<WGContractTableRow> _rows = new();
    private readonly WGContractMapControl _map;
    private readonly WGContractBackdrop _backdrop = new();
    private readonly WGContractWatermark _watermark = new();
    private List<WGContractCareerPrototype> _careers = new();

    /// <summary>What the rail was last built from, so a state that changes none of it leaves the rail alone.</summary>
    private string? _railShown;

    private WGContractBoardState? _state;
    private Tab _tab = Tab.Offers;
    private int? _selected;
    private int? _confirm;
    private TimeSpan _nextTick;
    private bool _mapView = WGContractFilters.BoardChart;

    public WGContractBoardWindow()
    {
        IoCManager.InjectDependencies(this);
        Title = Loc.GetString("wg-contract-board-title");
        // A small screen, or a large UI scale, gets a window that fits on it.
        var screen = UserInterfaceManager.RootControl.Size - new Vector2(24, 24);
        MinSize = Vector2.Min(new Vector2(1040, 660), screen);
        SetSize = Vector2.Max(MinSize, Vector2.Min(new Vector2(1440, 930), screen));

        var root = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical };
        ContentsContainer.AddChild(new PanelContainer { PanelOverride = WGContractTheme.Box(WGContractTheme.Window), Children = { root } });

        // The header: the board's mark and name, where it stands, and how many of the Lattice's anchors still do.
        var header = new WGContractHeaderBar();
        var headerRow = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, Margin = new Thickness(16, 0, 14, 0), MinHeight = 46 };
        headerRow.AddChild(new WGContractKeyIcon(WGContractKeyIcon.Kind.Hex, WGContractTheme.Amber)
        {
            MinSize = new Vector2(22, 22), VerticalAlignment = VAlignment.Center, Margin = new Thickness(0, 0, 14, 0),
        });
        headerRow.AddChild(new WGContractLetters(Loc.GetString("wg-contract-header-title"), WGContractTheme.Display(15), WGContractTheme.White, 0.22f)
        {
            VerticalAlignment = VAlignment.Center,
        });
        headerRow.AddChild(new PanelContainer
        {
            PanelOverride = WGContractTheme.Box(Color.FromHex("#333a46")), MinSize = new Vector2(1, 18), Margin = new Thickness(14, 0),
            VerticalAlignment = VAlignment.Center,
        });
        _location = new WGContractLetters(string.Empty, WGContractTheme.Mono(12), WGContractTheme.Muted, 0.08f)
        {
            VerticalAlignment = VAlignment.Center, HorizontalExpand = true,
        };
        headerRow.AddChild(_location);
        _lattice = new WGContractLetters(string.Empty, WGContractTheme.Mono(11), WGContractTheme.Lattice, 0.08f) { VerticalAlignment = VAlignment.Center };
        headerRow.AddChild(_lattice);
        header.AddChild(headerRow);
        root.AddChild(header);

        // The tabs, the chart or list switch, and the viewer's name and chips.
        var tabBar = new PanelContainer { PanelOverride = WGContractTheme.Box(WGContractTheme.Panel) };
        var tabs = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, Margin = new Thickness(16, 0) };
        foreach (var tab in Enum.GetValues<Tab>())
        {
            var button = new WGContractTabButton();
            button.OnPressed += _ => SetTab(tab);
            _tabs[tab] = button;
            tabs.AddChild(button);
        }

        _view = new WGContractSwitch(Loc.GetString("wg-contract-view-map"), Loc.GetString("wg-contract-view-list"))
        {
            Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VAlignment.Center,
        };
        _view.OnPicked += index =>
        {
            WGContractFilters.BoardChart = index == 0;
            SetView(index == 0);
        };
        _view.Pick(_mapView ? 0 : 1);
        tabs.AddChild(_view);
        // The name and chips drop out, name first, rather than widen the window.
        _character = WGContractTheme.Text(string.Empty, WGContractTheme.White, WGContractTheme.Sans(12, true));
        _character.VerticalAlignment = VAlignment.Center;
        // Spaced as the chips are, which sit 6 above their own bottom margin, so all of them centre on the tabs.
        _character.Margin = new Thickness(0, 0, 10, 6);
        _chips = new WGContractTheme.ClipRow { HorizontalExpand = true, VerticalAlignment = VAlignment.Stretch, Margin = new Thickness(12, 6, 0, 0) };
        tabs.AddChild(_chips);
        tabBar.AddChild(tabs);
        root.AddChild(tabBar);
        root.AddChild(Rule());

        var body = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, VerticalExpand = true };
        root.AddChild(body);

        _rail = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, Margin = new Thickness(16, 16, 16, 18) };
        var railScroll = new ScrollContainer { HScrollEnabled = false, VerticalExpand = true };
        railScroll.AddChild(_rail);
        body.AddChild(new PanelContainer
        {
            PanelOverride = WGContractTheme.Box(WGContractTheme.Panel), MinWidth = 264, Children = { railScroll },
        });
        body.AddChild(new PanelContainer { PanelOverride = WGContractTheme.Box(WGContractTheme.Line), MinWidth = 1 });

        var centre = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, HorizontalExpand = true };
        _invites = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical };
        _inviteScroll = new ScrollContainer { HScrollEnabled = false, MaxHeight = 120, Visible = false };
        _inviteScroll.AddChild(_invites);
        centre.AddChild(_inviteScroll);
        _map = new WGContractMapControl { HorizontalExpand = true, VerticalExpand = true };
        _map.OnSelect += Select;
        centre.AddChild(_map);

        // The list: a table on the starfield.
        _list = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical };
        var table = new PanelContainer
        {
            PanelOverride = WGContractTheme.Plate(WGContractTheme.Lit(Color.FromHex("#0c0e12").WithAlpha(0.94f)), WGContractTheme.Line),
            Margin = new Thickness(18), VerticalAlignment = VAlignment.Top,
            Children = { new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, Children = { new WGContractTableHeader(), _list } } },
        };
        var listScroll = new ScrollContainer { HScrollEnabled = false, VerticalExpand = true };
        listScroll.AddChild(table);
        _listColumn = new WGContractSkyPanel { HorizontalExpand = true, VerticalExpand = true, Children = { listScroll } };
        centre.AddChild(_listColumn);

        _standing = new WGContractStandingList();
        _standingScroll = new ScrollContainer { VerticalExpand = true, HorizontalExpand = true, HScrollEnabled = false, Visible = false };
        _standingScroll.AddChild(_standing);
        centre.AddChild(_standingScroll);

        _stories = new WGContractStoryList();
        _stories.OnOpen += OpenStory;
        _storiesScroll = new ScrollContainer { VerticalExpand = true, HorizontalExpand = true, HScrollEnabled = false, Visible = false };
        _storiesScroll.AddChild(_stories);
        centre.AddChild(_storiesScroll);

        _favours = new WGContractFavourList();
        _favours.OnCallIn += id => OnCallIn?.Invoke(id);
        _favours.OnWord += (from, to) => OnFavour?.Invoke(WGContractFavour.Word, 0, from, to);
        _favoursScroll = new ScrollContainer { VerticalExpand = true, HorizontalExpand = true, HScrollEnabled = false, Visible = false };
        _favoursScroll.AddChild(_favours);
        centre.AddChild(_favoursScroll);
        // The pages lie over the backdrop and under the page's name; the chart covers the one and goes without the other.
        body.AddChild(new Control { HorizontalExpand = true, Children = { _backdrop, centre, _watermark } });

        body.AddChild(new PanelContainer { PanelOverride = WGContractTheme.Box(WGContractTheme.Line), MinWidth = 1 });
        _details = new WGContractDetails(_timing) { HorizontalExpand = false, SetWidth = 340 };
        _details.OnAction += OnDetailsAction;
        _details.OnFavour += (contract, favour) => OnFavour?.Invoke(favour, contract.Id, null, null);
        _details.OnClose += () => Select(null);
        _details.OnPick += id => Select(id);
        body.AddChild(_details);

        SetTab(Tab.Offers);
    }

    private static PanelContainer Rule()
    {
        return new PanelContainer { PanelOverride = WGContractTheme.Box(WGContractTheme.Line), MinHeight = 1 };
    }

    public void UpdateState(WGContractBoardState state)
    {
        _state = state;
        _details.Context = state.Map;
        _tabs[Tab.Offers].Title = Loc.GetString("wg-contract-tab-offers-plain");
        _tabs[Tab.Accepted].Title = Loc.GetString("wg-contract-tab-accepted-plain", ("count", state.Active.Count), ("max", state.MaxActive));
        _tabs[Tab.Stories].Title = Loc.GetString("wg-contract-tab-stories-plain");
        _tabs[Tab.History].Title = Loc.GetString("wg-contract-tab-history");
        _tabs[Tab.Standing].Title = Loc.GetString("wg-contract-tab-standing");
        _tabs[Tab.Favours].Title = Loc.GetString("wg-contract-tab-favours");
        _location.Text = (state.Location ?? Loc.GetString("wg-contract-header-pda")).ToUpperInvariant();
        _lattice.Text = state.Map is { Anchors: > 0 } map
            ? Loc.GetString("wg-contract-header-lattice", ("standing", map.AnchorsStanding), ("count", map.Anchors))
            : string.Empty;
        _lattice.Color = state.Map is { } field && field.AnchorsStanding < field.Anchors ? WGContractTheme.Coda : WGContractTheme.Lattice;
        BuildChips(state);
        BuildInvitations(state);
        _standing.Update(state.Standing);
        _stories.Update(state);
        _favours.Update(state);
        Rebuild();
    }

    /// <summary>Invitations have no chart marker. Keep them visible above both views, outside offer filters.</summary>
    private void BuildInvitations(WGContractBoardState state)
    {
        _invites.RemoveAllChildren();
        foreach (var invite in state.Invitations)
        {
            var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, Margin = new Thickness(14, 5) };
            var title = WGContractTheme.Text(invite.Title, WGContractTheme.Amber, WGContractTheme.Sans(13), clip: true);
            title.HorizontalExpand = true;
            title.VerticalAlignment = VAlignment.Center;
            title.ToolTip = invite.Title;
            row.AddChild(title);
            var review = new WGContractBigButton(false) { Title = Loc.GetString("wg-hollow-review"), MinWidth = 110 };
            review.OnPressed += _ => Select(invite.Id);
            row.AddChild(review);
            _invites.AddChild(row);
        }
        foreach (var reason in state.CrewNotices)
            _invites.AddChild(WGContractTheme.Wrapped(reason, WGContractTheme.LockText, 12, margin: new Thickness(14, 6)));

        _inviteScroll.Visible = _tab == Tab.Offers && _invites.ChildCount > 0;
    }

    /// <summary>The viewer's name and chips by the tabs: their crew, best standing, the deepest band they are cleared to and any pay owed.</summary>
    private void BuildChips(WGContractBoardState state)
    {
        _chips.RemoveAllChildren();
        _character.Text = state.Character ?? string.Empty;
        _chips.AddChild(_character);
        if (!state.CanHold)
        {
            _chips.AddChild(WGContractTheme.Chip(Loc.GetString("wg-contract-chip-no-character"), color: WGContractTheme.Soft, border: WGContractTheme.Line));
            return;
        }

        _chips.AddChild(WGContractTheme.Chip(state.CrewSize > 1
            ? Loc.GetString("wg-contract-chip-crew", ("crew", state.CrewSize))
            : Loc.GetString("wg-contract-chip-solo"), color: WGContractTheme.Soft, border: WGContractTheme.Line));
        if (state.Rank is { } rank)
            _chips.AddChild(WGContractTheme.Chip(rank, color: WGContractTheme.Soft, border: WGContractTheme.Line));

        if (state.Map?.Bands.LastOrDefault(b => b.Cleared == true)?.Name is { } cleared)
        {
            _chips.AddChild(WGContractTheme.Chip(Loc.GetString("wg-contract-chip-cleared", ("band", cleared)), color: WGContractTheme.Teal,
                border: WGContractTheme.TealLine));
        }

        // The shift's shop events, short of hands and sale day, are on the summary page rather than up here, which is full.
        if (state.Owed > 0)
        {
            _chips.AddChild(WGContractTheme.Chip(Loc.GetString("wg-contract-chip-owed", ("pay", WGContractTheme.Number(state.Owed))),
                color: WGContractTheme.Amber, border: WGContractTheme.Mix(WGContractTheme.Panel, WGContractTheme.Amber, 0.5f)));
        }
    }

    /// <summary>Shows a tab, as its button does.</summary>
    public void ShowTab(Tab tab)
    {
        SetTab(tab);
    }

    private void SetTab(Tab tab)
    {
        _tab = tab;
        foreach (var (key, button) in _tabs)
        {
            button.SetActive(key == tab);
        }

        _watermark.Title = Loc.GetString(tab switch
        {
            Tab.Offers => "wg-contract-tab-offers-plain",
            Tab.Accepted => "wg-contract-page-accepted",
            Tab.Stories => "wg-contract-tab-stories-plain",
            Tab.History => "wg-contract-tab-history",
            Tab.Standing => "wg-contract-tab-standing",
            _ => "wg-contract-tab-favours",
        });
        _selected = null;
        UpdateVisibility();
        Rebuild();
    }

    /// <summary>Shows offers and accepted contracts on the chart or as a list.</summary>
    public void SetView(bool map)
    {
        _mapView = map;
        _view.Pick(map ? 0 : 1);
        UpdateVisibility();
        Rebuild();
    }

    private void UpdateVisibility()
    {
        var mappable = _tab is Tab.Offers or Tab.Accepted;
        _view.Visible = mappable;
        _inviteScroll.Visible = _tab == Tab.Offers && _invites.ChildCount > 0;
        _standingScroll.Visible = _tab == Tab.Standing;
        _storiesScroll.Visible = _tab == Tab.Stories;
        _favoursScroll.Visible = _tab == Tab.Favours;
        _map.Visible = mappable && _mapView;
        _watermark.Visible = !_map.Visible;
        _listColumn.Visible = _tab == Tab.History || mappable && !_mapView;
    }

    private static WGContractGroup GroupOf(WGContractView contract)
    {
        if (contract.Goal != null)
            return WGContractGroup.Goal;
        if (contract.Story != null)
            return WGContractGroup.Story;
        if (contract.Map?.World != null || contract.Site == WGContractSite.Planet)
            return WGContractGroup.Planet;
        if (contract.Map is { Centre: not null })
            return WGContractGroup.Space;
        return WGContractGroup.Station;
    }

    private List<WGContractView> Shown()
    {
        if (_state == null)
            return new List<WGContractView>();

        return _tab switch
        {
            Tab.Offers => _state.Offers
                .Where(c => !WGContractFilters.HiddenGroups.Contains(GroupOf(c)))
                .Where(c => c.Map?.Band is not { } band || !WGContractFilters.HiddenBands.Contains(band))
                .Where(c => WGContractFilters.CareerShown(CareerOf(c)?.ID))
                .Where(c => !WGContractFilters.HiddenTiers.Contains(TierOf(c)))
                .Where(c => WGContractFilters.Contractor == null || c.Contractor == WGContractFilters.Contractor)
                .Where(c => !WGContractFilters.CanTake || c.Locked == null)
                .Where(c => !WGContractFilters.OnFoot || c.OnFoot)
                .OrderBy(c => BandIndex(c))
                .ThenBy(c => c.Locked != null)
                .ThenBy(c => c.Tier)
                .ThenByDescending(c => c.Reward)
                .ToList(),
            Tab.Accepted => _state.Active,
            Tab.History => _state.History,
            _ => new List<WGContractView>(),
        };
    }

    /// <summary>The career a contract's kind of work belongs to; none for odd jobs and story chapters.</summary>
    private WGContractCareerPrototype? CareerOf(WGContractView contract)
    {
        return _careers.FirstOrDefault(c => c.Categories.Contains(contract.Category));
    }

    /// <summary>A contract's tier as the rail's tier buttons count it: on-foot work is tier 0.</summary>
    private static int TierOf(WGContractView contract)
    {
        return contract.Category == WGContractCategory.Errand ? 0 : Math.Clamp(contract.Tier, 0, 5);
    }

    private int BandIndex(WGContractView contract)
    {
        return _state?.Map is { } map && contract.Map?.Band is { } band ? Math.Max(0, map.Bands.FindIndex(b => b.Name == band)) : 0;
    }

    /// <summary>The viewer's own contracts, drawn on the chart taken and leading to their waypoints.</summary>
    private IEnumerable<WGContractView> Taken()
    {
        return _state == null || _tab == Tab.Accepted ? Enumerable.Empty<WGContractView>() : _state.Active.Where(c => c.Mine);
    }

    private void Rebuild()
    {
        if (_state == null)
            return;

        BuildRail();
        _list.RemoveAllChildren();
        _rows.Clear();
        var shown = Shown();
        if (shown.Count == 0)
        {
            _list.AddChild(WGContractTheme.Wrapped(Loc.GetString(_tab switch
            {
                Tab.Offers => "wg-contract-empty-offers",
                Tab.Accepted => "wg-contract-empty-accepted",
                _ => "wg-contract-empty-history",
            }), WGContractTheme.Soft, 12, margin: new Thickness(12)));
        }

        foreach (var contract in shown)
        {
            var row = new WGContractTableRow(contract, _state.Map);
            row.OnPressed += _ => Select(contract.Id);
            _rows.Add(row);
            _list.AddChild(row);
        }

        if (_selected is { } selected && Find(selected) == null)
            _selected = null;

        _map.Update(shown, Taken(), _state.Map, _selected);
        ShowSelected();
    }

    /// <summary>A contract the board knows: an offer, one of the crew's or one in the history.</summary>
    private WGContractView? Find(int id)
    {
        if (_state == null)
            return null;

        return _state.Invitations.FirstOrDefault(c => c.Id == id)
               ?? _state.Offers.FirstOrDefault(c => c.Id == id)
               ?? _state.Active.FirstOrDefault(c => c.Id == id)
               ?? _state.History.FirstOrDefault(c => c.Id == id);
    }

    /// <summary>The rail: groups, careers, bands, tier, contractor, the can-take filter and the key.</summary>
    private void BuildRail()
    {
        if (_state == null)
        {
            _rail.RemoveAllChildren();
            _railShown = null;
            return;
        }

        _careers = _proto.EnumeratePrototypes<WGContractCareerPrototype>().OrderBy(c => c.Order).ToList();

        // Rebuilt only when what it shows changes: every state push would otherwise close the contractor picker under the mouse.
        var signature = string.Join("|", _state.Offers.Select(c => $"{GroupOf(c)}:{CareerOf(c)?.ID}:{c.Map?.Band}:{c.Contractor}"))
                        + "#" + string.Join("|", _careers.Select(c => c.ID))
                        + "#" + string.Join("|", _state.Map?.Bands.Select(b => $"{b.Name}:{b.Inner}:{b.Cleared}") ?? Enumerable.Empty<string>())
                        + "#" + string.Join(",", WGContractFilters.HiddenGroups) + "#" + string.Join(",", WGContractFilters.HiddenCareers)
                        + "#" + string.Join(",", WGContractFilters.HiddenBands) + "#" + string.Join(",", WGContractFilters.HiddenTiers)
                        + $"#{WGContractFilters.Contractor}#{WGContractFilters.CanTake}#{WGContractFilters.OnFoot}#{WGContractFilters.HideOther}";
        if (signature == _railShown)
            return;

        _railShown = signature;
        _rail.RemoveAllChildren();

        _rail.AddChild(WGContractTheme.Section(Loc.GetString("wg-contract-rail-show"), size: 11));
        _rail.AddChild(new Control { MinHeight = 8 });
        foreach (var group in Enum.GetValues<WGContractGroup>())
        {
            var count = _state.Offers.Count(c => GroupOf(c) == group);
            // Sector goals are not posted yet; their row shows only when one is on the board.
            if (group == WGContractGroup.Goal && count == 0)
                continue;

            var row = new WGContractToggleRow(Loc.GetString($"wg-contract-group-{group.ToString().ToLowerInvariant()}"), null,
                count.ToString(CultureInfo.InvariantCulture), null, null, counted: true);
            row.SetOn(!WGContractFilters.HiddenGroups.Contains(group));
            row.OnPressed += _ =>
            {
                if (!WGContractFilters.HiddenGroups.Remove(group))
                    WGContractFilters.HiddenGroups.Add(group);
                Rebuild();
            };
            _rail.AddChild(row);
        }

        if (_careers.Count > 0)
        {
            _rail.AddChild(new Control { MinHeight = 14 });
            _rail.AddChild(WGContractTheme.Section(Loc.GetString("wg-contract-rail-careers"), size: 11));
            _rail.AddChild(new Control { MinHeight = 8 });
            foreach (var career in _careers)
            {
                var count = _state.Offers.Count(c => CareerOf(c) == career);
                var row = new WGContractToggleRow(Loc.GetString(career.Name), null, count.ToString(CultureInfo.InvariantCulture),
                    WGContractTheme.Muted, career.Color, counted: true);
                row.SetOn(!WGContractFilters.HiddenCareers.Contains(career.ID));
                var id = career.ID;
                row.OnPressed += _ =>
                {
                    if (!WGContractFilters.HiddenCareers.Remove(id))
                        WGContractFilters.HiddenCareers.Add(id);
                    Rebuild();
                };
                _rail.AddChild(row);
            }

            var others = _state.Offers.Count(c => CareerOf(c) == null);
            var other = new WGContractToggleRow(Loc.GetString("wg-contract-career-other"), null, others.ToString(CultureInfo.InvariantCulture),
                WGContractTheme.Muted, WGContractTheme.Muted, counted: true)
            {
                ToolTip = Loc.GetString("wg-contract-career-other-tip"),
            };
            other.SetOn(!WGContractFilters.HideOther);
            other.OnPressed += _ =>
            {
                WGContractFilters.HideOther = !WGContractFilters.HideOther;
                Rebuild();
            };
            _rail.AddChild(other);
        }

        if (_state.Map is { Bands.Count: > 0 } map)
        {
            _rail.AddChild(new Control { MinHeight = 14 });
            _rail.AddChild(WGContractTheme.Section(Loc.GetString("wg-contract-rail-bands"), size: 11));
            _rail.AddChild(new Control { MinHeight = 8 });
            for (var i = 0; i < map.Bands.Count; i++)
            {
                var band = map.Bands[i];
                var last = i + 1 >= map.Bands.Count;
                var edge = last ? band.Inner : map.Bands[i + 1].Inner;
                // The first row names the unit; the rest leave it out, to keep the rows short.
                var reach = Loc.GetString(last ? "wg-contract-rail-band-past" : i == 0 ? "wg-contract-rail-band-to" : "wg-contract-rail-band-to-short",
                    ("km", (int) MathF.Round(edge / 1000f)));
                var (state, color) = band.Cleared switch
                {
                    true => (Loc.GetString("wg-contract-rail-cleared"), WGContractTheme.Teal),
                    false => (Loc.GetString("wg-contract-rail-locked"), WGContractTheme.Faint),
                    _ => (_state.Offers.Count(c => c.Map?.Band == band.Name).ToString(CultureInfo.InvariantCulture), WGContractTheme.Muted),
                };
                var row = new WGContractToggleRow(band.Name, reach, state, color, WGContractTheme.BandColor(i), counted: band.Cleared == null);
                row.SetOn(!WGContractFilters.HiddenBands.Contains(band.Name));
                var name = band.Name;
                row.OnPressed += _ =>
                {
                    if (!WGContractFilters.HiddenBands.Remove(name))
                        WGContractFilters.HiddenBands.Add(name);
                    Rebuild();
                };
                _rail.AddChild(row);
            }
        }

        _rail.AddChild(new Control { MinHeight = 14 });
        _rail.AddChild(WGContractTheme.Section(Loc.GetString("wg-contract-rail-tiers"), size: 11));
        _rail.AddChild(new Control { MinHeight = 8 });
        var tiers = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6 };
        for (var tier = 0; tier <= 5; tier++)
        {
            var shown = !WGContractFilters.HiddenTiers.Contains(tier);
            var button = new ContainerButton { HorizontalExpand = true, MinHeight = 30 };
            var panel = new PanelContainer
            {
                PanelOverride = new WGContractFrameBox
                {
                    Fill = shown ? WGContractTheme.Raised : WGContractTheme.Ink, Line = shown ? WGContractTheme.LineStrong : WGContractTheme.Line,
                    Corners = shown ? WGContractTheme.Amber : null, CornerLength = 4f,
                },
            };
            var label = WGContractTheme.Text(tier.ToString(CultureInfo.InvariantCulture), shown ? WGContractTheme.White : WGContractTheme.Dash,
                WGContractTheme.Display(12));
            label.HorizontalAlignment = HAlignment.Center;
            label.VerticalAlignment = VAlignment.Center;
            panel.AddChild(label);
            button.AddChild(panel);
            button.ToolTip = TierTip(tier);
            var which = tier;
            button.OnPressed += _ =>
            {
                if (!WGContractFilters.HiddenTiers.Remove(which))
                    WGContractFilters.HiddenTiers.Add(which);
                Rebuild();
            };
            tiers.AddChild(button);
        }

        _rail.AddChild(tiers);

        var contractors = _state.Offers.Select(c => c.Contractor).Distinct().OrderBy(c => c).ToList();
        if (WGContractFilters.Contractor != null && !contractors.Contains(WGContractFilters.Contractor))
            contractors.Add(WGContractFilters.Contractor);

        _rail.AddChild(new Control { MinHeight = 14 });
        _rail.AddChild(WGContractTheme.Section(Loc.GetString("wg-contract-rail-contractor"), size: 11));
        _rail.AddChild(new Control { MinHeight = 8 });
        var picker = new OptionButton { HorizontalExpand = true };
        picker.AddItem(Loc.GetString("wg-contract-rail-contractor-all"), 0);
        for (var i = 0; i < contractors.Count; i++)
        {
            picker.AddItem(contractors[i], i + 1);
        }

        picker.SelectId(WGContractFilters.Contractor == null ? 0 : contractors.IndexOf(WGContractFilters.Contractor) + 1);
        picker.OnItemSelected += args =>
        {
            WGContractFilters.Contractor = args.Id == 0 ? null : contractors[args.Id - 1];
            Rebuild();
        };
        _rail.AddChild(picker);

        _rail.AddChild(new Control { MinHeight = 14 });
        var canTake = new WGContractSwitchRow(Loc.GetString("wg-contract-rail-can-take")) { On = WGContractFilters.CanTake };
        canTake.OnPressed += _ =>
        {
            WGContractFilters.CanTake = !WGContractFilters.CanTake;
            Rebuild();
        };
        _rail.AddChild(canTake);

        _rail.AddChild(new Control { MinHeight = 6 });
        var onFoot = new WGContractSwitchRow(Loc.GetString("wg-contract-rail-no-ship")) { On = WGContractFilters.OnFoot, ToolTip = Loc.GetString("wg-contract-rail-no-ship-tip") };
        onFoot.OnPressed += _ =>
        {
            WGContractFilters.OnFoot = !WGContractFilters.OnFoot;
            Rebuild();
        };
        _rail.AddChild(onFoot);

        _rail.AddChild(new Control { MinHeight = 20 });
        _rail.AddChild(WGContractTheme.Section(Loc.GetString("wg-contract-rail-key"), size: 11));
        _rail.AddChild(new Control { MinHeight = 4 });
        AddKey(WGContractKeyIcon.Kind.Marker, "wg-contract-key-marker");
        AddKey(WGContractKeyIcon.Kind.Story, "wg-contract-key-story");
        // Like the rail's group, the key lists sector goals only once one is on the board.
        if (_state.Offers.Any(c => c.Goal != null))
            AddKey(WGContractKeyIcon.Kind.Goal, "wg-contract-key-goal");
        AddKey(WGContractKeyIcon.Kind.Site, "wg-contract-key-site");
        AddKey(WGContractKeyIcon.Kind.Route, "wg-contract-key-route");
        AddKey(WGContractKeyIcon.Kind.Orbit, "wg-contract-key-orbit");
        AddKey(WGContractKeyIcon.Kind.Locked, "wg-contract-key-locked");
        AddKey(WGContractKeyIcon.Kind.Accepted, "wg-contract-key-accepted");
    }

    /// <summary>What a tier button's work is: odd jobs on foot for 0, else the least standing rank that takes it.</summary>
    private string TierTip(int tier)
    {
        if (tier == 0)
            return Loc.GetString("wg-contract-rail-tier-foot");

        if (!_proto.TryIndex(StandingTable, out var standing))
            return Loc.GetString("wg-contract-chip-tier", ("tier", tier));

        var hireable = standing.Ranks.FirstOrDefault(r => r.Tier > 0);
        var needed = standing.Ranks.FirstOrDefault(r => r.Tier >= tier);
        if (needed == null)
            return Loc.GetString("wg-contract-chip-tier", ("tier", tier));

        return needed == hireable
            ? Loc.GetString("wg-contract-rail-tier-open", ("tier", tier))
            : Loc.GetString("wg-contract-rail-tier-rank", ("tier", tier), ("rank", Loc.GetString(needed.Name)));
    }

    private void AddKey(WGContractKeyIcon.Kind kind, string key)
    {
        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, Margin = new Thickness(0, 5, 0, 0) };
        row.AddChild(new WGContractKeyIcon(kind, WGContractTheme.Soft) { MinSize = new Vector2(18, 18), Margin = new Thickness(0, 0, 10, 0) });
        var label = WGContractTheme.Text(Loc.GetString(key), WGContractTheme.Soft, WGContractTheme.Sans(11));
        label.VerticalAlignment = VAlignment.Center;
        row.AddChild(label);
        _rail.AddChild(row);
    }

    /// <summary>Shows a story's current chapter: the viewer's own if taken, else its offer, clearing the filters if they hide it.</summary>
    private void OpenStory(string story)
    {
        if (_state == null)
            return;

        var taken = _state.Active.FirstOrDefault(c => c.Mine && c.Story == story);
        if ((taken ?? _state.Offers.FirstOrDefault(c => c.Story == story)) is not { } contract)
            return;

        SetTab(taken != null ? Tab.Accepted : Tab.Offers);
        if (Shown().All(c => c.Id != contract.Id))
        {
            WGContractFilters.ShowAll();
            Rebuild();
        }

        Select(contract.Id);
    }

    /// <summary>Picks a contract out on the chart or in the list, and shows its page; null shows the viewer's own.</summary>
    public void Select(int? id)
    {
        _selected = id;
        _confirm = null;
        ShowSelected();
    }

    /// <summary>Picks a contract out on the chart or in the list, and shows its page.</summary>
    public void Select(int id)
    {
        Select((int?) id);
    }

    private void ShowSelected()
    {
        _map.SetSelected(_selected);
        foreach (var row in _rows)
        {
            row.SetSelected(row.Contract.Id == _selected);
        }

        if (_selected is not { } id || Find(id) is not { } contract)
        {
            if (_state != null)
                _details.ShowSummary(_state);
            else
                _details.Clear();

            return;
        }

        if (contract.Status == WGContractStatus.Offered)
            _details.Show(contract, WGContractDetails.Mode.Offer, contract.Locked);
        else if (contract.Status == WGContractStatus.Active)
            _details.Show(contract, contract.Mine ? WGContractDetails.Mode.Mine : WGContractDetails.Mode.Crewmate, confirm: _confirm == contract.Id);
        else
            _details.Show(contract, WGContractDetails.Mode.View);
    }

    private void OnDetailsAction(WGContractView contract)
    {
        if (contract.Status == WGContractStatus.Offered)
        {
            OnAccept?.Invoke(contract.Id, contract.JoinCrew);
            return;
        }

        if (contract.Status != WGContractStatus.Active || !contract.Mine)
            return;

        // Abandoning loses the deposit, so it takes a second press.
        if (_confirm != contract.Id)
        {
            _confirm = contract.Id;
            ShowSelected();
            return;
        }

        _confirm = null;
        OnAbandon?.Invoke(contract.Id);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_timing.RealTime < _nextTick)
            return;

        _nextTick = _timing.RealTime + TimeSpan.FromSeconds(1);
        _details.UpdateTime();
    }
}

/// <summary>The header's bar, shading down from a lighter grey to a dial's ticks along its foot, with an amber pointer at their middle.</summary>
public sealed class WGContractHeaderBar : PanelContainer
{
    protected override void Draw(DrawingHandleScreen handle)
    {
        var box = new UIBox2(Vector2.Zero, PixelSize);
        WGContractTheme.Gradient(handle, box, Color.FromHex("#1a1d25"), Color.FromHex("#13151b"));
        var pixel = MathF.Max(1f, MathF.Round(UIScale));
        var band = new UIBox2(0f, box.Bottom - 7f * UIScale, box.Right, box.Bottom - pixel);
        WGContractOrnament.Dial(handle, band, WGContractTheme.LineStrong, UIScale);
        handle.DrawRect(new UIBox2(0f, box.Bottom - pixel, box.Right, box.Bottom), WGContractTheme.Line);
        WGContractOrnament.Pointer(handle, new Vector2(MathF.Round(box.Width / 2f), band.Top + 2f * UIScale), 5f * UIScale, WGContractTheme.Amber);
        base.Draw(handle);
    }
}

/// <summary>A panel with the starfield behind its children, covering it.</summary>
public sealed class WGContractSkyPanel : PanelContainer
{
    private readonly Texture? _sky;

    public WGContractSkyPanel()
    {
        // The starfield is drawn to cover the panel, so on a wide, short panel it would spill over the tabs above.
        RectClipContent = true;
        _sky = IoCManager.Resolve<IResourceCache>().TryGetResource<TextureResource>("/Textures/_WG/Contracts/Map/starfield.png", out var sky)
            ? sky.Texture
            : null;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        var size = (Vector2) PixelSize;
        handle.DrawRect(new UIBox2(Vector2.Zero, size), WGContractTheme.Sky);
        if (_sky != null)
        {
            var aspect = (float) _sky.Width / _sky.Height;
            var width = MathF.Max(size.X, size.Y * aspect);
            var box = new Vector2(width, width / aspect);
            var corner = (size - box) / 2f;
            handle.DrawTextureRect(_sky, new UIBox2(corner, corner + box));
        }

        base.Draw(handle);
    }
}
