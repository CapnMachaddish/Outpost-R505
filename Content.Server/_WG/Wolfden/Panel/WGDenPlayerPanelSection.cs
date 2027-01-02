using Content.Server._WG.PlayerPanel;
using Content.Server._WG.Shards;
using Content.Server._WG.Wolfden.Homes;
using Content.Shared._WG.PlayerPanel;
using Content.Shared._WG.Wolfden.Panel;
using Content.Shared.Administration;
using Content.Shared.Database;

namespace Content.Server._WG.Wolfden.Panel;

/// <summary>Wolfden's tab in the Player Panel: where the player is, their homes, and what staff do about them.</summary>
public sealed partial class WGDenPlayerPanelSection : WGPlayerPanelSection
{
    [Dependency] private WGDenHomeSystem _homes = default!;
    [Dependency] private WGDenPanelSystem _panels = default!;
    [Dependency] private WGShardSystem _shards = default!;

    public override string Id => WGDenPlayerPanelIds.Section;
    public override LocId Name => "wg-den-section";
    public override string Icon => "campground";
    public override AdminFlags Flags => WGDenPanelPermissions.Base;
    public override int Order => 200;

    /// <summary>Somebody has their home and sleeps in it while they are away, too.</summary>
    public override WGPlayerPanelWorks Works => WGPlayerPanelWorks.Account;

    public override IReadOnlyList<WGPlayerPanelAction> Actions { get; } = new WGPlayerPanelAction[]
    {
        new(WGDenPlayerPanelIds.ToHub, "wg-den-board-to-hub", WGDenPanelPermissions.Required(WGDenPanelAction.ToHub)) { Works = WGPlayerPanelWorks.Round },
        new(WGDenPlayerPanelIds.ToHome, "wg-den-panel-to-home", WGDenPanelPermissions.Required(WGDenPanelAction.ToHome)) { Works = WGPlayerPanelWorks.Round },
        new(WGDenPlayerPanelIds.MakeHome, "wg-den-panel-make-home", WGDenPanelPermissions.Required(WGDenPanelAction.MakeHome)),
        new(WGDenPlayerPanelIds.NewLand, "wg-den-board-anew", WGDenPanelPermissions.Required(WGDenPanelAction.NewLand)) { Warning = "wg-den-board-anew-warning", Impact = LogImpact.High },
        new(WGDenPlayerPanelIds.OpenZone, "wg-den-panel-open-zone", WGDenPanelPermissions.Base) { Quiet = true },
        new(WGDenPlayerPanelIds.OpenHome, "wg-den-panel-open-home", WGDenPanelPermissions.Base) { Quiet = true },
        new(WGDenPlayerPanelIds.OpenShared, "wg-den-panel-open-home", WGDenPanelPermissions.Base) { Quiet = true },
    };

    public override bool Applies(WGPlayerPanelSubject subject) => _panels.Enabled;

    public override WGPlayerPanelData GetData(WGPlayerPanelRequest request, object? loaded)
    {
        var user = request.Subject.User;
        var zone = ZoneOf(request.Subject);
        var home = _homes.HomeOf(user);
        var shared = _homes.SharedHomeOf(user);
        return new WGDenPlayerPanelData
        {
            Zone = _panels.Link(zone),
            AsleepIn = zone == null && _shards.TryGetSleeper(user, out var asleep) ? _panels.Link(asleep) : null,
            Home = _panels.Link(home),
            HomeState = home == null ? default : WGDenPanelSystem.StateOf(home),
            HomeDetail = home != null && _homes.TryGetHome(home, out var known) ? _panels.Home(known) : null,
            Shared = _panels.Link(shared),
            SharedState = shared == null ? default : WGDenPanelSystem.StateOf(shared),
            OwnsShared = shared != null && _homes.TryGetHome(shared, out var theirs) && theirs.Owner == user.UserId,
            Head = _panels.Link(_homes.HeadOf(user)),
            Thinks = request.Subject.Body is { } body ? _panels.ThoughtOf(body) : "",
        };
    }

    /// <summary>Where their body is, or else their ghost.</summary>
    private WGShard? ZoneOf(WGPlayerPanelSubject subject) => _panels.ZoneAt(subject.Body) ?? _panels.ZoneAt(subject.Session?.AttachedEntity);

    public override WGPlayerPanelResult Run(WGPlayerPanelRequest request, string action, WGPlayerPanelArgs? args)
    {
        var user = request.Subject.User;
        switch (action)
        {
            case WGDenPlayerPanelIds.ToHub:
                return ForPlayer(request, WGDenPanelAction.ToHub);
            case WGDenPlayerPanelIds.ToHome:
                return ForPlayer(request, WGDenPanelAction.ToHome);
            case WGDenPlayerPanelIds.MakeHome:
                return ForPlayer(request, WGDenPanelAction.MakeHome);
            case WGDenPlayerPanelIds.NewLand:
                return _homes.HomeOf(user) is { } home && _homes.DueNow(home)
                    ? WGPlayerPanelResult.Ok(Loc.GetString("wg-den-panel-new-land-due"), $"new land for {home}")
                    : WGPlayerPanelResult.Fail(Loc.GetString("wg-den-panel-new-land-refused"));
            case WGDenPlayerPanelIds.OpenZone:
                return Open(request, ZoneOf(request.Subject) ?? (_shards.TryGetSleeper(user, out var asleep) ? asleep : null));
            case WGDenPlayerPanelIds.OpenHome:
                return Open(request, _homes.HomeOf(user));
            case WGDenPlayerPanelIds.OpenShared:
                return Open(request, _homes.SharedHomeOf(user));
            default:
                return base.Run(request, action, args);
        }
    }

    private WGPlayerPanelResult ForPlayer(WGPlayerPanelRequest request, WGDenPanelAction action)
    {
        if (request.Subject.Session is not { } player)
            return WGPlayerPanelResult.Fail(Loc.GetString("wg-den-panel-player-gone"));

        var answer = _panels.ForPlayer(player, action);
        return new WGPlayerPanelResult(answer.Done, answer.Text, answer.Log);
    }

    private WGPlayerPanelResult Open(WGPlayerPanelRequest request, WGShard? zone)
    {
        if (zone == null)
            return WGPlayerPanelResult.Fail(Loc.GetString("wg-den-panel-nowhere"));

        _panels.Open(request.Viewer, zone: zone.Id);
        return WGPlayerPanelResult.Ok(Loc.GetString("wg-den-panel-opened", ("zone", _homes.NameOf(zone))));
    }
}
