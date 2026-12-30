using System.Linq;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Genitals;
using Content.Shared._WG.Intimacy;
using Content.Shared.Database;
using Content.Shared.IdentityManagement;
using Robust.Shared.Player;

namespace Content.Server._WG.Intimacy;

public sealed partial class IntimacySystem
{
    private void OnRequest(IntimacyRequest ev, EntitySessionEventArgs args) => Handle(args.SenderSession, ev);

    /// <summary>Use the same deadlines for incoming commands and periodic updates.</summary>
    private bool Expired(Session s)
    {
        if (!Valid(s))
        {
            End(s);
            return true;
        }

        // An idle panel stays open until someone leaves.
        if (s.Phase == IntimacyPhase.Idle)
            return false;

        // A pause holds the action clock, but an abandoned one still ends.
        if (_time.CurTime < (s.PausedAt is { } paused ? paused + TimeSpan.FromMinutes(10) : s.Deadline))
            return false;

        if (s.PausedAt == null && s.Phase == IntimacyPhase.Active && s.Action is { Eggs: true } && StillAvailable(s))
        {
            FinishLaying(s);
            return true;
        }

        // A short gesture simply finishes. Reaching the full limit is worth explaining.
        var gesture = s.PausedAt == null && s.Action is { Sustained: false };
        var notice = gesture ? "wg-intimacy-settled" : "wg-intimacy-timeout";
        SetPhase(s, IntimacyPhase.Idle, s.First, notice, notice, keepStance: gesture);
        return true;
    }

