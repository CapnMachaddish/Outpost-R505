using System.Linq;
using System.Numerics;
using Content.Client._WG.PdaUi;
using Content.Client.UserInterface.Fragments;
using Content.Shared._WG.Contracts;
using Content.Shared.CartridgeLoader;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.Contracts;

/// <summary>The Contracts PDA app: the board in a pocket. Offers and the crew's contracts as a list or on the map, stories, history and standing.</summary>
public sealed partial class ContractsUi : UIFragment
{
    private ContractsUiFragment? _fragment;
    private BoundUserInterface? _owner;

    public override Control GetUIFragmentRoot()
    {
        return _fragment!;
    }

    /// <summary>Reuses the fragment when the PDA calls this again for the same window.</summary>
    public override void Setup(BoundUserInterface userInterface, EntityUid? fragmentOwner)
    {
        if (_fragment != null && _owner == userInterface && !_fragment.Disposed)
            return;

        _owner = userInterface;
        _fragment = new ContractsUiFragment();
        _fragment.OnAccept += id => userInterface.SendMessage(new CartridgeUiMessage(new WGContractCartridgeAcceptMessage(id)));
        _fragment.OnAbandon += id => userInterface.SendMessage(new CartridgeUiMessage(new WGContractCartridgeAbandonMessage(id)));
        _fragment.OnFavour += (favour, id, from, to) =>
            userInterface.SendMessage(new CartridgeUiMessage(new WGContractCartridgeFavourMessage(favour, id, from, to)));
        _fragment.OnCallIn += id => userInterface.SendMessage(new CartridgeUiMessage(new WGContractCartridgeCallInMessage(id)));
    }

    public override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is WGContractCartridgeUiState cast)
            _fragment?.Expect(cast.Sequence);
    }
}

