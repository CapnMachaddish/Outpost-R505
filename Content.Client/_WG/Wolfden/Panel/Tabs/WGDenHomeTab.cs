using System.Linq;
using Content.Client._WG.PlayerPanel;
using Content.Shared._WG.Wolfden.Homes;
using Content.Shared._WG.Wolfden.Panel;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Wolfden.Panel.Tabs;

/// <summary>Whose home a zone is, who lives there and who may come in. Staff change what the owner could.</summary>
public sealed class WGDenHomeTab : WGDenZoneTab
{
    private const int LongestName = 32;

    private readonly WGPanelLines _lines = WGDenPanelDesk.Lines();
    private readonly LineEdit _name = WGDenPanelDesk.Field("wg-den-homes-name", 260, LongestName);
    private readonly WGDenPicker _door = WGDenPanelDesk.Picker(180);
    private readonly Control _rename;
    private readonly BoxContainer _members = WGPlayerPanelParts.Stack(4);
    private readonly WGPanelBlock _live;
    private readonly Control _inviteRow;
    private readonly WGDenPlayerPicker _guest = new(260);
    private readonly WGDenPlayerPicker _heir = new(260);
    private WGDenDoor? _shownDoor;
    private string? _shownName;

    public WGDenHomeTab(WGDenPanelDesk desk) : base(desk, "wg-den-board-home")
    {
        _name.OnTextChanged += _ => Desk.Regate();
        _door.OnPicked += Desk.Regate;
        _guest.OnPicked += Desk.Regate;
        _heir.OnPicked += Desk.Regate;

        var home = WGDenPanelDesk.Block("wg-den-board-home");
        home.AddChild(_lines);
        home.AddChild(_rename = WGDenPanelDesk.Row(_name, Change("wg-den-homes-rename", "pen", () => new WGDenPanelWish(WGDenPanelAction.ForOwner) { Home = WGDenHomeAction.Rename, Text = _name.Text },
            () => _name.Text.Trim().Length == 0 || _name.Text.Trim() == Zone.Home?.Name ? Loc.GetString("wg-den-panel-type-name") : null)));
        home.AddChild(WGDenPanelDesk.Row(_door,
            Change("wg-den-panel-set-door", "door-open", () => new WGDenPanelWish(WGDenPanelAction.ForOwner) { Home = WGDenHomeAction.Door, Number = DoorPicked },
                () => Zone.Home is { } now && (int) now.Door == DoorPicked ? Loc.GetString("wg-den-panel-door-same") : null),
            Change("wg-den-homes-code-new", "key", () => new WGDenPanelWish(WGDenPanelAction.ForOwner) { Home = WGDenHomeAction.NewCode },
                () => Zone.Home?.Door == WGDenDoor.Code ? null : Loc.GetString("wg-den-panel-no-code"))));

        _live = WGDenPanelDesk.Block("wg-den-board-lives");
        _live.AddChild(_members);
        _inviteRow = WGDenPanelDesk.Row(_guest, Change("wg-den-homes-invite", "user-plus", () => new WGDenPanelWish(WGDenPanelAction.ForOwner) { Home = WGDenHomeAction.Invite, Text = _guest.Picked },
            () => Zone.Home?.Door == WGDenDoor.Closed ? Loc.GetString("wg-den-panel-door-closed") : _guest.Picked.Length == 0 ? Loc.GetString("wg-den-panel-pick-first") : null));
        _live.AddChild(_inviteRow);

        var give = WGDenPanelDesk.Block("wg-den-board-give");
        give.AddChild(WGDenPanelDesk.Note("wg-den-panel-give-help"));
        give.AddChild(WGDenPanelDesk.Row(_heir, desk.Button("wg-den-board-give", "hand-holding-heart", WGDenPanelAction.GiveAway, () =>
        {
            var wish = Wish(WGDenPanelAction.GiveAway);
            wish.Text = _heir.Picked;
            return wish;
        }, "wg-den-board-give-warning", blocked: () => _heir.Picked.Length == 0 ? Loc.GetString("wg-den-panel-pick-first") : null)));

        Body.AddChild(home);
        Body.AddChild(_live);
        Body.AddChild(give);
    }

    private int DoorPicked => int.TryParse(_door.Picked, out var door) ? door : 0;

    public override bool Fits(WGDenZoneDetail zone) => zone.Home != null;

