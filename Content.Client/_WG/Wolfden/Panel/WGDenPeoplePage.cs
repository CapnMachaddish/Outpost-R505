using System.Linq;
using Content.Client._WG.PlayerPanel;
using Content.Shared._WG.Wolfden.Panel;
using Robust.Client.Console;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Wolfden.Panel;

/// <summary>Who is on, where they are and where they live, and taking them somewhere else.</summary>
public sealed partial class WGDenPeoplePage : BoxContainer
{
    [Dependency] private IClientConsoleHost _console = default!;

    private readonly WGDenPanelDesk _desk;
    private readonly Dictionary<Guid, WGDenPersonRow> _people = new();
    private readonly Label _none = WGPlayerPanelParts.Label(Loc.GetString("wg-den-panel-pick-person"), WGPanelStyle.Muted);
    private readonly Label _name = WGPlayerPanelParts.Label(string.Empty, WGPanelStyle.Name);
    private readonly Label _summary = WGPlayerPanelParts.Label(string.Empty, WGPanelStyle.Muted);
    private readonly WGPanelLines _lines = WGDenPanelDesk.Lines();
    private readonly WGDenPlayerPicker _host = new(260);
    private readonly BoxContainer _open = WGPlayerPanelParts.Stack(4);
    private readonly Button _zone;
    private readonly Button _home;
    private readonly Button _shared;
    private Guid? _picked;

    public readonly WGDenPanelList List;

    public WGDenPeoplePage(WGDenPanelDesk desk)
    {
        IoCManager.InjectDependencies(this);
        _desk = desk;
        Orientation = LayoutOrientation.Horizontal;
        SeparationOverride = 8;
        VerticalExpand = true;
        List = new WGDenPanelList("wg-den-panel-search-people", "wg-den-panel-no-people");
        List.OnSearch += () => ShowList(true);
        List.OnPicked += Pick;
        _host.OnPicked += desk.Regate;

        _name.ClipText = true;
        _name.HorizontalExpand = true;
        _summary.ClipText = true;
        var head = WGPlayerPanelParts.Side(6, _name, WGDenPanelDesk.Plain("wg-den-panel-player-panel", "id-badge", () =>
        {
            if (Person is { } person)
                _console.ExecuteCommand($"playerpanel {person.User}");
        }));
        head.HorizontalExpand = true;

        var where = WGDenPanelDesk.Block("wg-den-panel-person-where",
            _zone = WGDenPanelDesk.Plain("wg-den-panel-open-zone", "eye", () => Open(Person?.Zone)),
            _home = WGDenPanelDesk.Plain("wg-den-panel-open-home", "house", () => Open(Person?.Home)),
            _shared = WGDenPanelDesk.Plain("wg-den-panel-open-shared", "house-user", () => Open(Person?.Shared)));
        where.AddChild(_lines);

        string? NoBody() => Person?.Body == WGDenBodyState.Body ? null : Loc.GetString("wg-den-panel-no-body");
        var take = WGDenPanelDesk.Block("wg-den-panel-take");
        take.AddChild(WGDenPanelDesk.Note("wg-den-panel-take-help"));
        take.AddChild(WGDenPanelDesk.Row(
            desk.Button("wg-den-board-to-hub", "gem", WGDenPanelAction.ToHub, () => Wish(WGDenPanelAction.ToHub), toolTip: "wg-den-board-to-hub-help", blocked: NoBody),
            desk.Button("wg-den-panel-to-home", "house", WGDenPanelAction.ToHome, () => Wish(WGDenPanelAction.ToHome), toolTip: "wg-den-board-to-home-help",
                blocked: () => NoBody() ?? (Person?.Head == null ? Loc.GetString("wg-den-panel-no-home") : null))));
        take.AddChild(WGDenPanelDesk.Row(_host, desk.Button("wg-den-panel-to-player", "users", WGDenPanelAction.ToPlayer, () =>
        {
            if (Wish(WGDenPanelAction.ToPlayer) is not { } wish)
                return null;

            wish.Text = _host.Picked;
            return wish;
        }, toolTip: "wg-den-board-to-player-help", blocked: () => NoBody() ?? (_host.Picked.Length == 0 || _host.Picked == Person?.Username ? Loc.GetString("wg-den-panel-pick-first") : null))));

        var home = WGDenPanelDesk.Block("wg-den-panel-make-home", desk.Button("wg-den-panel-make-home", "house", WGDenPanelAction.MakeHome, () => Wish(WGDenPanelAction.MakeHome),
            blocked: () => Person?.Home != null ? Loc.GetString("wg-den-panel-has-home") : null));
        home.AddChild(WGDenPanelDesk.Note("wg-den-panel-make-home-help"));

        var body = WGPlayerPanelParts.Stack(WGPlayerPanelSizes.BlockGap);
        body.Margin = new Thickness(WGPlayerPanelSizes.PagePadding, 8);
        body.AddChild(where);
        body.AddChild(take);
        body.AddChild(home);
        var scroll = new ScrollContainer { HScrollEnabled = false, VerticalExpand = true, HorizontalExpand = true };
        scroll.AddChild(body);
        _open.VerticalExpand = true;
        _open.Visible = false;
        _open.AddChild(head);
        _open.AddChild(_summary);
        _open.AddChild(scroll);
        _none.HorizontalExpand = true;
        _none.HorizontalAlignment = HAlignment.Center;
        AddChild(List);
        AddChild(_open);
        AddChild(_none);
    }

