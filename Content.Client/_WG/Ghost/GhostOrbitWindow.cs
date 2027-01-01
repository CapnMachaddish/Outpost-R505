using System.Linq;
using System.Numerics;
using Content.Client._WG.Branding;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.GhostEvents;
using Content.Client._WG.GhostHide;
using Content.Client._WG.Stylesheets;
using Content.Client._WG.UserInterface.WindowHeader;
using Content.Client._WG.UserInterface.WindowPopout;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Ghost;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Configuration;
using Robust.Shared.Input;
using Robust.Shared.Timing;

namespace Content.Client._WG.Ghost;

/// <summary>
/// The ghost menu: a slim dock beside the action buttons with a tab for people and ships, listed by ship, faction, status or
/// company, and one for the sector's places. Both share one search box and the filters. The Now Watching bar sits at the foot of it.
/// </summary>
public sealed partial class GhostOrbitWindow : BaseWindow, IWGPopoutTitle
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IGameTiming _timing = default!;

    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(5);

    /// <summary>How long after the last key a search asks for the NPCs.</summary>
    private static readonly TimeSpan SearchPause = TimeSpan.FromSeconds(0.4);

    /// <summary>A search this short would fetch every NPC for nothing.</summary>
    private const int NpcSearchLength = 3;

    /// <summary>The dock's width: enough for the Group By row and the drop-downs on one line each, at whatever text size.</summary>
    private float DockWidth => _look is { } look ? MathF.Max(look.DockWidth, look.ColumnsWidth + _rowWidth) : GhostOrbitRoom.DockWidth;

    /// <summary>What stands on both sides of those rows: the margins of the casing, the readout and the row.</summary>
    private const float RowEdges = 32;

    /// <summary>The dock's place while there are no action buttons to stand beside: where one column of them would leave it.</summary>
    private const float DockLeft = 84;

    /// <summary>How far the menu has to be pulled for that to be a drag and not a slip of the hand in a click.</summary>
    private const float DragStart = 6;
    private const float MinDockHeight = 320;
    private const float WideWidth = 900;
    private const float EdgeSize = 6;

    /// <summary>
    /// How much further the ghost buttons are taken to reach once the menu keeps clear of them. The countdown on the Respawn
    /// button makes their row wider and narrower all the time.
    /// </summary>
    private const float ButtonSlack = 32;

    private GhostOrbitLook? _look;
    private GhostOrbitSystem? _orbit;
    private GhostOrbitBarSystem? _barSystem;
    private GhostOrbitSystem? _madeFor;

    private GhostOrbitBar _bar = default!;
    private Control _casing = default!;
    private Control _plate = default!;
    private Label _alive = default!;
    private ContainerButton _keepOpen = default!;
    private LineEdit _search = default!;
    private readonly Dictionary<GhostMenuGrouping, Button> _groupings = new();
    private readonly Dictionary<GhostMenuTab, GhostOrbitTabButton> _tabs = new();
    private ContainerButton _foldAll = default!;
    private bool? _foldAllShown;
    private WolfgatePopoutButton _popout = default!;
    private float _rowWidth;
    private readonly Dictionary<GhostOrbitFilterKind, GhostOrbitDropDown> _drops = new();
    private Label _groupBy = default!;
    private Control _groupRow = default!;
    private ContainerButton _clear = default!;
    private Control _settings = default!;
    private ContainerButton _wideKey = default!;
    private ContainerButton _watchKey = default!;
    private ContainerButton _pingKey = default!;
    private Control _observing = default!;
    private GhostOrbitText _observed = default!;
    private GhostOrbitList _list = default!;
    private GhostOrbitTable _table = default!;

    private float _dockHeight = MinDockHeight;
    private Vector2? _grabbed;

    /// <summary>Where the menu was last put, and for which size of the screen. Null until it has been docked.</summary>
    private Spot? _spot;
    private bool _overButtons;

    /// <summary>The width the player pulled the dock to, if they did, and the height since it was opened.</summary>
    private float? _pulledWidth;
    private float? _pulledHeight;

    /// <summary>The menu was in an OS window of its own and has to be put back in its place.</summary>
    private bool _docking;

    /// <summary>The size the menu had when it was grabbed.</summary>
    private Vector2 _grabbedSize;

    /// <summary>The player moved the table since it was opened up.</summary>
    private bool _wideMoved;

    /// <summary>Where the player dragged the menu to while it was folded up into its bar.</summary>
    private Vector2? _barAt;

    private readonly GhostOrbitVotes _votes;

    /// <summary>Whether the player put the menu where it is. It stays there, whatever comes up beside it.</summary>
    private bool Dragged => _cfg.GetCVar(WGGhostMenuCVars.DockX) >= 0f && _cfg.GetCVar(WGGhostMenuCVars.DockY) >= 0f;

    private bool _folded;
    private bool _wide;
    private bool _dirty;
    private bool _settle;
    private TimeSpan _nextRefresh;

    /// <summary>Raised by the button that warps to whatever most ghosts follow.</summary>
    public event Action? OnGhostnadoClicked;

    /// <summary>Whether the menu is folded up into its bar.</summary>
    public bool Folded => _folded;

    /// <summary>The list, once the menu has been opened.</summary>
    public GhostOrbitList List => _list;

    /// <summary>The table of the Wide view, once the menu has been opened.</summary>
    public GhostOrbitTable Table => _table;

    /// <summary>The bar at the foot of the dock, once the menu has been opened.</summary>
    public GhostOrbitBar Bar => _bar;

    public LineEdit SearchBar => _search;

    public GhostOrbitTabButton TabButton(GhostMenuTab tab) => _tabs[tab];

    /// <summary>The row that groups the list, its label first, and the row of drop-downs. Each stands on one line.</summary>
    public IEnumerable<Control> GroupRow => _groupings.Values.Prepend<Control>(_groupBy);
    public IEnumerable<GhostOrbitDropDown> FilterRow => _drops.Values;

    public GhostOrbitDropDown DropDown(GhostOrbitFilterKind kind) => _drops[kind];

    public string PopoutTitle => Loc.GetString("wg-ghost-orbit-title");

    /// <summary>Whether the menu is in an OS window of its own, which then sees to its place and size.</summary>
    public bool PoppedOut => Parent is { } parent && parent != UserInterfaceManager.WindowRoot;

    public GhostOrbitWindow()
    {
        IoCManager.InjectDependencies(this);
        _votes = new GhostOrbitVotes(UserInterfaceManager);
        MouseFilter = MouseFilterMode.Stop;
        MinSize = new Vector2(280, 40);
        SetSize = new Vector2(DockWidth, _dockHeight);
    }

    /// <summary>Kept for the GhostGui and GhostUIController call sites; the menu asks for its own list.</summary>
    public void Populate()
    {
    }

    /// <summary>Opens the menu where the player left it, or unfolds it.</summary>
    public void OpenDocked()
    {
        // One left open over a lost connection still has what belonged to that.
        if (IsOpen && _madeFor != _entMan.System<GhostOrbitSystem>())
            Close();

        if (IsOpen)
        {
            Fold(false);
            MoveToFront();
            return;
        }

        Open();
        _pulledHeight = null;
        Place();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();

        _orbit = _entMan.System<GhostOrbitSystem>();
        _barSystem = _entMan.System<GhostOrbitBarSystem>();
        _orbit.TargetsReceived += OnTargetsReceived;
        _orbit.Changed += OnChanged;
        _orbit.OrbitStarted += OnOrbitStarted;
        _cfg.OnValueChanged(WGGhostMenuCVars.AfterWarp, OnSettingChanged);
        _cfg.OnValueChanged(WGGhostMenuCVars.Planets, OnPlanetsChanged);
        _cfg.OnValueChanged(WGGhostMenuCVars.KeepOpen, OnKeepOpenChanged);
        _cfg.OnValueChanged(WolfgateCVars.UiStyle, OnSkinChanged);
        _orbit.Observer.Changed += OnChanged;
        _cfg.OnValueChanged(WGGhostMenuCVars.TextScale, OnTextScaleChanged);
        _cfg.OnValueChanged(WGGhostMenuCVars.IconSize, OnSizeChanged);
        _cfg.OnValueChanged(WGGhostMenuCVars.Spacing, OnSizeChanged);
        _cfg.OnValueChanged(WGGhostMenuCVars.ListColumns, OnColumnsChanged);
        _cfg.OnValueChanged(WGGhostMenuCVars.TableColumns, OnTableColumnsChanged);
        _cfg.OnValueChanged(WolfgateCVars.WindowPopout, OnPopoutChanged);
        _docking = !PoppedOut;
        _dirty = true;
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();

        _votes.Lower();

        // Closed in the middle of a drag, it never hears of its end.
        _grabbed = null;

        if (_orbit is not { } orbit)
            return;

        orbit.TargetsReceived -= OnTargetsReceived;
        orbit.Changed -= OnChanged;
        orbit.OrbitStarted -= OnOrbitStarted;
        _cfg.UnsubValueChanged(WGGhostMenuCVars.AfterWarp, OnSettingChanged);
        _cfg.UnsubValueChanged(WGGhostMenuCVars.Planets, OnPlanetsChanged);
        _cfg.UnsubValueChanged(WGGhostMenuCVars.KeepOpen, OnKeepOpenChanged);
        _cfg.UnsubValueChanged(WolfgateCVars.UiStyle, OnSkinChanged);
        orbit.Observer.Changed -= OnChanged;
        _cfg.UnsubValueChanged(WGGhostMenuCVars.TextScale, OnTextScaleChanged);
        _cfg.UnsubValueChanged(WGGhostMenuCVars.IconSize, OnSizeChanged);
        _cfg.UnsubValueChanged(WGGhostMenuCVars.Spacing, OnSizeChanged);
        _cfg.UnsubValueChanged(WGGhostMenuCVars.ListColumns, OnColumnsChanged);
        _cfg.UnsubValueChanged(WGGhostMenuCVars.TableColumns, OnTableColumnsChanged);
        _cfg.UnsubValueChanged(WolfgateCVars.WindowPopout, OnPopoutChanged);
    }

    protected override void Opened()
    {
        base.Opened();

        // The window outlives a connection, and the systems its contents were made for do not.
        if (_look == null || _madeFor != _orbit || !_look.IsCurrent(_cfg))
            BuildContents();

        Fold(false);
        _orbit?.Measure();
        _settle = true;
        _dirty = true;
        RequestTargets();
        _search.GrabKeyboardFocus();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        // Folded up, the bar asks about the one target it shows and nobody needs the list.
        if (!_folded && _timing.RealTime >= _nextRefresh)
            RequestTargets();

        if (!PoppedOut)
        {
            if (_grabbed == null)
                Settle();
            KeepVotesClear();
        }

        if (_dirty)
            Render();
    }

    protected override DragMode GetDragModeFor(Vector2 relativeMousePos)
    {
        if (PoppedOut)
            return DragMode.None;

        if (_folded)
            return DragMode.Move;

        var mode = DragMode.None;
        if (relativeMousePos.Y > Size.Y - EdgeSize)
            mode |= DragMode.Bottom;
        if (relativeMousePos.X > Size.X - EdgeSize)
            mode |= DragMode.Right;
        return mode == DragMode.None ? DragMode.Move : mode;
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);

        if (args.Function == EngineKeyFunctions.UIClick && !PoppedOut)
            (_grabbed, _grabbedSize) = (Position, Size);
    }

    /// <summary>Remembers where the dock was let go of.</summary>
    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);

        if (args.Function != EngineKeyFunctions.UIClick || _grabbed is not { } from)
            return;

        _grabbed = null;
        var moved = Vector2.Distance(Position, from) >= DragStart;

        // It keeps the size it was pulled to or dropped with, but for what it must not cover.
        if (!_folded && !_wide)
        {
            if (MathF.Abs(Size.X - _grabbedSize.X) >= 1f)
                _pulledWidth = Size.X;
            if (moved || MathF.Abs(Size.Y - _grabbedSize.Y) >= 1f)
                _pulledHeight = Size.Y;
        }

        if (!moved)
            return;

        // Only the dock has a place of its own to go back to.
        if (_wide)
        {
            _wideMoved = true;
            if (_spot is { } spot)
                _spot = spot with { Left = Position.X, Top = Position.Y };
            return;
        }

        // Folded up, only the bar at its foot is there. It stays where it is dropped, and the menu opens over it.
        var top = Position.Y;
        if (_folded)
        {
            _barAt = Position;
            top -= _dockHeight - Size.Y;
        }

        _cfg.SetCVar(WGGhostMenuCVars.DockX, MathF.Max(0f, Position.X));
        _cfg.SetCVar(WGGhostMenuCVars.DockY, MathF.Max(0f, top));
        _cfg.SaveToFile();
    }

    /// <summary>Puts the dock where it was dragged to, or at the left edge, as tall as there is room for.</summary>
    private void Place()
    {
        if (_wide)
        {
            SetWide(false);
            return;
        }

        Put(Find());
    }

    /// <summary>Where the menu goes on the screen as it is now, and how large it is there.</summary>
    private Spot Find()
    {
        var ui = UserInterfaceManager;
        var room = ui.WindowRoot.Size;
        var topBar = GhostOrbitRoom.TopBar(ui);
        var actions = GhostOrbitRoom.Actions(ui);
        var dragged = Dragged;
        var moved = _wide && _wideMoved ? _spot : null;

        // A place saved on a bigger screen still has to be on this one.
        var left = moved?.Left ?? (dragged ? _cfg.GetCVar(WGGhostMenuCVars.DockX) : GhostOrbitRoom.Beside(actions, DockLeft));
        var chat = GhostOrbitRoom.Chat(ui);
        var width = _wide || _pulledWidth == null && _look is { Columns: > 1 }
            ? GhostOrbitRoom.Wide(chat, topBar, left, MathF.Min(_wide ? MathF.Max(WideWidth, DockWidth) : DockWidth, room.X))
            : MathF.Min(_pulledWidth ?? DockWidth, MathF.Max(MinSize.X, room.X));
        if (!_wide && !dragged && _pulledWidth == null)
            width = GhostOrbitRoom.Short(new[] { chat, GhostOrbitRoom.Alerts(ui) }, left, width, MinSize.X);

        left = Math.Clamp(left, 0f, MathF.Max(0f, room.X - width));

        var buttons = GhostOrbitRoom.Buttons(ui);
        if (_overButtons && buttons is { } row)
            buttons = new UIBox2(row.Left - ButtonSlack, row.Top, row.Right + ButtonSlack, row.Bottom);
        _overButtons = buttons is { } known && GhostOrbitRoom.Meets(known, left, width);

        // A menu the player put somewhere makes no way for a vote.
        var votes = dragged || moved != null ? null : _votes.Space();
        var bar = GhostOrbitRoom.Shown(_barSystem?.Bar);
        var (top, bottom) = GhostOrbitRoom.Between(topBar, buttons, room.Y, left, width, votes, MinDockHeight, actions, bar, GhostOrbitRoom.Foot(ui));
        var lowest = MathF.Max(0f, room.Y - MinDockHeight);
        if (moved is { } dropped)
            top = Math.Clamp(dropped.Top, 0f, lowest);
        else if (dragged)
            top = Math.Clamp(_cfg.GetCVar(WGGhostMenuCVars.DockY), _wide ? MathF.Min(top, lowest) : 0f, lowest);

        var height = MathF.Max(MinDockHeight, bottom - top);
        if (!_wide && _pulledHeight is { } pulled)
            height = MathF.Min(height, pulled);

        if (!_folded)
            return new Spot(room, left, top, width, height);

        // The bar stays at the foot of where the menu was.
        var barHeight = _bar.DesiredSize.Y;
        if (_barAt is { } at)
            return new Spot(room, Math.Clamp(at.X, 0f, MathF.Max(0f, room.X - width)), Math.Clamp(at.Y, 0f, MathF.Max(0f, room.Y - barHeight)), width, height);

        return new Spot(room, left, top + MathF.Max(0f, height - barHeight), width, height);
    }

    private void Put(Spot spot)
    {
        if (PoppedOut)
            return;

        _docking = false;
        _spot = spot;
        _dockHeight = spot.Height;
        SetSize = new Vector2(spot.Width, _folded ? float.NaN : spot.Height);
        LayoutContainer.SetPosition(this, new Vector2(spot.Left, spot.Top));
    }

    /// <summary>
    /// Puts the menu where it belongs whenever that changes: with the game window, or with a vote or anything else that comes
    /// up or goes away. A window moves by itself when the screen is resized, in steps while the layout settles, so its place
    /// is checked as well.
    /// </summary>
    private void Settle()
    {
        if (_spot is not { } spot)
            return;

        var now = Find();
        if (_docking || !now.Near(spot))
            Put(now);
        else if (Vector2.Distance(Position, new Vector2(spot.Left, spot.Top)) > 1f)
            LayoutContainer.SetPosition(this, new Vector2(spot.Left, spot.Top));
    }

    /// <summary>A place on a screen of some size.</summary>
    private readonly record struct Spot(Vector2 Room, float Left, float Top, float Width, float Height)
    {
        public bool Near(Spot other)
        {
            return Room == other.Room && Close(Left, other.Left) && Close(Top, other.Top) && Close(Width, other.Width) && Close(Height, other.Height);
        }

        private static bool Close(float one, float other) => MathF.Abs(one - other) <= 0.5f;
    }

    /// <summary>A vote the menu covers, because the player put it there or there is no room under it, goes over the menu.</summary>
    private void KeepVotesClear()
    {
        if (_votes.Space() is { } votes && votes.Intersects(new UIBox2(Position, Position + Size)))
            _votes.Lift();
        else if (_votes.Lifted)
            _votes.Lower();
    }

    /// <summary>Folds the menu up into its bar, or opens it out again.</summary>
    private void Fold(bool folded)
    {
        if (_folded == folded)
            return;

        // The bar on its own is as wide as the dock.
        if (folded)
            SetWide(false);

        _folded = folded;
        _barAt = null;
        _casing.Visible = !folded;
        // The window branding draws its mark over this row whether or not the casing shows.
        _plate.Visible = !folded;
        if (!PoppedOut)
            SetHeight = folded ? float.NaN : _dockHeight;
        _dirty = true;
        if (folded)
            return;

        _orbit?.Measure();
        _settle = true;
        RequestTargets();
    }

    /// <summary>Widens the dock into the table, or takes it back to its place.</summary>
    public void SetWide(bool wide)
    {
        // Entries side by side and a table don't go together.
        if (_wide == wide || wide && _look is { Columns: > 1 })
            return;

        _wide = wide;
        _wideMoved = false;
        Narrow();
        Put(Find());
    }

    /// <summary>Whether the table shows: it is of people, so the places keep their list however wide the menu is.</summary>
    private bool TableShown => _wide && _orbit?.Model.Tab != GhostMenuTab.Places;

    /// <summary>Goes to a tab. The search and the filters go with it.</summary>
    public void SetTab(GhostMenuTab tab)
    {
        if (_orbit is not { } orbit || orbit.Model.Tab == tab)
            return;

        orbit.Model.Tab = tab;
        Narrow();
    }

    private GhostMenuAfterWarp AfterWarp => (GhostMenuAfterWarp) _cfg.GetCVar(WGGhostMenuCVars.AfterWarp);

    private void OnOrbitStarted()
    {
        // The auto-observer warps by itself, and its line with the Stop button is in the menu. In a window of its own the menu
        // covers nothing.
        if (_orbit is { Observer.Active: true } || PoppedOut)
            return;

        if (AfterWarp == GhostMenuAfterWarp.FoldUp && !_cfg.GetCVar(WGGhostMenuCVars.KeepOpen))
            Fold(true);
    }

    private void OnSettingChanged(int value)
    {
        if (AfterWarp != GhostMenuAfterWarp.FoldUp)
            Fold(false);

        _dirty = true;
    }

    private void OnKeepOpenChanged(bool value) => _dirty = true;

    private void OnTextScaleChanged(float value) => Rebuild(newSkin: false);

    private void OnSizeChanged(int value) => Rebuild(newSkin: false);

    private void OnColumnsChanged(int value)
    {
        // A width for one column is none for three.
        _pulledWidth = null;
        if (value > 1)
            SetWide(false);
        Rebuild(newSkin: false);
    }

    private void OnTableColumnsChanged(string value)
    {
        _settle = true;
        _dirty = true;
    }

    private void OnPopoutChanged(bool value) => _dirty = true;

    private void OnPlanetsChanged(int value) => _dirty = true;

    private void OnSkinChanged(string skin) => Rebuild(newSkin: true);

    /// <summary>Builds the menu anew in another skin or size, as it was.</summary>
    private void Rebuild(bool newSkin)
    {
        var folded = _folded;
        var settings = _settings.ChildCount > 0 ? _settings.GetChild(0) : null;

        // The settings themselves stay, since the player may be in the middle of them.
        if (!newSkin)
            _settings.RemoveAllChildren();
        BuildContents();
        if (settings != null && newSkin)
            ToggleSettings();
        else if (settings != null)
            _settings.AddChild(settings);
        if (folded)
            Fold(true);
        _settle = true;
        _dirty = true;
    }

    private void OnTargetsReceived(GhostOrbitTargetsEvent ev)
    {
        _entMan.System<Content.Client._WG.NpcCrew.WGCrewUiDiagnosticsSystem>().DisplayGhost(ev.Targets.Count, IsOpen);
    }

    private void OnChanged() => _dirty = true;

    private void RequestTargets()
    {
        _nextRefresh = _timing.RealTime + RefreshInterval;
        _orbit?.RequestTargets(WantsNpcs());
    }

    /// <summary>NPCs come when their group is open or a search might mean one.</summary>
    private bool WantsNpcs() => GhostOrbitList.NpcsOpen || _search.Text.Trim().Length >= NpcSearchLength;

    /// <summary>Shows what is known now, in place.</summary>
    public void Render()
    {
        if (_orbit is not { } orbit || _look is not { } look)
            return;

        _dirty = false;
        var model = orbit.Model;
        var separate = AfterWarp == GhostMenuAfterWarp.SeparateBar;
        _bar.Visible = !separate && orbit.Watched.Valid;
        _bar.ListShown = !_folded;
        if (_bar.Visible)
            _bar.Refresh(_folded ? Loc.GetString("wg-ghost-orbit-open-list")
                : AfterWarp == GhostMenuAfterWarp.FoldUp && !PoppedOut ? Loc.GetString("wg-ghost-orbit-fold")
                : null);

        // The round ended under a folded menu, or its target went.
        if (_folded && !_bar.Visible)
            Fold(false);
        if (_folded)
            return;

        GhostOrbitLook.Set(_alive, Loc.GetString("wg-ghost-orbit-alive", ("count", model.Targets.Count(GhostOrbitModel.IsAlive))));
        _search.PlaceHolder = Loc.GetString(model.Admin ? "wg-ghost-orbit-search-admin" : "wg-ghost-orbit-search");
        _keepOpen.Visible = AfterWarp == GhostMenuAfterWarp.FoldUp;
        ShowKeepOpen(look);
        ShowTabs(model);
        var places = model.Tab == GhostMenuTab.Places;
        _groupRow.Visible = !places;
        foreach (var (grouping, key) in _groupings)
        {
            key.Pressed = model.Grouping == grouping;
        }

        // One key of the worn casing came off some other machine.
        if (look.Worn)
            _groupings[GhostMenuGrouping.Faction].ModulateSelfOverride = model.Grouping == GhostMenuGrouping.Faction ? null : look.OddKey;

        _popout.PoppedOut = PoppedOut;
        _popout.Visible = PoppedOut || _cfg.GetCVar(WolfgateCVars.WindowPopout);
        ShowFilters(model);
        ShowObserver(look, orbit.Observer);
        _wideKey.Disabled = look.Columns > 1;
        _wideKey.Modulate = Color.White.WithAlpha(look.Columns > 1 ? 0.4f : 1f);
        _wideKey.ToolTip = Loc.GetString(look.Columns > 1 ? "wg-ghost-orbit-wide-off-tooltip" : "wg-ghost-orbit-wide-tooltip");

        // Staff powers came or went, and other columns with them.
        if (_settings.ChildCount > 0 && _settings.GetChild(0) is GhostOrbitSettings settings && settings.Staff != model.Admin)
        {
            _settings.RemoveAllChildren();
            ToggleSettings();
        }

        var empty = Empty(model);
        _list.Visible = !TableShown;
        _table.Visible = TableShown;
        if (TableShown)
            _table.Show(_settle, empty);
        else
            _list.Show(model.Build(), model.Filter.Searching, _settle, empty);
        ShowFoldAll(look, model.Filter.Searching);
        _settle = model.Targets.Count == 0 && _settle;
    }

    /// <summary>The button that folds or opens every section: what it would do now, and that a search leaves nothing to fold.</summary>
    private void ShowFoldAll(GhostOrbitLook look, bool searching)
    {
        var open = _list.AllFolded;
        _foldAll.Visible = !TableShown;
        _foldAll.Disabled = searching;
        _foldAll.Modulate = Color.White.WithAlpha(searching ? 0.4f : 1f);
        _foldAll.ToolTip = Loc.GetString(searching ? "wg-ghost-orbit-fold-all-search-tooltip"
            : open ? "wg-ghost-orbit-unfold-all-tooltip"
            : "wg-ghost-orbit-fold-all-tooltip");
        if (_foldAllShown == open)
            return;

        _foldAllShown = open;
        if (_foldAll.GetChild(0) is Label icon)
            WGFontAwesome.SetIcon(icon, open ? "angles-down" : "angles-up", look.Scaled(13));
    }

    private static GhostMenuTab Other(GhostMenuTab tab) => tab == GhostMenuTab.Places ? GhostMenuTab.People : GhostMenuTab.Places;

    private static string TabName(GhostMenuTab tab) => Loc.GetString($"wg-ghost-orbit-tab-{tab.ToString().ToLowerInvariant()}");

    /// <summary>The tabs, each with what a search found in it.</summary>
    private void ShowTabs(GhostOrbitModel model)
    {
        foreach (var (tab, key) in _tabs)
        {
            key.Set(model.Filter.Searching
                ? Loc.GetString("wg-ghost-orbit-tab-hits", ("tab", TabName(tab)), ("count", model.Hits(tab)))
                : TabName(tab), model.Tab == tab);
        }
    }

    /// <summary>What an empty list says: what it waits for, or that the search found something in the other tab.</summary>
    private static string Empty(GhostOrbitModel model)
    {
        if (model.Targets.Count == 0)
            return Loc.GetString("wg-ghost-orbit-waiting");

        var other = Other(model.Tab);
        if (model.Filter.Searching && model.Hits(other) is var hits and > 0)
            return Loc.GetString("wg-ghost-orbit-other-tab", ("tab", TabName(other)), ("count", hits));

        return model.AbsentFactions() is { } absent
            ? Loc.GetString(model.Tab == GhostMenuTab.Places ? "wg-ghost-orbit-no-place-of" : "wg-ghost-orbit-nobody-of", ("faction", absent))
            : Loc.GetString("wg-ghost-orbit-nobody");
    }

    /// <summary>What the auto-observer watches and why, while it runs, and whether a ping can go out.</summary>
    private void ShowObserver(GhostOrbitLook look, WGGhostWatchSystem observer)
    {
        _watchKey.StyleBoxOverride = observer.Active ? look.KeyOn : look.KeyOff;
        _observing.Visible = observer.Active;
        _observed.Text = observer.Status ?? string.Empty;
        _pingKey.Disabled = !observer.CanPing;
        _pingKey.Modulate = Color.White.WithAlpha(observer.CanPing ? 1f : 0.4f);
    }

    /// <summary>What each drop-down has picked, and the entries of the one that is open. Places have no status.</summary>
    private void ShowFilters(GhostOrbitModel model)
    {
        var picked = false;
        foreach (var (kind, drop) in _drops)
        {
            drop.Visible = kind != GhostOrbitFilterKind.Status || model.Tab == GhostMenuTab.People;
            var picks = model.Filter.Picks(kind);
            picks.Sort(StringComparer.CurrentCultureIgnoreCase);
            drop.Say(kind == GhostOrbitFilterKind.Status ? picks.ConvertAll(GhostOrbitModel.StatusName) : picks);
            picked |= drop.Visible && picks.Count > 0;
            if (drop.IsOpen)
                drop.Show(model.Options(kind));
        }

        _clear.Visible = picked;
    }

    /// <summary>The search or a filter changed: show the new list from its top.</summary>
    private void Narrow()
    {
        _settle = true;
        _dirty = true;
        _list.Unpick();
        _list.SetScrollValue(Vector2.Zero);
        _table.Unpick();
        _table.ScrollToTop();
    }

    private void MovePicked(int step)
    {
        if (TableShown)
            _table.Move(step);
        else
            _list.Move(step);
    }

    private void SetGrouping(GhostMenuGrouping grouping)
    {
        _cfg.SetCVar(WGGhostMenuCVars.Grouping, (int) grouping);
        _orbit?.Measure();
        Narrow();
    }

    private void OnSearch(string text)
    {
        if (_orbit is not { } orbit)
            return;

        orbit.Model.Filter.SetSearch(text);
        Narrow();
        if (WantsNpcs() && !orbit.Model.NpcsListed)
            _nextRefresh = _timing.RealTime + SearchPause;
    }

    private void OnSearchKey(GUIBoundKeyEventArgs args)
    {
        if (args.Function == EngineKeyFunctions.TextReleaseFocus)
        {
            args.Handle();
            Close();
        }
        else if (args.Function == EngineKeyFunctions.TextHistoryPrev)
        {
            args.Handle();
            MovePicked(-1);
        }
        else if (args.Function == EngineKeyFunctions.TextHistoryNext)
        {
            args.Handle();
            MovePicked(1);
        }
    }

    /// <summary>Enter goes to the row the arrow keys are on, else to what the search most likely means.</summary>
    private void OnSearchEntered()
    {
        if (_orbit is not { } orbit)
            return;

        // With nothing in this tab, what the other one has is what was meant.
        var model = orbit.Model;
        var target = (TableShown ? _table.Picked : _list.Picked) ?? (model.Filter.Searching ? model.BestMatch(model.Build(), TableShown) : null);
        if (target == null && model.Filter.Searching)
        {
            // Next and Previous go on from there, so the menu goes there too.
            target = model.BestMatch(model.Build(Other(model.Tab)));
            if (target != null)
                SetTab(Other(model.Tab));
        }

        // One that is over is only there to be looked at, as with a click.
        if (target is not { } found || model.IsOver(found))
            return;

        model.TourGroup = TableShown ? null : _list.PickedGroup;
        orbit.Hold(found);
        orbit.Visit(found.Entity);
    }

    private void Refresh()
    {
        _orbit?.Measure();
        _settle = true;
        RequestTargets();
    }

    private void BuildContents()
    {
        var orbit = _entMan.System<GhostOrbitSystem>();
        var look = new GhostOrbitLook(_entMan);
        var search = _look == null ? string.Empty : _search.Text;
        var table = _look == null ? null : _table;
        _look = look;
        _madeFor = orbit;
        _folded = false;
        if (!PoppedOut)
            SetHeight = _dockHeight;
        _foldAllShown = null;
        _groupings.Clear();
        _drops.Clear();
        _tabs.Clear();
        RemoveAllChildren();

        var stack = GhostOrbitLook.Down(3);
        AddChild(stack);

        _bar = new GhostOrbitBar(look, orbit) { Margin = new Thickness(6, 0), Visible = false };
        _bar.Folded += () => Fold(!_folded);

        var casing = new PanelContainer { PanelOverride = look.Casing, VerticalExpand = true };
        _casing = casing;
        stack.AddChild(casing);
        stack.AddChild(_bar);
        AddChild(new GhostOrbitClamps(look, casing, _bar));

        var column = GhostOrbitLook.Down();
        casing.AddChild(column);
        BuildPlate(look, column);
        BuildTools(look, column);
        BuildTabs(look, column);

        var readout = new PanelContainer { PanelOverride = look.Readout, VerticalExpand = true, Margin = new Thickness(2, 0) };
        column.AddChild(readout);
        var inside = GhostOrbitLook.Down();
        readout.AddChild(inside);
        BuildFilters(look, inside);
        _list = new GhostOrbitList(look, orbit);
        _list.Chosen += target => orbit.Visit(target);
        _list.NpcsWanted += RequestTargets;
        inside.AddChild(_list);
        _table = new GhostOrbitTable(look, orbit) { Visible = TableShown };
        if (table != null)
            _table.SortLike(table);
        _table.Chosen += target =>
        {
            orbit.Hold(null);
            orbit.Model.TourGroup = null;
            orbit.Orbit(target);
        };
        _list.Visible = !TableShown;
        inside.AddChild(_table);

        _search.Text = search;
        orbit.Model.Filter.SetSearch(search);
        _rowWidth = MeasureRow();
    }

    /// <summary>How wide the dock has to be for the wider of its two rows of buttons, with room for the button that clears the filters.</summary>
    private float MeasureRow()
    {
        var group = 0f;
        foreach (var control in GroupRow)
        {
            control.Measure(new Vector2(float.PositiveInfinity, float.PositiveInfinity));
            group += control.DesiredSize.X + GhostOrbitLook.KeyGap;
        }

        // The drop-downs are all as wide as each other.
        _clear.Measure(new Vector2(float.PositiveInfinity, float.PositiveInfinity));
        var filters = _clear.DesiredSize.X + _drops.Count * (_drops.Values.Max(drop => drop.MeasureTitle()) + GhostOrbitLook.KeyGap);
        return RowEdges + MathF.Max(group, filters);
    }

    /// <summary>The tabs stand on the readout, and the one in use is part of it.</summary>
    private void BuildTabs(GhostOrbitLook look, BoxContainer column)
    {
        var row = GhostOrbitLook.Across(3);
        row.Margin = new Thickness(2, 0);
        column.AddChild(row);
        foreach (var (tab, icon) in new[] { (GhostMenuTab.People, "users"), (GhostMenuTab.Places, "map-location-dot") })
        {
            var key = new GhostOrbitTabButton(look, icon) { ToolTip = Loc.GetString($"wg-ghost-orbit-tab-{tab.ToString().ToLowerInvariant()}-tooltip") };
            key.OnPressed += _ => SetTab(tab);
            _tabs[tab] = key;
            row.AddChild(key);
        }

        _foldAll = look.IconKey("angles-up", Loc.GetString("wg-ghost-orbit-fold-all-tooltip"), () =>
        {
            _list.FoldAll();
            _dirty = true;
        });
        row.AddChild(_foldAll);
    }

    private void BuildPlate(GhostOrbitLook look, BoxContainer column)
    {
        var plate = new PanelContainer { PanelOverride = look.Plate };
        column.AddChild(plate);
        var row = GhostOrbitLook.Across(2);
        _plate = row;
        plate.AddChild(row);

        var title = look.Fitted(look.Skin.Accent, look.Title);
        title.Text = Loc.GetString("wg-ghost-orbit-title");
        row.AddChild(title);
        _alive = look.Text(look.Skin.TextMuted, look.Mono);
        _alive.Margin = new Thickness(0, 0, 4, 0);
        row.AddChild(_alive);

        row.AddChild(look.IconKey("eye", Loc.GetString("wg-ghost-orbit-most-watched-tooltip"), () => OnGhostnadoClicked?.Invoke()));
        row.AddChild(look.IconKey("rotate", Loc.GetString("wg-ghost-orbit-refresh-tooltip"), Refresh));
        _wideKey = look.IconKey("table", Loc.GetString("wg-ghost-orbit-wide-tooltip"), () => SetWide(!_wide));
        row.AddChild(_wideKey);
        _keepOpen = look.IconKey("thumbtack", Loc.GetString("wg-ghost-orbit-keep-open-tooltip"), ToggleKeepOpen);
        row.AddChild(_keepOpen);
        row.AddChild(look.IconKey("gear", Loc.GetString("wg-ghost-orbit-settings-tooltip"), ToggleSettings));

        _popout = new WolfgatePopoutButton { Margin = new Thickness(4, 0, 0, 0), SetSize = new Vector2(WGWindowHeaderButtons.ButtonSize, WGWindowHeaderButtons.ButtonSize) };
        _popout.OnPressed += _ => UserInterfaceManager.GetUIController<WindowPopoutUIController>().Toggle(this);
        row.AddChild(_popout);

        var close = new TextureButton { VerticalAlignment = VAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
        close.AddStyleClass(DefaultWindow.StyleClassWindowCloseButton);
        close.OnPressed += _ => Close();
        row.AddChild(close);

        // The logo's washed-out spectrum under the retro plate, one clean line under the futurist one.
        if (look.Worn)
            column.AddChild(new WGBrandBars { Rule = true, Alpha = 0.7f, SetHeight = 2, HorizontalExpand = true });
        else
            column.AddChild(new PanelContainer { PanelOverride = new Robust.Client.Graphics.StyleBoxFlat(look.Skin.AccentDim), SetHeight = 1 });
    }

    /// <summary>Opens the settings with what they are now, or puts them away.</summary>
    private void ToggleSettings()
    {
        if (_settings.ChildCount > 0 || _look is not { } look)
        {
            _settings.RemoveAllChildren();
            return;
        }

        _settings.AddChild(new GhostOrbitSettings(look, _cfg, () =>
        {
            _cfg.SetCVar(WGGhostMenuCVars.DockX, -1f);
            _cfg.SetCVar(WGGhostMenuCVars.DockY, -1f);
            _cfg.SaveToFile();
            _pulledWidth = null;
            _pulledHeight = null;
            Place();
        }, _orbit?.Model.Admin == true, new WGGhostHideList(look, _entMan.System<WGGhostHideSystem>())));
    }

    private void ToggleKeepOpen()
    {
        _cfg.SetCVar(WGGhostMenuCVars.KeepOpen, !_cfg.GetCVar(WGGhostMenuCVars.KeepOpen));
        _cfg.SaveToFile();
    }

    private void ShowKeepOpen(GhostOrbitLook look)
    {
        _keepOpen.StyleBoxOverride = _cfg.GetCVar(WGGhostMenuCVars.KeepOpen) ? look.KeyOn : look.KeyOff;
    }

    private void BuildTools(GhostOrbitLook look, BoxContainer column)
    {
        var tools = GhostOrbitLook.Down(5);
        tools.Margin = new Thickness(6);
        column.AddChild(tools);

        _search = new LineEdit { HorizontalExpand = true };
        _search.OnTextChanged += args => OnSearch(args.Text);
        _search.OnTextEntered += _ => OnSearchEntered();
        _search.OnKeyBindDown += OnSearchKey;
        var line = GhostOrbitLook.Across(2);
        tools.AddChild(line);
        line.AddChild(_search);
        _watchKey = look.IconKey("binoculars", Loc.GetString("wg-ghost-orbit-watch-tooltip"), ToggleObserver);
        line.AddChild(_watchKey);
        _pingKey = look.IconKey("bullhorn", Loc.GetString("wg-ghost-orbit-ping-here-tooltip"), () => _orbit?.Observer.Ping(null));
        line.AddChild(_pingKey);

        var observing = GhostOrbitLook.Across();
        _observing = observing;
        observing.Visible = false;
        tools.AddChild(observing);
        _observed = look.Fitted(look.Skin.NewEra, tip: true);
        observing.AddChild(_observed);
        observing.AddChild(look.Key(Loc.GetString("wg-ghost-orbit-watch-stop"), () => _orbit?.Observer.Stop(), Loc.GetString("wg-ghost-orbit-watch-stop-tooltip")));

        _settings = GhostOrbitLook.Down();
        tools.AddChild(_settings);
    }

    private void ToggleObserver()
    {
        if (_orbit is not { } orbit)
            return;

        if (orbit.Observer.Active)
            orbit.Observer.Stop();
        else
            orbit.Observer.Start();
    }

    /// <summary>The Group By row and the drop-downs, under the tabs and part of the one in use.</summary>
    private void BuildFilters(GhostOrbitLook look, BoxContainer column)
    {
        var tools = GhostOrbitLook.Down(5);
        tools.Margin = new Thickness(6);
        column.AddChild(tools);
        var keys = GhostOrbitLook.Wrap();
        _groupRow = keys;
        tools.AddChild(keys);
        _groupBy = look.Text(look.Skin.TextMuted, look.KeyFont);
        _groupBy.Text = Loc.GetString("wg-ghost-orbit-by");
        _groupBy.VerticalAlignment = VAlignment.Center;
        keys.AddChild(_groupBy);
        foreach (var grouping in new[] { GhostMenuGrouping.Hull, GhostMenuGrouping.Faction, GhostMenuGrouping.Status, GhostMenuGrouping.Company })
        {
            var key = look.Key(Loc.GetString($"wg-ghost-orbit-by-{grouping.ToString().ToLowerInvariant()}"), () => SetGrouping(grouping),
                Loc.GetString($"wg-ghost-orbit-by-{grouping.ToString().ToLowerInvariant()}-tooltip"), toggle: true);
            _groupings[grouping] = key;
            keys.AddChild(key);
        }

        var row = GhostOrbitLook.Across(GhostOrbitLook.KeyGap);
        tools.AddChild(row);
        foreach (var kind in Enum.GetValues<GhostOrbitFilterKind>())
        {
            var name = $"wg-ghost-orbit-filter-{kind.ToString().ToLowerInvariant()}";
            var drop = new GhostOrbitDropDown(look, Loc.GetString(name), Loc.GetString($"{name}-tooltip"));
            drop.Opening += () =>
            {
                if (_orbit is { } orbit)
                    drop.Show(orbit.Model.Options(kind));
            };
            drop.Ticked += key =>
            {
                _orbit?.Model.Filter.Toggle(kind, key);
                Narrow();
            };
            _drops[kind] = drop;
            row.AddChild(drop);
        }

        _clear = look.IconKey("xmark", Loc.GetString("wg-ghost-orbit-filters-clear-tooltip"), () =>
        {
            _orbit?.Model.Filter.Clear();
            Narrow();
        });
        row.AddChild(_clear);
    }
}
