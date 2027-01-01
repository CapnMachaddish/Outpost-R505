using System.Linq;
using Content.Server._WG.InnateOrgans;
using Content.Server._WG.MeridianTraits.Hemophage;
using Content.Server.Body.Systems;
using Content.Shared._WG.Intimacy;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Intimacy;

// Interactions done with organs picked in the character studio.
public sealed partial class IntimacySystem
{
    [Dependency] private IntimateOrganSystem _organs = default!;
    [Dependency] private WGHemophageSystem _hemophages = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private ProducerGlandSystem _producers = default!;
    [Dependency] private SharedBodySystem _parts = default!;

    private const float ScentPerBeat = 0.25f;

    private static readonly TimeSpan SipInterval = TimeSpan.FromSeconds(10);

    /// <summary>How much of a hemophage's bite a sip is.</summary>
    private const float SipShare = 0.25f;

    /// <summary>How much of a gland's product goes down at once, and how often.</summary>
    private static readonly FixedPoint2 Mouthful = 2;
    private static readonly TimeSpan MouthfulInterval = TimeSpan.FromSeconds(4);

    private static readonly TimeSpan BirthInterval = TimeSpan.FromSeconds(6);

    /// <summary>Species with paws instead of feet.</summary>
    private static readonly HashSet<ProtoId<SpeciesPrototype>> Pawed = new()
    {
        "Asakim", "Felinid", "Felionoid", "Protogen", "Rodentia", "Shadekin", "Tajaran", "Vulpkanin", "WGCanine", "WGMoyo", "Yowie",
    };

    /// <summary>The shares of a donor's blood at which both are warned. Nothing stops the drinking for them.</summary>
    private static readonly float[] BloodWarnings = { 0.85f, WolfmedStepChecks.DangerousBloodLevel };

    /// <summary>The organs, further opt-ins and room for eggs an action needs, checked for as long as it runs.</summary>
    private bool OrgansMatch(EntityUid source, EntityUid target, IntimacyActionPrototype action)
    {
        return OrganReaches(source, action.Organ, action) && OrganReaches(target, action.TargetOrgan, action)
            && (action.Consent is not { } consent || _consent.HasStrictConsent(target, consent))
            && (action.TargetOrgan != InteractionOrgan.Musk || _scents.CanSmell(source, target, out _))
            && (!action.Eggs || _reproduction.CanImplant(source, target))
            && (action.Births == EggCarrier.None
                || _reproduction.KnowsEggs(source, action.Births == EggCarrier.Lead ? source : target));
    }

    private bool OrganReaches(EntityUid body, InteractionOrgan organ, IntimacyActionPrototype action)
    {
        return _organs.Reaches(body, organ, action.Dose) && organ switch
        {
            InteractionOrgan.Tongue or InteractionOrgan.Fangs => Accessible(body, ContactSite.Mouth),
            // At the groin, clothes and a locked belt cover it like the rear.
            InteractionOrgan.Ovipositor => LayReaches(body),
            _ => true,
        };
    }

    /// <summary>Whether an ovipositor is out in the open, on a body that has one.</summary>
    private bool LayReaches(EntityUid body) =>
        _organs.Reaches(body, InteractionOrgan.Ovipositor) && (_organs.OvipositorInTail(body) || Accessible(body, ContactSite.Rear));

    /// <summary>Leaves the scent of an action on the partner, stronger with each beat. A discreet one leaves none.</summary>
    private void LeaveScent(Session s, IntimacyActionPrototype action)
    {
        if (action.Scent is { } scent && !s.Solo && !s.Discreet)
            _scents.Add(s.Other(s.Initiator).Body, scent, ScentPerBeat);
    }

    /// <summary>Gives the one dose of an action at its first beat, so one stopped at once gives none.</summary>
    private void GiveDose(Session s, IntimacyActionPrototype action)
    {
        if (action.Dose == null || s.Dosed)
            return;

        s.Dosed = true;
        var given = _organs.TryDose(s.Initiator.Body, s.Other(s.Initiator).Body);
        Send(s, s.Initiator, given ? "wg-intimacy-gland-given" : "wg-intimacy-gland-empty");
    }

    /// <summary>Has a hemophage drink a sip every few seconds, and tells it once why there is no more.</summary>
    private void DrinkBlood(Session s, IntimacyActionPrototype action)
    {
        if (!action.Drinks || s.Solo || s.SipsOver || _time.CurTime < s.NextSip)
            return;

        var drinker = action.TargetOrgan == InteractionOrgan.Fangs ? s.Other(s.Initiator) : s.Initiator;
        var donor = s.Other(drinker);
        var first = s.NextSip == default;
        s.NextSip = _time.CurTime + SipInterval;
        var sip = _hemophages.Sip(drinker.Body, donor.Body, SipShare);
        s.SipsOver = sip != WGSip.Drank;
        switch (sip)
        {
            case WGSip.Drank when first:
                Send(s, drinker, "wg-intimacy-blood-drink");
                Send(s, donor, "wg-intimacy-blood-given");
                break;
            case WGSip.Full:
                Send(s, drinker, "wg-intimacy-blood-full");
                break;
            case WGSip.Dry:
                Send(s, drinker, "wg-intimacy-blood-dry");
                break;
            case WGSip.Refused:
                Send(s, drinker, "wg-intimacy-blood-refused");
                break;
        }

        WarnOfBloodLoss(s, drinker, donor);
    }