/// <summary>The contract board in a PDA: header, tabs, career chips, then list, chart, stories or standing, and a picked contract's page.</summary>
public sealed partial class ContractsUiFragment : BoxContainer, IPdaProgramSize
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    public event Action<int>? OnAccept;
    public event Action<int>? OnAbandon;

    /// <summary>A favour spent: on a contract by id, or for a word from one contractor with another, by id.</summary>
    public event Action<WGContractFavour, int, string?, string?>? OnFavour;

    /// <summary>A call-in asked for on the Favours tab, by its prototype id.</summary>
    public event Action<string>? OnCallIn;

    private readonly Dictionary<WGContractBoardWindow.Tab, WGContractTabButton> _tabs = new();
    private readonly BoxContainer _tabRow;
    private readonly WGContractSwitch _view;
    private readonly Label _character;
    private readonly Label _customs;
    private readonly WGContractLetters _lattice;
    private readonly BoxContainer _careerBar;
    private readonly LineEdit _search;
    private readonly Label _footer;
    private readonly BoxContainer _listPage;
    private readonly BoxContainer _list;
    private readonly ScrollContainer _listScroll;
    private readonly ScrollContainer _standingScroll;
    private readonly WGContractStandingList _standing;
    private readonly ScrollContainer _storiesScroll;
    private readonly WGContractStoryList _stories;
    private readonly ScrollContainer _favoursScroll;
    private readonly WGContractFavourList _favours;
    private readonly BoxContainer _top;
    private readonly BoxContainer _detailPage;
    private readonly PanelContainer _divide;
    private readonly WGContractLetters _back;
    private readonly WGContractDetails _details;
    private readonly List<WGContractPdaRow> _rows = new();
    private readonly WGContractMapControl _map;
    private List<WGContractCareerPrototype> _careers = new();

    private WGContractBoardState? _state;
    private WGContractBoardWindow.Tab _tab = WGContractBoardWindow.Tab.Offers;
    private int? _open;
    private int? _confirm;
    private int? _accepting;
    private TimeSpan _nextTick;
    private bool _mapView = WGContractFilters.PdaChart;

    /// <summary>The app's width from which an open contract's page sits beside the list rather than over it.</summary>
    private const float WideAt = 780f;

    /// <summary>The open contract's page's width beside the list.</summary>
    private const float PageWidth = 344f;

    /// <summary>Whether the page was last laid out beside the list.</summary>
    private bool _wide;

    /// <summary>The PDA's default window is too small to read the board in, so the app asks for more.</summary>
    public Vector2 WindowSize => new(900f, 660f);

    /// <summary>The chart, for the preview command to point.</summary>
    public WGContractMapControl Map => _map;

    public ContractsUiFragment()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;
        VerticalExpand = true;

        // The header: the board's mark, the app's name, the character, and how many of the Lattice's anchors stand.
        var header = new WGContractHeaderBar();
        var headerRow = new BoxContainer { Orientation = LayoutOrientation.Horizontal, Margin = new Thickness(12, 0), MinHeight = 36 };
        headerRow.AddChild(new WGContractKeyIcon(WGContractKeyIcon.Kind.Hex, WGContractTheme.Amber)
        {
            MinSize = new Vector2(16, 16), VerticalAlignment = VAlignment.Center, Margin = new Thickness(0, 0, 10, 0),
        });
        headerRow.AddChild(new WGContractLetters(Loc.GetString("wg-contract-pda-title").ToUpperInvariant(), WGContractTheme.Display(13),
            WGContractTheme.White, 0.22f) { VerticalAlignment = VAlignment.Center });
        headerRow.AddChild(new PanelContainer
        {
            PanelOverride = WGContractTheme.Box(Color.FromHex("#333a46")), MinSize = new Vector2(1, 14), Margin = new Thickness(12, 0),
            VerticalAlignment = VAlignment.Center,
        });
        _character = WGContractTheme.Text(string.Empty, WGContractTheme.Light, WGContractTheme.Sans(12, true), clip: true);
        _character.HorizontalExpand = true;
        _character.VerticalAlignment = VAlignment.Center;
        headerRow.AddChild(_character);
        _lattice = new WGContractLetters(string.Empty, WGContractTheme.Mono(10), WGContractTheme.Lattice, 0.08f) { VerticalAlignment = VAlignment.Center };
        headerRow.AddChild(_lattice);
        header.AddChild(headerRow);
        AddChild(header);
        _customs = WGContractTheme.Text(string.Empty, WGContractTheme.Amber, WGContractTheme.Mono(11), clip: true);
        _customs.Margin = new Thickness(12, 3);
        AddChild(_customs);

        // The tabs and career chips run the app's whole width, over the page too on a wide app, so the list's narrower column never
        // crowds them; a page over the list on a narrow app hides them.
        _top = new BoxContainer { Orientation = LayoutOrientation.Vertical };
        AddChild(_top);

        // The list and, beside it on a wide app or over it on a narrow one, the open contract's page.
        var split = new BoxContainer { Orientation = LayoutOrientation.Horizontal, VerticalExpand = true };
        AddChild(split);
        _listPage = new BoxContainer { Orientation = LayoutOrientation.Vertical, VerticalExpand = true, HorizontalExpand = true };
        split.AddChild(_listPage);
        _divide = new PanelContainer { PanelOverride = WGContractTheme.Box(WGContractTheme.Line), MinWidth = 1, Visible = false };
        split.AddChild(_divide);

        // Flat tabs, and the chart or list switch where there is something to chart.
        var tabBar = new PanelContainer
        {
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = WGContractTheme.Panel, BorderColor = WGContractTheme.Line, BorderThickness = new Thickness(0, 0, 0, 1),
            },
        };
        _tabRow = new BoxContainer { Orientation = LayoutOrientation.Horizontal, Margin = new Thickness(4, 0, 10, 0) };
        foreach (var tab in Enum.GetValues<WGContractBoardWindow.Tab>())
        {
            // Six tabs and the chart switch share the app's width, so the tabs keep their padding small.
            var button = new WGContractTabButton(10, 6f, 34f);
            button.OnPressed += _ =>
            {
                _accepting = null;
                SetTab(tab);
            };
            _tabs[tab] = button;
            _tabRow.AddChild(button);
        }

        _tabRow.AddChild(new Control { HorizontalExpand = true });
        _view = new WGContractSwitch(10, 9f, 24f, Loc.GetString("wg-contract-view-map"), Loc.GetString("wg-contract-view-list"))
        {
            VerticalAlignment = VAlignment.Center,
        };
        _view.OnPicked += index =>
        {
            WGContractFilters.PdaChart = index == 0;
            SetView(index == 0);
        };
        _view.Pick(_mapView ? 0 : 1);
        _tabRow.AddChild(_view);
        tabBar.AddChild(_tabRow);
        _top.AddChild(tabBar);

        _careerBar = new BoxContainer { Orientation = LayoutOrientation.Horizontal, Margin = new Thickness(10, 8, 10, 8) };
        _top.AddChild(_careerBar);
        _search = new LineEdit
        {
            PlaceHolder = Loc.GetString("wg-contract-search"), Text = WGContractFilters.Search, Margin = new Thickness(10, 4, 10, 6),
        };
        _search.OnTextChanged += args =>
        {
            WGContractFilters.Search = args.Text;
            Rebuild();
        };
        _top.AddChild(_search);

        _listScroll = new ScrollContainer { VerticalExpand = true, HScrollEnabled = false };
        _list = new BoxContainer { Orientation = LayoutOrientation.Vertical, HorizontalExpand = true };
        _listScroll.AddChild(_list);
        _listPage.AddChild(_listScroll);

        _map = new WGContractMapControl { HorizontalExpand = true, VerticalExpand = true, Visible = false };
        _map.OnSelect += Open;
        _listPage.AddChild(_map);

        _standing = new WGContractStandingList(1, 12f);
        _standingScroll = new ScrollContainer { VerticalExpand = true, HScrollEnabled = false, Visible = false };
        _standingScroll.AddChild(_standing);
        _listPage.AddChild(_standingScroll);

        _stories = new WGContractStoryList(2, 12f);
        _stories.OnOpen += OpenStory;
        _storiesScroll = new ScrollContainer { VerticalExpand = true, HScrollEnabled = false, Visible = false };
        _storiesScroll.AddChild(_stories);
        _listPage.AddChild(_storiesScroll);

        _favours = new WGContractFavourList(1, 12f);
        _favours.OnCallIn += id => OnCallIn?.Invoke(id);
        _favours.OnWord += (from, to) => OnFavour?.Invoke(WGContractFavour.Word, 0, from, to);
        _favoursScroll = new ScrollContainer { VerticalExpand = true, HScrollEnabled = false, Visible = false };
        _favoursScroll.AddChild(_favours);
        _listPage.AddChild(_favoursScroll);

        var footer = new PanelContainer
        {
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = WGContractTheme.Panel, BorderColor = WGContractTheme.Line, BorderThickness = new Thickness(0, 1, 0, 0),
            },
        };
        _footer = WGContractTheme.Text(string.Empty, WGContractTheme.Muted, WGContractTheme.Sans(11), clip: true);
        _footer.Margin = new Thickness(12, 5);
        footer.AddChild(_footer);
        _listPage.AddChild(footer);

        // A contract's page, as the board's, under a bar back to the list.
        _detailPage = new BoxContainer { Orientation = LayoutOrientation.Vertical, VerticalExpand = true, HorizontalExpand = true, Visible = false };
        var backButton = new ContainerButton();
        var backBar = new PanelContainer
        {
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = WGContractTheme.Panel, BorderColor = WGContractTheme.Line, BorderThickness = new Thickness(0, 0, 0, 1),
            },
        };
        _back = new WGContractLetters(string.Empty, WGContractTheme.Display(11), WGContractTheme.Muted, 0.16f)
        {
            Margin = new Thickness(12, 9), VerticalAlignment = VAlignment.Center,
        };
        backBar.AddChild(_back);
        backButton.AddChild(backBar);
        backButton.OnPressed += _ => Close();
        _detailPage.AddChild(backButton);
        _details = new WGContractDetails(_timing) { Closable = false };
        _details.OnAction += OnDetailsAction;
        _details.OnFavour += (contract, favour) => OnFavour?.Invoke(favour, contract.Id, null, null);
        _details.OnClose += Close;
        _detailPage.AddChild(_details);
        split.AddChild(_detailPage);

        SetTab(WGContractBoardWindow.Tab.Offers);
    }

    private int? _pending;

    /// <summary>The loader carries only a sequence number. The carrier alone receives its matching data.</summary>
    public void Expect(int sequence)
    {
        _pending = sequence;
        TryReadLedger();
    }

    private void TryReadLedger()
    {
        if (_pending is not { } sequence)
            return;

        if (IoCManager.Resolve<IEntitySystemManager>().GetEntitySystem<WGContractInbox>().Find(sequence) is { } state)
        {
            _pending = null;
            UpdateState(state);
        }
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        handle.DrawRect(new UIBox2(Vector2.Zero, PixelSize), WGContractTheme.Window);
        base.Draw(handle);
    }

    public void UpdateState(WGContractBoardState state)
    {
        _state = state;
        _tabs[WGContractBoardWindow.Tab.Offers].Title = Loc.GetString("wg-contract-tab-offers-plain");
        _tabs[WGContractBoardWindow.Tab.Accepted].Title = Loc.GetString("wg-contract-tab-accepted-plain", ("count", state.Active.Count),
            ("max", state.MaxActive));
        _tabs[WGContractBoardWindow.Tab.Stories].Title = Loc.GetString("wg-contract-tab-stories-plain");
        _tabs[WGContractBoardWindow.Tab.History].Title = Loc.GetString("wg-contract-tab-history");
        _tabs[WGContractBoardWindow.Tab.Standing].Title = Loc.GetString("wg-contract-tab-standing");
        _tabs[WGContractBoardWindow.Tab.Favours].Title = Loc.GetString("wg-contract-tab-favours");
        // The customs line showing or hiding moves the tabs, and the row is then measured from above without being laid out again.
        _tabRow.InvalidateMeasure();
        _customs.Visible = state.Customs != null;
        _customs.Text = _customs.ToolTip = state.Customs ?? string.Empty;
        _character.Text = state.Character ?? Loc.GetString("wg-contract-chip-no-character");
        _lattice.Text = state.Map is { Anchors: > 0 } map
            ? Loc.GetString("wg-contract-header-lattice", ("standing", map.AnchorsStanding), ("count", map.Anchors))
            : string.Empty;
        _lattice.Color = state.Map is { } field && field.AnchorsStanding < field.Anchors ? WGContractTheme.Coda : WGContractTheme.Lattice;
        _footer.Text = !state.CanHold
            ? Loc.GetString("wg-contract-board-no-character")
            : state.Owed > 0
                ? Loc.GetString("wg-contract-board-owed", ("pay", state.Owed))
                : Loc.GetString("wg-contract-pda-hint", ("offers", state.Offers.Count), ("crew", state.CrewSize),
                    ("slots", state.MaxActive), ("next", state.NextSlotAt));
        _footer.FontColorOverride = state.Owed > 0 ? WGContractTheme.Amber : WGContractTheme.Muted;
        _standing.Update(state.Standing);
        _stories.Update(state);
        _favours.Update(state);

        // An offer just taken from its page follows the player to the Accepted tab.
        if (_accepting is { } taken && state.Active.Any(c => c.Id == taken && c.Mine))
        {
            _accepting = null;
            SetTab(WGContractBoardWindow.Tab.Accepted);
            _open = taken;
        }

        BuildCareers();
        Rebuild();
    }

    /// <summary>Shows a tab, as its button does.</summary>
    public void ShowTab(WGContractBoardWindow.Tab tab)
    {
        SetTab(tab);
    }

    private void SetTab(WGContractBoardWindow.Tab tab)
    {
        _tab = tab;
        foreach (var (key, button) in _tabs)
        {
            button.SetActive(key == tab);
        }

        _open = null;
        _confirm = null;
        UpdateVisibility();
        Rebuild();
    }

    /// <summary>Shows offers and the crew's contracts on the chart or as a list.</summary>
    public void SetView(bool map)
    {
        _mapView = map;
        _view.Pick(map ? 0 : 1);
        UpdateVisibility();
        Rebuild();
    }

    private void UpdateVisibility()
    {
        var standing = _tab == WGContractBoardWindow.Tab.Standing;
        var stories = _tab == WGContractBoardWindow.Tab.Stories;
        var favours = _tab == WGContractBoardWindow.Tab.Favours;
        var mappable = _tab is WGContractBoardWindow.Tab.Offers or WGContractBoardWindow.Tab.Accepted;
        _view.Visible = mappable;
        _standingScroll.Visible = standing;
        _storiesScroll.Visible = stories;
        _favoursScroll.Visible = favours;
        _listScroll.Visible = !standing && !stories && !favours && !(mappable && _mapView);
        _map.Visible = mappable && _mapView;
        _careerBar.Visible = _tab == WGContractBoardWindow.Tab.Offers;
        _search.Visible = mappable || _tab == WGContractBoardWindow.Tab.History;
    }

    /// <summary>A chip for each career and one for work of none, lit while its work is shown; then the no-ship switch.</summary>
    private void BuildCareers()
    {
        _careers = _proto.EnumeratePrototypes<WGContractCareerPrototype>().OrderBy(c => c.Order).ToList();
        _careerBar.RemoveAllChildren();
        foreach (var career in _careers)
        {
            var chip = new WGContractChipToggle(Loc.GetString(career.Name), career.Color, 11);
            chip.SetOn(!WGContractFilters.HiddenCareers.Contains(career.ID));
            var id = career.ID;
            chip.OnPressed += _ =>
            {
                if (!WGContractFilters.HiddenCareers.Remove(id))
                    WGContractFilters.HiddenCareers.Add(id);
                BuildCareers();
                Rebuild();
            };
            _careerBar.AddChild(chip);
        }

        var other = new WGContractChipToggle(Loc.GetString("wg-contract-career-other"), WGContractTheme.Muted, 11)
        {
            ToolTip = Loc.GetString("wg-contract-career-other-tip"),
        };
        other.SetOn(!WGContractFilters.HideOther);
        other.OnPressed += _ =>
        {
            WGContractFilters.HideOther = !WGContractFilters.HideOther;
            BuildCareers();
            Rebuild();
        };
        _careerBar.AddChild(other);

        // A switch, not a chip: on, it hides work, where a lit chip shows it.
        _careerBar.AddChild(new Control { HorizontalExpand = true });
        var onFoot = new WGContractSwitchRow(Loc.GetString("wg-contract-rail-no-ship"), compact: true)
        {
            On = WGContractFilters.OnFoot, ToolTip = Loc.GetString("wg-contract-rail-no-ship-tip"),
        };
        onFoot.OnPressed += _ =>
        {
            WGContractFilters.OnFoot = !WGContractFilters.OnFoot;
            BuildCareers();
            Rebuild();
        };
        _careerBar.AddChild(onFoot);

        UpdateVisibility();
    }

    /// <summary>The career a contract's kind of work belongs to; none for odd jobs and story chapters.</summary>
    private WGContractCareerPrototype? CareerOf(WGContractView contract)
    {
        return _careers.FirstOrDefault(c => c.Categories.Contains(contract.Category));
    }

    private List<WGContractView> Shown()
    {
        if (_state == null)
            return new List<WGContractView>();

        return _tab switch
        {
            WGContractBoardWindow.Tab.Offers => _state.Offers
                // Held for the viewer for a few minutes, so listed first whatever the filters.
                .Where(c => c.Reserved || WGContractFilters.CareerShown(CareerOf(c)?.ID) && (!WGContractFilters.OnFoot || c.OnFoot))
                .OrderByDescending(c => c.Reserved)
                .ThenBy(c => c.Locked != null)
                .ThenBy(c => c.Tier)
                .ThenByDescending(c => c.Reward)
                .ToList(),
            WGContractBoardWindow.Tab.Accepted => _state.Active,
            WGContractBoardWindow.Tab.History => _state.History,
            _ => new List<WGContractView>(),
        };
    }

    private void Rebuild()
    {
        _list.RemoveAllChildren();
        _rows.Clear();
        if (_state == null)
            return;

        // The filters may have been cleared, or the search changed on a board, since the box was typed in.
        if (_search.Text != WGContractFilters.Search)
            _search.Text = WGContractFilters.Search;

        var shown = Shown().Where(WGContractFilters.Found).ToList();
        if (shown.Count == 0)
        {
            _list.AddChild(WGContractTheme.Wrapped(Loc.GetString(WGContractFilters.Search.Length > 0 ? "wg-contract-empty-search" : _tab switch
            {
                WGContractBoardWindow.Tab.Offers => "wg-contract-empty-offers",
                WGContractBoardWindow.Tab.Accepted => "wg-contract-empty-accepted",
                _ => "wg-contract-empty-history",
            }), WGContractTheme.Soft, 12, margin: new Thickness(12)));
        }

        foreach (var contract in shown)
        {
            var row = new WGContractPdaRow(contract, _state.Map, _timing);
            row.OnPressed += _ => Open(contract.Id);
            _rows.Add(row);
            _list.AddChild(row);
        }

        // The open page follows its contract; once it leaves the list, back to the list.
        if (_open is { } open && shown.All(c => c.Id != open))
            _open = null;

        _details.Context = _state.Map;
        _map.Update(shown, _tab == WGContractBoardWindow.Tab.Accepted ? Enumerable.Empty<WGContractView>() : _state.Active.Where(c => c.Mine),
            _state.Map, _open);
        ShowPage();
    }

    /// <summary>Opens a story's current chapter: the viewer's own if taken, else its offer, clearing the filters if they hide it.</summary>
    private void OpenStory(string story)
    {
        if (_state == null)
            return;

        var taken = _state.Active.FirstOrDefault(c => c.Mine && c.Story == story);
        if ((taken ?? _state.Offers.FirstOrDefault(c => c.Story == story)) is not { } contract)
            return;

        SetTab(taken != null ? WGContractBoardWindow.Tab.Accepted : WGContractBoardWindow.Tab.Offers);
        if (!Shown().Exists(c => c.Id == contract.Id && WGContractFilters.Found(c)))
        {
            WGContractFilters.ShowAll();
            BuildCareers();
            Rebuild();
        }

        Open(contract.Id);
    }

    /// <summary>Opens a contract's page.</summary>
    public void Open(int id)
    {
        // The Offers chart also draws the viewer's own taken contracts, whose page is the Accepted tab's.
        if (_tab == WGContractBoardWindow.Tab.Offers && _state != null && Shown().All(c => c.Id != id)
            && _state.Active.Any(c => c.Id == id))
            SetTab(WGContractBoardWindow.Tab.Accepted);

        _open = id;
        _confirm = null;
        ShowPage();
    }

    private void Close()
    {
        // A refused accept is not followed later, when a crewmate takes the same offer.
        _accepting = null;
        _open = null;
        _confirm = null;
        ShowPage();
    }

    private void ShowPage()
    {
        var contract = _open is { } id ? Shown().FirstOrDefault(c => c.Id == id) : null;
        SetOut(contract != null);
        // Beside the chart on a wide app, so the chart picks what the page shows.
        _map.SetSelected(contract?.Id);
        if (contract == null)
        {
            _details.Clear();
            return;
        }

        _back.Text = Loc.GetString("wg-contract-pda-back").ToUpperInvariant();
        switch (_tab)
        {
            case WGContractBoardWindow.Tab.Offers:
                _details.Show(contract, WGContractDetails.Mode.Offer, contract.Locked);
                break;
            case WGContractBoardWindow.Tab.Accepted:
                _details.Show(contract, contract.Mine ? WGContractDetails.Mode.Mine : WGContractDetails.Mode.Crewmate, confirm: _confirm == contract.Id);
                break;
            default:
                _details.Show(contract, WGContractDetails.Mode.View);
                break;
        }
    }

    private void OnDetailsAction(WGContractView contract)
    {
        if (_tab == WGContractBoardWindow.Tab.Offers)
        {
            _accepting = contract.Id;
            OnAccept?.Invoke(contract.Id);
            return;
        }

        if (_tab != WGContractBoardWindow.Tab.Accepted)
            return;

        // Abandoning loses the deposit, so it takes a second press.
        if (_confirm != contract.Id)
        {
            _confirm = contract.Id;
            ShowPage();
            return;
        }

        _confirm = null;
        OnAbandon?.Invoke(contract.Id);
    }

    /// <summary>Sets the list and an open contract's page out: side by side on a wide app, the page alone on a narrow one.</summary>
    private void SetOut(bool open)
    {
        _wide = Width >= WideAt;
        _detailPage.Visible = open;
        _listPage.Visible = !open || _wide;
        _top.Visible = !open || _wide;
        _divide.Visible = open && _wide;
        _detailPage.HorizontalExpand = !_wide;
        _detailPage.SetWidth = _wide ? PageWidth : float.NaN;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        TryReadLedger();
        // The page moves beside the list, or back over it, when the app is resized across the width that decides it.
        if (Width >= WideAt != _wide)
            SetOut(_detailPage.Visible);

        if (_timing.RealTime < _nextTick)
            return;

        _nextTick = _timing.RealTime + TimeSpan.FromSeconds(1);
        foreach (var row in _rows)
        {
            row.UpdateTime();
        }

        _details.UpdateTime();
    }
}
