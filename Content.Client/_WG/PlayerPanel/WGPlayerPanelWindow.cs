using System.Linq;
using System.Numerics;
using Content.Client._WG.PlayerPanel.Sections;
using Content.Client.UserInterface.Controls;
using Content.Shared._WG.PlayerPanel;
using Content.Shared.Eui;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Network;
using Robust.Shared.Reflection;

namespace Content.Client._WG.PlayerPanel;

/// <summary>
/// The Player Panel's window: the player list on the left; the header over the tabs, the open tab's sections and the
/// Quick Actions on the right; the result of the last action at the bottom. It knows the header's section by name, whose
/// status row and pinned tools have places of their own, and no other.
/// </summary>
public sealed partial class WGPlayerPanelWindow : FancyWindow
{
    [Dependency] private IClipboardManager _clipboard = default!;
    [Dependency] private IDynamicTypeFactory _factory = default!;
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private ILogManager _log = default!;
    [Dependency] private IReflectionManager _reflection = default!;

    /// <summary>How much is left to see of what belongs to the player before.</summary>
    private const float Dimmed = 0.35f;

    private readonly WGPlayerPanelClientSystem _memory;
    private readonly Dictionary<string, Holder> _sections = new();
    private readonly Dictionary<string, WGPlayerPanelRailRow> _railRows = new();

    private readonly BoxContainer _subject;
    private readonly Label _nobody;
    private readonly SpriteView _picture;
    private readonly Label _noPicture;
    private readonly Label _name;
    private readonly WGPanelChip _open = new();
    private readonly WGPanelKey _pin;
    private readonly BoxContainer _names;
    private readonly BoxContainer _rail;
    private readonly PanelContainer _railPanel;
    private readonly ScrollContainer _scroll;
    private readonly BoxContainer _page;
    private readonly Label _loading;
    private readonly PanelContainer _quick;
    private readonly BoxContainer _quickBox;
    private readonly BoxContainer _quickTop;
    private readonly BoxContainer _quickFixed;
    private readonly BoxContainer _quickMore;
    private readonly BoxContainer _quickSections;
    private readonly PanelContainer _status;
    private readonly Label _count;
    private readonly WGPanelIcon _resultIcon = new(null);
    private readonly Label _result;

    /// <summary>The client halves by id, made when the first section is shown.</summary>
    private Dictionary<string, WGPlayerPanelSectionControl>? _controls;
    private WGPlayerPanelView? _view;
    private float _width;

    /// <summary>A player was picked and the server hasn't answered yet.</summary>
    private bool _asked;
    private readonly Control _quickCover = new() { MouseFilter = MouseFilterMode.Stop, Visible = false };

    /// <summary>Raised with a message for the server.</summary>
    public event Action<EuiMessageBase>? OnMessage;

    /// <summary>The player list.</summary>
    public readonly WGPlayerPanelList Players;

    /// <summary>The id of the open tab.</summary>
    public string Tab { get; private set; } = WGPlayerPanelIds.Overview;

    /// <summary>The ids of the tabs shown, in order, for tests.</summary>
    public IEnumerable<string> TabIds => _view?.Sections.Where(IsTab).Select(section => section.Id) ?? Enumerable.Empty<string>();

    /// <summary>The result line's text, for tests.</summary>
    public string Result { get; private set; } = string.Empty;

    /// <summary>The window's regions, for tests.</summary>
    public PanelContainer HeaderBand { get; }
    public Control Rail => _railPanel;
    public ScrollContainer Page => _scroll;
    public Control PageContent => _page;
    public Control Quick => _quick;
    public ScrollContainer QuickScroll { get; }
    public Control StatusBar => _status;
    public Label Count => _count;
    public IEnumerable<WGPlayerPanelRailRow> RailRows => _railRows.Values;

