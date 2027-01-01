using Content.Shared._WG.CCVar;
using Content.Shared._WG.Genitals;
using Content.Shared._WG.Genitals.Components;
using Content.Shared._WG.Intimacy;
using Content.Shared._WG.Scents;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Intimacy;

public sealed partial class IntimacySystem
{
    private static readonly ProtoId<WGScentNotePrototype> SexScent = "WGScentSex";

    /// <summary>Session-local stimulation in hundredths of a point. Only its owner gets the meter.</summary>
    internal sealed class PleasureMeter
    {
        private int _hundredths;
        public byte Value => (byte) (_hundredths / 100);

        public void Adjust(int hundredths) => _hundredths = Math.Clamp(_hundredths + hundredths, 0, 10000);

        /// <summary>
        /// Readiness scales the contact gain from half to full strength. It goes no higher than the limit, and what is
        /// already above that stays.
        /// </summary>
        public void Build(int gain, byte arousal, int sensitivity, int limit = 100) =>
            Adjust(Math.Clamp(limit * 100 - _hundredths, 0, (gain * sensitivity * (100 + arousal) + 100) / 200));
    }

    internal PleasureMeter? Pleasure(EntityUid body) => _sessions.TryGetValue(body, out var s)
        ? (s.First.Body == body ? s.First : s.Second).Pleasure : null;

    /// <summary>Only uninterrupted time at maximum during an eligible action counts.</summary>
    private void UpdateDeadline(Session s, Participant who)
    {
        var seconds = _cfg.GetCVar(WolfgateCVars.IntimacyAutomaticClimaxSeconds);
        if (seconds <= 0 || s.Phase != IntimacyPhase.Active || s.Paused || !CanClimax(s, who))
            who.ClimaxAt = null;
        else
            who.ClimaxAt ??= _time.CurTime + TimeSpan.FromSeconds(seconds);
    }

    /// <summary>Only the penetrating role can default to the active route. A different route always needs a manual choice.</summary>
    private (bool Partner, ConceptionRoute Route) AutomaticTarget(Session s, Participant who)
    {
        var action = s.Action!;
        if (s.Solo)
            return default;

        if (action.Route != ConceptionRoute.None)
            return (who == s.Initiator) != action.Reverse && CanFinishInside(s, who, action.Route)
                ? (true, action.Route) : default;

        static bool Genital(ContactSite site) => site is ContactSite.Groin or ContactSite.Penis or ContactSite.Vagina;
        // Between breasts or feet, only the other one can climax onto them.
        static bool Around(ContactSite site) => site is ContactSite.Chest or ContactSite.Feet or ContactSite.Paws;
        var (own, theirs) = who == s.Initiator ? (action.Source, action.Target) : (action.Target, action.Source);
        return Genital(own) && (Genital(theirs) || Around(theirs)) && CanExternal(s, who)
            ? (true, ConceptionRoute.None) : default;
    }

    /// <summary>Check both deadlines before changing phase so simultaneous peaks resolve together.</summary>
    private bool TryAutomaticFinish(Session s, TimeSpan now)
    {
        if (s.Phase != IntimacyPhase.Active || s.Paused)
            return false;

        var lead = s.Action!.Reverse ? s.Other(s.Initiator) : s.Initiator;
        var other = s.Other(lead);
        UpdateDeadline(s, lead);
        if (!s.Solo)
            UpdateDeadline(s, other);
        var firstDue = lead.ClimaxAt <= now;
        var secondDue = !s.Solo && other.ClimaxAt <= now;
        if (!firstDue && !secondDue)
            return false;

        var who = firstDue ? lead : other;
        if (firstDue && secondDue)
            Resolve(s, other, deferPhase: true);
        Resolve(s, who);
        return true;
    }