    /// <summary>Tells both by popup, as the panel may be closed, once at each level how much of the donor's blood is gone.</summary>
    private void WarnOfBloodLoss(Session s, Participant drinker, Participant donor)
    {
        var passed = BloodWarnings.Count(level => _bloodstream.GetBloodLevelPercentage(donor.Body) < level);
        if (passed <= s.BloodWarnings)
            return;

        s.BloodWarnings = passed;
        var type = passed == BloodWarnings.Length ? PopupType.LargeCaution : PopupType.MediumCaution;
        _popup.PopupEntity(Loc.GetString($"wg-intimacy-blood-low-{passed}"), drinker.Body, drinker.Body, type);
        _popup.PopupEntity(Loc.GetString($"wg-intimacy-blood-low-{passed}-donor"), donor.Body, donor.Body, type);
    }

    /// <summary>Has one of the two swallow a mouthful from the other's gland every few seconds, and tells them once when it ends.</summary>
    private void Nurse(Session s, IntimacyActionPrototype action)
    {
        if (!action.Nurses || s.Solo || s.MouthfulsOver || _time.CurTime < s.NextMouthful)
            return;

        var drinker = action.Organ == InteractionOrgan.Producer ? s.Other(s.Initiator) : s.Initiator;
        var producer = s.Other(drinker);
        var first = s.NextMouthful == default;
        s.NextMouthful = _time.CurTime + MouthfulInterval;
        var liquid = _producers.Liquid(producer.Body);
        var result = _producers.Nurse(producer.Body, drinker.Body, Mouthful);
        s.MouthfulsOver = result != WGNurse.Drank;
        if (result == WGNurse.Drank)
        {
            if (!first)
                return;

            Send(s, drinker, $"wg-intimacy-nurse-{liquid}");
            Send(s, producer, $"wg-intimacy-nurse-{liquid}-given");
            return;
        }

        Send(s, drinker, $"wg-intimacy-nurse-{result}");
        Send(s, producer, $"wg-intimacy-nurse-{result}-given");
    }

    /// <summary>Lays the eggs that are due by now, evenly over the time of the action. A pause holds them back too.</summary>
    private void LayEggs(Session s, IntimacyActionPrototype action, bool all = false)
    {
        if (!action.Eggs || s.Solo)
            return;

        var progress = all ? 1 : 1 - (s.Deadline - _time.CurTime).TotalSeconds / action.Duration;
        var due = Math.Min(s.Clutch, (int) (s.Clutch * progress)) - s.Laid;
        var (lead, other) = (s.Initiator, s.Other(s.Initiator));
        if (due <= 0 || _reproduction.AddEggs(lead.Body, other.Body, due) == 0)
            return;

        s.Laid += due;
        s.Layee = other.Body;
        _popup.PopupEntity(Loc.GetString("wg-intimacy-egg-in", ("count", s.Laid)), other.Body, lead.Body);
        _popup.PopupEntity(Loc.GetString("wg-intimacy-egg-in-target", ("count", s.Laid)), other.Body, other.Body);
    }

    /// <summary>Brings the next egg out when it is time.</summary>
    /// <returns>Whether that was the last one, which ends the action.</returns>
    private bool BringOutEggs(Session s, IntimacyActionPrototype action)
    {
        if (action.Births == EggCarrier.None || _time.CurTime < s.NextBirth)
            return false;

        s.NextBirth = _time.CurTime + BirthInterval;
        var carrier = action.Births == EggCarrier.Lead ? s.Initiator : s.Other(s.Initiator);
        var left = _reproduction.PushEgg(carrier.Body);
        if (!s.Solo)
        {
            var other = s.Other(carrier);
            _popup.PopupEntity(Loc.GetString(left > 0 ? "wg-intimacy-egg-out" : "wg-intimacy-egg-out-last"), carrier.Body, other.Body);
        }

        if (left > 0)
            return false;

        SetPhase(s, IntimacyPhase.Idle, carrier, "wg-intimacy-egg-last", "wg-intimacy-egg-out-last", keepStance: true);
        return true;
    }

    /// <summary>Whether a body has at least one foot and nothing on it.</summary>
    private bool Barefoot(EntityUid body)
    {
        return !_inventory.TryGetSlotEntity(body, "shoes", out _) && !_organs.InHardsuit(body)
            && _parts.GetBodyChildrenOfType(body, BodyPartType.Foot).Any();
    }

    private bool HasPaws(EntityUid body) => TryComp<HumanoidAppearanceComponent>(body, out var looks) && Pawed.Contains(looks.Species);

    /// <summary>Ends an action that ran its full time with the rest of the clutch it was for.</summary>
    private void FinishLaying(Session s)
    {
        var lead = s.Initiator;
        LayEggs(s, s.Action!, true);
        if (s.Laid > 0)
            SetPhase(s, IntimacyPhase.Idle, lead, "wg-intimacy-eggs-given", "wg-intimacy-egg-started", keepStance: true);
        else
            SetPhase(s, IntimacyPhase.Idle, lead, "wg-intimacy-settled", "wg-intimacy-settled", keepStance: true);
    }

    /// <summary>Whether one player's body may affect another's outside a session: in reach, with no block or recent stop between them.</summary>
    internal bool MayAffect(EntityUid source, EntityUid target, float range)
    {
        return MayContact(source, target) && _interaction.InRangeUnobstructed(source, target, range, popup: false);
    }

    /// <summary>Whether two bodies have players with no block or recent stop between them.</summary>
    internal bool MayContact(EntityUid source, EntityUid target)
    {
        return TryComp<ActorComponent>(source, out var a) && TryComp<ActorComponent>(target, out var b)
            && MayContact(a.PlayerSession, b.PlayerSession);
    }
}