    public WGPlayerPanelWindow()
    {
        IoCManager.InjectDependencies(this);
        _memory = _entMan.System<WGPlayerPanelClientSystem>();
        Title = Loc.GetString("wg-player-panel-title");
        MinSize = new Vector2(WGPlayerPanelSizes.MinWidth, WGPlayerPanelSizes.MinHeight);
        SetSize = new Vector2(WGPlayerPanelSizes.Width, WGPlayerPanelSizes.Height);

        Players = new WGPlayerPanelList(_memory);
        Players.OnPicked += Ask;

        // Header band: the picture, the name row and the status row, which the header's section fills.
        _picture = new SpriteView
        {
            OverrideDirection = Direction.South,
            Scale = new Vector2(2, 2),
            Stretch = SpriteView.StretchMode.Fit,
            SetSize = new Vector2(WGPlayerPanelSizes.PictureWidth - 4, WGPlayerPanelSizes.PictureHeight - 4),
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
        };
        _noPicture = WGPlayerPanelParts.Label(Loc.GetString("wg-player-panel-no-picture"), WGPanelStyle.Small);
        _noPicture.HorizontalAlignment = HAlignment.Center;
        var frame = new PanelContainer
        {
            StyleClasses = { WGPanelStyle.Frame },
            SetSize = new Vector2(WGPlayerPanelSizes.PictureWidth, WGPlayerPanelSizes.PictureHeight),
            VerticalAlignment = VAlignment.Center,
        };
        frame.AddChild(_picture);
        frame.AddChild(_noPicture);

        _name = WGPlayerPanelParts.Label(string.Empty, WGPanelStyle.Name);
        _name.ClipText = true;
        _name.HorizontalExpand = true;
        _name.MouseFilter = MouseFilterMode.Pass;
        _pin = new WGPanelKey("thumbtack", Loc.GetString("wg-player-panel-pin"), () =>
        {
            if (_view == null)
                return;

            _memory.TogglePin(_view.User);
            ShowPin();
            Players.Arrange();
        });
        var nameRow = WGPlayerPanelParts.Side(6, _name, _pin, _open);
        nameRow.SetHeight = WGPlayerPanelSizes.NameRow;
        _names = WGPlayerPanelParts.Stack(4);
        _names.VerticalAlignment = VAlignment.Center;
        _names.AddChild(nameRow);
        var header = WGPlayerPanelParts.Side(10, frame, _names);
        header.Margin = new Thickness(WGPlayerPanelSizes.HeaderPadding, 0);
        HeaderBand = new PanelContainer { StyleClasses = { WGPanelStyle.Band }, SetHeight = WGPlayerPanelSizes.Header };
        HeaderBand.AddChild(header);

        // Tab rail.
        _rail = WGPlayerPanelParts.Stack(0);
        var railScroll = new ScrollContainer { HScrollEnabled = false, HorizontalExpand = true, VerticalExpand = true };
        railScroll.AddChild(_rail);
        _railPanel = new PanelContainer { StyleClasses = { WGPanelStyle.Well } };
        _railPanel.AddChild(railScroll);

        // Page.
        _loading = WGPlayerPanelParts.Label(Loc.GetString("wg-player-panel-loading"), WGPanelStyle.Muted);
        _page = WGPlayerPanelParts.Stack(WGPlayerPanelSizes.BlockGap);
        var pageBox = WGPlayerPanelParts.Stack(WGPlayerPanelSizes.BlockGap);
        pageBox.Margin = new Thickness(WGPlayerPanelSizes.PagePadding);
        pageBox.AddChild(_loading);
        pageBox.AddChild(_page);
        _scroll = new ScrollContainer { HScrollEnabled = false, HorizontalExpand = true, VerticalExpand = true };
        _scroll.AddChild(pageBox);

        // Quick Actions: the header's section, which stays put, over other sections and the pinned tools, which scroll.
        _quickFixed = WGPlayerPanelParts.Stack(0);
        _quickTop = WGPlayerPanelParts.Stack(0);
        _quickTop.AddChild(_quickFixed);
        _quickSections = WGPlayerPanelParts.Stack(2);
        _quickMore = WGPlayerPanelParts.Stack(2);
        _quickMore.AddChild(_quickSections);
        QuickScroll = new ScrollContainer { HScrollEnabled = false, HorizontalExpand = true, VerticalExpand = true };
        QuickScroll.AddChild(_quickMore);
        _quickBox = WGPlayerPanelParts.Stack(0);
        _quickBox.AddChild(_quickTop);
        _quickBox.AddChild(WGPlayerPanelParts.Divider(WGPanelStyle.EdgeSoft, true));
        _quickBox.AddChild(QuickScroll);
        _quick = new PanelContainer { StyleClasses = { WGPanelStyle.Side } };
        _quick.AddChild(_quickBox);
        _quick.AddChild(_quickCover);

        // The page is offered the width it gets, not the Quick Actions' as well: measured for a wider page, a box that is laid
        // out again by itself comes out too low for its text.
        var body = new WGPanelTextRow(0, _scroll,
            _railPanel,
            WGPlayerPanelParts.Divider(WGPanelStyle.EdgeSoft),
            _scroll,
            WGPlayerPanelParts.Divider(WGPanelStyle.Edge),
            _quick);
        body.VerticalExpand = true;
        _subject = WGPlayerPanelParts.Stack(0);
        _subject.VerticalExpand = true;
        _subject.Visible = false;
        _subject.AddChild(HeaderBand);
        _subject.AddChild(body);
        _nobody = WGPlayerPanelParts.Label(Loc.GetString("wg-player-panel-nobody"), WGPanelStyle.Muted);
        _nobody.HorizontalAlignment = HAlignment.Center;
        _nobody.HorizontalExpand = true;

        var main = WGPlayerPanelParts.Side(0, Players, WGPlayerPanelParts.Divider(WGPanelStyle.Edge), _subject, _nobody);
        main.VerticalExpand = true;

        // Status bar.
        _count = WGPlayerPanelParts.Label(string.Empty, WGPanelStyle.Small);
        _count.ClipText = true;
        _count.Margin = new Thickness(8, 0, 0, 0);
        _result = WGPlayerPanelParts.Label(string.Empty, WGPanelStyle.Text);
        _result.ClipText = true;
        _result.HorizontalExpand = true;
        _result.Margin = new Thickness(6, 0);
        _result.MouseFilter = MouseFilterMode.Pass;
        _resultIcon.Margin = new Thickness(10, 0, 0, 0);
        var refresh = new WGPanelKey("rotate", Loc.GetString("wg-player-panel-refresh"), () => OnMessage?.Invoke(new WGPlayerPanelTabMessage(Tab)))
        {
            Margin = new Thickness(0, 0, 8, 0),
        };
        _status = new PanelContainer { StyleClasses = { WGPanelStyle.Status }, SetHeight = WGPlayerPanelSizes.StatusBar };
        _status.AddChild(WGPlayerPanelParts.Side(0, _count, WGPlayerPanelParts.Divider(WGPanelStyle.Edge), _resultIcon, _result, refresh));
        Players.OnCount += ShowCount;

        var root = WGPlayerPanelParts.Stack(0);
        root.AddChild(main);
        root.AddChild(_status);
        // The skins' window lets the world through, which a page full of text can't have behind it.
        var ground = new PanelContainer { StyleClasses = { WGPanelStyle.Ground } };
        ground.AddChild(root);
        ContentsContainer.AddChild(ground);
        FitWidth(WGPlayerPanelSizes.Width);
        ShowCount(0, 0);
        SetResult(null, Loc.GetString("wg-player-panel-ready"));
    }

