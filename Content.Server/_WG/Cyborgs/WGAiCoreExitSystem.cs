using Content.Server._WG.CoreUpload;
using Content.Server._WG.ShipAccess;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Administration.Logs;
using Content.Server.EUI;
using Content.Server.Ghost;
using Content.Shared._WG.Cyborgs;
using Content.Shared._WG.Wolfmed.Life;
using Content.Shared.Database;
using Content.Shared.Mind;
using Content.Shared.Popups;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Verbs;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._WG.Cyborgs;

/// <summary>
/// Lets an AI leave its core for good, after a yes, and lets the owner of a ship decide whether ghosts may take the
/// AI cores aboard. <see cref="WGAiCoreGhostRoleSystem"/> opens and closes the ghost role itself.
/// </summary>
public sealed partial class WGAiCoreExitSystem : EntitySystem
{
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private GhostSystem _ghost = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGAiCoreGhostRoleSystem _roles = default!;
    [Dependency] private WGCoreUploadSystem _uploads = default!;
    [Dependency] private WGShipAccessServerSystem _shipAccess = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<StationAiHeldComponent, WGLeaveAiCoreActionEvent>(OnLeaveAction);
        SubscribeLocalEvent<StationAiCoreComponent, GetVerbsEvent<InteractionVerb>>(OnCoreVerbs);
    }

    private void OnLeaveAction(Entity<StationAiHeldComponent> ent, ref WGLeaveAiCoreActionEvent args)
    {
        if (args.Handled || !TryComp<ActorComponent>(ent, out var actor))
            return;

        args.Handled = true;

        // Someone with a body in reach leaves the core for that, and not the round.
        if (TryComp(ent, out WGCoreMindComponent? moved) && _uploads.CanReturn((ent, moved)))
        {
            _uploads.TryStartReturn((ent, moved));
            return;
        }

        var ai = ent.Owner;
        var session = actor.PlayerSession;
        _eui.OpenEui(new WolfmedChoiceEui(new WolfmedChoiceEuiState(
            Loc.GetString("wg-ai-core-leave-title"),
            Loc.GetString("wg-ai-core-leave-text"),
            Loc.GetString("wg-ai-core-leave-accept"),
            Loc.GetString("wg-ai-core-leave-deny")), accepted =>
        {
            if (accepted)
                Leave(ai, session);
        }), session);
    }

    /// <summary>Ghosts a player out of the AI they are, with no way back. False if they aren't in it any more.</summary>
    public bool Leave(EntityUid ai, ICommonSession session)
    {
        if (TerminatingOrDeleted(ai) || session.AttachedEntity != ai || !_mind.TryGetMind(ai, out var mindId, out var mind))
            return false;

        return _ghost.OnGhostAttempt(mindId, false, mind: mind);
    }

    private void OnCoreVerbs(Entity<StationAiCoreComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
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
