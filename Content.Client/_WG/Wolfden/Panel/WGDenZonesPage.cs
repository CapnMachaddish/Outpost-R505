using System.Linq;
using Content.Client._WG.PlayerPanel;
using Content.Client._WG.Wolfden.Panel.Tabs;
using Content.Shared._WG.Wolfden.Panel;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Wolfden.Panel;

/// <summary>What the list of zones can be narrowed to.</summary>
public enum WGDenZoneFilter : byte
{
    All,
    Homes,
    Wild,
    Awake,
    Asleep,
    People,
    Faults,
}

public enum WGDenZoneSort : byte
{
    /// <summary>The hub, then homes, then wild zones, each by name.</summary>
    Kind,
    Name,
    Owner,
    People,
    Visited,
}

/// <summary>Every zone on the left, and the one that is open in tabs on the right.</summary>
public sealed class WGDenZonesPage : BoxContainer
{
    private readonly WGDenPanelDesk _desk;
    private readonly Dictionary<Guid, WGDenZoneRow> _zones = new();
    private readonly WGDenPicker _filter = WGDenPanelDesk.Picker(160);
    private readonly WGDenPicker _sort = WGDenPanelDesk.Picker(160);
    private readonly WGPanelIcon _icon = new(null);
    private readonly Label _name = WGPlayerPanelParts.Label(string.Empty, WGPanelStyle.Name);
    private readonly WGPanelChip _state = new();
    private readonly Label _summary = WGPlayerPanelParts.Label(string.Empty, WGPanelStyle.Muted);
    private readonly Label _none = WGPlayerPanelParts.Label(Loc.GetString("wg-den-panel-pick-zone"), WGPanelStyle.Muted);
    private readonly BoxContainer _open = WGPlayerPanelParts.Stack(4);
    private readonly List<WGDenZoneTab> _tabs;

    /// <summary>Lies over the last zone until the one that was picked is in, so that nothing is done to the wrong one.</summary>
    private readonly Control _cover = new() { MouseFilter = MouseFilterMode.Stop, Visible = false };
    private Guid? _picked;

    /// <summary>The zone that is open, as the server sent it last.</summary>
    public WGDenZoneDetail? Zone { get; private set; }

    public readonly WGDenPanelList List;
    public readonly TabContainer Tabs = new() { VerticalExpand = true, HorizontalExpand = true };
    public readonly WGDenLandTab Land;
    public readonly WGDenDangerTab Danger;

    public WGDenZonesPage(WGDenPanelDesk desk)
    {
        _desk = desk;
        Orientation = LayoutOrientation.Horizontal;
        SeparationOverride = 8;
        VerticalExpand = true;

        _filter.Fill(Enum.GetValues<WGDenZoneFilter>().Select(one => new WGDenChoice(one.ToString(), Loc.GetString($"wg-den-panel-filter-{one.ToString().ToLowerInvariant()}"))));
        _sort.Fill(Enum.GetValues<WGDenZoneSort>().Select(one => new WGDenChoice(one.ToString(), Loc.GetString($"wg-den-panel-sort-{one.ToString().ToLowerInvariant()}"))));
        _filter.OnPicked += () => ShowList(true);
        _sort.OnPicked += () => ShowList(true);
        List = new WGDenPanelList("wg-den-panel-search-zones", "wg-den-panel-no-zones", WGPlayerPanelParts.Side(4, _filter, _sort));
        List.OnSearch += () => ShowList(true);
        List.OnPicked += Pick;
        List.OnJump += Jump;

        Land = new WGDenLandTab(desk);
        Danger = new WGDenDangerTab(desk);
        _tabs = new List<WGDenZoneTab> { new WGDenOverviewTab(desk), new WGDenHomeTab(desk), Land, new WGDenStoneTab(desk), new WGDenEventsTab(desk), Danger };
        _tabs.ForEach(tab => Tabs.AddChild(tab));

        _name.ClipText = true;
        _name.HorizontalExpand = true;
        _summary.ClipText = true;
        var jump = desk.Button("wg-den-panel-jump", "location-arrow", WGDenPanelAction.Jump, () => new WGDenPanelWish(WGDenPanelAction.Jump) { Zone = Zone?.Id }, toolTip: "wg-den-panel-jump-tooltip",
            blocked: () => Zone?.State == WGDenZoneState.Awake ? null : Loc.GetString("wg-den-panel-not-awake"), hub: () => Zone?.Kind == WGDenZoneKind.Hub);
        var head = WGPlayerPanelParts.Side(6, _icon, _name, _state, jump);
        head.HorizontalExpand = true;
        _open.AddChild(head);
        _open.AddChild(_summary);
        _open.AddChild(Tabs);
        _open.VerticalExpand = true;
        _open.Visible = false;
        _none.HorizontalExpand = true;
        _none.HorizontalAlignment = HAlignment.Center;

        var right = new Control { HorizontalExpand = true, VerticalExpand = true };
        right.AddChild(_open);
        right.AddChild(_none);
        right.AddChild(_cover);
        AddChild(List);
        AddChild(right);
    }

    /// <summary>Opens a zone: marks it at once, and asks the server for the rest.</summary>
    public void Pick(Guid zone)
    {
        _picked = zone;
        List.Pick(zone);
        ShowWaiting();
        _desk.Send(new WGDenPanelSelectMessage(zone));
    }