    protected override void Resized()
    {
        base.Resized();
        // Also runs while the base class builds itself.
        if (_quick != null)
            FitWidth(Size.X);
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _input.FirstChanceOnKeyEvent += OnKey;
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        _input.FirstChanceOnKeyEvent -= OnKey;
    }

    /// <summary>Ctrl+F puts the keyboard into the player search while this is the window in front.</summary>
    private void OnKey(KeyEventArgs args, KeyEventType type)
    {
        if (type != KeyEventType.Down || args.Key != Keyboard.Key.F || !args.Control
            || Parent?.Children.OfType<BaseWindow>().LastOrDefault(window => window.Visible) != this)
            return;

        Players.FocusSearch();
        args.Handle();
    }

    /// <summary>
    /// Shares a width out: the list narrows first, then the Quick Actions become icons, then the tabs. See
    /// <see cref="WGPlayerPanelSizes"/>.
    /// </summary>
    private void FitWidth(float width)
    {
        if (width <= 0 || MathHelper.CloseTo(width, _width))
            return;

        _width = width;
        Set(Players, WGPlayerPanelSizes.ListAt(width));
        Players.SetNarrow(WGPlayerPanelSizes.ListAt(width) < WGPlayerPanelSizes.ListWide);
        Set(_count, WGPlayerPanelSizes.ListAt(width) - 8);
        Set(_railPanel, WGPlayerPanelSizes.RailAt(width));
        Set(_quick, WGPlayerPanelSizes.QuickAt(width));
        foreach (var row in _railRows.Values)
        {
            row.SetIcons(RailIcons);
        }

        var padding = QuickIcons ? WGPlayerPanelSizes.QuickPaddingIcons : WGPlayerPanelSizes.QuickPadding;
        _quickTop.Margin = new Thickness(padding, WGPlayerPanelSizes.QuickPadding);
        _quickMore.Margin = new Thickness(padding, 6, padding, 8);
        foreach (var holder in _sections.Values)
        {
            Fit(holder);
        }

        return;

        static void Set(Control control, float width)
        {
            if (!MathHelper.CloseTo(control.SetWidth, width))
                control.SetWidth = width;
        }
    }