    /// <summary>Fall back to the player's own body if the world rejects the planned destination.</summary>
    private void Resolve(Session s, Participant who, bool deferPhase = false)
    {
        if (!Finish(s, who, Planned(s, who), deferPhase))
            Finish(s, who, new InteractionFinish(IntimacyCommand.Climax), deferPhase);
    }

    /// <summary>The saved preference while it is possible, otherwise the automatic target.</summary>
    private InteractionFinish Planned(Session s, Participant who)
    {
        if (who.Finish.Command != IntimacyCommand.None && MayFinish(s, who, who.Finish))
            return who.Finish;

        var (partner, route) = AutomaticTarget(s, who);
        if (route != ConceptionRoute.None)
        {
            var conceive = new InteractionFinish(IntimacyCommand.FinishConceive, route);
            return MayFinish(s, who, conceive) ? conceive : new InteractionFinish(IntimacyCommand.FinishInternal, route);
        }
        return new InteractionFinish(partner ? IntimacyCommand.FinishExternal : IntimacyCommand.Climax);
    }

    /// <summary>Check a destination without spending anything. Pleasure is checked separately.</summary>
    private bool MayFinish(Session s, Participant who, InteractionFinish choice)
    {
        if (!MayClimax(s, who))
            return false;

        // Only an ovipositor can be out while the rest is covered.
        var body = who.Body;
        if (choice.Command is not (IntimacyCommand.Climax or IntimacyCommand.FinishEggs) && !Accessible(body, ContactSite.Groin))
            return false;

        return choice.Command switch
        {
            IntimacyCommand.Climax => true,
            IntimacyCommand.FinishEggs => CanFinishEggs(s, who),
            IntimacyCommand.SelfFace => Accessible(body, ContactSite.Mouth) && _fluids.CanDeposit(body, body),
            IntimacyCommand.FinishOnFloor => _fluids.FloorUnits(body, spill: false) > 0,
            IntimacyCommand.FillVessel => Ejaculates(body) && TryGetEntity(choice.Vessel, out var vessel)
                && ReachableVessel(body, vessel.Value) && _fluids.TransferUnits(body, vessel.Value, false) > 0,
            IntimacyCommand.FinishExternal => !s.Solo && CanExternal(s, who),
            IntimacyCommand.FinishFace => !s.Solo && CanExternal(s, who) && Accessible(s.Other(who).Body, ContactSite.Mouth),
            IntimacyCommand.FinishInternal => CanFinishInside(s, who, choice.Route),
            IntimacyCommand.FinishConceive => (Routes(s, who) & choice.Route) != 0
                && _reproduction.AllowsRoute(body, s.Other(who).Body, choice.Route),
            _ => false,
        };
    }

    private const int HoldBackSeconds = 5;

    /// <summary>Each delay in a row costs more stamina.</summary>
    private static int HoldBackCost(Participant who) => 10 + 5 * who.HeldBack;

    private void HoldBack(Session s, Participant who)
    {
        var now = _time.CurTime;
        if (who.ClimaxAt is not { } deadline || now < who.NextHoldBack || !HasEnergy(who.Body, HoldBackCost(who)))
            return;

        Spend(who.Body, HoldBackCost(who));
        who.HeldBack++;
        who.NextHoldBack = now + TimeSpan.FromSeconds(1);
        who.ClimaxAt = deadline + TimeSpan.FromSeconds(HoldBackSeconds);
        Send(s, who, "wg-intimacy-held-back");
    }