    /// <summary>Safety controls tolerate a refresh within this session. Other commands need the current view.</summary>
    internal void Handle(ICommonSession sender, IntimacyRequest ev)
    {
        if (sender.AttachedEntity is not { } body || !_sessions.TryGetValue(body, out var s))
            return;

        var who = body == s.First.Body ? s.First : s.Second;
        if (who.Player != sender)
            return;

        if (ev.Revision < s.FirstRevision || ev.Revision > s.Revision)
            return;

        if (ev.Command is IntimacyCommand.End or IntimacyCommand.Block)
        {
            Leave(s, who, ev.Command == IntimacyCommand.Block);
            return;
        }

        if (ev.Command == IntimacyCommand.Unblock)
        {
            Unblock(s, who, ev.Block);
            return;
        }

        // A timeout can return the session to idle with a pose or sharing still enabled.
        if (Expired(s) && (s.Phase == IntimacyPhase.Closed || ev.Command is not
            (IntimacyCommand.Stop or IntimacyCommand.ReleaseHold or IntimacyCommand.ReleaseStance or IntimacyCommand.UnshareNearby
                or IntimacyCommand.Settle)))
            return;

        if (Withdraw(s, who, ev.Command) || SyncBoundaries(s) || ev.Revision != s.Revision)
            return;

        if (!StillAvailable(s))
        {
            SetPhase(s, IntimacyPhase.Idle);
            return;
        }

        if (s.Paused && ev.Command is not (IntimacyCommand.Pause or IntimacyCommand.Resume
            or IntimacyCommand.Discreet or IntimacyCommand.ShareNearby or IntimacyCommand.SetLayer))
            return;

        switch (ev.Command)
        {
            case IntimacyCommand.Pause or IntimacyCommand.Resume when Continuity && s.Phase == IntimacyPhase.Active:
                if (who.Paused != (ev.Command == IntimacyCommand.Pause))
                {
                    who.Paused = !who.Paused;
                    InterruptRhythm(s);
                }
                break;
            case IntimacyCommand.SetLayer when Pairing && !s.Solo && !s.Discreet && Enum.IsDefined(ev.Layer):
                s.Front = ev.Layer switch
                {
                    InteractionLayer.Self => who,
                    InteractionLayer.Partner => s.Other(who),
                    _ => null,
                };
                Refresh(s);
                break;
            case IntimacyCommand.Arrange
                when Pairing && s.Phase == IntimacyPhase.Active:
                Arrange(s, ev);
                break;
            case IntimacyCommand.Tune
                when s.Phase == IntimacyPhase.Active && s.Action is { Tunable: true } && MayTune(s, who):
                Tune(s, who, ev);
                break;
            case IntimacyCommand.SetRepeat when s.Phase == IntimacyPhase.Active && s.Action is { Sustained: true } && s.Once != ev.Once:
                s.Once = ev.Once;
                Refresh(s);
                break;
            case IntimacyCommand.ShareNearby when !s.Discreet && !who.ShareNearby:
                who.ShareNearby = true;
                Refresh(s);
                break;
            case IntimacyCommand.Discreet when s.Phase is IntimacyPhase.Active or IntimacyPhase.Idle or IntimacyPhase.Attached:
                who.Discreet = !who.Discreet;
                if (s.Discreet)
                {
                    s.Front = null;
                    s.First.ShareNearby = s.Second.ShareNearby = false;
                    if (s.Hold is { Shared: true } activeHold)
                        s.Hold = activeHold with { Shared = false };
                }
                Refresh(s);
                break;
            case IntimacyCommand.ToggleKnot when s.Phase == IntimacyPhase.Active && CanSwitchKnot(s, who):
                who.SkipKnot = !who.SkipKnot;
                Refresh(s);
                break;
            case IntimacyCommand.AttachedTouch or IntimacyCommand.AttachedRest when s.Phase == IntimacyPhase.Attached:
                if (CanHold(s, PairPose.Free) && s.HoldingHands != (ev.Command == IntimacyCommand.AttachedTouch))
                {
                    s.HoldingHands = !s.HoldingHands;
                    Refresh(s);
                }
                break;
            case IntimacyCommand.Lock or IntimacyCommand.Unlock
                or IntimacyCommand.UnlockPartner or IntimacyCommand.SafetyRelease
                when s.Phase == IntimacyPhase.Idle:
                if (_gear.Handle(body, s.Other(who).Body, sender, ev))
                    Refresh(s);
                break;
            case IntimacyCommand.SetHold:
                SetHold(s, who, ev.Hold);
                break;
            case IntimacyCommand.Position when s.Phase == IntimacyPhase.Idle
                && _cfg.GetCVar(WolfgateCVars.IntimacyPositions) && _time.CurTime >= s.NextPosition:
                s.NextPosition = _time.CurTime + TimeSpan.FromSeconds(0.5);
                if (ChangePosition(body, ev.Position))
                {
                    if (Valid(s))
                    {
                        var move = $"wg-intimacy-move-{ev.Position}";
                        SetPhase(s, IntimacyPhase.Idle, who, move, move);
                        ShareLine(s, who, move);
                    }
                    else
                        End(s);
                }
                else
                    Send(s, who, "wg-intimacy-position-failed");
                break;
            case IntimacyCommand.Start when s.Phase == IntimacyPhase.Idle
                || Continuity && s.Phase == IntimacyPhase.Active
                && ev.Action != s.Action?.ID:
                StartAction(s, who, ev);
                break;
            case IntimacyCommand.Climax or IntimacyCommand.SelfFace or IntimacyCommand.FinishOnFloor
                or IntimacyCommand.FillVessel or IntimacyCommand.FinishExternal or IntimacyCommand.FinishFace
                or IntimacyCommand.FinishInternal or IntimacyCommand.FinishConceive or IntimacyCommand.FinishEggs
                when s.Phase == IntimacyPhase.Active && CanClimax(s, who):
                var route = ev.Command == IntimacyCommand.FinishInternal && ev.Route == ConceptionRoute.None
                    && (who == s.Initiator) != s.Action!.Reverse ? s.Action.Route : ev.Route;
                if (!Finish(s, who, new InteractionFinish(ev.Command, route, ev.Vessel))
                    && ev.Command is IntimacyCommand.FinishOnFloor or IntimacyCommand.FillVessel)
                    Send(s, who, ev.Command == IntimacyCommand.FinishOnFloor
                        ? "wg-intimacy-floor-failed" : "wg-intimacy-vessel-failed");
                break;
            case IntimacyCommand.SetFinish when s.Phase == IntimacyPhase.Active
                && (ev.Finish.Command == IntimacyCommand.None || MayFinish(s, who, ev.Finish)):
                who.Finish = ev.Finish;
                Send(s, who, null);
                break;
            case IntimacyCommand.StartSide when s.Phase == IntimacyPhase.Active:
                StartSide(s, who, ev.Action);
                break;
            case IntimacyCommand.Order:
                Order(s, who, ev.Order);
                break;
            case IntimacyCommand.HoldBack when s.Phase == IntimacyPhase.Active:
                HoldBack(s, who);
                break;
            case IntimacyCommand.Wipe or IntimacyCommand.ReleaseFluid when s.Phase == IntimacyPhase.Idle:
                if (_fluids.Handle(body, ev.Command))
                {
                    if (ev.Command == IntimacyCommand.ReleaseFluid)
                        Cue(s, body, body, InteractionEffect.Release);
                    SetPhase(s, IntimacyPhase.Idle);
                }
                break;
            case IntimacyCommand.ClearPregnancy when s.Solo && s.Phase == IntimacyPhase.Idle:
                var eggs = TryComp<PrivatePregnancyComponent>(body, out var current) && current.Remaining > 0;
                if (_reproduction.Clear(body))
                    SetPhase(s, IntimacyPhase.Idle, who, eggs ? "wg-intimacy-egg-cleared" : "wg-intimacy-cleared");
                break;
        }
    }