    private bool RailIcons => WGPlayerPanelSizes.RailAt(_width) <= WGPlayerPanelSizes.Icons;

    private bool QuickIcons => WGPlayerPanelSizes.QuickAt(_width) <= WGPlayerPanelSizes.Icons;

    private void Fit(Holder holder)
    {
        holder.Section?.SetWide(WGPlayerPanelSizes.PageAt(_width) >= WGPlayerPanelSizes.TwoColumns);
        if (holder.Section is WGHeaderControl header)
            header.SetIcons(QuickIcons);
    }

    /// <summary>
    /// Asks for another player. What is shown dims at once and can't be pressed, so nothing is done to the one before.
    /// </summary>
    private void Ask(NetUserId user)
    {
        if (_view != null && (_view.User != user || _view.Slot != null))
        {
            SetAsked(true);
            Players.Select(user);
        }

        OnMessage?.Invoke(new WGPlayerPanelSelectMessage(user));
    }

    private void SetAsked(bool asked)
    {
        _asked = asked;
        _names.Modulate = asked ? Color.White.WithAlpha(Dimmed) : Color.White;
        foreach (var holder in _sections.Values)
        {
            holder.SetAsked(asked);
        }

        LookQuick();
    }

    /// <summary>
    /// The Quick Actions wait with the page: until it is known how the new player is, they are dimmed and can't be pressed.
    /// </summary>
    private void LookQuick()
    {
        var waits = _sections.TryGetValue(WGPlayerPanelIds.Header, out var header) && header.Waiting;
        _quickBox.Modulate = waits ? Color.White.WithAlpha(Dimmed) : Color.White;
        _quickCover.Visible = waits;
    }

    private static bool IsTab(WGPlayerPanelSectionInfo section) => WGPlayerPanelIds.IsTab(section.Id, section.Tab);

    /// <summary>Every client half there is, by reflection. Also how a test finds a section without one.</summary>
    public static IEnumerable<Type> FindControls(IReflectionManager reflection)
    {
        return reflection.GetAllChildren<WGPlayerPanelSectionControl>();
    }

    /// <summary>Shows whom the panel is open on, and the sections the viewer may see there.</summary>
    public void SetView(WGPlayerPanelView view)
    {
        var other = _view == null || _view.User != view.User || _view.Slot != view.Slot;
        _view = view;
        if (_asked)
            SetAsked(false);

        if (other)
        {
            foreach (var holder in _sections.Values)
            {
                holder.Wait();
            }

            _memory.Opened(view.User);
            Players.Select(view.User);
            SetResult(null, string.Empty);
        }

        _subject.Visible = true;
        _nobody.Visible = false;
        _name.Text = view.Character.Length > 0 ? view.Character : view.Username;
        _name.ToolTip = _name.Text;
        ShowOpen(view);
        ShowPin();

        // The server sends this body from wherever it is; the picture appears once it has arrived.
        if (view.Body is { } body)
            _picture.SetEntity(body);
        else
            _picture.SetEntity((EntityUid?) null);

        _picture.Visible = view.Body != null;
        _noPicture.Visible = view.Body == null;

        BuildTabs(view);
        foreach (var info in view.Sections)
        {
            Hold(info).SetView(view, info);
        }

        var quick = view.Sections.Where(section => section.Tab == WGPlayerPanelIds.Header).ToList();
        Lay(_quickFixed, quick.Where(section => section.Id == WGPlayerPanelIds.Header));
        Lay(_quickSections, quick.Where(section => section.Id != WGPlayerPanelIds.Header));
        Lay(_page, view.Sections.Where(section => section.Tab == Tab));
        ShowLoading();
        LookQuick();
    }

