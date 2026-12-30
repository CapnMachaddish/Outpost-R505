using System.Linq;
using Content.Server._WG.MentorCritters;
using Content.Server._WG.MentorHelp;
using Content.Server._WG.Mentors;
using Content.Server._WG.RaceDiona;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.Chat.Managers;
using Content.Server.Ghost;
using Content.Server.Medical;
using Content.Shared._WG.MentorCritters;
using Content.Shared._WG.MentorObserve;
using Content.Shared._WG.Mentors;
using Content.Shared.Actions;
using Content.Shared.Administration;
using Content.Shared.Alert;
using Content.Shared.Buckle.Components;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.Follower;
using Content.Shared.Follower.Components;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Content.Shared.Stunnable;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.MentorObserve;

/// <summary>
/// Mentors going to the asker of a ticket after the asker allows it: watching (a ghost bound to the asker's view, or a
/// living mentor stepped out into an observer, D10 and D11), or joining as a critter. Ends on return (the key, the
/// action, the button), the ticket closing or leaving the mentor's hands, the asker withdrawing, leaving or changing
/// bodies, the time limit, or the stepped-out body coming to harm.
/// </summary>
public sealed partial class WGMentorVisitSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private HealthAnalyzerSystem _analyzer = default!;
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private WGMentorCritterSystem _critters = default!;
    [Dependency] private SharedCuffableSystem _cuffs = default!;
    [Dependency] private SharedEyeSystem _eye = default!;
    [Dependency] private FollowerSystem _follower = default!;
    [Dependency] private GhostSystem _ghost = default!;
    [Dependency] private WGMentorHelpSystem _help = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private WGMentorSystem _mentors = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedRoleSystem _roles = default!;
    [Dependency] private IGameTiming _timing = default!;

    public static readonly EntProtoId ObserverPrototype = "WGMentorObserver";
    public static readonly EntProtoId ReturnAction = "WGActionMentorReturn";

    /// <summary>Shown to the asker while anyone is visiting them, so they know with the window closed.</summary>
    public static readonly ProtoId<AlertPrototype> VisitedAlert = "WGMentorVisited";

    private sealed class Visit
    {
        public int Ticket;
        public NetUserId Mentor;
        public NetUserId Asker;
        public MentorVisitKind Kind;
        public EntityUid AskerBody;

        /// <summary>Whether the mentor came as Staff, for what the asker is told.</summary>
        public bool ByStaff;

        /// <summary>The mentor's body while they are away from it; null for a ghost.</summary>
        public EntityUid? Body;

        /// <summary>The bound ghost, the observer stepped out into, or the critter.</summary>
        public EntityUid? Vessel;

        /// <summary>The mind went into the critter for good (from a ghost with no body to go back to).</summary>
        public bool Transferred;

        /// <summary>The mind came from a ghost that can go back to its body, and gets such a ghost again after.</summary>
        public bool GhostReturn;

        public TimeSpan? Ends;

        /// <summary>Whom the mentor's medical scan reads, once they have opened one the asker was told of.</summary>
        public EntityUid? Scanned;
    }

    private sealed record Pending(NetUserId Mentor, MentorVisitKind Kind, string? Critter, TimeSpan Expires);

    private readonly Dictionary<NetUserId, Visit> _visits = new();
    private readonly Dictionary<int, Pending> _pending = new();
    private readonly Dictionary<NetUserId, TimeSpan> _lastVisit = new();
    private readonly Dictionary<int, TimeSpan> _deniedUntil = new();
    private TimeSpan _nextCheck;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGMentorVisitRequestEvent>(OnRequest);
        SubscribeNetworkEvent<WGMentorVisitAnswerEvent>(OnAnswer);
        SubscribeNetworkEvent<WGMentorVisitCancelEvent>(OnCancel);
        SubscribeNetworkEvent<WGMentorVisitEndEvent>(OnAskerEnd);
        SubscribeNetworkEvent<WGMentorReturnRequestEvent>((_, args) => Return(args.SenderSession));
        SubscribeNetworkEvent<WGMentorVisitScanEvent>((_, args) => Scan(args.SenderSession));

        SubscribeLocalEvent<WGMentorObserverComponent, WGMentorReturnActionEvent>(OnReturnAction);
        SubscribeLocalEvent<WGMentorCritterComponent, WGMentorReturnActionEvent>(OnReturnAction);
        SubscribeLocalEvent<WGMentorObserverComponent, PlayerDetachedEvent>(OnVesselDetached);
        SubscribeLocalEvent<WGMentorCritterComponent, PlayerDetachedEvent>(OnVesselDetached);
        SubscribeLocalEvent<WGMentorAwayComponent, DamageChangedEvent>(OnAwayDamaged);
        SubscribeLocalEvent<WGMentorAwayComponent, MobStateChangedEvent>(OnAwayMobState);
        SubscribeLocalEvent<WGMentorAwayComponent, CuffedStateChangeEvent>(OnAwayCuffed);
        SubscribeLocalEvent<WGMentorAwayComponent, PullStartedMessage>(OnAwayPulled);
        SubscribeLocalEvent<WGMentorAwayComponent, BuckledEvent>(OnAwayBuckled);
        SubscribeLocalEvent<WGMentorAwayComponent, StunnedEvent>(OnAwayStunned);
        SubscribeLocalEvent<WGMentorAwayComponent, EntGotInsertedIntoContainerMessage>(OnAwayInserted);
        // Every EntityTerminatingEvent subscription here takes the same order: ahead of the mind system, so a body that
        // goes while its mentor is away doesn't hand the mind to the observer or critter for good.
        SubscribeLocalEvent<WGMentorAwayComponent, EntityTerminatingEvent>(OnBodyTerminating, before: new[] { typeof(Content.Server.Mind.MindSystem) });
        SubscribeLocalEvent<WGMentorAwayComponent, ExaminedEvent>(OnAwayExamined);
        SubscribeLocalEvent<WGMentorRecentHurtComponent, DamageChangedEvent>(OnHurt);
        SubscribeLocalEvent<WGMentorWatcherComponent, StoppedFollowingEntityEvent>(OnStoppedFollowing);
        SubscribeLocalEvent<WGMentorObserverComponent, EntityTerminatingEvent>(OnObserverTerminating, before: new[] { typeof(Content.Server.Mind.MindSystem) });
        SubscribeLocalEvent<WGMentorCritterComponent, EntityTerminatingEvent>(OnCritterTerminating, before: new[] { typeof(Content.Server.Mind.MindSystem) });
        SubscribeLocalEvent<PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Clear());

        _help.TicketClosed += OnTicketClosed;
        _critters.RidingChanged += Refresh;
        _players.PlayerStatusChanged += OnPlayerStatusChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _help.TicketClosed -= OnTicketClosed;
        _critters.RidingChanged -= Refresh;
        _players.PlayerStatusChanged -= OnPlayerStatusChanged;
    }

    /// <summary>A mentor's visit, if they are on one: the ticket and how.</summary>
    public (int Ticket, MentorVisitKind Kind)? VisitOf(NetUserId mentor)
    {
        return _visits.TryGetValue(mentor, out var visit) ? (visit.Ticket, visit.Kind) : null;
    }

    /// <summary>Whether anyone is visiting this asker.</summary>
    public bool IsVisited(NetUserId asker)
    {
        return _visits.Values.Any(v => v.Asker == asker);
    }

    /// <summary>Whether a mentor's request on this ticket is waiting for the asker.</summary>
    public bool IsPending(int ticket)
    {
        return _pending.ContainsKey(ticket);
    }

    /// <summary>Whether a session may skip the asker's consent: staff with the Adminhelp flag, not Event alone.</summary>
    public bool CanForce(ICommonSession session)
    {
        return _admin.HasAdminFlag(session, AdminFlags.Adminhelp);
    }

    #region Asking

    private void OnRequest(WGMentorVisitRequestEvent ev, EntitySessionEventArgs args)
    {
        if (RequestVisit(args.SenderSession, ev) is { } refusal)
            Notify(args.SenderSession, refusal);
    }

    /// <summary>A responder asks the asker of a ticket to let them watch or join. Returns a refusal, or null once the asker is asked.</summary>
    public string? RequestVisit(ICommonSession mentor, WGMentorVisitRequestEvent ev)
    {
        // Staff going at once replace a request still waiting on the asker, theirs or another mentor's.
        var force = ev.Force && CanForce(mentor);
        Pending? replaced = null;
        if (force && _pending.Remove(ev.TicketId, out var waiting))
            replaced = waiting;

        if (Refusal(mentor, ev.TicketId, ev.Kind, ev.Critter, force) is { } refusal)
        {
            if (replaced != null)
                _pending[ev.TicketId] = replaced;

            return refusal;
        }

        if (replaced != null && replaced.Mentor != mentor.UserId)
        {
            Notify(replaced.Mentor, Loc.GetString("wg-mentor-request-replaced"));
            SendState(replaced.Mentor);
        }

        var ticket = _help.Tickets[ev.TicketId];
        if (force)
        {
            // Staff go at once: no prompt for the asker, who is told who came.
            if (!_players.TryGetSessionById(ticket.Player, out var forced))
                return Loc.GetString("wg-mentor-watch-refused-asker");

            Start(mentor, forced, ticket, new Pending(mentor.UserId, ev.Kind, ev.Critter, TimeSpan.Zero), forcedByStaff: true);
            return null;
        }

        _pending[ev.TicketId] = new Pending(mentor.UserId, ev.Kind, ev.Critter, _timing.CurTime + MentorObserveRules.PendingTime);
        SendState(mentor.UserId);
        SendState(ticket.Player);
        return null;
    }

    /// <summary>Why a responder may not visit a ticket's asker now, or null.</summary>
    private string? Refusal(ICommonSession mentor, int ticketId, MentorVisitKind kind, string? critter, bool force)
    {
        // CanSee is false for the mentor's own question, so nobody visits themselves.
        if (!_help.Tickets.TryGetValue(ticketId, out var ticket) || ticket.Closed || !_help.CanSee(mentor, ticket))
            return Loc.GetString("wg-mentor-watch-refused-ticket");

        if (ticket.Claimer != mentor.UserId && !_help.IsStaff(mentor))
            return Loc.GetString("wg-mentor-watch-refused-ticket");

        if (_visits.ContainsKey(mentor.UserId) || _pending.ContainsKey(ticketId))
            return Loc.GetString("wg-mentor-watch-refused-busy");

        if (!_players.TryGetSessionById(ticket.Player, out var asker) || asker.AttachedEntity is not { } askerBody
            || HasComp<GhostComponent>(askerBody))
        {
            return Loc.GetString("wg-mentor-watch-refused-asker");
        }

        // An asker who is themselves away helping someone would pass on a third player's view.
        if (HasComp<WGMentorObserverComponent>(askerBody) || HasComp<WGMentorCritterComponent>(askerBody))
            return Loc.GetString("wg-mentor-watch-refused-asker-away");

        if (mentor.AttachedEntity is not { } body)
            return Loc.GetString("wg-mentor-watch-refused-lobby");

        var senior = _help.IsStaff(mentor) || _mentors.GetTier(mentor.UserId) is MentorTier.Mentor or MentorTier.Senior;
        if (kind == MentorVisitKind.Critter)
        {
            if (!_cfg.GetCVar(MentorObserveCVars.Critters))
                return Loc.GetString("wg-mentor-critter-refused-off");

            if (critter == null || !_proto.HasIndex<WGMentorCritterPrototype>(critter))
                return Loc.GetString("wg-mentor-critter-refused-unknown");

            if (!senior)
                return Loc.GetString("wg-mentor-critter-refused-trainee");
        }

        // Staff forcing a visit skip the asker's answer and the limits below.
        if (force)
            return null;

        var now = _timing.CurTime;
        if (_deniedUntil.TryGetValue(ticketId, out var denied) && now < denied)
            return Loc.GetString("wg-mentor-request-refused-denied", ("seconds", (int) Math.Ceiling((denied - now).TotalSeconds)));

        var ghost = HasComp<GhostComponent>(body);
        if (_lastVisit.TryGetValue(mentor.UserId, out var last) && now - last < MentorObserveRules.Cooldown)
        {
            var wait = (int) Math.Ceiling((MentorObserveRules.Cooldown - (now - last)).TotalSeconds);
            return Loc.GetString(ghost ? "wg-mentor-visit-refused-cooldown" : "wg-mentor-watch-refused-cooldown", ("seconds", wait));
        }

        // A ghost only orbits; stepping out of a living body has the D10 limits, and Trainees orbit only (D4).
        if (ghost)
            return null;

        if (kind == MentorVisitKind.Watch && !senior)
            return Loc.GetString("wg-mentor-watch-refused-trainee");

        return StepOutRefusal(mentor, body);
    }

    /// <summary>
    /// Why a living mentor may not leave their body now, or null. Sitting buckled or in a locker of their own choosing
    /// is fine; being cuffed or dragged is not.
    /// </summary>
    private string? StepOutRefusal(ICommonSession mentor, EntityUid body)
    {
        if (!_mobState.IsAlive(body)
            || TryComp<CuffableComponent>(body, out var cuffable) && _cuffs.IsCuffed((body, cuffable))
            || TryComp<PullableComponent>(body, out var pullable) && pullable.BeingPulled
            || TryComp<WGMentorRecentHurtComponent>(body, out var hurt) && hurt.LastHurt > _timing.CurTime - MentorObserveRules.RecentDamage)
        {
            return Loc.GetString("wg-mentor-watch-refused-danger");
        }

        if (_mind.TryGetMind(mentor, out var mindId, out _) && _roles.MindIsAntagonist(mindId))
            return Loc.GetString("wg-mentor-watch-refused-antag");

        return null;
    }

    private void OnAnswer(WGMentorVisitAnswerEvent ev, EntitySessionEventArgs args)
    {
        AnswerVisit(args.SenderSession, ev.TicketId, ev.Allow);
    }

    /// <summary>The asker allows or refuses the visit waiting on their ticket.</summary>
    public void AnswerVisit(ICommonSession asker, int ticketId, bool allow)
    {
        // Only the asker may answer, so the request is checked before it is taken off the list.
        if (!_help.Tickets.TryGetValue(ticketId, out var ticket)
            || ticket.Player != asker.UserId
            || !_pending.Remove(ticketId, out var pending))
        {
            return;
        }

        SendState(asker.UserId);
        if (!_players.TryGetSessionById(pending.Mentor, out var mentor))
            return;

        if (!allow)
        {
            _deniedUntil[ticketId] = _timing.CurTime + MentorObserveRules.DeniedCooldown;
            Notify(mentor, Loc.GetString("wg-mentor-watch-denied"));
            SendState(mentor.UserId);
            return;
        }

        // Things may have changed while the asker read the prompt.
        if (Refusal(mentor, ticketId, pending.Kind, pending.Critter, false) is { } refusal)
        {
            Notify(mentor, refusal);
            SendState(mentor.UserId);
            return;
        }

        Start(mentor, asker, ticket, pending);
    }

    private void OnCancel(WGMentorVisitCancelEvent ev, EntitySessionEventArgs args)
    {
        if (_pending.TryGetValue(ev.TicketId, out var pending) && pending.Mentor == args.SenderSession.UserId)
            DropPending(ev.TicketId, null);
    }

    /// <summary>Takes a request off the list: the mentor is told why (if a reason is given), and the asker's prompt goes.</summary>
    private void DropPending(int ticketId, string? reason)
    {
        if (!_pending.Remove(ticketId, out var pending))
            return;

        if (reason != null)
            Notify(pending.Mentor, Loc.GetString(reason));

        SendState(pending.Mentor);
        if (_help.Tickets.TryGetValue(ticketId, out var ticket))
            SendState(ticket.Player);
    }

    #endregion

    #region Starting

    private void Start(ICommonSession mentor, ICommonSession asker, MentorTicket ticket, Pending pending, bool forcedByStaff = false)
    {
        var askerBody = asker.AttachedEntity!.Value;
        var body = mentor.AttachedEntity!.Value;
        var staff = _help.IsStaff(mentor);
        var visit = new Visit
        {
            Ticket = ticket.Id,
            Mentor = mentor.UserId,
            Asker = asker.UserId,
            Kind = pending.Kind,
            AskerBody = askerBody,
            ByStaff = staff,
        };

        var ghost = HasComp<GhostComponent>(body);
        var ok = pending.Kind == MentorVisitKind.Watch
            ? StartWatch(mentor, body, visit)
            : StartCritter(mentor, body, visit, pending.Critter!, ticket);

        if (!ok)
        {
            Notify(mentor, Loc.GetString("wg-mentor-visit-failed"));
            SendState(mentor.UserId);
            return;
        }

        _visits[mentor.UserId] = visit;
        _alerts.ShowAlert(askerBody, VisitedAlert);
        var kind = pending.Kind == MentorVisitKind.Watch ? "watch" : "critter";
        var staffText = Loc.GetString(forcedByStaff ? "wg-mentor-watch-staff-start-forced" : "wg-mentor-watch-staff-start",
            ("mentor", mentor.Name), ("character", ticket.CharacterName), ("kind", kind),
            ("staff", staff ? "yes" : "no"));
        _chat.SendAdminAlert(staffText);
        _help.RecordVisit(ticket, mentor.UserId, kind, staffText);
        _adminLog.Add(LogType.WGMentor, forcedByStaff ? LogImpact.Medium : LogImpact.Low,
            $"Mentor visit: {(staff ? "Staff" : "Mentor")} {mentor:player} started a mentor {kind} of {asker:asker} from ticket #{ticket.Id}{(forcedByStaff ? " without asking" : "")}");

        if (forcedByStaff)
            Notify(asker, Loc.GetString(pending.Kind == MentorVisitKind.Watch ? "wg-mentor-forced-watch" : "wg-mentor-forced-critter"));

        if (pending.Kind == MentorVisitKind.Watch)
            Notify(mentor, Loc.GetString("wg-mentor-watch-started", ("character", ticket.CharacterName), ("ghost", ghost ? "yes" : "no")));

        SendState(mentor.UserId);
        SendState(asker.UserId);
    }

    private bool StartWatch(ICommonSession mentor, EntityUid body, Visit visit)
    {
        if (HasComp<GhostComponent>(body))
        {
            // D11: the ghost sees what the asker sees until it moves away or the watch ends.
            _follower.StartFollowingEntity(body, visit.AskerBody);
            _eye.SetTarget(body, visit.AskerBody);
            _eye.SetDrawFov(body, true);
            EnsureComp<WGMentorWatcherComponent>(body).Asker = visit.AskerBody;
            visit.Vessel = body;
            return true;
        }

        if (!_mind.TryGetMind(mentor, out var mindId, out var mind) || mind.VisitingEntity != null)
            return false;

        var observer = SpawnAttachedTo(ObserverPrototype, Transform(visit.AskerBody).Coordinates);
        _mind.Visit(mindId, observer, mind);
        if (mind.VisitingEntity != observer)
        {
            QueueDel(observer);
            return false;
        }

        _follower.StartFollowingEntity(observer, visit.AskerBody);
        _eye.SetTarget(observer, visit.AskerBody);
        _actions.AddAction(observer, ReturnAction);

        EnsureComp<WGMentorAwayComponent>(body);
        visit.Body = body;
        visit.Vessel = observer;
        visit.Ends = StepOutEnds();
        return true;
    }

    private bool StartCritter(ICommonSession mentor, EntityUid body, Visit visit, string critterId, MentorTicket ticket)
    {
        if (!_mind.TryGetMind(mentor, out var mindId, out var mind)
            || !_proto.TryIndex<WGMentorCritterPrototype>(critterId, out var proto))
        {
            return false;
        }

        var ghost = HasComp<GhostComponent>(body);
        var critter = _critters.Spawn(proto, visit.AskerBody, ticket.Id, ghost);
        _actions.AddAction(critter, ReturnAction);

        if (ghost && mind.VisitingEntity != body)
        {
            // A ghost with no body to go back to goes into the critter for good, and gets a new ghost after.
            _mind.TransferTo(mindId, critter, mind: mind);
            visit.Transferred = true;
        }
        else
        {
            // A ghost that can go back to its body (a dead player, an admin ghost) leaves the ghost here; it gets a
            // ghost that can go back again at the end, rather than being put into the body.
            if (mind.VisitingEntity != null)
                _mind.UnVisit(mindId, mind);

            _mind.Visit(mindId, critter, mind);
            if (mind.VisitingEntity != critter)
            {
                QueueDel(critter);
                if (ghost)
                    _ghost.SpawnGhost((mindId, mind), visit.AskerBody, canReturn: mind.OwnedEntity != null);

                return false;
            }

            if (ghost)
            {
                visit.GhostReturn = true;
            }
            else if (mind.OwnedEntity is { } owned && !HasComp<GhostComponent>(owned))
            {
                EnsureComp<WGMentorAwayComponent>(owned);
                visit.Body = owned;
            }
        }

        visit.Vessel = critter;
        // M5: a critter visit has the step-out limit, from a body or a ghost alike.
        visit.Ends = StepOutEnds();
        return true;
    }

    private TimeSpan StepOutEnds()
    {
        return _timing.CurTime + TimeSpan.FromMinutes(_cfg.GetCVar(MentorObserveCVars.StepOutMinutes));
    }

    #endregion

    /// <summary>
    /// Opens a health scan of the asker for the mentor visiting them, trainees included, and tells the asker. Pressing
    /// again while it is open does nothing. False when they aren't visiting anyone.
    /// </summary>
    public bool Scan(ICommonSession mentor)
    {
        if (!_visits.TryGetValue(mentor.UserId, out var visit) || visit.Vessel is not { } vessel
            || mentor.AttachedEntity != vessel || Lapsed(visit, _timing.CurTime) != null)
        {
            return false;
        }

        if (visit.Scanned is { } open && _analyzer.IsGhostScanning(vessel, open))
            return true;

        var target = new WGScanTargetEvent(visit.AskerBody);
        RaiseLocalEvent(visit.AskerBody, ref target);
        visit.Scanned = target.Target;
        _analyzer.GhostScan(vessel, target.Target);
        _popup.PopupEntity(Loc.GetString("wg-mentor-visit-scanned"), visit.AskerBody, visit.AskerBody, PopupType.Medium);
        _adminLog.Add(LogType.WGMentor, LogImpact.Low,
            $"Mentor visit: {mentor:player} ran a medical scan on {ToPrettyString(visit.AskerBody):asker} from ticket #{visit.Ticket}");
        return true;
    }

    #region Ending

    /// <summary>The mentor goes back: from the observer or critter to the body, or a ghost stops following.</summary>
    public void Return(ICommonSession mentor)
    {
        if (_visits.TryGetValue(mentor.UserId, out var visit))
            End(visit, null);
    }

    private void OnReturnAction(EntityUid uid, Component comp, WGMentorReturnActionEvent args)
    {
        if (args.Handled || !TryComp<ActorComponent>(args.Performer, out var actor))
            return;

        args.Handled = true;
        Return(actor.PlayerSession);
    }

    /// <summary>The mind left the observer or critter some other way (the ghost command, an admin moving it): the visit is over.</summary>
    private void OnVesselDetached(EntityUid uid, Component comp, PlayerDetachedEvent args)
    {
        if (_visits.Values.FirstOrDefault(v => v.Vessel == uid) is { } visit && visit.Mentor == args.Player.UserId)
            End(visit, null);
    }

    private void OnAskerEnd(WGMentorVisitEndEvent ev, EntitySessionEventArgs args)
    {
        var asker = args.SenderSession.UserId;
        foreach (var visit in _visits.Values.Where(v => v.Asker == asker).ToList())
        {
            if (ev.TakeOutOnly)
            {
                if (visit.Kind == MentorVisitKind.Critter && visit.Vessel is { } critter)
                    _critters.TakeOut(critter);

                continue;
            }

            End(visit, "wg-mentor-return-withdrawn");
        }

        SendState(asker);
    }

    private void OnTicketClosed(MentorTicket ticket)
    {
        foreach (var visit in _visits.Values.Where(v => v.Ticket == ticket.Id).ToList())
        {
            End(visit, "wg-mentor-return-closed");
        }

        DropPending(ticket.Id, null);
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus != SessionStatus.Disconnected)
            return;

        foreach (var visit in _visits.Values.Where(v => v.Mentor == args.Session.UserId || v.Asker == args.Session.UserId).ToList())
        {
            End(visit, visit.Asker == args.Session.UserId ? "wg-mentor-return-withdrawn" : null);
        }
    }

    /// <summary>Every player's body keeps the time it was last hurt, for the step-out rule; Staff without a tier too.</summary>
    private void OnPlayerAttached(PlayerAttachedEvent args)
    {
        if (!HasComp<GhostComponent>(args.Entity) && !HasComp<WGMentorObserverComponent>(args.Entity)
            && !HasComp<WGMentorCritterComponent>(args.Entity))
        {
            EnsureComp<WGMentorRecentHurtComponent>(args.Entity);
        }
    }

    private void OnHurt(EntityUid uid, WGMentorRecentHurtComponent comp, DamageChangedEvent args)
    {
        if (args.DamageIncreased)
            comp.LastHurt = _timing.CurTime;
    }

    private void OnAwayDamaged(EntityUid uid, WGMentorAwayComponent comp, DamageChangedEvent args)
    {
        if (args.DamageIncreased)
            EndForBody(uid, "wg-mentor-return-hurt");
    }

    private void OnAwayMobState(EntityUid uid, WGMentorAwayComponent comp, MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive)
            EndForBody(uid, "wg-mentor-return-hurt");
    }

    private void OnAwayCuffed(EntityUid uid, WGMentorAwayComponent comp, ref CuffedStateChangeEvent args)
    {
        if (TryComp<CuffableComponent>(uid, out var cuffable) && _cuffs.IsCuffed((uid, cuffable)))
            EndForBody(uid, "wg-mentor-return-restrained");
    }

    private void OnAwayPulled(EntityUid uid, WGMentorAwayComponent comp, PullStartedMessage args)
    {
        if (args.PulledUid == uid)
            EndForBody(uid, "wg-mentor-return-restrained");
    }

    private void OnAwayBuckled(EntityUid uid, WGMentorAwayComponent comp, ref BuckledEvent args)
    {
        EndForBody(uid, "wg-mentor-return-restrained");
    }

    private void OnAwayStunned(EntityUid uid, WGMentorAwayComponent comp, ref StunnedEvent args)
    {
        EndForBody(uid, "wg-mentor-return-restrained");
    }

    private void OnAwayInserted(EntityUid uid, WGMentorAwayComponent comp, EntGotInsertedIntoContainerMessage args)
    {
        EndForBody(uid, "wg-mentor-return-restrained");
    }

    private void OnBodyTerminating(EntityUid uid, WGMentorAwayComponent comp, ref EntityTerminatingEvent args)
    {
        EndForBody(uid, null);
    }

    private void OnAwayExamined(EntityUid uid, WGMentorAwayComponent comp, ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-mentor-away-examine"));
    }

    private void OnStoppedFollowing(EntityUid uid, WGMentorWatcherComponent comp, StoppedFollowingEntityEvent args)
    {
        if (_visits.Values.FirstOrDefault(v => v.Vessel == uid && v.Body == null) is { } visit)
            End(visit, null, stopFollowing: false);
    }

    private void OnObserverTerminating(EntityUid uid, WGMentorObserverComponent comp, ref EntityTerminatingEvent args)
    {
        VesselGone(uid);
    }

    private void OnCritterTerminating(EntityUid uid, WGMentorCritterComponent comp, ref EntityTerminatingEvent args)
    {
        VesselGone(uid);
    }

    private void VesselGone(EntityUid vessel)
    {
        if (_visits.Values.FirstOrDefault(v => v.Vessel == vessel) is { } visit)
            End(visit, null, vesselGone: true);
    }

    private void EndForBody(EntityUid body, string? reason)
    {
        if (_visits.Values.FirstOrDefault(v => v.Body == body) is { } visit)
            End(visit, reason);
    }

    /// <summary>Each second: requests that lapsed, and visits that can't go on.</summary>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _nextCheck)
            return;

        _nextCheck = now + TimeSpan.FromSeconds(1);
        foreach (var (ticketId, pending) in _pending.ToList())
        {
            if (PendingLapsed(ticketId, pending, now) is { } why)
                DropPending(ticketId, why.Length > 0 ? why : null);
        }

        foreach (var visit in _visits.Values.ToList())
        {
            if (Lapsed(visit, now) is { } reason)
                End(visit, reason);
        }
    }

    /// <summary>Why a request can no longer wait: a reason key, "" to drop it without telling the mentor, or null.</summary>
    private string? PendingLapsed(int ticketId, Pending pending, TimeSpan now)
    {
        if (!_players.TryGetSessionById(pending.Mentor, out var mentor) || mentor.Status == SessionStatus.Disconnected)
            return "";

        if (!_help.Tickets.TryGetValue(ticketId, out var ticket) || ticket.Closed)
            return "";

        if (ticket.Claimer != pending.Mentor && !_help.IsStaff(mentor))
            return "wg-mentor-request-unclaimed";

        if (!_players.TryGetSessionById(ticket.Player, out var asker) || asker.Status == SessionStatus.Disconnected)
            return "wg-mentor-watch-refused-asker";

        return now >= pending.Expires ? "wg-mentor-request-expired" : null;
    }

    /// <summary>Why a visit can't go on: the time limit, the question closing or leaving the mentor, or the asker's body.</summary>
    private string? Lapsed(Visit visit, TimeSpan now)
    {
        if (visit.Ends <= now)
            return "wg-mentor-return-time";

        if (!_help.Tickets.TryGetValue(visit.Ticket, out var ticket) || ticket.Closed)
            return "wg-mentor-return-closed";

        // Unclaimed, taken over, handed on, or the mentor went off duty or lost the role: only Staff keep a visit
        // to a question they don't hold.
        if (_players.TryGetSessionById(visit.Mentor, out var mentor)
            && ticket.Claimer != visit.Mentor && !_help.IsStaff(mentor))
        {
            return "wg-mentor-return-unclaimed";
        }

        // The asker took another body, ghosted, died or lost the body: the visit was to that body.
        if (!_players.TryGetSessionById(visit.Asker, out var asker) || asker.AttachedEntity != visit.AskerBody
            || !Exists(visit.AskerBody) || _mobState.IsDead(visit.AskerBody))
        {
            return "wg-mentor-return-asker-gone";
        }

        return null;
    }

    /// <summary>Ends a visit: the mentor goes back, the vessel goes, and both sides and staff are told.</summary>
    private void End(Visit visit, string? reason, bool stopFollowing = true, bool vesselGone = false)
    {
        if (!_visits.Remove(visit.Mentor))
            return;

        _players.TryGetSessionById(visit.Mentor, out var mentor);
        if (visit.Vessel is { } vessel && Exists(vessel))
        {
            if (visit.Body == null && visit.Kind == MentorVisitKind.Watch)
            {
                // A bound ghost: let it go, and close the scan the visit gave it.
                if (visit.Scanned is { } scanned)
                    _analyzer.EndGhostScan(vessel, scanned);

                RemComp<WGMentorWatcherComponent>(vessel);
                if (stopFollowing && TryComp<FollowerComponent>(vessel, out var follower))
                    _follower.StopFollowingEntity(vessel, follower.Following);

                _eye.SetTarget(vessel, null);
                _eye.SetDrawFov(vessel, false);
            }
            else
            {
                // Only a mind still in the vessel is moved; one that already left (the ghost command, an admin) stays put.
                if (mentor != null && _mind.TryGetMind(mentor, out var mindId, out var mind))
                {
                    if (visit.Transferred)
                    {
                        if (mind.OwnedEntity == vessel && mind.VisitingEntity == null)
                            _ghost.SpawnGhost((mindId, mind), vessel);
                    }
                    else if (mind.VisitingEntity == vessel)
                    {
                        _mind.UnVisit(mindId, mind);
                        if (visit.GhostReturn)
                            _ghost.SpawnGhost((mindId, mind), vessel, canReturn: mind.OwnedEntity != null);
                    }
                }

                if (visit.Kind == MentorVisitKind.Critter)
                    _critters.Despawn(vessel, visit.AskerBody);
                else if (!vesselGone)
                    QueueDel(vessel);
            }
        }

        if (visit.Body is { } body)
            RemComp<WGMentorAwayComponent>(body);

        _lastVisit[visit.Mentor] = _timing.CurTime;
        if (Exists(visit.AskerBody) && !_visits.Values.Any(v => v.AskerBody == visit.AskerBody))
            _alerts.ClearAlert(visit.AskerBody, VisitedAlert);

        // What the mentor is back to: their body, a ghost again, or a ghost no longer following.
        var back = visit.Body != null ? "body" : visit.Kind == MentorVisitKind.Watch ? "follow" : "ghost";
        if (mentor != null && reason != null)
            Notify(mentor, Loc.GetString(reason, ("back", back)));

        var character = _help.Tickets.TryGetValue(visit.Ticket, out var ticket) ? ticket.CharacterName : "";
        _chat.SendAdminAlert(Loc.GetString("wg-mentor-watch-staff-end",
            ("mentor", mentor?.Name ?? visit.Mentor.ToString()), ("character", character),
            ("kind", visit.Kind == MentorVisitKind.Watch ? "watch" : "critter"),
            ("staff", visit.ByStaff ? "yes" : "no")));

        var why = reason != null ? LogReason(reason) : "returned";
        if (mentor != null)
        {
            _adminLog.Add(LogType.WGMentor, LogImpact.Low,
                $"Mentor visit: {mentor:player} ended a mentor visit to ticket #{visit.Ticket} ({why})");
        }
        else
        {
            _adminLog.Add(LogType.WGMentor, LogImpact.Low,
                $"Mentor visit: {visit.Mentor.ToString()} ended a mentor visit to ticket #{visit.Ticket} ({why})");
        }

        SendState(visit.Mentor);
        SendState(visit.Asker);
    }

    /// <summary>A short English reason for the admin log, from the notice's key.</summary>
    private static string LogReason(string reason)
    {
        const string prefix = "wg-mentor-return-";
        return reason.StartsWith(prefix) ? reason[prefix.Length..] : reason;
    }

    private void Clear()
    {
        _visits.Clear();
        _pending.Clear();
        _deniedUntil.Clear();
    }

    #endregion

    /// <summary>Tells one player where their visits stand, as mentor and as asker.</summary>
    private void SendState(NetUserId user)
    {
        if (!_players.TryGetSessionById(user, out var session) || session.Status != SessionStatus.InGame)
            return;

        var ev = new WGMentorVisitStateEvent
        {
            Pending = _pending.Where(p => p.Value.Mentor == user).Select(p => p.Key).ToList(),
        };

        foreach (var (ticketId, pending) in _pending)
        {
            if (!_help.Tickets.TryGetValue(ticketId, out var ticket) || ticket.Player != user)
                continue;

            ev.PromptTicket = ticketId;
            ev.PromptKind = pending.Kind;
            ev.PromptAnimal = pending.Kind == MentorVisitKind.Critter && pending.Critter != null
                                && _proto.TryIndex<WGMentorCritterPrototype>(pending.Critter, out var critter)
                ? Loc.GetString(critter.Animal)
                : "";
        }

        foreach (var visit in _visits.Values)
        {
            if (visit.Mentor == user)
            {
                ev.VisitingTicket = visit.Ticket;
                ev.VisitingKind = visit.Kind;
                ev.VisitingAsGhost = visit.Kind == MentorVisitKind.Watch && visit.Body == null;
            }

            if (visit.Asker != user)
                continue;

            if (visit.Kind == MentorVisitKind.Watch)
            {
                ev.Watched = true;
                ev.WatchedByStaff |= visit.ByStaff;
            }
            else
            {
                ev.CritterWithMe = true;
                ev.CritterByStaff |= visit.ByStaff;
                ev.CritterRiding = visit.Vessel is { } critter && _critters.IsRiding(critter);
            }
        }

        RaiseNetworkEvent(ev, session);
    }

    /// <summary>Sends the asker's state again, as after the critter climbs on or off.</summary>
    public void Refresh(EntityUid askerBody)
    {
        foreach (var visit in _visits.Values.Where(v => v.AskerBody == askerBody).ToList())
        {
            SendState(visit.Asker);
        }
    }

    private void Notify(NetUserId user, string text)
    {
        if (_players.TryGetSessionById(user, out var session))
            Notify(session, text);
    }

    private void Notify(ICommonSession session, string text)
    {
        if (session.Status != SessionStatus.Disconnected)
            _chat.DispatchServerMessage(session, text);
    }
}
