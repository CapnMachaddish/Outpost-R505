using System.Linq;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Genitals;
using Content.Shared._WG.Intimacy;
using Content.Shared._WG.Genitals.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.Random;

namespace Content.Server._WG.Intimacy;

public sealed partial class IntimacySystem
{
    [Dependency] private IRobustRandom _random = default!;

    /// <summary>Only ear marking families qualify. Screens, earrings and antennae are separate markings.</summary>
    internal static bool EarMarking(string id)
    {
        if (id == "PointyEarsNone" || id.Contains("Antenna", StringComparison.OrdinalIgnoreCase))
            return false;

        return id is "CatEars" or "FoxEar" or "VulpEar" or "MEarsFox" or "HumanLongEars" or "TwoProtogenEars"
                or "LizardHornsFloppyKoboldEars" or "LizardHornsKoboldEars" or "WGMeridianMarkingEarsHead"
            || EarFamilies.Any(prefix => id.StartsWith(prefix, StringComparison.Ordinal));
    }

    private static readonly string[] EarFamilies =
    {
        "Ears", "AvaliEars", "FelinidEars", "FeroxiEars", "GoblinEars", "HarpyEars", "KitsuneEars", "LongEars",
        "PointyEars", "ProtogenEars", "ResomiEars", "ResomiUpperEars", "TajaranEars", "ThavenEars", "WGMeridianEars",
    };

    private bool HasFeature(EntityUid body, ContactSite site)
    {
        if (!TryComp<HumanoidAppearanceComponent>(body, out var appearance))
            return false;
        if (site > ContactSite.Wings && !_cfg.GetCVar(WolfgateCVars.IntimacySpecies))
            return false;

        bool Has(MarkingCategories category, string keyword)
        {
            var layer = category switch
            {
                MarkingCategories.Tail => HumanoidVisualLayers.Tail,
                MarkingCategories.Wings => HumanoidVisualLayers.Wings,
                MarkingCategories.HeadTop => HumanoidVisualLayers.HeadTop,
                MarkingCategories.HeadSide => HumanoidVisualLayers.HeadSide,
                MarkingCategories.Special => HumanoidVisualLayers.Special,
                MarkingCategories.Snout => HumanoidVisualLayers.Snout,
                MarkingCategories.Head => HumanoidVisualLayers.Head,
                _ => HumanoidVisualLayers.Chest,
            };
            return !appearance.PermanentlyHidden.Contains(layer) && !appearance.HiddenLayers.ContainsKey(layer)
                && appearance.MarkingSet.Markings.TryGetValue(category, out var parts)
                && parts.Any(part => part.Visible && (site == ContactSite.Ears
                    ? EarMarking(part.MarkingId) : part.MarkingId.Contains(keyword, StringComparison.OrdinalIgnoreCase)));
        }
        bool Head(string key) => Has(MarkingCategories.HeadTop, key) || Has(MarkingCategories.HeadSide, key)
            || Has(MarkingCategories.Special, key) || Has(MarkingCategories.Head, key);
        var species = appearance.Species.Id;
        return site switch
        {
            ContactSite.Ears => Head(""),
            ContactSite.Tail => Has(MarkingCategories.Tail, "tail"),
            ContactSite.Wings => Has(MarkingCategories.Wings, "") || Has(MarkingCategories.Tail, "wing"),
            ContactSite.Horns => Head("horn") || Head("antler"),
            ContactSite.Antennae => Head("antenn"),
            ContactSite.Fins => Head("fin") || Has(MarkingCategories.Tail, "fin"),
            ContactSite.Mandibles => Has(MarkingCategories.Snout, "mandible") || Head("mandible")
                || species is "Arachnid" or "Chitinid",
            ContactSite.Feathers => HasComp<Content.Shared._WG.Avali.Feathers.PreenableComponent>(body)
                || species is "Avali" or "Harpy" or "Resomi" or "Vox" || Head("feather")
                || Has(MarkingCategories.Tail, "feather") || Has(MarkingCategories.Wings, "feather"),
            ContactSite.Fur => species is "Felinid" or "WGCanine" or "Vulpkanin" or "Rodentia" or "Kitsune"
                || Has(MarkingCategories.Chest, "fur"),
            ContactSite.Scales => species == "Reptilian" || Has(MarkingCategories.Chest, "scale"),
            ContactSite.Slime => species == "SlimePerson",
            ContactSite.Synthetic => species == "IPC" || Has(MarkingCategories.Chassis, ""),
            _ => false,
        };
    }