    /// <summary>Who is open, as the server sent them last.</summary>
    public WGDenPersonRow? Person => _picked is { } id ? _people.GetValueOrDefault(id) : null;

    private WGDenPanelWish? Wish(WGDenPanelAction action) => Person is { } person ? new WGDenPanelWish(action) { Who = person.User.UserId } : null;

    private void Open(WGDenZoneLink? zone)
    {
        if (zone is { } there)
            _desk.ShowZone(there.Id);
    }

    public void Pick(Guid user)
    {
        if (_picked != user)
        {
            WGDenPanelDesk.Disarm(_open);
            _host.Clear();
        }

        _picked = user;
        List.Pick(user);
        ShowPerson();
        _desk.Regate();
    }

    public void Take(WGDenPanelPeopleMessage people)
    {
        if (people.Full)
            _people.Clear();
        foreach (var gone in people.Gone)
        {
            _people.Remove(gone.UserId);
        }

        foreach (var row in people.Rows)
        {
            _people[row.User.UserId] = row;
        }

        ShowList(false);
        ShowPerson();
    }

    private void ShowList(bool asked)
    {
        var search = List.Search;
        var shown = _people.Values.Where(row => search.Length == 0
                                                || row.Username.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                                                || row.Character.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                                                || row.Zone?.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase) == true)
            .OrderBy(row => row.Username, StringComparer.OrdinalIgnoreCase)
            .Select(Entry).ToList();
        List.Show(shown, _people.Count, asked);
    }

    private static WGDenListEntry Entry(WGDenPersonRow row)
    {
        var (icon, state) = row.Body switch
        {
            WGDenBodyState.Ghost => ("ghost", Loc.GetString("wg-den-panel-body-ghost")),
            WGDenBodyState.None => ("clock", Loc.GetString("wg-den-panel-body-none")),
            _ => ("user", string.Empty),
        };
        return new WGDenListEntry(row.User.UserId, icon, WGPanelStyle.Muted, row.Character.Length > 0 ? row.Character : row.Username, state, WGPanelStyle.Muted,
            Loc.GetString("wg-den-panel-row-person", ("player", row.Username), ("zone", NameOf(row.Zone, "wg-den-board-nowhere"))), false, row.Username);
    }

    private static string NameOf(WGDenZoneLink? zone, string none) => zone?.Name ?? Loc.GetString(none);

    private void ShowPerson()
    {
        var person = Person;
        _open.Visible = person != null;
        _none.Visible = person == null;
        _none.Text = Loc.GetString(_picked != null && person == null ? "wg-den-panel-player-gone" : "wg-den-panel-pick-person");
        if (person == null)
            return;

        _name.Text = person.Character.Length > 0 ? person.Character : person.Username;
        _summary.Text = person.Username;
        WGPlayerPanelParts.SetOff(_zone, person.Zone == null);
        WGPlayerPanelParts.SetOff(_home, person.Home == null);
        WGPlayerPanelParts.SetOff(_shared, person.Shared == null);
        var lines = new List<(string, string)>
        {
            (Loc.GetString("wg-den-board-where"), NameOf(person.Zone, "wg-den-board-nowhere")),
            (Loc.GetString("wg-den-panel-own-home"), NameOf(person.Home, "wg-den-panel-none")),
            (Loc.GetString("wg-den-panel-shared-home"), NameOf(person.Shared, "wg-den-panel-none")),
            (Loc.GetString("wg-den-board-heads"), NameOf(person.Head, "wg-den-board-no-home")),
            (Loc.GetString("wg-den-board-thinks"), person.Thinks.Length > 0 ? person.Thinks : Loc.GetString("wg-den-panel-none")),
        };
        _desk.Fill(_lines, lines);
    }
}