    /// <summary>End the session and keep the partner from reopening it, for a while or for the round.</summary>
    private void Leave(Session s, Participant who, bool block)
    {
        if (!s.Solo)
        {
            var other = s.Other(who).Player;
            var pair = (other.UserId, who.Player.UserId);
            if (block)
            {
                _blocked[pair] = new RoundBlock(++_lastBlock, Identity.Name(s.Other(who).Body, EntityManager, who.Body), other);
                _adminLog.Add(LogType.WGAnatomy, LogImpact.Low,
                    $"{who.Player:actor} blocked private interactions with {other:target} for this round");
            }
            else
                _contactAfter[pair] = _time.CurTime + TimeSpan.FromMinutes(2);
        }
        End(s, who);
    }

    /// <summary>A round block, with the blocked player's name as the one who set it saw it then.</summary>
    private readonly record struct RoundBlock(int Id, string Name, ICommonSession Player);

    /// <summary>Lifts a round block that this player set.</summary>
    private void Unblock(Session s, Participant who, int id)
    {
        foreach (var (pair, block) in _blocked)
        {
            if (block.Id != id || pair.To != who.Player.UserId)
                continue;

            _blocked.Remove(pair);
            _adminLog.Add(LogType.WGAnatomy, LogImpact.Low,
                $"{who.Player:actor} unblocked private interactions with {block.Player:target}");
            Refresh(s);
            return;
        }
    }

    /// <summary>The round blocks this player set, oldest first.</summary>
    private BlockedPlayer[] BlockedBy(ICommonSession player)
    {
        return _blocked.Where(entry => entry.Key.To == player.UserId)
            .Select(entry => new BlockedPlayer(entry.Value.Id, entry.Value.Name))
            .OrderBy(block => block.Id)
            .ToArray();
    }

