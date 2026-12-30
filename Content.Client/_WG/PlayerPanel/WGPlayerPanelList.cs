using System.Linq;
using System.Numerics;
using Content.Shared._WG.PlayerPanel;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Client._WG.PlayerPanel;

/// <summary>What the player list can be narrowed to, in the order of the buttons.</summary>
public enum WGPlayerPanelFilter : byte
{
    Ticket,
    Hurt,
    New,
    Antagonist,
    Disconnected,
}

/// <summary>
/// The Player Panel's list: pinned players and the last few on top, a search and filters. A row is made once and then
/// only changed, and rows only move when one is added, renamed or pinned, so the list stays where it was scrolled to.
/// </summary>
public sealed class WGPlayerPanelList : PanelContainer
{
    private readonly WGPlayerPanelClientSystem _memory;
    private readonly Dictionary<NetUserId, WGPlayerPanelListRow> _rows = new();
    private readonly Dictionary<WGPlayerPanelFilter, Button> _filters = new();
    private readonly WGPanelSearch _search = new();
    private readonly BoxContainer _list = WGPlayerPanelParts.Stack(0);
    private readonly ScrollContainer _scroll;
    private readonly WrapContainer _filterRow;
    private readonly Label _note = WGPlayerPanelParts.Label(Loc.GetString("wg-player-panel-loading"), WGPanelStyle.Muted);
    private readonly Label _restCount = WGPlayerPanelParts.Label(string.Empty, WGPanelStyle.Small);
    private readonly BoxContainer _pinnedCaption = Caption("wg-player-panel-list-pinned");
    private readonly BoxContainer _recentCaption = Caption("wg-player-panel-list-recent");
    private readonly BoxContainer _restCaption = Caption("wg-player-panel-list-players");

    /// <summary>
    /// The recent players the list was last put in order for. It follows the real ones when the panel opens and when
    /// the search changes, so a row doesn't jump away from under the pointer that picked it.
    /// </summary>
    private List<NetUserId> _recent;
    private NetUserId? _selected;
    private NetUserId? _lit;
    private NetUserId? _clicked;
    private NetUserId? _scrollTo;
    private WGPlayerPanelFilter? _filter;
    private bool _arrived;

    /// <summary>Raised when a player is picked.</summary>
    public event Action<NetUserId>? OnPicked;

    /// <summary>Raised with how many players are shown, of how many.</summary>
    public event Action<int, int>? OnCount;

    /// <summary>The players shown now, in order.</summary>
    public IEnumerable<NetUserId> Shown => ShownRows.Select(row => row.Row.User);

    /// <summary>The player the arrow keys stand on, for tests.</summary>
    public NetUserId? Lit => _lit;

    private IEnumerable<WGPlayerPanelListRow> ShownRows => _list.Children.OfType<WGPlayerPanelListRow>().Where(row => row.Visible);

    public WGPlayerPanelList(WGPlayerPanelClientSystem memory)
    {
        _memory = memory;
        _recent = memory.Recent.ToList();
        AddStyleClass(WGPanelStyle.Well);
        SetWidth = WGPlayerPanelSizes.ListWide;

        _search.PlaceHolder = Loc.GetString("wg-player-panel-list-search");
        _search.ToolTip = Loc.GetString("wg-player-panel-list-search-tooltip");
        _search.HorizontalExpand = true;
        _search.SetHeight = WGPlayerPanelSizes.Button;
        _search.OnTextChanged += _ => Searched();
        _search.OnTextEntered += _ => PickLit();
        _search.OnMove += MoveLit;

        _filterRow = new WrapContainer { SeparationOverride = 3, CrossSeparationOverride = 3, HorizontalExpand = true };
        foreach (var filter in Enum.GetValues<WGPlayerPanelFilter>())
        {
            var name = filter.ToString().ToLowerInvariant();
            var button = new Button
            {
                Text = Loc.GetString($"wg-player-panel-filter-{name}"),
                ToolTip = Loc.GetString($"wg-player-panel-filter-{name}-tooltip"),
                ToggleMode = true,
                SetHeight = WGPlayerPanelSizes.Filter,
                StyleClasses = { WGPanelStyle.Filter },
            };
            button.OnToggled += args => SetFilter(args.Pressed ? filter : null);
            _filters[filter] = button;
            _filterRow.AddChild(button);
        }

        var top = WGPlayerPanelParts.Stack(6);
        top.Margin = new Thickness(8);
        top.AddChild(_search);
        top.AddChild(_filterRow);
        var band = new PanelContainer { StyleClasses = { WGPanelStyle.Band } };
        band.AddChild(top);

        _note.HorizontalAlignment = HAlignment.Center;
        _note.Margin = new Thickness(0, 12);
        _restCaption.AddChild(_restCount);
        var rows = WGPlayerPanelParts.Stack(0);
        rows.AddChild(_note);
        rows.AddChild(_list);
        _scroll = new ScrollContainer { HScrollEnabled = false, VerticalExpand = true, HorizontalExpand = true };
        _scroll.AddChild(rows);

        var box = WGPlayerPanelParts.Stack(0);
        box.AddChild(band);
        box.AddChild(_scroll);
        AddChild(box);
    }

