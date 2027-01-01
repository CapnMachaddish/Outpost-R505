using Content.Server.Administration.Logs;
using Content.Server._WG.InnateOrgans;
using Content.Shared._Common.Consent;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Genitals.Systems;
using Content.Shared._WG.InnateOrgans;
using Content.Shared._WG.Intimacy;
using Content.Shared.Actions;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Popups;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Intimacy;

/// <summary>
/// The action of an aphrodisiac gland, which doses somebody without the interaction panel. It gives the same doses under the
/// same rules, and whoever it is used on sees it coming.
/// </summary>
public sealed partial class DoseActionSystem : EntitySystem
{
    [Dependency] private GenitalConsentSystem _consent = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IntimacySystem _sessions = default!;
    [Dependency] private IntimateOrganSystem _organs = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StrikeGlandSystem _strikes = default!;

    public static readonly ProtoId<ConsentTogglePrototype> Toggle = "WGAphrodisiacs";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGDoseGlandComponent, InnateOrganWorkingEvent>(OnWorking);
        SubscribeLocalEvent<WGDoseGlandComponent, WGDoseActionEvent>(OnDose);
        SubscribeLocalEvent<WGDoseGlandComponent, WGDoseDoAfterEvent>(OnDosed);
    }

    private void OnWorking(Entity<WGDoseGlandComponent> ent, ref InnateOrganWorkingEvent args)
    {
        if (args.Working)
        {
            _actions.AddAction(args.Body, ref ent.Comp.ActionEntity, ent.Comp.Action, ent);
            return;
        }

        QueueDel(ent.Comp.ActionEntity);
        ent.Comp.ActionEntity = null;
    }

    private void OnDose(Entity<WGDoseGlandComponent> ent, ref WGDoseActionEvent args)
    {
        if (args.Handled)
            return;

        var body = args.Performer;
        if (Problem(ent, body) is { } problem)
        {
            _popup.PopupEntity(Loc.GetString(problem), body, body, PopupType.SmallCaution);
            return;
        }

        // One answer for every reason, so that nobody learns what a player opted in to.
        args.Handled = true;
        if (!CanDose(body, args.Target)
            || !_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, body, ent.Comp.Windup, new WGDoseDoAfterEvent(), ent, target: args.Target)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                DistanceThreshold = ent.Comp.Range,
                NeedHand = false,
                Hidden = true,
            }))
        {
            _popup.PopupEntity(Loc.GetString("wg-dose-nothing"), body, body);
            return;
        }

        Tell(ent, body, args.Target, "start");
    }

    private void OnDosed(Entity<WGDoseGlandComponent> ent, ref WGDoseDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Args.Target is not { } target)
            return;

        args.Handled = true;
        var body = args.Args.User;
        if (Problem(ent, body) != null || !CanDose(body, target) || !_organs.TryDose(body, target))
        {
            _popup.PopupEntity(Loc.GetString("wg-dose-nothing"), body, body);
            return;
        }

        Tell(ent, body, target, "given");
        _adminLog.Add(LogType.WGAnatomy, LogImpact.Low,
            $"{ToPrettyString(body):player} dosed {ToPrettyString(target):target} with {ent.Comp.Reagent.Id} from a gland");
    }

    /// <summary>What keeps a body from using its own gland, as a line to tell it.</summary>
    private string? Problem(Entity<WGDoseGlandComponent> gland, EntityUid body)
    {
        if (!WolfgateCVars.AllowsAphrodisiacs(_cfg) || !_sessions.OptedIn(body))
            return "wg-adult-organ-off";

        var strike = _strikes.Strike(gland, body);
        if (_strikes.IsBlocked(body, strike))
            return $"wg-strike-blocked-{strike.ToString().ToLowerInvariant()}";

        return _organs.HasDose(gland) ? null : "wg-dose-empty";
    }

    /// <summary>Whether a player may be dosed by another: both opted in, neither blocked the other and they aren't fighting.</summary>
    private bool CanDose(EntityUid body, EntityUid target)
    {
        return target != body
            && _sessions.Eligible(target)
            && _consent.HasStrictConsent(target, Toggle)
            && _sessions.MayContact(body, target);
    }

    /// <summary>Tells the two of them, and nobody else.</summary>
    private void Tell(EntityUid gland, EntityUid body, EntityUid target, string stage)
    {
        var line = $"wg-dose-{stage}-{_strikes.Strike(gland, body).ToString().ToLowerInvariant()}";
        _popup.PopupEntity(Loc.GetString(line, ("target", target)), target, body);
        _popup.PopupEntity(Loc.GetString($"{line}-target", ("user", body)), body, target, PopupType.Medium);
    }
}
