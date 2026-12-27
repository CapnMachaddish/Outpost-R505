using System.Linq;
using Content.Server.Body.Components;
using Content.Server.GameTicking;
using Content.Server.Ghost;
using Content.Server.Mind;
using Content.Shared._WG.RaceDiona;
using Content.Shared.Database;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Popups;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Player;

namespace Content.Server._WG.RaceDiona;

/// <summary>
/// How the body changes hands. Lent for a time, nobody's mind moves: the body stays its owner's, who visits a seat, and the borrower visits the
/// body. So the job, the goals and everything else that goes with a mind stay where they were, and whatever ends it puts both back. Given
/// for good, the two minds trade places. Either way WGBorrowedBodySystem shuts what belongs to the owner as a player.
/// </summary>
public sealed partial class WGCouncilSystem
{
    private void InitializeHandover()
    {
        SubscribeLocalEvent<WGCouncilComponent, MindUnvisitedMessage>(OnBodyUnvisited);
        SubscribeLocalEvent<WGCouncilComponent, MindRemovedMessage>(OnBodyLeft);
        SubscribeLocalEvent<WGCouncilComponent, MobStateChangedEvent>(OnBodyState);
        SubscribeLocalEvent<WGCouncilComponent, ContainerGettingInsertedAttemptEvent>(OnBodyInserted);
        // Ahead of the snapshot a gibbed Diona is remembered by, which is to be of its owner's body.
        SubscribeLocalEvent<WGCouncilComponent, BeforeGibbedEvent>(OnBodyGibbed, before: [typeof(WGGestaltSystem)]);
        // Ahead of the mind system, which would leave each player in whatever they are visiting.
        SubscribeLocalEvent<WGCouncilComponent, EntityTerminatingEvent>(OnBodyTerminating, before: [typeof(MindSystem)]);
        SubscribeLocalEvent<WGCouncilSeatComponent, EntityTerminatingEvent>(OnSeatTerminating, before: [typeof(MindSystem)]);
        SubscribeLocalEvent<WGCouncilSeatComponent, MindUnvisitedMessage>(OnSeatUnvisited);
        SubscribeLocalEvent<WGCouncilSeatComponent, WGTakeBodyBackActionEvent>(OnTakeBackAction);
        Subs.BuiEvents<WGCouncilSeatComponent>(WGCouncilUiKey.Seat, subs =>
        {
            subs.Event<WGAnswerOfferMessage>(OnAnswer);
            subs.Event<WGTakeBodyBackMessage>(OnTakeBack);
        });
        SubscribeLocalEvent<GhostAttemptHandleEvent>(OnGhostAttempt);
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevel);
    }

    private bool IsConnected(MindComponent mind)
    {
        return _players.TryGetSessionById(mind.UserId, out var session) && session.Status != SessionStatus.Disconnected;
    }

    #region Offering

    private void OnOffer(Entity<WGCouncilComponent> ent, ref WGOfferBodyMessage args)
    {
        if (!IsOwn(ent, args) || !args.ForGood && !ent.Comp.Times.Contains(args.Minutes) || !ent.Comp.Seats.TryGetValue(args.Part, out var uid)
            || !TryComp<WGCouncilSeatComponent>(uid, out var seat))
            return;

        if (WhyNotHandOver(ent, uid, args.ForGood) is { } refusal)
        {
            _popup.PopupEntity(Loc.GetString(refusal), ent, ent, PopupType.MediumCaution);
            return;
        }

        ent.Comp.OfferedTo = args.Part;
        ent.Comp.OfferedMinutes = args.Minutes;
        ent.Comp.OfferedForGood = args.ForGood;
        ent.Comp.OfferUntil = _timing.CurTime + ent.Comp.OfferTime;
        UpdateSeatWindow((uid, seat));
        _ui.TryOpenUi(uid, WGCouncilUiKey.Seat, uid);
        _popup.PopupEntity(Loc.GetString("wg-diona-council-offered"), uid, uid, PopupType.Medium);
        UpdateWindow(ent);
    }

    private void OnAnswer(Entity<WGCouncilSeatComponent> ent, ref WGAnswerOfferMessage args)
    {
        if (!IsOwn(ent, args) || !TryComp<WGCouncilComponent>(ent.Comp.Body, out var council) || council.OfferedTo == null || council.OfferedTo != ent.Comp.Part)
            return;

        var body = new Entity<WGCouncilComponent>(ent.Comp.Body, council);
        var forGood = council.OfferedForGood;
        var minutes = council.OfferedMinutes;
        var late = _timing.CurTime >= council.OfferUntil;
        council.OfferedTo = null;
        _ui.CloseUi(ent.Owner, WGCouncilUiKey.Seat);
        if (!args.Yes || late)
        {
            _popup.PopupEntity(Loc.GetString("wg-diona-council-declined"), body, body);
            UpdateWindow(body);
            return;
        }

        // Much can change while someone reads.
        if (WhyNotHandOver(body, ent, forGood) is { } refusal)
        {
            _popup.PopupEntity(Loc.GetString(refusal), body, body, PopupType.MediumCaution);
            _popup.PopupEntity(Loc.GetString("wg-diona-council-refuse-now"), ent, ent);
            return;
        }

        if (forGood)
            GiveForGood(body, ent);
        else
            Lend(body, ent, minutes == 0 ? null : TimeSpan.FromMinutes(minutes));
    }

    /// <summary>Why a body can't pass to a mind in a seat, or null if it can.</summary>
    public string? WhyNotHandOver(Entity<WGCouncilComponent> ent, EntityUid seat, bool forGood)
    {
        if (ent.Comp.LenderSeat != null || _ticker.RunLevel != GameRunLevel.InRound)
            return "wg-diona-council-refuse-now";

        // Not into cuffs, a fall or a fight.
        if (!_body.IsFree(ent) || HasComp<WGNymphAwayComponent>(ent))
            return "wg-diona-council-refuse-body";

        if (FoughtLately(ent))
            return "wg-diona-council-refuse-fight";

        // A hand holds no card that could be let go of.
        if (_hands.EnumerateHeld(ent.Owner).Any(_borrowed.Carries))
            return "wg-diona-council-refuse-holding";

        if (!_mind.TryGetMind(ent, out var mindId, out var mind) || mind.UserId == null || mind.VisitingEntity != null)
            return "wg-diona-council-refuse-now";

        // What an antagonist is and has to do is told to one player.
        if (_roles.MindIsAntagonist(mindId))
            return "wg-diona-council-refuse-antag";

        if (!_mind.TryGetMind(seat, out _, out var other) || other.UserId is not { } user || other.VisitingEntity != null || !IsConnected(other))
            return "wg-diona-council-refuse-seat";

        // Its own player needs no leave to have it back, and nobody else can pass it on.
        if (_borrowed.OwnerOf(ent) is { } owner)
        {
            if (owner == user)
                return null;

            if (owner != mind.UserId)
                return "wg-diona-council-refuse-not-yours";
        }

        if (DiedLately(user, ent.Comp))
            return "wg-diona-council-refuse-died-other";

        return JobOf(ent, mindId) is { } job && _bans.GetJobBans(user) is { } bans && bans.Any(ban => ban.Id == job)
            ? "wg-diona-council-refuse-banned"
            : null;
    }

    /// <summary>The job that goes with a body: its mind's, or that of whoever gave it away.</summary>
    private string? JobOf(Entity<WGCouncilComponent> ent, EntityUid mindId)
    {
        if (_jobs.MindTryGetJobId(mindId, out var job) && job != null)
            return job.Value.Id;

        return ent.Comp.Former is { } former && _mind.TryGetMind(former, out var formerId, out _) && _jobs.MindTryGetJobId(formerId, out job) ? job?.Id : null;
    }

    #endregion

    #region For a time

    /// <summary>
    /// Puts a mind in charge of the body for a time, or until it is taken back, and its owner in a seat of their own.
    /// </summary>
    public bool Lend(Entity<WGCouncilComponent> ent, EntityUid seat, TimeSpan? time)
    {
        if (!_mind.TryGetMind(ent, out var ownerId, out var owner) || owner.UserId is not { } user || !_mind.TryGetMind(seat, out var borrowerId, out var borrower))
            return false;

        var lender = MakeSeat(ent, ent.Comp.OwnSeat, null);
        _actions.AddAction(lender, lender.Comp.TakeBackAction);
        ent.Comp.LenderSeat = lender;
        ent.Comp.BorrowerSeat = seat;
        ent.Comp.LentUntil = _timing.CurTime + time;
        ent.Comp.Inward = false;

        // Shut before anyone else is in the body.
        ent.Comp.OwnerUser ??= _borrowed.OwnerOf(ent) ?? user;
        _borrowed.Lend(ent, ent.Comp.OwnerUser.Value);

        _moving = true;
        _mind.Visit(ownerId, lender, owner);
        if (owner.VisitingEntity == lender.Owner)
            _mind.Visit(borrowerId, ent, borrower);
        _moving = false;
        if (borrower.VisitingEntity != ent.Owner)
        {
            EndLoan(ent, "wg-diona-council-refuse-now");
            return false;
        }

        // Its own player borrowing it back has everything again.
        if (borrower.UserId is { } now && _borrowed.BelongsTo(ent, now))
            _borrowed.GiveBack(ent);

        _borrowed.RefreshConsent(ent);
        _popup.PopupEntity(Loc.GetString("wg-diona-council-lent-lender"), lender, lender, PopupType.Large);
        _popup.PopupEntity(Loc.GetString("wg-diona-council-lent-borrower"), ent, ent, PopupType.Large);
        _adminLog.Add(LogType.Mind, LogImpact.Medium,
            $"{ToPrettyString(ent):player} of {owner.UserId?.ToString() ?? "nobody"} was lent to {borrower.UserId?.ToString() ?? "nobody"} for {time?.TotalMinutes.ToString("0") ?? "any number of"} minutes");
        return true;
    }

    /// <summary>
    /// Ends a loan, whatever ended it: the borrower goes back to their seat, and then the owner to their body. Does nothing if there is none.
    /// </summary>
    private void EndLoan(Entity<WGCouncilComponent> ent, string? reason)
    {
        if (ent.Comp.LenderSeat is not { } lender)
            return;

        var borrowerSeat = ent.Comp.BorrowerSeat;
        ent.Comp.LenderSeat = null;
        ent.Comp.BorrowerSeat = null;
        ent.Comp.LentUntil = null;
        ent.Comp.Inward = false;
        _ui.CloseUserUis(ent.Owner);

        _moving = true;
        // The borrower first: the owner can't come to a body someone else is attached to.
        var borrower = borrowerSeat is { } seat && _mind.TryGetMind(seat, out var borrowerId, out var other) ? other : null;
        if (borrower != null && borrower.VisitingEntity == ent.Owner)
            _mind.UnVisit(_mind.GetMind(borrowerSeat!.Value)!.Value, borrower);
        DropVisit(ent);

        if (_mind.TryGetMind(ent, out var ownerId, out var owner))
        {
            // A borrower on their way out is still attached until whoever moves them is done.
            if (TryComp<ActorComponent>(ent, out var actor) && actor.PlayerSession.UserId != owner.UserId)
                _players.SetAttachedEntity(actor.PlayerSession, borrowerSeat is { } place && !TerminatingOrDeleted(place) ? place : null);

            if (owner.VisitingEntity == lender)
                _mind.UnVisit(ownerId, owner);
            // Already on their way out of the seat when this was called: the body is free only now.
            if (owner.VisitingEntity == null && !TerminatingOrDeleted(ent) && _players.TryGetSessionById(owner.UserId, out var session)
                && session.AttachedEntity != ent.Owner)
                _players.SetAttachedEntity(session, ent);
        }

        _moving = false;
        if (!TerminatingOrDeleted(ent))
        {
            Settle(ent);
            _popup.PopupEntity(Loc.GetString(reason ?? "wg-diona-council-back"), ent, ent, PopupType.Medium);
        }

        if (borrowerSeat is { } back && !TerminatingOrDeleted(back))
            _popup.PopupEntity(Loc.GetString("wg-diona-council-back-borrower"), back, back, PopupType.Medium);
        QueueDel(lender);
        _adminLog.Add(LogType.Mind, LogImpact.Medium, $"{ToPrettyString(ent):player} is no longer lent, and back with {owner?.UserId?.ToString() ?? "nobody"}");
        UpdateWindow(ent);
    }

    /// <summary>Opens or shuts what belongs to the body's own player, by who has it now.</summary>
    private void Settle(Entity<WGCouncilComponent> ent)
    {
        if (!_mind.TryGetMind(ent, out _, out var mind) || mind.UserId is not { } user)
            return;

        if (_borrowed.BelongsTo(ent, user))
            _borrowed.GiveBack(ent);
        else if (ent.Comp.OwnerUser is { } owner && owner != user)
            _borrowed.Lend(ent, owner);

        _borrowed.RefreshConsent(ent);
    }

    /// <summary>What ends a loan or an offer by itself, and a body that was given away and left.</summary>
    private void CheckLoan(Entity<WGCouncilComponent> ent, TimeSpan now)
    {
        if (ent.Comp.OfferedTo != null && now >= ent.Comp.OfferUntil)
            ent.Comp.OfferedTo = null;

        if (ent.Comp.LenderSeat != null)
        {
            if (now >= ent.Comp.LentUntil)
                EndLoan(ent, "wg-diona-council-back-time");
            else if (!_mind.TryGetMind(ent, out _, out var owner) || !IsConnected(owner) || ent.Comp.BorrowerSeat is not { } seat
                     || !_mind.TryGetMind(seat, out _, out var borrower) || !IsConnected(borrower) || borrower.VisitingEntity != ent.Owner)
                EndLoan(ent, "wg-diona-council-back-gone");
        }

        if (!ent.Comp.Orphaned)
            return;

        // Set aside, as a body someone was changed out of is, its mind may yet return to it. Nor does anyone wake up in one that is dying
        // or that an admin is in. It is looked at again every time.
        if (Paused(ent) || ent.Comp.Former != null && (!_mobState.IsAlive(ent) || HasComp<ActorComponent>(ent)))
            return;

        if (_mind.TryGetMind(ent, out _, out _) || ent.Comp.Former is not { } former || !_mind.TryGetMind(former, out var formerId, out var mind))
        {
            ent.Comp.Orphaned = false;
            return;
        }

        _moving = true;
        _mind.TransferTo(formerId, ent, mind: mind);
        _moving = false;
        ent.Comp.Orphaned = mind.OwnedEntity != ent.Owner;
        if (ent.Comp.Orphaned)
            return;

        _crowd.PassOn(ent.Comp.LeftBy, formerId);
        Forget(ent, former);
        QueueDel(former);
        Settle(ent);
        _popup.PopupEntity(Loc.GetString("wg-diona-council-back-orphaned"), ent, ent, PopupType.Large);
        _adminLog.Add(LogType.Mind, LogImpact.Medium, $"{ToPrettyString(ent):player} was left, and is back with {mind.UserId?.ToString() ?? "nobody"}");
    }

    private void OnGiveBack(Entity<WGCouncilComponent> ent, ref WGGiveBodyBackMessage args)
    {
        if (IsOwn(ent, args))
            EndLoan(ent, null);
    }

    private void OnTakeBack(Entity<WGCouncilSeatComponent> ent, ref WGTakeBodyBackMessage args)
    {
        if (IsOwn(ent, args))
            TakeBack(ent);
    }

    private void OnTakeBackAction(Entity<WGCouncilSeatComponent> ent, ref WGTakeBodyBackActionEvent args)
    {
        args.Handled = true;
        TakeBack(ent);
    }

    private void TakeBack(EntityUid seat)
    {
        if (LoanOf(seat) is { } body)
            EndLoan(body, null);
    }

    /// <summary>The body whose lender or borrower an entity is, if it is lent.</summary>
    private Entity<WGCouncilComponent>? LoanOf(EntityUid uid)
    {
        var body = CompOrNull<WGCouncilSeatComponent>(uid)?.Body ?? uid;
        return TryComp<WGCouncilComponent>(body, out var council) && council.LenderSeat != null && (body == uid || council.LenderSeat == uid || council.BorrowerSeat == uid)
            ? (body, council)
            : null;
    }

    #endregion

    #region For good

    /// <summary>The mind in a seat gets the body for the rest of the round, and whoever had it gets the seat.</summary>
    public void GiveForGood(Entity<WGCouncilComponent> ent, Entity<WGCouncilSeatComponent> seat)
    {
        if (seat.Comp.Part is not { } part || !_mind.TryGetMind(ent, out var oldId, out var old) || old.UserId is not { } oldUser
            || !_mind.TryGetMind(seat, out var newId, out var next))
            return;

        ent.Comp.OwnerUser ??= _borrowed.OwnerOf(ent) ?? oldUser;
        _borrowed.Lend(ent, ent.Comp.OwnerUser.Value);
        var place = MakeSeat(ent, ent.Comp.OwnSeat, part);
        _moving = true;
        _mind.TransferTo(oldId, place, createGhost: false, mind: old);
        _mind.TransferTo(newId, ent, mind: next);
        _moving = false;
        ent.Comp.Orphaned = false;
        _crowd.PassOn(oldId, newId);
        next.CharacterName = Name(ent);
        Dirty(newId, next);

        ent.Comp.Inward = false;
        ent.Comp.Seats[part] = place;
        ent.Comp.Former = place;
        Del(seat);
        Settle(ent);
        // Its own player gave it away once, and has it again.
        if (!HasComp<WGBorrowedBodyComponent>(ent))
            ent.Comp.Former = null;

        _popup.PopupEntity(Loc.GetString("wg-diona-council-given-new"), ent, ent, PopupType.Large);
        _popup.PopupEntity(Loc.GetString("wg-diona-council-given-old"), place, place, PopupType.Large);
        _adminLog.Add(LogType.Mind, LogImpact.High, $"{ToPrettyString(ent):player} was given for good by {oldUser} to {next.UserId?.ToString() ?? "nobody"}");
        UpdateWindow(ent);
    }

    /// <summary>Whoever was given the body left it for good, as a ghost or for another. It goes back to the one who gave it.</summary>
    private void OnBodyLeft(Entity<WGCouncilComponent> ent, ref MindRemovedMessage args)
    {
        // Not now: a mind is on its way somewhere.
        if (!_moving && ent.Comp.Former != null && !TerminatingOrDeleted(ent))
        {
            ent.Comp.Orphaned = true;
            ent.Comp.LeftBy = args.Mind.Owner;
        }
    }

    #endregion

    #region What ends it

    /// <summary>The borrower left the body some other way, such as an admin's.</summary>
    private void OnBodyUnvisited(Entity<WGCouncilComponent> ent, ref MindUnvisitedMessage args)
    {
        if (!_moving)
            EndLoan(ent, "wg-diona-council-back-gone");
    }

    /// <summary>The owner left the seat some other way, and is about to be put in their body: it has to be free by then.</summary>
    private void OnSeatUnvisited(Entity<WGCouncilSeatComponent> ent, ref MindUnvisitedMessage args)
    {
        if (!_moving && LoanOf(ent) is { } body && body.Comp.LenderSeat == ent.Owner)
            EndLoan(body, null);
    }

    private void OnBodyState(Entity<WGCouncilComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Alive)
            return;

        // Dying is for the one whose life it is.
        EndLoan(ent, "wg-diona-council-back-hurt");
        if (args.NewMobState == MobState.Dead)
            EmptyAll(ent);
    }

    /// <summary>No lent body goes into cryosleep, also not one its own player has borrowed back. WGBorrowedBodySystem sees to the rest.</summary>
    private void OnBodyInserted(Entity<WGCouncilComponent> ent, ref ContainerGettingInsertedAttemptEvent args)
    {
        if (ent.Comp.LenderSeat == null || HasComp<WGBorrowedBodyComponent>(ent) || !_borrowed.IsCryo(args.Container.Owner))
            return;

        args.Cancel();
        _popup.PopupEntity(Loc.GetString("wg-diona-borrowed-refuse-cryo"), ent, ent);
    }

    private void OnBodyGibbed(Entity<WGCouncilComponent> ent, ref BeforeGibbedEvent args)
    {
        EndLoan(ent, null);
        EmptyAll(ent);
    }

    private void OnBodyTerminating(Entity<WGCouncilComponent> ent, ref EntityTerminatingEvent args)
    {
        EndLoan(ent, null);
    }

    private void OnSeatTerminating(Entity<WGCouncilSeatComponent> ent, ref EntityTerminatingEvent args)
    {
        LeaveNymph(ent, null);
        if (LoanOf(ent) is { } body)
            EndLoan(body, null);
    }

    /// <summary>
    /// Asking for a ghost while the body is lent first puts everyone back where they belong. That is all, for someone who can ask again; whoever
    /// is made a ghost goes on from there.
    /// </summary>
    private void OnGhostAttempt(GhostAttemptHandleEvent args)
    {
        if (args.Handled || args.Mind.VisitingEntity is not { } visiting || LoanOf(visiting) is not { } body)
            return;

        EndLoan(body, null);
        if (!args.CanReturnGlobal)
            return;

        args.Handled = true;
        args.Result = true;
    }

    /// <summary>The round is over: what is counted and saved now is the owner's.</summary>
    private void OnRunLevel(GameRunLevelChangedEvent args)
    {
        if (args.New != GameRunLevel.PostRound)
            return;

        var lent = new List<Entity<WGCouncilComponent>>();
        var query = AllEntityQuery<WGCouncilComponent>();
        while (query.MoveNext(out var uid, out var council))
        {
            if (council.LenderSeat != null)
                lent.Add((uid, council));
        }

        foreach (var council in lent)
        {
            EndLoan(council, null);
        }
    }

    #endregion
}