    private static BoxContainer Caption(string text)
    {
        var caption = WGPlayerPanelParts.Side(6, WGPlayerPanelParts.Label(Loc.GetString(text), WGPanelStyle.Small));
        caption.SetHeight = WGPlayerPanelSizes.ListCaption;
        caption.Margin = new Thickness(8, 0);
        return caption;
    }

    /// <summary>Puts the keyboard into the search.</summary>
    public void FocusSearch()
    {
        _search.GrabKeyboardFocus();
    }

    /// <summary>Moves the filters together, so the five stay on one line in the narrow list.</summary>
    public void SetNarrow(bool narrow)
    {
        _filterRow.SeparationOverride = narrow ? 1 : 3;
    }

    /// <summary>The highlighted player, who is the one open or about to be.</summary>
    public NetUserId? Selected => _selected;

    /// <summary>Whether what is typed goes into the search.</summary>
    public bool SearchFocused => _search.HasKeyboardFocus();

    /// <summary>Takes the whole list, or the rows that changed.</summary>
    public void Update(WGPlayerPanelRosterMessage message)
    {
        var moved = !_arrived;
        _arrived = true;
        if (message.Full)
        {
            var listed = message.Rows.Select(row => row.User).ToHashSet();
            foreach (var user in _rows.Keys.Where(user => !listed.Contains(user)).ToList())
            {
                moved |= _rows.Remove(user);
            }
        }

        foreach (var user in message.Gone)
        {
            moved |= _rows.Remove(user);
        }

        foreach (var row in message.Rows)
        {
            if (_rows.TryGetValue(row.User, out var known))
            {
                moved |= known.Title != WGPlayerPanelListRow.TitleOf(row);
                known.Set(row);
                continue;
            }

            var added = new WGPlayerPanelListRow(row);
            added.OnPressed += _ => Pick(added.Row.User);
            added.SetSelected(row.User == _selected);
            _rows[row.User] = added;
            moved = true;
        }

        if (moved)
            Arrange();
        else
            Narrow();
    }

    /// <summary>Marks the player the panel is open on. One opened from outside the list is scrolled to.</summary>
    public void Select(NetUserId user)
    {
        if (_selected == user)
        {
            _clicked = null;
            return;
        }

        if (_selected is { } old && _rows.TryGetValue(old, out var before))
            before.SetSelected(false);

        _selected = user;
        if (_rows.TryGetValue(user, out var row))
            row.SetSelected(true);

        if (_clicked != user)
            _scrollTo = user;

        _clicked = null;
    }

    /// <summary>Shows only players the filter fits; null shows all.</summary>
    public void SetFilter(WGPlayerPanelFilter? filter)
    {
        _filter = filter;
        foreach (var (kind, button) in _filters)
        {
            button.Pressed = kind == filter;
        }

        Narrow();
    }

    /// <summary>Searches as if it had been typed.</summary>
    public void Search(string text)
    {
        _search.Text = text;
        Searched();
    }

    private void Searched()
    {
        Light(null);
        _recent = _memory.Recent.ToList();
        Arrange();
    }

    /// <summary>Moves the highlight by a number of rows, as the arrow keys do.</summary>
    public void MoveLit(int by)
    {
        var shown = Shown.ToList();
        if (shown.Count == 0)
            return;

        var at = _lit is { } lit ? shown.IndexOf(lit) : -1;
        var next = at < 0 ? (by > 0 ? 0 : shown.Count - 1) : Math.Clamp(at + by, 0, shown.Count - 1);
        Light(shown[next]);
        _scrollTo = shown[next];
    }

    /// <summary>Opens the highlighted player, or the first one shown, as Enter does.</summary>
    public void PickLit()
    {
        var shown = Shown.ToList();
        if (shown.Count > 0)
            Pick(_lit is { } lit && shown.Contains(lit) ? lit : shown[0]);
    }

    private void Pick(NetUserId user)
    {
        _clicked = user;
        OnPicked?.Invoke(user);
    }

    private void Light(NetUserId? user)
    {
        if (_lit is { } old && _rows.TryGetValue(old, out var before))
            before.SetLit(false);

        _lit = user;
        if (user is { } now && _rows.TryGetValue(now, out var row))
            row.SetLit(true);
    }