    private void ShowOpen(WGPlayerPanelView view)
    {
        var (icon, color, words) = view.Slot != null ? ("floppy-disk", WGPanelStyle.Caution, "wg-player-panel-open-saved")
            : view.Body == null ? ("circle-minus", WGPanelStyle.Muted, "wg-player-panel-open-none")
            : view.Connected ? ("circle-play", WGPanelStyle.Good, "wg-player-panel-open-round")
            : ("plug-circle-xmark", WGPanelStyle.Caution, "wg-player-panel-open-left");
        _open.Set(icon, Loc.GetString(words), color, WGPanelStyle.Text);
    }

    /// <summary>Gives a section what the server sent for it.</summary>
    public void SetSection(WGPlayerPanelSectionMessage message)
    {
        // Sent for a player who isn't open any more.
        if (_view == null || message.User != _view.User || message.Slot != _view.Slot)
            return;

        if (_sections.TryGetValue(message.Section, out var holder))
            holder.SetData(message.Data);

        ShowLoading();
        LookQuick();
    }

    /// <summary>One line for a tab nothing of has arrived yet.</summary>
    private void ShowLoading()
    {
        _loading.Visible = _view != null && !_view.Sections.Any(section => section.Tab == Tab && Hold(section).Shown);
    }

    /// <summary>Shows how an action went; null for a line that is no result.</summary>
    public void SetResult(bool? done, string text)
    {
        // Refused, so the player before stays.
        if (_asked && done == false)
        {
            SetAsked(false);
            if (_view != null)
                Players.Select(_view.User);
        }

        Result = text;
        _result.Text = text;
        _result.ToolTip = text;
        WGPanelStyle.Recolor(_result, done == false ? WGPanelStyle.Danger : WGPanelStyle.Text);
        _resultIcon.Set(done switch { true => "circle-check", false => "circle-xmark", _ => null },
            done == false ? WGPanelStyle.Danger : WGPanelStyle.Good);
    }

    private void ShowCount(int shown, int total)
    {
        _count.Text = Loc.GetString("wg-player-panel-list-count", ("shown", shown), ("total", total));
    }

    /// <summary>Shows a tab and asks the server for it.</summary>
    public void OpenTab(string tab)
    {
        if (_view == null || !_view.Sections.Any(section => IsTab(section) && section.Id == tab))
            return;

        if (Tab != tab)
        {
            Tab = tab;
            _scroll.SetScrollValue(Vector2.Zero);
            Lay(_page, _view.Sections.Where(section => section.Tab == tab));
        }

        MarkTab();
        ShowLoading();
        foreach (var section in _view.Sections)
        {
            if (section.Tab == tab)
                Hold(section).Section?.TabOpened();
        }

        OnMessage?.Invoke(new WGPlayerPanelTabMessage(tab));
    }

    /// <summary>The panel was asked for again: comes to the front, on a tab if one is named.</summary>
    public void BringTab(string tab)
    {
        MoveToFront();
        if (tab.Length == 0 || tab == Tab)
            return;

        // The view that follows lays the tab out; the server is sending it already.
        Tab = tab;
        _scroll.SetScrollValue(Vector2.Zero);
    }

