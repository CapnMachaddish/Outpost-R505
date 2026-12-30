using Content.Shared._WG.CCVar;
using Content.Shared._WG.Genitals;
using Content.Shared._WG.Genitals.Components;
using Content.Shared._WG.Genitals.Systems;
using Content.Shared._WG.InnateOrgans;
using Content.Shared._WG.Intimacy;

namespace Content.Server._WG.Intimacy;

public sealed partial class IntimacySystem
{
    private bool Accessible(EntityUid body, ContactSite site)
    {
        if (site == ContactSite.None)
            return true;
        if (site == ContactSite.Mouth)
            return !_food.IsMouthBlocked(body);
        if (site is ContactSite.Feet or ContactSite.Paws)
            return Barefoot(body) && site == ContactSite.Paws == HasPaws(body);
        if (site >= ContactSite.Ears)
            return HasFeature(body, site);
        if (site != ContactSite.Chest && _gear.Locked(body))
            return false;

        var anatomy = Comp<GenitalsComponent>(body);
        var coverage = _coverage.GetCoverage((body, anatomy, null));
        bool Exposed(GenitalSlot slot) => _coverage.GetExposure((body, anatomy), slot, coverage).Exposed;

        return site switch
        {
            ContactSite.Chest => Exposed(GenitalSlot.Breasts),
            ContactSite.Groin => Exposed(GenitalSlot.Penis) || Exposed(GenitalSlot.Vagina),
            ContactSite.Penis => Exposed(GenitalSlot.Penis),
            ContactSite.Vagina => Exposed(GenitalSlot.Vagina),
            // The rear has no organ visibility setting. Revealing a different slot cannot expose it.
            ContactSite.Rear => ((coverage.Clothing | coverage.Undergarments) & GenitalRegion.Groin) == 0,
            _ => false,
        };
    }

    /// <summary>Actions are directional. The player requesting an outcome may differ from the initiator.</summary>
    internal bool Available(EntityUid source, EntityUid target, IntimacyActionPrototype action)
    {
        return (source != target || action.Solo)
            && (action.Group != IntimacyGroup.Aftercare || Continuity)
            && (!action.SpeciesAction || SpeciesEnabled)
            && Fits(source, target, action.Stance) && PoseMatches(source, target, action.Pose)
            && _gear.GearMatches(source, target, action.Gear) && Accessible(source, action.Source)
            && Accessible(target, action.Target) && OrgansMatch(source, target, action)
            && (!action.Webbed || HasComp<WGWebbedComponent>(target));
    }

    /// <summary>Check incoming categories on both discovery and execution.</summary>
    private bool MayStart(Session s, Participant who, IntimacyActionPrototype action)
    {
        var recipient = s.Other(who);
        return (s.Solo || _time.CurTime >= _contactAfter.GetValueOrDefault((who.Player.UserId, recipient.Player.UserId)))
            && (action.Stance != PairPose.Embrace || CanHold(s, action.Stance))
            && (s.Solo || !recipient.Blocks(action.Group)) && Available(who.Body, recipient.Body, action);
    }

    private bool CanClimax(Session s, Participant who) => who.Pleasure.Value == 100
        && !Recovering(who.Body) && MayClimax(s, who) && !Denied(s, who);

    /// <summary>How far an action takes someone's pleasure, by what is done to them in it.</summary>
    private static int PleasureLimit(Session s, Participant who, IntimacyActionPrototype action, Participant lead) =>
        s.Solo ? action.SoloPleasureLimit : action.PleasureLimit(who == lead);

    /// <summary>Whether what is going on can finish someone, from the action or from what a tail does beside it.</summary>
    private static bool Finishes(Session s, Participant who) =>
        s.Action is { } action && s.Initiator is { } lead && PleasureLimit(s, who, action, lead) == 100
        || s.Side is { } side && s.SideLead is { } beside && PleasureLimit(s, who, side, beside) == 100;

    /// <summary>Destinations can be chosen before pleasure is full.</summary>
    private bool MayClimax(Session s, Participant who)
    {
        return _cfg.GetCVar(WolfgateCVars.IntimacyClimaxEnabled) && Finishes(s, who) && !s.Paused
            && (Accessible(who.Body, ContactSite.Groin) || UsesOvipositor(s, who));
    }

    /// <summary>Whether the running action is done with this player's ovipositor, which can be in a tail outside their clothes.</summary>
    private static bool UsesOvipositor(Session s, Participant who) =>
        (who == s.Initiator ? s.Action?.Organ : s.Action?.TargetOrgan) == InteractionOrgan.Ovipositor;

    /// <summary>Whether a climax can lay a clutch in the partner. An action that lays one by itself needs no climax for it.</summary>
    private bool CanFinishEggs(Session s, Participant who)
    {
        return !s.Solo && s.Action is { Eggs: false, Group: IntimacyGroup.Internal } && UsesOvipositor(s, who)
            && !s.Other(who).Blocks(IntimacyGroup.Internal) && MayClimax(s, who)
            && _reproduction.CanImplant(who.Body, s.Other(who).Body);
    }

    private bool Ejaculates(EntityUid body) =>
        IntimacyFluidSystem.Production(Comp<GenitalsComponent>(body)).Units > 0;

    private ConceptionRoute Routes(Session s, Participant who)
    {
        if (s.Solo || s.Other(who).Blocks(IntimacyGroup.Internal) || !MayClimax(s, who) || s.Action == null
            || !Accessible(who.Body, ContactSite.Penis))
            return ConceptionRoute.None;

        var target = s.Other(who).Body;
        var allowed = _reproduction.AvailableRoutes(who.Body, target);
        if (!Accessible(target, ContactSite.Vagina))
            allowed &= ~ConceptionRoute.Vaginal;
        if (!Accessible(target, ContactSite.Rear))
            allowed &= ~ConceptionRoute.Anal;
        if (s.Action.Route != ConceptionRoute.None && (s.Initiator == who) != s.Action.Reverse)
            return allowed & s.Action.Route;

        return s.Action is { Source: ContactSite.Groin, Target: ContactSite.Groin }
            ? allowed : ConceptionRoute.None;
    }

    private bool CanExternal(Session s, Participant who) =>
        !s.Other(who).Blocks(IntimacyGroup.Intimate) && CanDeposit(s, who);

    private bool CanDeposit(Session s, Participant who)
    {
        return Accessible(who.Body, ContactSite.Groin) && Ejaculates(who.Body) && _fluids.CanDeposit(who.Body, s.Other(who).Body);
    }

    private bool StillAvailable(Session s)
    {
        if (s.Phase == IntimacyPhase.Active && !Fits(s.Initiator.Body, s.Other(s.Initiator).Body, s.Stance))
            return false;
        if (s.Action != null && (!Available(s.Initiator.Body, s.Other(s.Initiator).Body, s.Action)
            || !ValidFocus(s.Initiator.Body, s.Focus) || !ValidFocus(s.Other(s.Initiator).Body, s.PartnerFocus)))
            return false;

        return s.Phase != IntimacyPhase.Attached || s.Joint != null && HasJoint(s.Joint)
            && CanKnot(s.Finisher, s.Finisher == s.First.Body ? s.Second.Body : s.First.Body);
    }

    internal bool Recovering(EntityUid body) => _recoverUntil.GetValueOrDefault(body) > _time.CurTime;

    internal InteractionPhysiology Settings(EntityUid uid) => _cfg.GetCVar(WolfgateCVars.IntimacyPhysiology)
        ? Comp<GenitalsComponent>(uid).SourceProfile?.Physiology.Normalized() ?? new InteractionPhysiology()
        : new InteractionPhysiology();
}