    private void Jump(Guid zone) => _desk.Send(new WGDenPanelWish(WGDenPanelAction.Jump) { Zone = zone });

    public void Take(WGDenPanelZonesMessage zones)
    {
        if (zones.Full)
            _zones.Clear();
        foreach (var gone in zones.Gone)
        {
            _zones.Remove(gone);
        }

        foreach (var row in zones.Rows)
        {
            _zones[row.Id] = row;
        }

        ShowList(false);
    }

    public void Take(WGDenZoneDetail? zone)
    {
        // An answer about the zone before the one that was picked just now.
        if (zone != null && _picked is { } wanted && wanted != zone.Id && Zone != null && zone.Id == Zone.Id)
            return;

        Zone = zone;
        _picked = zone?.Id;
        List.Pick(_picked);
        ShowWaiting();
        _open.Visible = zone != null;
        _none.Visible = zone == null;
        if (zone == null)
            return;

        _icon.Set(WGDenPanelText.IconOf(zone.Kind, zone.Home?.Shared == true), WGPanelStyle.Accent);
        _name.Text = zone.Name;
        _state.Set(zone.State == WGDenZoneState.Awake ? "sun" : zone.State == WGDenZoneState.Asleep ? "moon" : "hourglass-half", WGDenPanelText.State(zone.State), WGDenPanelText.ColorOf(zone.State), WGDenPanelText.ColorOf(zone.State));
        _summary.Text = Loc.GetString("wg-den-panel-summary", ("kind", zone.KindName), ("people", WGDenPanelText.People(zone.Players, zone.People)), ("saved", WGDenPanelText.Ago(zone.SavedAt)));
        foreach (var tab in _tabs)
        {
            TabContainer.SetTabVisible(tab, tab.Fits(zone));
            tab.Update(zone);
        }

        // A home's tab means nothing for the next zone if that is a wild one.
        if (!TabContainer.GetTabVisible(Tabs.GetChild(Tabs.CurrentTab)))
            Tabs.CurrentTab = 0;
    }

    private void ShowWaiting()
    {
        _cover.Visible = Zone != null && _picked != Zone.Id;
        _open.Modulate = _cover.Visible ? Color.White.WithAlpha(0.35f) : Color.White;
    }

    private void ShowList(bool asked)
    {
        Enum.TryParse<WGDenZoneFilter>(_filter.Picked, out var filter);
        Enum.TryParse<WGDenZoneSort>(_sort.Picked, out var sort);
        List.Show(Order(_zones.Values, filter, sort, List.Search).ConvertAll(Entry), _zones.Count, asked);
    }

    /// <summary>The zones that are shown, in their order.</summary>
    public static List<WGDenZoneRow> Order(IEnumerable<WGDenZoneRow> zones, WGDenZoneFilter filter, WGDenZoneSort sort, string search)
    {
        var shown = zones.Where(row => Fits(row, filter) && (search.Length == 0
                                                             || row.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                                                             || row.Owner.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                                                             || row.Id.ToString().StartsWith(search, StringComparison.OrdinalIgnoreCase)));
        var sorted = sort switch
        {
            WGDenZoneSort.Name => shown.OrderBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase),
            WGDenZoneSort.Owner => shown.OrderBy(row => row.Owner.Length == 0).ThenBy(row => row.Owner, StringComparer.CurrentCultureIgnoreCase),
            WGDenZoneSort.People => shown.OrderByDescending(row => row.Players).ThenByDescending(row => row.People),
            WGDenZoneSort.Visited => shown.OrderByDescending(row => row.Visited ?? DateTime.MinValue),
            _ => shown.OrderBy(row => row.Kind),
        };
        return sorted.ThenBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(row => row.Id).ToList();
    }

    private static bool Fits(WGDenZoneRow row, WGDenZoneFilter filter)
    {
        return filter switch
        {
            WGDenZoneFilter.Homes => row.Kind == WGDenZoneKind.Home,
            WGDenZoneFilter.Wild => row.Kind == WGDenZoneKind.Wild,
            WGDenZoneFilter.Awake => row.State != WGDenZoneState.Asleep,
            WGDenZoneFilter.Asleep => row.State == WGDenZoneState.Asleep,
            WGDenZoneFilter.People => row.Players > 0,
            WGDenZoneFilter.Faults => row.Fault,
            _ => true,
        };
    }

    private static WGDenListEntry Entry(WGDenZoneRow row)
    {
        var people = WGDenPanelText.People(row.Players, row.People);
        var under = row is { Shared: true, Owner.Length: > 0 } ? Loc.GetString("wg-den-panel-row-shared", ("owner", row.Owner), ("people", people)) : people;
        var toolTip = row.Visited is { } visited ? Loc.GetString("wg-den-panel-row-tooltip", ("name", row.Name), ("visited", WGDenPanelText.Ago(visited))) : row.Name;
        if (row.Fault)
            toolTip = $"{toolTip}\n{Loc.GetString("wg-den-panel-row-fault")}";

        return new WGDenListEntry(row.Id, row.Fault ? "triangle-exclamation" : WGDenPanelText.IconOf(row.Kind, row.Shared), row.Fault ? WGPanelStyle.Danger : row.Kind == WGDenZoneKind.Hub ? WGPanelStyle.Accent : WGPanelStyle.Muted,
            row.Name, WGDenPanelText.State(row.State), WGDenPanelText.ColorOf(row.State), under, row.State == WGDenZoneState.Awake, toolTip);
    }
}