    private bool PoseMatches(EntityUid actor, EntityUid target, InteractionPose pose)
    {
        if (pose == InteractionPose.Any)
            return true;
        if (!_cfg.GetCVar(WolfgateCVars.IntimacyPositions))
            return false;

        return pose switch
        {
            InteractionPose.Seated => Posture(actor) == InteractionPosture.Seated,
            InteractionPose.SeatedPartner => Posture(target) == InteractionPosture.Seated,
            InteractionPose.Resting => Posture(actor) is InteractionPosture.Lying or InteractionPosture.Reclining,
            InteractionPose.RestingPartner => Posture(target) is InteractionPosture.Lying or InteractionPosture.Reclining,
            InteractionPose.Elevated => Posture(actor) == InteractionPosture.Elevated,
            InteractionPose.Standing => Posture(actor) == InteractionPosture.Standing
                && Posture(target) == InteractionPosture.Standing,
            _ => false,
        };
    }

    private bool CanSwitchKnot(Session s, Participant who)
    {
        return s.Action is { Knot: true } action && !s.Solo
            && (action.Route == ConceptionRoute.None || (who == s.Initiator) != action.Reverse)
            && CanKnot(who.Body, s.Other(who).Body);
    }

    private bool WantsKnot(Session s, Participant who) => !who.SkipKnot && CanSwitchKnot(s, who);

    /// <summary>Invalidate stale requests without resetting the action clock.</summary>
    private void Refresh(Session s)
    {
        s.Revision = ++_revision;
        Publish(s);
    }

    /// <summary>Apply a live change without banking partial ticks or extending the action.</summary>
    private void Tune(Session s, Participant who, IntimacyRequest ev)
    {
        var now = _time.CurTime;
        if (now < s.NextTune || !Enum.IsDefined(ev.Pace) || !Enum.IsDefined(ev.Intensity)
            || ev.Pace == s.Pace && ev.Intensity == s.Intensity)
            return;

        s.TunedBy = who;
        s.NextTune = now + TimeSpan.FromSeconds(1);
        s.Pace = ev.Pace;
        s.Intensity = ev.Intensity;
        s.Started = now;
        s.NextEffect = now + s.Period;
        s.NextCue = s.NextEffect;
        s.MannerAt = now + TimeSpan.FromSeconds(1.5);
        Refresh(s);
    }

    /// <summary>Describe a new rhythm once it settles, so trying several gives one line.</summary>
    private void AnnounceManner(Session s, TimeSpan now)
    {
        if (s.MannerAt is not { } due || now < due || s.Paused || s.Phase != IntimacyPhase.Active || s.Action == null)
            return;

        s.MannerAt = null;
        TellWhoTuned(s);
        var key = s.Action.MannerKey(s.Pace, s.Intensity);
        if (s.Manner == key)
            return;

        s.Manner = key;
        s.Revision = ++_revision;
        Publish(s, s.Initiator, key, key);
        ShareLine(s, s.Initiator, key);
    }

    /// <summary>
    /// Tells the two of them, and nobody nearby, who set the rhythm. The manner line is worded from the one leading, so
    /// it alone reads as theirs.
    /// </summary>
    private void TellWhoTuned(Session s)
    {
        if (s.Solo || s.TunedBy is not { } who)
            return;

        s.Revision = ++_revision;
        Publish(s, who, IntimacyView.TunedNotice, IntimacyView.TunedNotice);
    }