    /// <summary>A button for what the owner could do as well.</summary>
    private Button Change(string text, string icon, Func<WGDenPanelWish> wish, Func<string?>? blocked = null, string? warning = null)
    {
        return Desk.Button(text, icon, WGDenPanelAction.ForOwner, () =>
        {
            var asked = wish();
            asked.Zone = Zone.Id;
            return asked;
        }, warning, blocked: blocked);
    }

    protected override void Cleared()
    {
        _shownDoor = null;
        _shownName = null;
        _guest.Clear();
        _heir.Clear();
    }

    protected override void Show(WGDenZoneDetail zone)
    {
        if (zone.Home is not { } home)
            return;

        var lines = new List<(string, string)>
        {
            (Loc.GetString("wg-den-board-owner"), home.OwnerName),
            (Loc.GetString("wg-den-panel-line-sort"), Loc.GetString(home.Shared ? "wg-den-panel-shared-home" : "wg-den-panel-own-home")),
            (Loc.GetString("wg-den-board-door"), Door(home.Door)),
        };
        if (home.Code.Length > 0)
            lines.Add((Loc.GetString("wg-den-panel-line-code"), home.Code));
        Desk.Fill(_lines, lines);

        // What is typed or picked stays until the home itself says something else.
        _rename.Visible = home.Shared;
        if (_shownName != home.Name)
            _name.Text = _shownName = home.Name;

        // Nobody else can live in a home of one's own, so there is nothing to ask for.
        _door.Fill(Enum.GetValues<WGDenDoor>().Where(door => home.Shared || door == home.Door || door is not (WGDenDoor.Code or WGDenDoor.Requests))
            .Select(door => new WGDenChoice(((int) door).ToString(), Door(door))));
        if (_shownDoor != home.Door)
        {
            _shownDoor = home.Door;
            _door.Pick(((int) home.Door).ToString());
        }

        _live.Count = (home.Members.Count + 1).ToString();
        ShowPeople(home);
    }

    private void ShowPeople(WGDenHomeDetail home)
    {
        if (!Desk.IsNew(_members, home.Members.Select(one => $"{one}").Append(home.OwnerName).Concat(home.Asked.Select(one => $"asked {one}")).Concat(home.Invited.Select(one => $"invited {one}"))))
            return;

        _members.RemoveAllChildren();
        _members.AddChild(WGDenPanelDesk.Entry(Loc.GetString("wg-den-panel-owner", ("name", home.OwnerName))));
        foreach (var member in home.Members)
        {
            var keeper = member.Rank == WGDenRank.Keeper;
            _members.AddChild(WGDenPanelDesk.Entry(Loc.GetString(keeper ? "wg-den-homes-keeper" : "wg-den-homes-member", ("name", member.Name)),
                Change(keeper ? "wg-den-homes-to-member" : "wg-den-homes-to-keeper", keeper ? "user" : "key",
                    () => For(member, WGDenHomeAction.Rank, (int) (keeper ? WGDenRank.Member : WGDenRank.Keeper))),
                Desk.Button("wg-den-homes-hand-over", "crown", WGDenPanelAction.GiveAway, () =>
                {
                    var wish = Wish(WGDenPanelAction.GiveAway);
                    wish.Text = member.Name;
                    return wish;
                }, "wg-den-board-give-warning"),
                Change("wg-den-homes-remove", "user-minus", () => For(member, WGDenHomeAction.Remove), warning: "wg-den-homes-remove-warning")));
        }

        foreach (var person in home.Asked)
        {
            _members.AddChild(WGDenPanelDesk.Entry(Loc.GetString("wg-den-homes-wants-in", ("name", person.Name)),
                Change("wg-den-homes-accept", "check", () => For(person, WGDenHomeAction.Accept)),
                Change("wg-den-homes-refuse", "xmark", () => For(person, WGDenHomeAction.Refuse))));
        }

        foreach (var person in home.Invited)
        {
            _members.AddChild(WGDenPanelDesk.Entry(Loc.GetString("wg-den-homes-invited", ("name", person.Name)),
                Change("wg-den-homes-take-back", "xmark", () => For(person, WGDenHomeAction.Remove), warning: "wg-den-panel-take-back-warning")));
        }
    }

    private static WGDenPanelWish For(WGDenPerson person, WGDenHomeAction what, int number = 0)
    {
        return new WGDenPanelWish(WGDenPanelAction.ForOwner) { Home = what, Who = person.User, Number = number };
    }

    private static string Door(WGDenDoor door) => Loc.GetString($"wg-den-door-{door.ToString().ToLowerInvariant()}");
}
