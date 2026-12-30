using System.Linq;
using Content.Server._EinsteinEngines.Language;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.Chat.Managers;
using Content.Server.Chat.Systems;
using Content.Server.GameTicking;
using Content.Server.Ghost;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Mind;
using Content.Shared._WG.RaceDiona;
using Content.Shared._WG.Voice;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.Emoting;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Content.Shared.Speech;
using Content.Shared.UserInterface;
using Content.Shared.Verbs;
using Robust.Server.GameObjects;
using Robust.Server.Player;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceDiona;

/// <summary>
/// The council: a Diona opens seats in its own body, and ghosts take them. A mind in a seat sees and hears what the body does, talks inside
/// the head or through the mouth, and can walk the nymph it is part of. How the body itself changes hands is in
/// WGCouncilSystem.Handover.
/// </summary>
public sealed partial class WGCouncilSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private GhostRoleSystem _ghostRoles = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IBanManager _bans = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private LanguageSystem _language = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private MindSystem _mind = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedJobSystem _jobs = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedRoleSystem _roles = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private WGBorrowedBodySystem _borrowed = default!;
    [Dependency] private WGCrowdSystem _crowd = default!;
    [Dependency] private WGDionaBodySystem _body = default!;
    [Dependency] private WGSentNymphSystem _sent = default!;

    private static readonly WGNymphPart[] Parts = [WGNymphPart.Stomach, WGNymphPart.Lungs];
    private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(1);

    /// <summary>When each player last died this round.</summary>
    private readonly Dictionary<NetUserId, TimeSpan> _deaths = new();

    /// <summary>Who was in a body last, for one that dies after its player has gone.</summary>
    private readonly Dictionary<EntityUid, NetUserId> _lastPlayers = new();

    private TimeSpan _nextCheck;

    /// <summary>Set while this system moves minds about, so their coming and going means nothing more.</summary>
    private bool _moving;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCouncilComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGCouncilComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
        SubscribeLocalEvent<WGCouncilComponent, DamageChangedEvent>(OnDamaged);
        SubscribeLocalEvent<WGCouncilComponent, CheckTargetedSpeechEvent>(OnBodySpeech);
        SubscribeLocalEvent<WGCouncilComponent, WGNymphSentEvent>(OnNymphSent);
        SubscribeLocalEvent<WGCouncilComponent, WGNymphRecallEvent>(OnNymphRecalled);
        SubscribeLocalEvent<WGCouncilComponent, BoundUserInterfaceMessageAttempt>(OnBodyMessage);
        SubscribeLocalEvent<WGCouncilComponent, WGCryoStoringEvent>(OnCryoStoring);
        Subs.BuiEvents<WGCouncilComponent>(WGCouncilUiKey.Body, subs =>
        {
            subs.Event<WGSeatOrderMessage>(OnSeatOrder);
            subs.Event<WGSpeakInwardMessage>(OnSpeakInward);
            subs.Event<WGOfferBodyMessage>(OnOffer);
            subs.Event<WGGiveBodyBackMessage>(OnGiveBack);
        });

        SubscribeLocalEvent<WGCouncilSeatComponent, BoundUserInterfaceMessageAttempt>(OnSeatMessage);
        SubscribeLocalEvent<WGCouncilSeatComponent, TakeGhostRoleEvent>(OnSeatTaken);
        SubscribeLocalEvent<WGCouncilSeatComponent, MindRemovedMessage>(OnSeatLeft);
        SubscribeLocalEvent<WGCouncilSeatComponent, CheckTargetedSpeechEvent>(OnSeatSpeech);
        SubscribeLocalEvent<WGCouncilSeatComponent, SpeakAttemptEvent>(OnSeatSpeakAttempt);
        SubscribeLocalEvent<WGCouncilSeatComponent, EmoteAttemptEvent>(OnSeatEmoteAttempt);
        SubscribeLocalEvent<WGCouncilSeatComponent, InteractionAttemptEvent>(OnSeatInteract);
        SubscribeLocalEvent<WGCouncilSeatComponent, UserOpenActivatableUIAttemptEvent>(OnSeatOpenUi);
        SubscribeLocalEvent<WGCouncilSeatComponent, WGSpeakAloudActionEvent>(OnSpeakAloud);
        SubscribeLocalEvent<WGCouncilSeatComponent, WGCouncilWindowActionEvent>(OnSeatWindow);
        SubscribeLocalEvent<WGWalkedNymphComponent, WGOpenEyesActionEvent>(OnWalkerReturns);
        SubscribeLocalEvent<WGWalkedNymphComponent, CheckTargetedSpeechEvent>(OnWalkerSpeech);
        SubscribeLocalEvent<WGWalkedNymphComponent, EmoteAttemptEvent>(OnWalkerEmoteAttempt);

        SubscribeLocalEvent<ExpandICChatRecipientsEvent>(OnExpandRecipients);
        SubscribeLocalEvent<MobStateChangedEvent>(OnAnyoneDied);
        SubscribeLocalEvent<PlayerDetachedEvent>(OnAnyoneLeft);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _deaths.Clear();
            _lastPlayers.Clear();
        });
        InitializeHandover();
    }

    private void OnMapInit(Entity<WGCouncilComponent> ent, ref MapInitEvent args)
    {
        _ui.SetUi(ent.Owner, WGCouncilUiKey.Body, new InterfaceData("WGCouncilBoundUserInterface"));
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _nextCheck)
            return;

        _nextCheck = now + CheckEvery;
        var due = new List<Entity<WGCouncilComponent>>();
        // A lender put away with the body gets it back too.
        var query = AllEntityQuery<WGCouncilComponent>();
        while (query.MoveNext(out var uid, out var council))
        {
            if (council.Seats.Count > 0 || council.LenderSeat != null || council.Orphaned)
                due.Add((uid, council));
        }

        foreach (var council in due)
        {
            if (TerminatingOrDeleted(council))
                continue;

            CheckLoan(council, now);
            foreach (var seat in council.Comp.Seats.Values.ToList())
            {
                if (TryComp<WGCouncilSeatComponent>(seat, out var comp) && comp.Nymph is { } nymph && !_sent.IsInReach(council, nymph))
                    LeaveNymph((seat, comp), "wg-diona-nymph-back-far");
            }

            UpdateWindow(council);
        }
    }

    #region Seats

    private void OnGetVerbs(Entity<WGCouncilComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (args.User != ent.Owner || !args.CanInteract)
            return;

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("wg-diona-council-verb"),
            Message = Loc.GetString("wg-diona-council-verb-message"),
            Act = () =>
            {
                UpdateWindow(ent);
                _ui.TryOpenUi(ent.Owner, WGCouncilUiKey.Body, ent);
            },
        });
    }

    /// <summary>The window is for whoever has the body, and nobody else can open it or send anything through it.</summary>
    private void OnBodyMessage(Entity<WGCouncilComponent> ent, ref BoundUserInterfaceMessageAttempt args)
    {
        if (args.UiKey is WGCouncilUiKey.Body && args.Actor != ent.Owner)
            args.Cancel();
    }

    /// <summary>So is the window of a seat.</summary>
    private void OnSeatMessage(Entity<WGCouncilSeatComponent> ent, ref BoundUserInterfaceMessageAttempt args)
    {
        if (args.UiKey is WGCouncilUiKey.Seat && args.Actor != ent.Owner)
            args.Cancel();
    }

    /// <summary>Whether a message comes from the one whose window it is. Every handler of both windows asks this first.</summary>
    private static bool IsOwn(EntityUid uid, BoundUserInterfaceMessage args)
    {
        return args.Actor == uid;
    }

    private void OnSeatOrder(Entity<WGCouncilComponent> ent, ref WGSeatOrderMessage args)
    {
        // Someone who has the body for a time doesn't run its council.
        if (!IsOwn(ent, args) || ent.Comp.LenderSeat != null || !Parts.Contains(args.Part))
            return;

        var seat = ent.Comp.Seats.TryGetValue(args.Part, out var uid) && TryComp<WGCouncilSeatComponent>(uid, out var comp)
            ? new Entity<WGCouncilSeatComponent>(uid, comp)
            : (Entity<WGCouncilSeatComponent>?) null;
        switch (args.Order)
        {
            case WGSeatOrder.Open when seat == null:
                TryOpenSeat(ent, args.Part);
                break;
            case WGSeatOrder.Empty when seat is { } taken:
                // Whose body it is always has a place in it.
                if (IsOwnersSeat(ent, taken))
                    _popup.PopupEntity(Loc.GetString("wg-diona-council-refuse-empty"), ent, ent);
                else
                    Empty(ent, taken);
                break;
            case WGSeatOrder.Hush when seat is { } loud:
                loud.Comp.HushedUntil = _timing.CurTime < loud.Comp.HushedUntil ? TimeSpan.Zero : _timing.CurTime + ent.Comp.HushTime;
                _popup.PopupEntity(Loc.GetString(loud.Comp.HushedUntil > _timing.CurTime ? "wg-diona-council-hushed" : "wg-diona-council-unhushed"), loud, loud);
                break;
            case WGSeatOrder.Walk when seat is { } walker:
                walker.Comp.Walks = !walker.Comp.Walks;
                break;
        }

        UpdateWindow(ent);
    }

    /// <summary>Opens a seat for a ghost, or tells the Diona why it can't.</summary>
    public bool TryOpenSeat(Entity<WGCouncilComponent> ent, WGNymphPart part)
    {
        if (!_mobState.IsAlive(ent) || ent.Comp.Seats.ContainsKey(part))
            return false;

        if (FoughtLately(ent))
        {
            _popup.PopupEntity(Loc.GetString("wg-diona-council-refuse-fight"), ent, ent);
            return false;
        }

        var seat = MakeSeat(ent, ent.Comp.Seat, part);
        if (TryComp<GhostRoleComponent>(seat, out var role))
        {
            role.RoleName = Name(seat);
            role.RoleDescription = Loc.GetString("wg-diona-council-role-description", ("body", Name(ent)));
            role.RoleRules = Loc.GetString("wg-diona-council-role-rules");
        }

        ent.Comp.Seats[part] = seat;
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(ent):player} opened a council seat for ghosts, {ToPrettyString(seat):entity}");
        return true;
    }

    private bool IsOwnersSeat(Entity<WGCouncilComponent> ent, EntityUid seat)
    {
        return _borrowed.OwnerOf(ent) is { } owner && _mind.TryGetMind(seat, out _, out var mind) && mind.UserId == owner;
    }

    /// <summary>Whether a player is in a body that isn't theirs alone, or sits in someone's: not one to be made an antagonist.</summary>
    public bool IsHandedOver(EntityUid uid)
    {
        if (HasComp<WGWalkedNymphComponent>(uid))
            return true;

        // Looking through a nymph, they are still whoever's body they left standing.
        if (TryComp<WGSentNymphComponent>(uid, out var nymph) && HasComp<WGCouncilComponent>(nymph.Body))
            uid = nymph.Body;

        return HasComp<WGCouncilSeatComponent>(uid) || HasComp<WGBorrowedBodyComponent>(uid) || CompOrNull<WGCouncilComponent>(uid)?.LenderSeat != null;
    }

    private bool FoughtLately(Entity<WGCouncilComponent> ent)
    {
        return ent.Comp.LastHurt != TimeSpan.MinValue && _timing.CurTime < ent.Comp.LastHurt + ent.Comp.FightWait;
    }

    private Entity<WGCouncilSeatComponent> MakeSeat(Entity<WGCouncilComponent> ent, string prototype, WGNymphPart? part)
    {
        var seat = SpawnAtPosition(prototype, Transform(ent).Coordinates);
        var comp = Comp<WGCouncilSeatComponent>(seat);
        comp.Body = ent;
        comp.Part = part;
        _meta.SetEntityName(seat, Loc.GetString($"wg-diona-council-name-{part?.ToString().ToLowerInvariant() ?? "head"}", ("body", Name(ent))));
        var container = _containers.EnsureContainer<Container>(ent, WGCouncilComponent.Container);
        container.OccludesLight = false;
        container.ShowContents = false;
        _containers.Insert(seat, container, force: true);

        if (TryComp<LanguageKnowledgeComponent>(ent, out var knows))
        {
            var knowledge = EnsureComp<LanguageKnowledgeComponent>(seat);
            knowledge.SpokenLanguages = new(knows.SpokenLanguages);
            knowledge.UnderstoodLanguages = new(knows.UnderstoodLanguages);
            _language.UpdateEntityLanguages(seat);
        }

        // Its own voice, and still wood.
        var voice = EnsureComp<SpeechVoiceComponent>(seat);
        voice.Voice = new SpeechVoice { Pitch = part == WGNymphPart.Stomach ? 0.65f : part == WGNymphPart.Lungs ? 1.5f : 1f, Filter = SpeechVoiceFilter.Plant };
        Dirty(seat, voice);

        foreach (var action in comp.Actions)
        {
            _actions.AddAction(seat, action);
        }

        _ui.SetUi(seat, WGCouncilUiKey.Seat, new InterfaceData("WGCouncilSeatBoundUserInterface"));
        return (seat, comp);
    }

    /// <summary>Sends whoever is in a seat back to the ghosts, and closes it.</summary>
    private void Empty(Entity<WGCouncilComponent> ent, Entity<WGCouncilSeatComponent> seat)
    {
        if (ent.Comp.BorrowerSeat == seat.Owner)
            EndLoan(ent, null);

        LeaveNymph(seat, null);
        Forget(ent, seat);
        // The mind system makes a ghost of a mind whose entity goes.
        Del(seat);
    }

    private void Forget(Entity<WGCouncilComponent> ent, EntityUid seat)
    {
        foreach (var (part, uid) in ent.Comp.Seats.ToList())
        {
            if (uid != seat)
                continue;

            ent.Comp.Seats.Remove(part);
            if (ent.Comp.OfferedTo == part)
                ent.Comp.OfferedTo = null;
        }

        if (ent.Comp.Former == seat)
            ent.Comp.Former = null;
    }

    /// <summary>Every seat is emptied: the body is dead or in pieces, and what lived in it is a ghost.</summary>
    private void EmptyAll(Entity<WGCouncilComponent> ent)
    {
        foreach (var uid in ent.Comp.Seats.Values.ToList())
        {
            if (TryComp<WGCouncilSeatComponent>(uid, out var seat))
                Empty(ent, (uid, seat));
        }
    }

    /// <summary>Nobody is put away with someone else's body: the seats are emptied first, and closed to ghosts.</summary>
    private void OnCryoStoring(Entity<WGCouncilComponent> ent, ref WGCryoStoringEvent args)
    {
        EndLoan(ent, null);
        EmptyAll(ent);
    }

    private void OnSeatTaken(Entity<WGCouncilSeatComponent> ent, ref TakeGhostRoleEvent args)
    {
        if (args.TookRole || !TryComp<GhostRoleComponent>(ent, out var role) || TryComp<MindContainerComponent>(ent, out var mind) && mind.HasMind
            || !TryComp<WGCouncilComponent>(ent.Comp.Body, out var council))
            return;

        if (DiedLately(args.Player.UserId, council))
        {
            _chat.DispatchServerMessage(args.Player, Loc.GetString("wg-diona-council-refuse-died"));
            return;
        }

        _ghostRoles.GhostRoleInternalCreateMindAndTransfer(args.Player, ent, ent, role);
        _ghostRoles.UnregisterGhostRole((ent, role));
        args.TookRole = true;
        _popup.PopupEntity(Loc.GetString("wg-diona-council-joined", ("name", Name(ent))), ent.Comp.Body, ent.Comp.Body, PopupType.Medium);
    }

    private bool DiedLately(NetUserId user, WGCouncilComponent council)
    {
        return _deaths.TryGetValue(user, out var died) && _timing.CurTime < died + council.DeathWait;
    }

    private void OnAnyoneDied(MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead)
            return;

        // Whoever lived in it, there or only out of it. A nymph someone looks through, or a coat of three, is no life of theirs.
        if (TryComp<ActorComponent>(args.Target, out var actor) && !OwnsAnother(actor.PlayerSession.UserId, args.Target))
            _deaths[actor.PlayerSession.UserId] = _timing.CurTime;
        if (_mind.TryGetMind(args.Target, out _, out var mind) && mind.UserId is { } user)
            _deaths[user] = _timing.CurTime;
        // Nobody in it: it is still the death of whoever left it to die.
        else if (actor == null && _lastPlayers.TryGetValue(args.Target, out var gone))
            _deaths[gone] = _timing.CurTime;

        _lastPlayers.Remove(args.Target);
    }

    private void OnAnyoneLeft(PlayerDetachedEvent args)
    {
        // Someone who only had it on loan, or only looked through it, leaves no life behind.
        if (!_moving && !OwnsAnother(args.Player.UserId, args.Entity) && HasComp<MobStateComponent>(args.Entity) && !_mobState.IsDead(args.Entity) && !IsHandedOver(args.Entity))
            _lastPlayers[args.Entity] = args.Player.UserId;
    }

    /// <summary>Whether a player's mind belongs to another body than the one they are in.</summary>
    private bool OwnsAnother(NetUserId user, EntityUid uid)
    {
        return _mind.TryGetMind(user, out _, out var mind) && mind.OwnedEntity is { } own && own != uid;
    }

    /// <summary>A mind left its seat by itself, as a ghost or for another body.</summary>
    private void OnSeatLeft(Entity<WGCouncilSeatComponent> ent, ref MindRemovedMessage args)
    {
        if (_moving || TerminatingOrDeleted(ent) || !TryComp<WGCouncilComponent>(ent.Comp.Body, out var council))
            return;

        var body = new Entity<WGCouncilComponent>(ent.Comp.Body, council);
        if (council.BorrowerSeat == ent.Owner)
            EndLoan(body, null);

        Forget(body, ent);
        QueueDel(ent);
        _popup.PopupEntity(Loc.GetString("wg-diona-council-left", ("name", Name(ent))), body, body);
    }

    private void OnDamaged(Entity<WGCouncilComponent> ent, ref DamageChangedEvent args)
    {
        if (args.DamageDelta is { } delta && DamageSpecifier.GetPositive(delta).GetTotal() >= 1)
            ent.Comp.LastHurt = _timing.CurTime;
    }

    #endregion

    #region Talking

    /// <summary>Everyone who hears what is said inside the head.</summary>
    private void AddInside(Entity<WGCouncilComponent> ent, List<EntityUid> targets)
    {
        targets.Add(ent);
        targets.AddRange(ent.Comp.Seats.Values);
        if (ent.Comp.LenderSeat is { } lender)
            targets.Add(lender);
        foreach (var seat in ent.Comp.Seats.Values)
        {
            if (CompOrNull<WGCouncilSeatComponent>(seat)?.Nymph is { } nymph)
                targets.Add(nymph);
        }
    }

    private void OnSpeakInward(Entity<WGCouncilComponent> ent, ref WGSpeakInwardMessage args)
    {
        if (!IsOwn(ent, args))
            return;

        ent.Comp.Inward = !ent.Comp.Inward;
        _popup.PopupEntity(Loc.GetString(ent.Comp.Inward ? "wg-diona-council-inward" : "wg-diona-council-outward"), ent, ent);
        UpdateWindow(ent);
    }

    private void OnBodySpeech(Entity<WGCouncilComponent> ent, ref CheckTargetedSpeechEvent args)
    {
        if (ent.Comp.Inward && (ent.Comp.Seats.Count > 0 || ent.Comp.LenderSeat != null))
            AddInside(ent, args.Targets);
    }

    private void OnSeatSpeech(Entity<WGCouncilSeatComponent> ent, ref CheckTargetedSpeechEvent args)
    {
        if (Silence(ent, ent, args))
            return;

        if (!ent.Comp.Aloud && TryComp<WGCouncilComponent>(ent.Comp.Body, out var council))
            AddInside((ent.Comp.Body, council), args.Targets);
    }

    /// <summary>A hushed mind is hushed in the nymph it walks too.</summary>
    private void OnWalkerSpeech(Entity<WGWalkedNymphComponent> ent, ref CheckTargetedSpeechEvent args)
    {
        if (TryComp<WGCouncilSeatComponent>(ent.Comp.Seat, out var seat))
            Silence((ent.Comp.Seat, seat), ent, args);
    }

    private void OnWalkerEmoteAttempt(Entity<WGWalkedNymphComponent> ent, ref EmoteAttemptEvent args)
    {
        if (TryComp<WGCouncilSeatComponent>(ent.Comp.Seat, out var seat) && IsHushed((ent.Comp.Seat, seat)))
            args.Cancel();
    }

    private bool Silence(Entity<WGCouncilSeatComponent> seat, EntityUid speaker, CheckTargetedSpeechEvent args)
    {
        if (!IsHushed(seat))
            return false;

        args.WgSilenced = true;
        _popup.PopupEntity(Loc.GetString("wg-diona-council-refuse-hushed"), speaker, speaker);
        return true;
    }

    private void OnSeatSpeakAttempt(Entity<WGCouncilSeatComponent> ent, ref SpeakAttemptEvent args)
    {
        // It has no mouth but the body's.
        if (IsHushed(ent) || ent.Comp.Aloud && !_blocker.CanSpeak(ent.Comp.Body))
            args.Cancel();
    }

    /// <summary>What is typed as an emote is told inside the head. One off the wheel would be seen and heard outside, from nobody.</summary>
    private void OnSeatEmoteAttempt(Entity<WGCouncilSeatComponent> ent, ref EmoteAttemptEvent args)
    {
        args.Cancel();
    }

    private bool IsHushed(Entity<WGCouncilSeatComponent> ent)
    {
        return _timing.CurTime < ent.Comp.HushedUntil;
    }

    private void OnSpeakAloud(Entity<WGCouncilSeatComponent> ent, ref WGSpeakAloudActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        ent.Comp.Aloud = !ent.Comp.Aloud;
        _popup.PopupEntity(Loc.GetString(ent.Comp.Aloud ? "wg-diona-council-aloud" : "wg-diona-council-inside"), ent, ent);
    }

    /// <summary>What a seat says aloud comes out of the body's mouth, so the bubble is over the body.</summary>
    private void OnExpandRecipients(ExpandICChatRecipientsEvent args)
    {
        if (!TryComp<WGCouncilSeatComponent>(args.Source, out var seat))
            return;

        foreach (var (session, data) in args.Recipients.ToList())
        {
            args.Recipients[session] = data with { BubbleSource = seat.Body };
        }
    }

    private void OnSeatInteract(Entity<WGCouncilSeatComponent> ent, ref InteractionAttemptEvent args)
    {
        if (args.Target is { } target && target != ent.Owner)
            args.Cancelled = true;
    }

    private void OnSeatOpenUi(Entity<WGCouncilSeatComponent> ent, ref UserOpenActivatableUIAttemptEvent args)
    {
        args.Cancel();
    }

    #endregion

    #region Walking a nymph

    private void OnNymphSent(Entity<WGCouncilComponent> ent, ref WGNymphSentEvent args)
    {
        if (args.Handled || !ent.Comp.Seats.TryGetValue(args.Part, out var uid) || !TryComp<WGCouncilSeatComponent>(uid, out var seat) || !seat.Walks
            || ent.Comp.BorrowerSeat == uid || !_mind.TryGetMind(uid, out var mindId, out var mind) || mind.VisitingEntity != null || !IsConnected(mind))
            return;

        _mind.Visit(mindId, args.Nymph, mind);
        if (mind.VisitingEntity != args.Nymph)
            return;

        seat.Nymph = args.Nymph;
        EnsureComp<WGWalkedNymphComponent>(args.Nymph).Seat = uid;
        _popup.PopupEntity(Loc.GetString("wg-diona-council-walks"), args.Nymph, args.Nymph, PopupType.Medium);
        args.Handled = true;
    }

    private void OnNymphRecalled(Entity<WGCouncilComponent> ent, ref WGNymphRecallEvent args)
    {
        if (TryComp<WGWalkedNymphComponent>(args.Nymph, out var walked) && TryComp<WGCouncilSeatComponent>(walked.Seat, out var seat))
            LeaveNymph((walked.Seat, seat), null);
    }

    private void OnWalkerReturns(Entity<WGWalkedNymphComponent> ent, ref WGOpenEyesActionEvent args)
    {
        if (TryComp<WGCouncilSeatComponent>(ent.Comp.Seat, out var seat))
            LeaveNymph((ent.Comp.Seat, seat), null);
    }

    /// <summary>Brings a mind back to its seat from the nymph it walks. The nymph stays where it is.</summary>
    private void LeaveNymph(Entity<WGCouncilSeatComponent> seat, string? reason)
    {
        if (seat.Comp.Nymph is not { } nymph)
            return;

        seat.Comp.Nymph = null;
        if (_mind.TryGetMind(seat, out var mindId, out var mind) && mind.VisitingEntity == nymph)
            _mind.UnVisit(mindId, mind);

        if (!TerminatingOrDeleted(nymph))
        {
            RemComp<WGWalkedNymphComponent>(nymph);
            DropVisit(nymph);
        }

        if (reason != null)
            _popup.PopupEntity(Loc.GetString(reason), seat, seat, PopupType.MediumCaution);
    }

    /// <summary>Leaving only marks the visit for removal, and until it is gone nobody else can visit.</summary>
    private void DropVisit(EntityUid uid)
    {
        if (!TerminatingOrDeleted(uid) && TryComp<VisitingMindComponent>(uid, out var visit) && visit.MindId == null)
            RemComp(uid, visit);
    }

    #endregion

    #region Windows

    private void UpdateWindow(Entity<WGCouncilComponent> ent)
    {
        if (TerminatingOrDeleted(ent) || !_ui.HasUi(ent, WGCouncilUiKey.Body))
            return;

        var seats = new List<WGSeatInfo>();
        var owner = _borrowed.OwnerOf(ent);
        var passed = owner != null && _mind.TryGetMind(ent, out _, out var now) && now.UserId != owner;
        foreach (var part in Parts)
        {
            if (!ent.Comp.Seats.TryGetValue(part, out var uid) || !TryComp<WGCouncilSeatComponent>(uid, out var seat))
            {
                seats.Add(new WGSeatInfo(part, WGSeatStatus.Closed, false, false, false, false));
                continue;
            }

            var taken = TryComp<MindContainerComponent>(uid, out var mind) && mind.HasMind;
            seats.Add(new WGSeatInfo(part, taken ? WGSeatStatus.Taken : WGSeatStatus.Open, IsHushed((uid, seat)), seat.Walks,
                IsOwnersSeat(ent, uid), taken && (!passed || IsOwnersSeat(ent, uid))));
        }

        _ui.SetUiState(ent.Owner, WGCouncilUiKey.Body, new WGCouncilState(seats, ent.Comp.LenderSeat != null, ent.Comp.Inward, ent.Comp.OfferedTo));
    }

    private void UpdateSeatWindow(Entity<WGCouncilSeatComponent> ent)
    {
        if (!TryComp<WGCouncilComponent>(ent.Comp.Body, out var council))
            return;

        var offered = council.OfferedTo != null && council.OfferedTo == ent.Comp.Part;
        _ui.SetUiState(ent.Owner, WGCouncilUiKey.Seat, new WGCouncilSeatState(Name(ent.Comp.Body), offered, council.OfferedForGood, council.OfferedMinutes,
            council.LenderSeat == ent.Owner));
    }

    private void OnSeatWindow(Entity<WGCouncilSeatComponent> ent, ref WGCouncilWindowActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        UpdateSeatWindow(ent);
        _ui.TryOpenUi(ent.Owner, WGCouncilUiKey.Seat, ent);
    }

    #endregion
}
