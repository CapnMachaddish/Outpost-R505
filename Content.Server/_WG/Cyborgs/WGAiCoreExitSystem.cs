using Content.Server._CorvaxNext.Silicons.Borgs;
using Content.Server._WG.CoreUpload;
using Content.Server._WG.ShipAccess;
using Content.Server.Administration.Logs;
using Content.Server.EUI;
using Content.Server.Ghost;
using Content.Shared._CorvaxNext.Silicons.Borgs.Components;
using Content.Shared.Database;
using Content.Shared.Mind;
using Content.Shared.Popups;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Verbs;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._WG.Cyborgs;

/// <summary>
/// Lets an AI leave its core for good: a right-click on its own core, or on the cyborg it is out in, and a yes in the window
/// that follows. Lets the owner of a ship decide whether ghosts may take the AI cores aboard.
/// <see cref="WGAiCoreGhostRoleSystem"/> opens and closes the ghost role itself.
/// </summary>
public sealed partial class WGAiCoreExitSystem : EntitySystem
{
    [Dependency] private AiRemoteControlSystem _remotes = default!;
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private GhostSystem _ghost = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStationAiSystem _stationAi = default!;
    [Dependency] private WGAiCoreGhostRoleSystem _roles = default!;
    [Dependency] private WGBorgRadioKeysServerSystem _radioKeys = default!;
    [Dependency] private WGCoreUploadSystem _uploads = default!;
    [Dependency] private WGShipAccessServerSystem _shipAccess = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<StationAiCoreComponent, GetVerbsEvent<InteractionVerb>>(OnCoreVerbs);
        SubscribeLocalEvent<AiRemoteControllerComponent, GetVerbsEvent<InteractionVerb>>(OnCyborgVerbs);
    }

    /// <summary>
    /// The way out. It asks for no reach and no working core, so that an AI can always leave: one whose core is loose or has no power
    /// looks out of it, with the core in the middle of the screen.
    /// </summary>
    private void AddLeave(GetVerbsEvent<InteractionVerb> args, EntityUid ai)
    {
        if (!TryComp<ActorComponent>(args.User, out var actor))
            return;

        var session = actor.PlayerSession;
        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("wg-ai-core-leave-title"),
            Message = Loc.GetString("wg-ai-core-leave-verb-message"),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/eject.svg.192dpi.png")),
            Priority = -20,
            DoContactInteraction = false,
            Act = () => _eui.OpenEui(new WGAiLeaveEui(ai, this), session),
        });
    }

    private void OnCyborgVerbs(Entity<AiRemoteControllerComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (args.User == ent.Owner && ent.Comp.AiHolder is { } ai && !TerminatingOrDeleted(ai) && _stationAi.WGBodyOf(ai) == ent.Owner)
            AddLeave(args, ai);
    }

    /// <summary>What becomes of an AI's player who leaves now, for the window that asks them.</summary>
    public string WhatHappens(EntityUid ai)
    {
        if (TerminatingOrDeleted(ai))
            return string.Empty;

        if (TryComp(ai, out WGCoreMindComponent? moved) && _uploads.CanReturn((ai, moved)))
            return Loc.GetString("wg-ai-core-leave-text-home", ("seconds", (int) _uploads.ReturnTime((ai, moved)).TotalSeconds));

        var text = Loc.GetString(_roles.RoleAfter(ai) switch
        {
            WGAiRoleAfter.Opens => "wg-ai-core-leave-text-opens",
            WGAiRoleAfter.OpensLater => "wg-ai-core-leave-text-later",
            WGAiRoleAfter.Closed => "wg-ai-core-leave-text-closed",
            _ => "wg-ai-core-leave-text-empty",
        });

        return moved != null && _uploads.HasLivingBody(ai) ? $"{text} {Loc.GetString("wg-ai-core-leave-text-body")}" : text;
    }

    /// <summary>
    /// Takes a player who has said yes out of the AI they are, in its core or in its cyborg: to the body they came from, or out of the
    /// round. False if they aren't that AI any more.
    /// </summary>
    public bool LeaveNow(EntityUid ai, ICommonSession session)
    {
        if (TerminatingOrDeleted(ai))
            return false;

        var body = _stationAi.WGBodyOf(ai);
        if (session.AttachedEntity != body)
            return false;

        if (!TryComp(ai, out WGCoreMindComponent? moved) || !_uploads.CanReturn((ai, moved)))
            return Leave(ai, session);

        if (body != ai)
        {
            _remotes.ReturnMindIntoAi(body);
            _radioKeys.RestoreAfterAi(body);
        }

        return _uploads.TryStartReturn((ai, moved));
    }

    /// <summary>Ghosts a player out of the AI they are, with no way back. False if they aren't in it any more.</summary>
    public bool Leave(EntityUid ai, ICommonSession session)
    {
        if (TerminatingOrDeleted(ai))
            return false;

        var body = _stationAi.WGBodyOf(ai);
        if (session.AttachedEntity != body
            || !_mind.TryGetMind(body, out var mindId, out var mind)
            || !_ghost.OnGhostAttempt(mindId, false, mind: mind))
            return false;

        // The cyborg would hand the ghost's mind back to the core once it is destroyed.
        _roles.ReleaseBorgs(ai);
        return true;
    }

    private void OnCoreVerbs(Entity<StationAiCoreComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (_stationAi.TryGetHeld(new Entity<StationAiCoreComponent?>(ent.Owner, ent.Comp), out var ai) && ai == args.User)
            AddLeave(args, ai);

        if (!args.CanAccess || !args.CanInteract || Transform(ent).GridUid is not { } grid || !_shipAccess.IsOwner(args.User, grid))
            return;

        var user = args.User;
        var close = !HasComp<WGAiCoreClosedComponent>(ent);
        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString(close ? "wg-ai-core-close-verb" : "wg-ai-core-open-verb"),
            Message = Loc.GetString(close ? "wg-ai-core-close-verb-message" : "wg-ai-core-open-verb-message"),
            Icon = new SpriteSpecifier.Texture(new ResPath(close
                ? "/Textures/Interface/VerbIcons/lock.svg.192dpi.png"
                : "/Textures/Interface/VerbIcons/unlock.svg.192dpi.png")),
            Act = () =>
            {
                SetClosed(ent, close);
                _popup.PopupEntity(Loc.GetString(close ? "wg-ai-core-closed" : "wg-ai-core-opened"), ent, user);
                _adminLog.Add(LogType.Action, LogImpact.Medium,
                    $"{ToPrettyString(user):player} {(close ? "closed" : "opened")} the AI core {ToPrettyString(ent.Owner):entity} to ghosts");
            },
        });
    }

    /// <summary>Closes an AI core to ghosts or opens it again. A player already in it stays.</summary>
    public void SetClosed(EntityUid core, bool closed)
    {
        if (closed)
            EnsureComp<WGAiCoreClosedComponent>(core);
        else
            RemComp<WGAiCoreClosedComponent>(core);

        _roles.Check();
    }
}