    private void DescribeControls(Session s, Participant who, IntimacyView view)
    {
        view.Discreet = s.Discreet;
        view.MineDiscreet = who.Discreet;
        view.MineShareNearby = who.ShareNearby;
        view.PartnerShareNearby = !s.Solo && s.Other(who).ShareNearby;
        view.CanHoldHands = s.Phase == IntimacyPhase.Attached && CanHold(s, PairPose.Free);
        view.MutualTouch = s.HoldingHands;
        if (s.Phase != IntimacyPhase.Active)
            return;

        view.IntervalMs = (int) s.Period.TotalMilliseconds;
        var tunable = s.Action is { Tunable: true };
        view.TuneLocked = tunable && !MayTune(s, who);
        view.CanTune = tunable && !view.TuneLocked && _time.CurTime >= s.NextTune;
        view.CanSwitchKnot = CanSwitchKnot(s, who);
        view.SkipKnot = who.SkipKnot;
    }

    private bool HasEnergy(EntityUid uid, float cost)
    {
        return cost <= 0 || !TryComp<StaminaComponent>(uid, out var stamina)
            || !stamina.Critical && _stamina.GetStaminaDamage(uid, stamina) + cost < stamina.CritThreshold - 1;
    }

    private void Spend(EntityUid uid, float cost)
    {
        if (cost > 0 && TryComp<StaminaComponent>(uid, out var stamina))
            _stamina.TakeStaminaDamage(uid, cost, stamina, visual: false, damageLimit: stamina.CritThreshold - 1);
    }

    private static readonly TimeSpan SingleGrace = TimeSpan.FromSeconds(10);

    /// <summary>Whether the running action ends with its next beat. One someone is about to climax from doesn't.</summary>
    private bool IsSingle(Session s) => s.Once && s.Phase == IntimacyPhase.Active && !s.Paused
        && !CanClimax(s, s.First) && (s.Solo || !CanClimax(s, s.Second));

    /// <summary>Ends an action that isn't repeated.</summary>
    private bool FinishSingle(Session s, TimeSpan now)
    {
        if (!IsSingle(s))
            return false;

        s.FadeAfter = now + SingleGrace;
        SetPhase(s, IntimacyPhase.Idle, s.Initiator, keepStance: true);
        return true;
    }

    /// <summary>Check both costs before spending anything. Solo actions apply one gain and one cost.</summary>
    private bool Perform(Session s, IntimacyActionPrototype action, TimeSpan now)
    {
        var lead = s.Initiator;
        var other = s.Other(lead);
        var cost = action.Cost(s.Intensity, false);
        var second = s.Solo ? 0 : action.Cost(s.Intensity, true);
        if (!HasEnergy(lead.Body, cost) || !HasEnergy(other.Body, second))
        {
            SetPhase(s, IntimacyPhase.Idle, lead, "wg-intimacy-rest", "wg-intimacy-rest");
            return false;
        }

        var before = lead.Pleasure.Value;
        var partnerBefore = other.Pleasure.Value;
        Spend(lead.Body, cost);
        Spend(other.Body, second);
        if (!s.Solo)
            Choke(action.Reverse ? lead.Body : other.Body, action.AirlossAt(s.Intensity));
        Gain(lead, other, action.GainAt(s.Intensity, !s.Solo), PleasureLimit(s, lead, action, lead));
        if (!s.Solo)
            Gain(other, lead, action.GainAt(s.Intensity), PleasureLimit(s, other, action, lead));
        GiveDose(s, action);
        DrinkBlood(s, action);
        Nurse(s, action);
        LayEggs(s, action);
        LeaveScent(s, action);
        PerformSide(s);
        if (BringOutEggs(s, action))
            return false;

        if (Continuity)
        {
            CheckThreshold(lead, before);
            if (!s.Solo)
                CheckThreshold(other, partnerBefore);
            if (s.Paused)
            {
                InterruptRhythm(s);
                return false;
            }
        }

        if (now >= s.NextCue)
        {
            // One done once is heard as it starts.
            Cue(s, lead.Body, other.Body, InteractionEffect.Beat, quiet: IsSingle(s));
            // Space out sustained sounds so a single gesture does not become a constant loop.
            var sparse = action.Sound is InteractionSound.Default or InteractionSound.Rub or InteractionSound.Skin or InteractionSound.Brush
                or InteractionSound.Wings or InteractionSound.Link or InteractionSound.Chime;
            s.NextCue = now + s.Period * (sparse ? 3 : 1);
        }

        if (now >= s.NextReaction)
        {
            React(s, action, now);
            return false;
        }
        return true;
    }
}
