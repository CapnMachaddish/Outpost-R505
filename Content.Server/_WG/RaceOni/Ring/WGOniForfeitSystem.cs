using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.Carrying;
using Content.Shared._WG.CustomItems;
using Content.Shared._WG.RaceOni.Ring;
using Content.Shared._WG.Roles;
using Content.Shared.Administration;
using Content.Shared.Alert;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Content.Shared.Rejuvenate;
using Content.Shared.Verbs;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceOni.Ring;

/// <summary>
/// What the loser of a bout owes, and how it ends: the winner calls it paid, the loser refuses and is seen to have, or it
/// is forgotten. A title is chosen by its wearer, goes through the same checks as a job title and an item's name, and can
/// be taken off by them or by an admin.
/// </summary>
public sealed partial class WGOniForfeitSystem : EntitySystem
{
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private QuickDialogSystem _dialogs = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGOniStrengthSystem _strength = default!;

    private static readonly ProtoId<AlertPrototype> OwedAlert = "WGOniForfeitOwed";
    private static readonly ProtoId<AlertPrototype> DueAlert = "WGOniForfeitDue";
    private static readonly ProtoId<AlertPrototype> TitleAlert = "WGOniTitleWon";

    /// <summary>The rules a title is held to: those of the job title most players write themselves.</summary>
    private static readonly ProtoId<CustomJobTitlePrototype> TitleRules = "JobContractor";

    /// <summary>The furthest a carrier can get in one tick on foot, in tiles.</summary>
    private const float MaxStep = 1f;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGOniForfeitOwedComponent, WGOniRefuseForfeitAlertEvent>(OnRefuse);
        SubscribeLocalEvent<WGOniForfeitOwedComponent, RejuvenateEvent>(OnOwedRejuvenate);
        SubscribeLocalEvent<WGOniForfeitDueComponent, WGOniSettleForfeitAlertEvent>(OnSettle);
        SubscribeLocalEvent<WGOniForfeitRefusedComponent, ExaminedEvent>(OnRefusedExamined);
        SubscribeLocalEvent<WGOniForfeitRefusedComponent, RejuvenateEvent>(OnRefusedRejuvenate);
        SubscribeLocalEvent<WGOniTitleComponent, ExaminedEvent>(OnTitleExamined);
        SubscribeLocalEvent<WGOniTitleComponent, WGOniDropTitleAlertEvent>(OnDropTitle);
        SubscribeLocalEvent<WGOniTitleComponent, GetVerbsEvent<Verb>>(OnTitleVerbs);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var owed = EntityQueryEnumerator<WGOniForfeitOwedComponent>();
        while (owed.MoveNext(out var uid, out var comp))
        {
            if (now >= comp.Until || TerminatingOrDeleted(comp.Winner))
                Forget((uid, comp));
            else if (comp.Forfeit == WGOniForfeit.Carry)
                FollowCarry((uid, comp));
        }

        var due = EntityQueryEnumerator<WGOniForfeitDueComponent>();
        while (due.MoveNext(out var uid, out var comp))
        {
            if (CompOrNull<WGOniForfeitOwedComponent>(comp.Loser)?.Winner != uid)
                ClearDue(uid);
        }

        var refused = EntityQueryEnumerator<WGOniForfeitRefusedComponent>();
        while (refused.MoveNext(out var uid, out var comp))
        {
            if (now >= comp.Until)
                RemComp<WGOniForfeitRefusedComponent>(uid);
        }