    /// <summary>Resolve once, after a fresh check of the actor and the destination. False changes nothing.</summary>
    private bool Finish(Session s, Participant who, InteractionFinish choice, bool deferPhase = false)
    {
        if (!CanClimax(s, who) || !MayFinish(s, who, choice))
            return false;

        var body = who.Body;
        var other = s.Other(who);
        var target = other.Body;
        var anatomy = Comp<GenitalsComponent>(body);
        if (!_arousal.CanBeAroused((body, anatomy)) && !UsesOvipositor(s, who))
            return false;

        var floor = choice.Command == IntimacyCommand.FinishOnFloor;
        EntityUid? vessel = choice.Command == IntimacyCommand.FillVessel ? GetEntity(choice.Vessel) : null;
        var transferred = floor ? _fluids.FloorUnits(body, spill: true)
            : vessel is { } container ? _fluids.TransferUnits(body, container, true) : 0;
        if ((floor || vessel != null) && transferred <= 0)
            return false;

        var eggs = choice.Command == IntimacyCommand.FinishEggs;
        if (eggs && !_reproduction.Implant(body, target))
            return false;

        var ejaculated = !eggs && Accessible(body, ContactSite.Groin) && Ejaculates(body);
        var conceive = choice.Command == IntimacyCommand.FinishConceive;
        var inside = conceive || choice.Command == IntimacyCommand.FinishInternal;
        var route = inside ? choice.Route : ConceptionRoute.None;
        var partner = inside || choice.Command is IntimacyCommand.FinishExternal or IntimacyCommand.FinishFace;
        s.Face = choice.Command is IntimacyCommand.SelfFace or IntimacyCommand.FinishFace;

        var now = _time.CurTime;
        var together = !s.Solo && other.LastClimax is { } last && now - last <= TimeSpan.FromSeconds(5);
        _arousal.SetArousal((body, anatomy), (byte) (anatomy.Arousal / 2));
        _recoverUntil[body] = now + TimeSpan.FromSeconds(Settings(body).RecoverySeconds);
        who.LastClimax = now;
        who.ClimaxAt = null;
        who.HeldBack = 0;
        who.GainRemainder = 0;
        who.Pleasure.Adjust(-10000);
        who.Released = true;
        if (!s.Discreet)
        {
            _scents.Add(body, SexScent, 0.6f);
            if (!s.Solo)
                _scents.Add(target, SexScent, 0.6f);
        }

        var outcome = "wg-intimacy-complete";
        if (conceive && ejaculated)
            outcome = _reproduction.Conceive(body, target, route)
                ? _reproduction.Plan(target).Count > 0 ? "wg-intimacy-egg-started" : "wg-intimacy-conceived"
                : "wg-intimacy-missed";

        if (eggs)
            outcome = "wg-intimacy-eggs-climax-target";

        var destination = vessel ?? (partner || eggs ? target : body);
        if (transferred == 0 && ejaculated && (!partner || CanDeposit(s, who)))
            transferred = _fluids.DepositUnits(body, destination, inside, route, s.Face, s.Discreet);
        if (route == ConceptionRoute.Maw && transferred > 0)
            outcome = "wg-intimacy-maw-swallowed";
        var effect = transferred <= 0 ? InteractionEffect.Finish
            : inside ? InteractionEffect.Dribble : InteractionEffect.Pour;
        Cue(s, body, destination, effect, transferred, route, floor);

        if (inside && s.Joint == null && WantsKnot(s, who))
        {
            s.Finisher = body;
            s.KnotSeconds = KnotDuration(body, target);
            s.Joint = Attach(body, target);
        }

        if (deferPhase)
            return true;

        var notice = floor ? "wg-intimacy-floor-finished" : vessel != null ? "wg-intimacy-vessel-filled"
            : eggs ? "wg-intimacy-eggs-climax" : ejaculated ? "wg-intimacy-ejaculation" : "wg-intimacy-finished";
        if (together)
        {
            notice = "wg-intimacy-together";
            if (!eggs && (!conceive || !ejaculated))
                outcome = notice;
            ShareLine(s, who, notice);
        }

        // One climax leaves the action running for the partner. A shared one closes the scene.
        if (s.Solo || together || s.Joint != null)
            SetPhase(s, s.Joint == null ? IntimacyPhase.Idle : IntimacyPhase.Attached, who, notice, outcome, keepStance: true);
        else
        {
            s.Revision = ++_revision;
            Publish(s, who, notice, outcome);
        }
        return true;
    }
}
