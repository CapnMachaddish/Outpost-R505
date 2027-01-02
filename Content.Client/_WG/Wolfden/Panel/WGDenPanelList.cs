using System.Linq;
using Content.Client._WG.PlayerPanel;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Wolfden.Panel;

/// <summary>One line of a list: a zone or a player.</summary>
/// <param name="Jump">Whether the row has a button that leads there.</param>
public sealed record WGDenListEntry(Guid Id, string Icon, string IconColor, string Title, string State, string StateColor, string Under, bool Jump, string ToolTip);

/// <summary>
/// A list with a search, and room for what narrows it. A row is made once and then only changed. While the pointer is over
/// the list, rows only move when one comes or goes, so nothing is put under a press.
/// </summary>
public sealed class WGDenPanelList : PanelContainer
{
    public const float ListWidth = 340;

    private readonly Dictionary<Guid, Row> _rows = new();
    private readonly WGPanelSearch _search = new();
    private readonly BoxContainer _list = WGPlayerPanelParts.Stack(0);
    private readonly ScrollContainer _scroll = new() { HScrollEnabled = false, VerticalExpand = true, HorizontalExpand = true };
    private readonly Label _none;
    private readonly Label _count = WGPlayerPanelParts.Label(string.Empty, WGPanelStyle.Small);
    private Guid? _picked;

    /// <summary>Raised when something else is searched for.</summary>
    public event Action? OnSearch;
    public event Action<Guid>? OnPicked;
    public event Action<Guid>? OnJump;

    public string Search => _search.Text.Trim();

    /// <summary>The rows shown, in order, for tests.</summary>
    public IEnumerable<Guid> Shown => _list.Children.OfType<Row>().Select(row => row.Entry.Id);

    public WGDenPanelList(string hint, string none, params Control[] controls)
    {
        AddStyleClass(WGPanelStyle.Well);
        SetWidth = ListWidth;
        _search.PlaceHolder = Loc.GetString(hint);
        _search.HorizontalExpand = true;
        _search.SetHeight = WGPlayerPanelSizes.Button;
        _search.OnTextChanged += _ => OnSearch?.Invoke();
        _none = WGPlayerPanelParts.Label(Loc.GetString(none), WGPanelStyle.Muted);
        _none.Margin = new Thickness(8, 12);

        var top = WGPlayerPanelParts.Stack(6);
        top.Margin = new Thickness(8);
        top.AddChild(_search);
        foreach (var control in controls)
        {
            top.AddChild(control);
        }

        var band = new PanelContainer { StyleClasses = { WGPanelStyle.Band } };
        band.AddChild(top);
        var rows = WGPlayerPanelParts.Stack(0);
        rows.AddChild(_none);
        rows.AddChild(_list);
        _scroll.AddChild(rows);
        _count.Margin = new Thickness(8, 4);
        var box = WGPlayerPanelParts.Stack(0);
        box.AddChild(band);
        box.AddChild(_scroll);
        box.AddChild(_count);
        AddChild(box);
    }

    /// <summary>Shows these rows in this order.</summary>
    /// <param name="total">How many there are with those that are left out.</param>
    /// <param name="asked">Whether the viewer has asked for another order or other rows just now.</param>
    public void Show(List<WGDenListEntry> entries, int total, bool asked)
    {
        var listed = entries.Select(entry => entry.Id).ToHashSet();
        var moves = asked || !_scroll.GlobalRect.Contains(UserInterfaceManager.MousePositionScaled.Position);
        foreach (var gone in _rows.Keys.Where(id => !listed.Contains(id)).ToList())
        {
            _rows.Remove(gone);
            moves = true;
        }

        foreach (var entry in entries)
        {
            if (!_rows.TryGetValue(entry.Id, out var row))
            {
                _rows[entry.Id] = row = new Row(entry, id => OnPicked?.Invoke(id), id => OnJump?.Invoke(id));
                row.SetPicked(entry.Id == _picked);
                moves = true;
            }

            row.Set(entry);
        }

        var wanted = entries.ConvertAll(entry => _rows[entry.Id]);
        if (moves && !_list.Children.SequenceEqual(wanted))
        {
            _list.RemoveAllChildren();
            wanted.ForEach(row => _list.AddChild(row));
        }

        _none.Visible = entries.Count == 0;
        _count.Text = Loc.GetString("wg-den-panel-count", ("shown", entries.Count), ("total", total));
    }

    /// <summary>Marks the row that is open.</summary>
    public void Pick(Guid? id)
    {
        if (_picked is { } old && _rows.TryGetValue(old, out var before))
            before.SetPicked(false);

        _picked = id;
        if (id is { } now && _rows.TryGetValue(now, out var row))
            row.SetPicked(true);
    }

    private sealed class Row : ContainerButton
    {
        private readonly WGPanelIcon _icon = new(null);
        private readonly Label _title = WGPlayerPanelParts.Label(string.Empty, WGPanelStyle.Text);
        private readonly Label _state = WGPlayerPanelParts.Label(string.Empty, WGPanelStyle.Tiny);
        private readonly Label _under = WGPlayerPanelParts.Label(string.Empty, WGPanelStyle.Small);
        private readonly WGPanelKey _jump;

        public WGDenListEntry Entry;

        public Row(WGDenListEntry entry, Action<Guid> picked, Action<Guid> jumped)
        {
            Entry = entry;
            HorizontalExpand = true;
            SetHeight = WGPlayerPanelSizes.ListRow;
            AddStyleClass(WGPanelStyle.Row);
            _title.ClipText = true;
            _title.HorizontalExpand = true;
            _under.ClipText = true;
            _under.HorizontalExpand = true;
            _jump = new WGPanelKey("location-arrow", Loc.GetString("wg-den-panel-jump-tooltip"), () => jumped(Entry.Id)) { MouseFilter = MouseFilterMode.Stop };

            var top = WGPlayerPanelParts.Side(4, _title, _state);
            top.HorizontalExpand = true;
            var lines = WGPlayerPanelParts.Stack(0);
            lines.VerticalAlignment = VAlignment.Center;
            lines.AddChild(top);
            lines.AddChild(_under);
            var line = WGPlayerPanelParts.Side(6, _icon, lines, _jump);
            line.HorizontalExpand = true;
            line.Margin = new Thickness(8, 0);
            AddChild(line);
            OnPressed += _ => picked(Entry.Id);
            Set(entry);
        }

        public void Set(WGDenListEntry entry)
        {
            Entry = entry;
            _icon.Set(entry.Icon, entry.IconColor);
            _title.Text = entry.Title;
            _state.Text = entry.State;
            WGPanelStyle.Recolor(_state, entry.StateColor);
            _under.Text = entry.Under;
            _jump.Visible = entry.Jump;
            ToolTip = entry.ToolTip;
        }

        public void SetPicked(bool picked)
        {
            if (picked && !HasStyleClass(WGPanelStyle.RowPicked))
                AddStyleClass(WGPanelStyle.RowPicked);
            else if (!picked)
                RemoveStyleClass(WGPanelStyle.RowPicked);
        }
    }
}