    private void BuildTabs(WGPlayerPanelView view)
    {
        var tabs = view.Sections.Where(IsTab).ToList();
        if (tabs.Count > 0 && tabs.All(tab => tab.Id != Tab))
        {
            // The open tab is one the viewer can't see here, such as after losing a flag.
            Tab = tabs[0].Id;
            OnMessage?.Invoke(new WGPlayerPanelTabMessage(Tab));
        }

        if (!tabs.Select(tab => tab.Id).SequenceEqual(_railRows.Keys))
        {
            _rail.RemoveAllChildren();
            _railRows.Clear();
            foreach (var tab in tabs)
            {
                var id = tab.Id;
                var row = new WGPlayerPanelRailRow(id, Loc.GetString(tab.Name), tab.Icon);
                row.OnPressed += _ => OpenTab(id);
                row.SetIcons(RailIcons);
                _railRows[id] = row;
                _rail.AddChild(row);
            }
        }

        foreach (var tab in tabs)
        {
            _railRows[tab.Id].SetBlocked(tab.Blocked is { } reason ? Loc.GetString(reason) : null);
        }

        MarkTab();
    }

    private void MarkTab()
    {
        foreach (var (id, row) in _railRows)
        {
            row.SetOpen(id == Tab);
        }
    }

    /// <summary>Puts the sections of a tab into a box, leaving it alone when they are in it already.</summary>
    private void Lay(BoxContainer box, IEnumerable<WGPlayerPanelSectionInfo> sections)
    {
        var holders = sections.Select(section => (Control) Hold(section)).ToList();
        if (box.Children.SequenceEqual(holders))
            return;

        box.RemoveAllChildren();
        foreach (var holder in holders)
        {
            box.AddChild(holder);
        }
    }

    private Holder Hold(WGPlayerPanelSectionInfo info)
    {
        if (_sections.TryGetValue(info.Id, out var holder))
            return holder;

        if (_controls == null)
        {
            _controls = new Dictionary<string, WGPlayerPanelSectionControl>();
            foreach (var type in FindControls(_reflection))
            {
                var found = (WGPlayerPanelSectionControl) _factory.CreateInstance(type);
                _controls[found.Id] = found;
            }
        }

        var control = _controls.GetValueOrDefault(info.Id);
        if (control == null)
            _log.GetSawmill("wg.player_panel").Error($"The Player Panel section {info.Id} has no control on the client.");

        return Register(info.Id, control);
    }

    /// <summary>
    /// Uses this control for a section. Those in the game's own assemblies are found by themselves; this is for a test,
    /// whose classes aren't looked through.
    /// </summary>
    public void Register(WGPlayerPanelSectionControl control)
    {
        Register(control.Id, control);
    }

    private Holder Register(string id, WGPlayerPanelSectionControl? control)
    {
        if (control != null)
        {
            control.OnMessage += message =>
            {
                // Whatever pressed it: between two players an action is meant for neither.
                if (message is WGPlayerPanelActionMessage && _sections[id].Waiting)
                    return;

                OnMessage?.Invoke(message);
            };
            control.OnTab += OpenTab;
        }

        if (control is WGHeaderControl header)
        {
            _names.AddChild(header.Status);
            _quickMore.AddChild(header.Pinned);
            header.OnCopy += _clipboard.SetText;
        }

        var holder = new Holder(control);
        _sections[id] = holder;
        Fit(holder);
        return holder;
    }

    private void ShowPin()
    {
        if (_view == null)
            return;

        var pinned = _memory.IsPinned(_view.User);
        _pin.Icon.Set("thumbtack", pinned ? WGPanelStyle.Accent : WGPanelStyle.Muted);
        _pin.ToolTip = Loc.GetString(pinned ? "wg-player-panel-unpin" : "wg-player-panel-pin");
    }

    /// <summary>
    /// A section's place in a tab. The section shows once there is something for it. While data for another player is on
    /// its way it stays as it was, dimmed and out of reach, so the page keeps its shape. A section that doesn't fit what is
    /// open says what is missing.
    /// </summary>
    private sealed class Holder : Control
    {
        public readonly WGPlayerPanelSectionControl? Section;
        private readonly Label _note = WGPlayerPanelParts.Label(string.Empty, WGPanelStyle.Muted);
        private readonly Control _cover = new() { MouseFilter = MouseFilterMode.Stop, Visible = false };
        private LocId? _blocked;
        private bool _arrived;
        private bool _waits;
        private bool _asked;

