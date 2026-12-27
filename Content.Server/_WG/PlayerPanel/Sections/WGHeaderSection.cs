using Content.Server._WG.Administration.Systems;
using Content.Server.Administration.Systems;
using Content.Server.Afk;
using Content.Shared._WG.PlayerPanel;
using Content.Shared.Administration;
using Content.Shared.Database;
using Robust.Server.Console;
using Robust.Server.GameObjects;

namespace Content.Server._WG.PlayerPanel.Sections;

/// <summary>The header: how and where the player is, and the actions that stand on every tab.</summary>
public sealed partial class WGHeaderSection : WGPlayerPanelSection
{
    [Dependency] private IAfkManager _afk = default!;
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IServerConsoleHost _console = default!;
    [Dependency] private AdminFollowSystem _follow = default!;
    [Dependency] private SecondChanceSystem _secondChance = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private WGPlayerPanelSystem _panels = default!;

    public const string GoTo = "GoTo";
    public const string Bring = "Bring";
    public const string Follow = "Follow";
    public const string Freeze = "Freeze";
    public const string Unfreeze = "Unfreeze";
    public const string AHelp = "AHelp";
    public const string SecondChance = "SecondChance";
    public const string Inspect = "Inspect";

    public override string Id => WGPlayerPanelIds.Header;
    public override LocId Name => "wg-player-panel-section-header";
    public override string Icon => "user";
    public override AdminFlags Flags => AdminFlags.Admin;
    public override int Order => 0;
    public override WGPlayerPanelWorks Works => WGPlayerPanelWorks.Account;

    public override IReadOnlyList<WGPlayerPanelAction> Actions { get; } = new WGPlayerPanelAction[]
    {
        new(GoTo, "wg-player-panel-go-to", AdminFlags.Admin) { Works = WGPlayerPanelWorks.Round, Impact = LogImpact.Low, Quiet = true },
        new(Bring, "wg-player-panel-bring", AdminFlags.Admin) { Works = WGPlayerPanelWorks.Round },
        new(Follow, "wg-player-panel-follow", AdminFlags.Admin) { Works = WGPlayerPanelWorks.Round, Quiet = true },
        new(Freeze, "wg-player-panel-freeze", AdminFlags.Admin) { Works = WGPlayerPanelWorks.Round },
        new(Unfreeze, "wg-player-panel-unfreeze", AdminFlags.Admin) { Works = WGPlayerPanelWorks.Round },
        new(AHelp, "wg-player-panel-ahelp", AdminFlags.Adminhelp) { Quiet = true },
        new(SecondChance, "wg-player-panel-second-chance", AdminFlags.Admin) { Works = WGPlayerPanelWorks.Round },
        new(Inspect, "wg-player-panel-inspect", AdminFlags.VarEdit) { Or = AdminFlags.Debug, Works = WGPlayerPanelWorks.Round, Quiet = true },
    };

    public override WGPlayerPanelData GetData(WGPlayerPanelRequest request, object? loaded)
    {
        var subject = request.Subject;
        var data = new WGPlayerPanelHeaderData
        {
            Job = _panels.JobOf(subject),
            Company = _panels.CompanyOf(subject).Name,
            State = _panels.StateOf(subject),
        };

        if (subject.Body is { } body)
        {
            data.Place = _panels.ShipOf(body);
            data.Frozen = _entMan.HasComponent<AdminFrozenComponent>(body);
        }

        if (subject.Session is { } session)
        {
            data.Ping = session.Ping;
            data.ConnectedMinutes = (int) (DateTime.UtcNow - session.ConnectedTime.ToUniversalTime()).TotalMinutes;
            data.IdleMinutes = (int?) _afk.WGIdleTime(session)?.TotalMinutes;
        }

        return data;
    }

    public override WGPlayerPanelResult Run(WGPlayerPanelRequest request, string action, WGPlayerPanelArgs? args)
    {
        var name = request.Subject.Username;
        switch (action)
        {
            case GoTo:
                return Move(request.Viewer.AttachedEntity, request.Body, "wg-player-panel-result-went", name);
            case Bring:
                return Move(request.Body, request.Viewer.AttachedEntity, "wg-player-panel-result-brought", name);
            case Follow:
                if (request.Viewer.AttachedEntity == null)
                    return WGPlayerPanelResult.Fail(Loc.GetString("wg-player-panel-result-no-body"));

                _follow.Follow(request.Viewer, request.Body);
                return Ok("wg-player-panel-result-following", name);
            case Freeze:
                _entMan.EnsureComponent<AdminFrozenComponent>(request.Body);
                return Ok("wg-player-panel-result-frozen", name);
            case Unfreeze:
                _entMan.RemoveComponent<AdminFrozenComponent>(request.Body);
                return Ok("wg-player-panel-result-unfrozen", name);
            case AHelp:
                _console.RemoteExecuteCommand(request.Viewer, $"openahelp \"{request.Subject.User}\"");
                return Ok("wg-player-panel-result-ahelp", name);
            case SecondChance:
                var offered = _secondChance.TryOfferFromPanel(request.Viewer, request.Subject.User, out var message);
                return new WGPlayerPanelResult(offered, message);
            case Inspect:
                // The Inspector takes this over once it is in the game.
                _console.RemoteExecuteCommand(request.Viewer, $"vv {_entMan.GetNetEntity(request.Body)}");
                return Ok("wg-player-panel-result-inspecting", name);
            default:
                return base.Run(request, action, args);
        }
    }

    /// <summary>Puts one body where another is, as the tpto command does.</summary>
    private WGPlayerPanelResult Move(EntityUid? who, EntityUid? to, string result, string name)
    {
        if (who is not { } moved || to is not { } target)
            return WGPlayerPanelResult.Fail(Loc.GetString("wg-player-panel-result-no-body"));

        _transform.SetMapCoordinates(moved, _transform.GetMapCoordinates(target));
        _transform.AttachToGridOrMap(moved);
        return Ok(result, name);
    }

    private static WGPlayerPanelResult Ok(string text, string name)
    {
        return WGPlayerPanelResult.Ok(Loc.GetString(text, ("player", name)));
    }
}