    /// <summary>Puts the rows in order. They are only taken out and put back if the order changed.</summary>
    public void Arrange()
    {
        var pinned = _rows.Values.Where(row => _memory.IsPinned(row.Row.User)).OrderBy(row => row.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
        var recent = _recent.Where(user => !_memory.IsPinned(user) && _rows.ContainsKey(user)).Select(user => _rows[user]).ToList();
        var rest = _rows.Values.Where(row => !_memory.IsPinned(row.Row.User) && !_recent.Contains(row.Row.User))
            .OrderBy(row => row.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        var wanted = new List<Control> { _pinnedCaption };
        wanted.AddRange(pinned);
        wanted.Add(_recentCaption);
        wanted.AddRange(recent);
        wanted.Add(_restCaption);
        wanted.AddRange(rest);
        if (!_list.Children.SequenceEqual(wanted))
        {
            _list.RemoveAllChildren();
            foreach (var control in wanted)
            {
                _list.AddChild(control);
            }
        }

        Narrow();
    }

    private void Narrow()
    {
        var search = _search.Text.Trim();
        var shown = 0;
        var inGroup = 0;
        BoxContainer? caption = null;
        foreach (var child in _list.Children)
        {
            if (child is not WGPlayerPanelListRow row)
            {
                if (caption != null)
                    caption.Visible = inGroup > 0;

                caption = child as BoxContainer;
                inGroup = 0;
                continue;
            }

            row.Visible = Fits(row.Row, search);
            if (!row.Visible)
                continue;

            shown++;
            inGroup++;
        }

        if (caption != null)
            caption.Visible = inGroup > 0;

        // The last group is the rest.
        _restCount.Text = inGroup.ToString();
        _note.Text = Loc.GetString(_arrived ? "wg-player-panel-list-none" : "wg-player-panel-loading");
        _note.Visible = shown == 0;
        OnCount?.Invoke(shown, _rows.Count);
    }

    private bool Fits(WGPlayerPanelRow row, string search)
    {
        var fits = _filter switch
        {
            WGPlayerPanelFilter.Hurt => row.State is WGPlayerPanelState.Hurt or WGPlayerPanelState.Critical or WGPlayerPanelState.Dead,
            WGPlayerPanelFilter.New => row.Flags.HasFlag(WGPlayerPanelRowFlags.New),
            WGPlayerPanelFilter.Antagonist => row.Flags.HasFlag(WGPlayerPanelRowFlags.Antagonist),
            WGPlayerPanelFilter.Disconnected => row.Flags.HasFlag(WGPlayerPanelRowFlags.Disconnected),
            WGPlayerPanelFilter.Ticket => row.Flags.HasFlag(WGPlayerPanelRowFlags.Ticket),
            _ => true,
        };
        return fits && (search.Length == 0
                        || row.Character.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                        || row.Username.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                        || row.Job.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                        || row.Ship.Contains(search, StringComparison.CurrentCultureIgnoreCase));
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        // Once the rows have their places, which a new or moved one gets after this frame's messages.
        if (_scrollTo is not { } user || !_list.IsArrangeValid || !_rows.TryGetValue(user, out var row) || row.Parent == null || row.Height <= 0)
            return;

        _scrollTo = null;
        var value = _scroll.GetScrollValue(true).Y;
        var top = _list.Position.Y + row.Position.Y;
        var parent = _list.Parent;
        if (parent != null)
            top += parent.Position.Y + value;

        if (top < value)
            _scroll.SetScrollValue(new Vector2(0, top));
        else if (top + row.Height > value + _scroll.Height)
            _scroll.SetScrollValue(new Vector2(0, top + row.Height - _scroll.Height));
    }
}

/// <summary>
/// One player in the list: character, flags and state, then username and job, with the company's color on the edge.
/// </summary>
public sealed class WGPlayerPanelListRow : ContainerButton
{
    private static readonly (WGPlayerPanelRowFlags Flag, string Icon, string Color)[] Flags =
    {
        (WGPlayerPanelRowFlags.Ticket, "comment", WGPanelStyle.Caution),
        (WGPlayerPanelRowFlags.Handover, "note-sticky", WGPanelStyle.Accent),
        (WGPlayerPanelRowFlags.New, "seedling", WGPanelStyle.Good),
        (WGPlayerPanelRowFlags.Antagonist, "mask", WGPanelStyle.Danger),
    };

    private readonly PanelContainer _edge = new() { SetWidth = 3, StyleClasses = { WGPanelStyle.EdgeSoft } };
    private readonly Label _title = WGPlayerPanelParts.Label(string.Empty, WGPanelStyle.Text);
    private readonly Label _state = WGPlayerPanelParts.Label(string.Empty, WGPanelStyle.Tiny);
    private readonly Label _username = WGPlayerPanelParts.Label(string.Empty, WGPanelStyle.MonoSmall);
    private readonly Label _job = WGPlayerPanelParts.Label(string.Empty, WGPanelStyle.Small);
    private readonly Control _gap = new();
    private readonly Dictionary<WGPlayerPanelRowFlags, WGPanelIcon> _flags = new();

    public WGPlayerPanelRow Row { get; private set; }

    /// <summary>The name the row is sorted by.</summary>
    public string Title => TitleOf(Row);

    public WGPlayerPanelListRow(WGPlayerPanelRow row)
    {
        Row = row;
        HorizontalExpand = true;
        SetHeight = WGPlayerPanelSizes.ListRow;
        AddStyleClass(WGPanelStyle.Row);
        _title.ClipText = true;
        _title.HorizontalExpand = true;

        var top = WGPlayerPanelParts.Side(4, _title);
        foreach (var (flag, icon, color) in Flags)
        {
            var sign = new WGPanelIcon(icon, color, WGPlayerPanelSizes.Flag, WGPlayerPanelSizes.SmallIcon)
            {
                ToolTip = Loc.GetString($"wg-player-panel-flag-{flag.ToString().ToLowerInvariant()}"),
                MouseFilter = MouseFilterMode.Pass,
                Visible = false,
            };
            _flags[flag] = sign;
            top.AddChild(sign);
        }

        top.AddChild(_state);
        // The job gives way first, down to half the row, then the username.
        var bottom = new WGPanelSqueezeRow { Separation = 6, HorizontalExpand = true };
        bottom.AddChild(_username);
        bottom.AddChild(_gap);
        bottom.AddChild(_job);
        bottom.Fill(_gap);
        bottom.Shrink(_job, 0.45f);
        bottom.Shrink(_username);

        var lines = WGPlayerPanelParts.Stack(0);
        lines.Margin = new Thickness(8, 0);
        lines.VerticalAlignment = VAlignment.Center;
        lines.AddChild(top);
        lines.AddChild(bottom);
        var box = WGPlayerPanelParts.Side(0, _edge, lines);
        box.HorizontalExpand = true;
        AddChild(box);
        Set(row);
    }

    /// <summary>The character's name, or the username of somebody without one.</summary>
    public static string TitleOf(WGPlayerPanelRow row)
    {
        return row.Character.Length > 0 ? row.Character : row.Username;
    }

    public void Set(WGPlayerPanelRow row)
    {
        Row = row;
        _title.Text = TitleOf(row);
        _username.Text = row.Username;
        _job.Text = row.Job;
        // The company's own color, which no skin has.
        _edge.PanelOverride = row.CompanyColor is { } color ? new StyleBoxFlat(color) : null;
        foreach (var (flag, sign) in _flags)
        {
            sign.Visible = row.Flags.HasFlag(flag);
        }

        var left = row.Flags.HasFlag(WGPlayerPanelRowFlags.Disconnected);
        _state.Text = left ? Loc.GetString("wg-player-panel-state-left")
            : row.State == WGPlayerPanelState.Alive ? string.Empty
            : Loc.GetString($"wg-player-panel-state-{row.State.ToString().ToLowerInvariant()}");
        _state.Visible = _state.Text.Length > 0;
        WGPanelStyle.Recolor(_state, left ? WGPanelStyle.Muted : WGPanelStyle.ColorOf(row.State));
        ToolTip = Details(row);
    }

    public void SetSelected(bool selected)
    {
        SetClass(WGPanelStyle.RowPicked, selected);
    }

    /// <summary>The look of the row the arrow keys stand on.</summary>
    public void SetLit(bool lit)
    {
        SetClass(WGPanelStyle.RowLit, lit);
    }

    private void SetClass(string name, bool on)
    {
        if (on && !HasStyleClass(name))
            AddStyleClass(name);
        else if (!on)
            RemoveStyleClass(name);
    }

    /// <summary>The whole names, and what the row has no room for.</summary>
    private static string Details(WGPlayerPanelRow row)
    {
        var lines = new List<string> { row.Character.Length > 0 ? $"{row.Character} ({row.Username})" : row.Username };
        if (row.Job.Length > 0)
            lines.Add(row.Job);

        if (row.Company.Length > 0)
            lines.Add(row.Company);

        if (row.Ship.Length > 0)
            lines.Add(Loc.GetString("wg-player-panel-list-aboard", ("ship", row.Ship)));

        foreach (var flag in Enum.GetValues<WGPlayerPanelRowFlags>())
        {
            if (flag != WGPlayerPanelRowFlags.None && row.Flags.HasFlag(flag))
                lines.Add(Loc.GetString($"wg-player-panel-flag-{flag.ToString().ToLowerInvariant()}"));
        }

        return string.Join("\n", lines);
    }
}