        var titles = EntityQueryEnumerator<WGOniTitleComponent>();
        while (titles.MoveNext(out var uid, out var comp))
        {
            if (now >= comp.Until)
                RemoveTitle(uid);
        }
    }

    /// <summary>The loser of a bout owes the winner what they agreed to. An older debt of either is forgotten.</summary>
    public void Owe(EntityUid winner, EntityUid loser, WGOniForfeit forfeit, WGOniRingFighterComponent rules)
    {
        if (TryComp<WGOniForfeitOwedComponent>(loser, out var old))
            Forget((loser, old));
        if (TryComp<WGOniForfeitDueComponent>(winner, out var older) && TryComp<WGOniForfeitOwedComponent>(older.Loser, out var other))
            Forget((older.Loser, other));

        var now = _timing.CurTime;
        var owed = EnsureComp<WGOniForfeitOwedComponent>(loser);
        owed.Winner = winner;
        owed.Forfeit = forfeit;
        owed.Until = now + rules.OwedTime;
        owed.MarkTime = rules.TitleTime;
        owed.CarryLeft = rules.CarryDistance;
        EnsureComp<WGOniForfeitDueComponent>(winner).Loser = loser;
        _alerts.ShowAlert(loser, OwedAlert, cooldown: (now, owed.Until));
        _alerts.ShowAlert(winner, DueAlert, cooldown: (now, owed.Until));
        _popup.PopupEntity(Loc.GetString("wg-oni-forfeit-owed", ("forfeit", forfeit.ToString()), ("target", Identity.Entity(winner, EntityManager))), loser, loser, PopupType.Large);
        _popup.PopupEntity(Loc.GetString("wg-oni-forfeit-due", ("forfeit", forfeit.ToString()), ("target", Identity.Entity(loser, EntityManager))), winner, winner, PopupType.Large);
        if (forfeit == WGOniForfeit.Title)
            AskTitle(winner);
    }

    /// <summary>Once around the room on the loser's back, and it is paid.</summary>
    private void FollowCarry(Entity<WGOniForfeitOwedComponent> ent)
    {
        if (!TryComp<CarryingComponent>(ent, out var carrying) || carrying.Carried != ent.Comp.Winner)
        {
            ent.Comp.CarriedTo = null;
            return;
        }

        // On the grid's own floor, so a ship under way walks nobody anywhere. On another grid the count goes on from there.
        var here = _transform.GetMoverCoordinates(ent);
        if (ent.Comp.CarriedTo is { } last && last.EntityId == here.EntityId)
            ent.Comp.CarryLeft -= MathF.Min((here.Position - last.Position).Length(), MaxStep);

        ent.Comp.CarriedTo = here;
        if (ent.Comp.CarryLeft <= 0f)
            Settle(ent);
    }

    #region How it ends

    /// <summary>The debt is paid, for all to hear.</summary>
    private void Settle(Entity<WGOniForfeitOwedComponent> ent)
    {
        var winner = ent.Comp.Winner;
        Forget(ent);
        _popup.PopupEntity(Loc.GetString("wg-oni-forfeit-settled", ("user", Identity.Entity(ent, EntityManager)), ("target", Identity.Entity(winner, EntityManager))),
            ent, PopupType.Medium);
    }

    /// <summary>Takes a debt off both, with nothing said.</summary>
    private void Forget(Entity<WGOniForfeitOwedComponent> ent)
    {
        var winner = ent.Comp.Winner;
        RemComp<WGOniForfeitOwedComponent>(ent);
        _alerts.ClearAlert(ent, OwedAlert);
        if (CompOrNull<WGOniForfeitDueComponent>(winner)?.Loser == ent.Owner)
            ClearDue(winner);
    }

    private void ClearDue(EntityUid winner)
    {
        RemComp<WGOniForfeitDueComponent>(winner);
        if (!TerminatingOrDeleted(winner))
            _alerts.ClearAlert(winner, DueAlert);
    }

    private void OnRefuse(Entity<WGOniForfeitOwedComponent> ent, ref WGOniRefuseForfeitAlertEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        Refuse(ent);
    }

    /// <summary>The loser won't. Nothing makes them, and people see it when they look at them.</summary>
    private void Refuse(Entity<WGOniForfeitOwedComponent> ent)
    {
        var winner = ent.Comp.Winner;
        EnsureComp<WGOniForfeitRefusedComponent>(ent).Until = _timing.CurTime + ent.Comp.MarkTime;
        Forget(ent);
        _popup.PopupEntity(Loc.GetString("wg-oni-forfeit-refused", ("user", Identity.Entity(ent, EntityManager)), ("target", Identity.Entity(winner, EntityManager))),
            ent, PopupType.LargeCaution);
    }

    private void OnSettle(Entity<WGOniForfeitDueComponent> ent, ref WGOniSettleForfeitAlertEvent args)
    {
        if (args.Handled || !TryComp<WGOniForfeitOwedComponent>(ent.Comp.Loser, out var owed) || owed.Winner != ent.Owner)
            return;

        args.Handled = true;
        if (owed.Forfeit == WGOniForfeit.Title)
            AskTitle(ent);
        else
            Settle((ent.Comp.Loser, owed));
    }

    private void OnOwedRejuvenate(Entity<WGOniForfeitOwedComponent> ent, ref RejuvenateEvent args)
    {
        Forget(ent);
    }

    private void OnRefusedRejuvenate(Entity<WGOniForfeitRefusedComponent> ent, ref RejuvenateEvent args)
    {
        RemComp<WGOniForfeitRefusedComponent>(ent);
    }

    private void OnRefusedExamined(Entity<WGOniForfeitRefusedComponent> ent, ref ExaminedEvent args)
    {
        if (_timing.CurTime < ent.Comp.Until && _strength.IsPlain(ent))
            args.PushMarkup(Loc.GetString("wg-oni-forfeit-refused-examine", ("user", Identity.Entity(ent, EntityManager))));
    }

    #endregion

    #region Titles

    private void AskTitle(EntityUid winner)
    {
        if (!TryComp<ActorComponent>(winner, out var actor))
            return;

        _dialogs.OpenDialog(actor.PlayerSession, Loc.GetString("wg-oni-title-window"), Loc.GetString("wg-oni-title-prompt"), (string title) =>
        {
            if (!TerminatingOrDeleted(winner) && !TrySetTitle(winner, title, out var error) && error != null)
                _popup.PopupEntity(error, winner, winner, PopupType.MediumCaution);
        });
    }

    /// <summary>Gives the winner of a bout the title they typed, if one is owed to them and the words are allowed.</summary>
    public bool TrySetTitle(EntityUid winner, string title, out string? error)
    {
        error = null;
        if (!TryComp<WGOniForfeitDueComponent>(winner, out var due) || !TryComp<WGOniForfeitOwedComponent>(due.Loser, out var owed)
            || owed.Winner != winner || owed.Forfeit != WGOniForfeit.Title)
        {
            error = Loc.GetString("wg-oni-title-not-owed");
            return false;
        }

        title = CustomJobTitleRules.Clean(title);
        if (title.Length == 0)
        {
            error = Loc.GetString("wg-oni-title-empty");
            return false;
        }

        if (!CustomJobTitleRules.IsValid(title, _proto.Index(TitleRules), _proto, out error))
            return false;

        var blocked = _cfg.GetCVar(WGCustomItemCVars.BlockedWords).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (CustomJobTitleRules.ContainsAny(title, blocked))
        {
            error = Loc.GetString("custom-job-title-blocked");
            return false;
        }

        var loser = due.Loser;
        var until = _timing.CurTime + owed.MarkTime;
        Forget((loser, owed));
        var worn = EnsureComp<WGOniTitleComponent>(winner);
        worn.Title = title;
        worn.Until = until;
        _alerts.ShowAlert(winner, TitleAlert, cooldown: (_timing.CurTime, until));
        _adminLog.Add(LogType.Identity, LogImpact.Low, $"{ToPrettyString(winner):player} took the title \"{title}\" after beating {ToPrettyString(loser):target} in a ring");
        _popup.PopupEntity(Loc.GetString("wg-oni-title-taken", ("user", Identity.Entity(winner, EntityManager)), ("title", title)), winner, PopupType.Medium);
        return true;
    }

    /// <summary>Takes a title off its wearer.</summary>
    public void RemoveTitle(EntityUid uid)
    {
        RemComp<WGOniTitleComponent>(uid);
        _alerts.ClearAlert(uid, TitleAlert);
    }

    private void OnDropTitle(Entity<WGOniTitleComponent> ent, ref WGOniDropTitleAlertEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        RemoveTitle(ent);
        _popup.PopupEntity(Loc.GetString("wg-oni-title-dropped"), ent, ent);
    }

    private void OnTitleExamined(Entity<WGOniTitleComponent> ent, ref ExaminedEvent args)
    {
        if (_timing.CurTime < ent.Comp.Until && _strength.IsPlain(ent))
            args.PushMarkup(Loc.GetString("wg-oni-title-examine", ("user", Identity.Entity(ent, EntityManager)), ("title", FormattedMessage.EscapeText(ent.Comp.Title))));
    }

    private void OnTitleVerbs(Entity<WGOniTitleComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!TryComp<ActorComponent>(args.User, out var actor) || !_admins.HasAdminFlag(actor.PlayerSession, AdminFlags.Admin))
            return;

        var admin = args.User;
        args.Verbs.Add(new Verb
        {
            Act = () =>
            {
                _adminLog.Add(LogType.Identity, LogImpact.Medium, $"{ToPrettyString(admin):admin} took the title \"{ent.Comp.Title}\" off {ToPrettyString(ent.Owner):target}");
                RemoveTitle(ent);
            },
            Text = Loc.GetString("wg-oni-title-verb-remove", ("title", ent.Comp.Title)),
            Category = VerbCategory.Admin,
            ConfirmationPopup = true,
            Impact = LogImpact.Medium,
        });
    }

    #endregion
}