        /// <summary>Whether it shows a player who isn't open any more, or won't be in a moment.</summary>
        public bool Waiting => _waits || _asked;

        /// <summary>Whether anything is to be seen of it.</summary>
        public bool Shown => _blocked != null || _arrived || Section == null;

        public Holder(WGPlayerPanelSectionControl? section)
        {
            Section = section;
            HorizontalExpand = true;
            AddChild(_note);
            if (section != null)
            {
                _arrived = section.ShownAtOnce;
                AddChild(section);
            }

            AddChild(_cover);
            Look();
        }

        public void SetView(WGPlayerPanelView view, WGPlayerPanelSectionInfo info)
        {
            _blocked = info.Blocked;
            Section?.SetView(view, info);
            Look();
        }

        public void SetData(WGPlayerPanelData? data)
        {
            _arrived = true;
            _waits = false;
            if (data != null)
                Section?.SetData(data);

            Look();
        }

        /// <summary>What it shows is somebody else's until new data is in.</summary>
        public void Wait()
        {
            _waits = Section != null && _arrived;
            Look();
        }

        /// <summary>Another player was picked, and the server hasn't answered yet.</summary>
        public void SetAsked(bool asked)
        {
            _asked = asked;
            Look();
        }

        private void Look()
        {
            // The window dims the Quick Actions, whose pinned tools stand outside.
            var dimmed = Waiting && Section is { ShownAtOnce: false };
            Visible = Shown;
            if (Section != null)
            {
                Section.Visible = _arrived && _blocked == null;
                Section.Modulate = dimmed ? Color.White.WithAlpha(Dimmed) : Color.White;
            }

            _cover.Visible = dimmed && _blocked == null;
            _note.Visible = _blocked != null;
            _note.Text = _blocked is { } blocked ? Loc.GetString(blocked) : string.Empty;
        }
    }
}

/// <summary>One tab in the rail: its icon and its name, or the icon alone.</summary>
public sealed class WGPlayerPanelRailRow : ContainerButton
{
    private readonly string _name;
    private readonly WGPanelIcon _icon;
    private bool _open;
    private string? _blocked;

    public readonly string Id;
    public readonly Label NameLabel;

    public WGPlayerPanelRailRow(string id, string name, string icon)
    {
        Id = id;
        _name = name;
        _icon = new WGPanelIcon(icon, WGPanelStyle.Muted, 20);
        NameLabel = WGPlayerPanelParts.Label(name, WGPanelStyle.Text);
        NameLabel.ClipText = true;
        NameLabel.HorizontalExpand = true;
        NameLabel.Margin = new Thickness(0, 0, 8, 0);
        SetHeight = WGPlayerPanelSizes.RailRow;
        HorizontalExpand = true;
        AddStyleClass(WGPanelStyle.Row);
        var row = WGPlayerPanelParts.Side(6, _icon, NameLabel);
        row.HorizontalExpand = true;
        row.Margin = new Thickness(WGPlayerPanelSizes.RailEdge + 5, 0, 0, 0);
        AddChild(row);
        Look();
    }

    public void SetIcons(bool icons)
    {
        NameLabel.Visible = !icons;
    }

    public void SetOpen(bool open)
    {
        _open = open;
        Look();
    }

    /// <summary>Greys the tab, with the reason in its tooltip. It can still be opened, and the page says why.</summary>
    public void SetBlocked(string? reason)
    {
        _blocked = reason;
        Look();
    }

    private void Look()
    {
        if (_open && !HasStyleClass(WGPanelStyle.RailOn))
            AddStyleClass(WGPanelStyle.RailOn);
        else if (!_open)
            RemoveStyleClass(WGPanelStyle.RailOn);

        WGPanelStyle.Recolor(NameLabel, _open ? WGPanelStyle.Accent : _blocked != null ? WGPanelStyle.Off : WGPanelStyle.Text);
        WGPanelStyle.Recolor(_icon.Glyph, _open ? WGPanelStyle.Accent : _blocked != null ? WGPanelStyle.Off : WGPanelStyle.Muted);
        ToolTip = _blocked == null ? _name : string.Concat(_name, "\n", _blocked);
    }
}