    /// <summary>Withdrawals still work when the partner has just changed the panel revision.</summary>
    /// <returns>Whether the command was one of these.</returns>
    private bool Withdraw(Session s, Participant who, IntimacyCommand command)
    {
        switch (command)
        {
            case IntimacyCommand.UnshareNearby:
                if (who.ShareNearby)
                {
                    who.ShareNearby = false;
                    if (s.Hold is { Shared: true } held)
                        s.Hold = held with { Shared = false };
                    Refresh(s);
                }
                return true;
            case IntimacyCommand.ReleaseStance:
                if (s.Phase != IntimacyPhase.Active && s.Posed)
                {
                    s.Stance = PairPose.Free;
                    s.Embrace = false;
                    Refresh(s);
                }
                return true;
            case IntimacyCommand.ReleaseHold:
                if (s.Hold is { } released)
                {
                    ShareRelease(s, released);
                    s.Hold = null;
                    s.Other(who).HoldAfter = _time.CurTime + TimeSpan.FromMinutes(2);
                    HoldChanged(s, "wg-intimacy-hold-released");
                }
                return true;
            case IntimacyCommand.StopSide:
                if (s.Side != null)
                {
                    s.Side = null;
                    Refresh(s);
                }
                return true;
            // An ordinary ending for either player, without the wait that Stop puts on the partner.
            case IntimacyCommand.Settle:
                if (s.Phase == IntimacyPhase.Active)
                    SetPhase(s, IntimacyPhase.Idle, who, "wg-intimacy-settled", "wg-intimacy-settled", keepStance: true);
                return true;
            case IntimacyCommand.Stop:
                if (s.Phase != IntimacyPhase.Idle || s.Hold != null || s.Posed)
                {
                    if (!s.Solo)
                    {
                        var other = s.Other(who);
                        _adminLog.Add(LogType.WGAnatomy, LogImpact.Low,
                            $"{who.Player:actor} stopped a private interaction with {other.Player:target}");
                        _contactAfter[(other.Player.UserId, who.Player.UserId)] = _time.CurTime + TimeSpan.FromMinutes(2);
                    }
                    if (s.Hold is { } stopped)
                        ShareRelease(s, stopped);
                    s.Hold = null;
                    s.Front = null;
                    s.Stance = PairPose.Free;
                    s.Embrace = false;
                    SetPhase(s, IntimacyPhase.Idle, who, s.Solo ? null : "wg-intimacy-stopped", "wg-intimacy-stopped");
                }
                return true;
            default:
                return false;
        }
    }

    private void StartAction(Session s, Participant who, IntimacyRequest ev)
    {
        if (_time.CurTime < s.NextInput || ev.Action is not { Length: > 0 and <= 64 } id
            || !Enum.IsDefined(ev.Pace) || !Enum.IsDefined(ev.Intensity)
            || !_proto.TryIndex<IntimacyActionPrototype>(id, out var action) || !MayStart(s, who, action)
            || !ChooseFocus(who.Body, action.Source == ContactSite.Groin || s.Solo && action.Target == ContactSite.Groin,
                ev.Focus, out var focus)
            || !ChooseFocus(s.Other(who).Body, !s.Solo && action.Target == ContactSite.Groin,
                ev.PartnerFocus, out var partnerFocus))
            return;

        s.NextInput = _time.CurTime + TimeSpan.FromSeconds(2);
        if (action.Stance != PairPose.Free || !Fits(who.Body, s.Other(who).Body, s.Stance))
        {
            s.Embrace = action.Stance == PairPose.Embrace;
            s.Stance = action.Stance;
        }
        s.First.SkipKnot = s.Second.SkipKnot = false;
        s.Action = action;
        s.Focus = focus;
        s.PartnerFocus = partnerFocus;
        s.Pace = action.Tunable ? ev.Pace : InteractionPace.Steady;
        s.Intensity = action.Tunable ? ev.Intensity : InteractionIntensity.Normal;
        s.Once = ev.Once && action.Sustained;
        s.Initiator = who;
        if (!s.Solo)
            _contactAfter.Remove((s.Other(who).Player.UserId, who.Player.UserId));
        SetPhase(s, IntimacyPhase.Active);
    }
}
