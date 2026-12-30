using System.Linq;
using Content.Server.Bible.Components;
using Content.Server.Body.Components;
using Content.Shared._Common.Consent;
using Content.Shared._NF.Implants.Components;
using Content.Shared._WG.BloodChemistry;
using Content.Shared._WG.MeridianTraits.Hemophage;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.Humanoid;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Popups;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.MeridianTraits.Hemophage;

/// <summary>What came of a sip of a willing donor's blood.</summary>
public enum WGSip : byte
{
    Drank,

    /// <summary>The drinker can hold no more.</summary>
    Full,

    /// <summary>The donor has none left.</summary>
    Dry,

    /// <summary>The tongue won't take this donor's blood.</summary>
    Refused,
}

public sealed partial class WGHemophageSystem
{
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedConsentSystem _consent = default!;
    [Dependency] private WGBeingDrainedSystem _held = default!;

    /// <summary>Consent toggle that lets hemophages feed on a player.</summary>
    public static readonly ProtoId<ConsentTogglePrototype> DrainConsent = "WGHemophageDrain";

    private static readonly SoundSpecifier DrinkSound = new SoundPathSpecifier("/Audio/Items/drink.ogg");

    /// <summary>How long past the bite the victim's hold lasts if the bite never reports its end.</summary>
    private static readonly TimeSpan HoldGrace = TimeSpan.FromSeconds(1);

    /// <summary>Feeding rules for a body that has a corrupted tongue but no tumor of its own.</summary>
    private static readonly WGHemophageComponent DrainDefaults = new();

    private void InitializeDrain()
    {
        SubscribeLocalEvent<WGHemophageDrainerComponent, ComponentStartup>(OnDrainerStartup);
        SubscribeLocalEvent<WGHemophageDrainerComponent, ComponentShutdown>(OnDrainerShutdown);
        SubscribeLocalEvent<WGHemophageDrainerComponent, WGHemophageDrainActionEvent>(OnDrainAction);
        SubscribeLocalEvent<WGHemophageDrainerComponent, WGHemophageDrainDoAfterEvent>(OnDrainDoAfter);
        InitializeAsk();
        InitializeExamine();
    }

    private void OnDrainerStartup(Entity<WGHemophageDrainerComponent> ent, ref ComponentStartup args)
    {
        _actions.AddAction(ent, ref ent.Comp.DrainAction, ent.Comp.DrainActionId);
        _actions.AddAction(ent, ref ent.Comp.AskAction, ent.Comp.AskActionId);
        if (TryComp<WGHemophageComponent>(ent, out var hemophage) && hemophage.Dormant)
        {
            _actions.SetEnabled(ent.Comp.DrainAction, false);
            _actions.SetEnabled(ent.Comp.AskAction, false);
        }
    }

    private void OnDrainerShutdown(Entity<WGHemophageDrainerComponent> ent, ref ComponentShutdown args)
    {
        WithdrawAsksBy(ent);
        if (TerminatingOrDeleted(ent))
            return;

        _actions.RemoveAction(ent, ent.Comp.DrainAction);
        _actions.RemoveAction(ent, ent.Comp.AskAction);
    }

    private void OnDrainAction(Entity<WGHemophageDrainerComponent> ent, ref WGHemophageDrainActionEvent args)
    {
        if (args.Handled || !TryComp<BloodstreamComponent>(ent, out var blood))
            return;

        if (!TryComp<PullerComponent>(ent, out var puller) || puller.Pulling is not { } victim
            || !HasComp<MobStateComponent>(victim))
        {
            _popup.PopupEntity(Loc.GetString("wg-hemophage-drain-no-target"), ent, ent, PopupType.SmallCaution);
            return;
        }

        if (!CanDrain(ent, blood, victim, out _))
            return;

        if (!_consent.HasConsent(victim, DrainConsent))
        {
            _popup.PopupEntity(Loc.GetString("wg-hemophage-drain-no-consent", ("target", victim)), ent, ent, PopupType.SmallCaution);
            return;
        }

        args.Handled = true;
        var biteTime = Rules(ent).BiteTime;
        var doAfter = new DoAfterArgs(EntityManager, ent, biteTime, new WGHemophageDrainDoAfterEvent(), ent, target: victim)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = false,
        };
        if (!_doAfter.TryStartDoAfter(doAfter))
            return;

        _held.Hold(victim, ent, biteTime + HoldGrace);
        _popup.PopupEntity(Loc.GetString("wg-hemophage-drain-held", ("user", ent)), victim, victim, PopupType.MediumCaution);
    }

    private WGHemophageComponent Rules(EntityUid drinker) => CompOrNull<WGHemophageComponent>(drinker) ?? DrainDefaults;

    /// <summary>The most blood this drinker can hold: a hemophage's whole pool, or a full bloodstream for anyone else.</summary>
    private FixedPoint2 DrinkerMax(EntityUid drinker, BloodstreamComponent blood)
    {
        return TryComp<WGHemophageComponent>(drinker, out var hemophage)
            ? MaxBlood((drinker, hemophage, blood))
            : blood.BloodMaxVolume;
    }

    /// <summary>
    /// Whether <paramref name="drinker"/> can ask to drink from <paramref name="donor"/> now, telling the drinker why
    /// not. The consent toggle is not checked here: a willing donor has agreed. A donor the tongue won't touch, such as
    /// a chaplain, is told nothing and sets <paramref name="declined"/>, so the ask can read as a plain no.
    /// </summary>
    public bool CanFeedOn(EntityUid drinker, EntityUid donor, out bool declined)
    {
        declined = false;
        return TryComp<BloodstreamComponent>(drinker, out var blood)
               && CanDrain(drinker, blood, donor, true, out _, out declined);
    }

    /// <summary>The blood meal a donor's blood is to a drinker: an animal's whatever its blood, else its blood's own.</summary>
    public WGBloodMealPrototype DonorMeal(EntityUid drinker, EntityUid donor, BloodstreamComponent donorBlood)
    {
        return IsAnimal(Rules(drinker), donor) ? _meals.GetAnimalMeal() : _meals.GetMeal(donorBlood.BloodReagent);
    }

    /// <summary>Checks the donor is someone whose blood the tongue will take, explaining why not.</summary>
    private bool CanDrain(EntityUid uid, BloodstreamComponent blood, EntityUid victim, out WGBloodMealPrototype? meal)
    {
        return CanDrain(uid, blood, victim, false, out meal, out _);
    }

    /// <summary>
    /// Checks the donor is someone whose blood the tongue will take, explaining why not. For an ask
    /// (<paramref name="asked"/>), a blessed or garlic-laced donor is not a bite flinched from: neither of them is
    /// told anything and <paramref name="declined"/> is set instead.
    /// </summary>
    private bool CanDrain(EntityUid uid, BloodstreamComponent blood, EntityUid victim, bool asked,
        out WGBloodMealPrototype? meal, out bool declined)
    {
        meal = null;
        declined = false;
        var rules = Rules(uid);
        if (BloodOf(uid, blood) >= DrinkerMax(uid, blood))
        {
            _popup.PopupEntity(Loc.GetString("wg-hemophage-drain-full"), uid, uid, PopupType.SmallCaution);
            return false;
        }

        if (_mobState.IsDead(victim))
        {
            _popup.PopupEntity(Loc.GetString("wg-hemophage-drain-dead"), uid, uid, PopupType.SmallCaution);
            return false;
        }

        if (!TryComp<BloodstreamComponent>(victim, out var victimBlood) || BloodOf(victim, victimBlood) <= FixedPoint2.Zero)
        {
            _popup.PopupEntity(Loc.GetString("wg-hemophage-drain-unsuitable", ("target", victim)), uid, uid, PopupType.SmallCaution);
            return false;
        }

        var found = DonorMeal(uid, victim, victimBlood);
        if (found.Refused)
        {
            _popup.PopupEntity(Loc.GetString("wg-hemophage-drain-unsuitable", ("target", victim)), uid, uid, PopupType.SmallCaution);
            return false;
        }

        var holy = HasComp<BibleUserComponent>(victim) || HasComp<BibleUserImplantComponent>(victim);
        if (asked && (holy || HasRepellent(rules, victim, victimBlood)))
        {
            declined = true;
            return false;
        }

        if (holy)
        {
            _popup.PopupEntity(Loc.GetString("wg-hemophage-drain-holy-victim", ("user", uid)), victim, victim, PopupType.MediumCaution);
            _popup.PopupEntity(Loc.GetString("wg-hemophage-drain-holy", ("target", victim)), uid, uid, PopupType.MediumCaution);
            return false;
        }

        if (HasRepellent(rules, victim, victimBlood))
        {
            _popup.PopupEntity(Loc.GetString("wg-hemophage-drain-garlic-victim", ("user", uid)), victim, victim, PopupType.MediumCaution);
            _popup.PopupEntity(Loc.GetString("wg-hemophage-drain-garlic", ("target", victim)), uid, uid, PopupType.MediumCaution);
            return false;
        }

        if (found.Fill > 0f && BloodOf(uid, blood) >= BloodLimit(uid, blood, found))
        {
            _popup.PopupEntity(Loc.GetString("wg-hemophage-drain-capped"), uid, uid, PopupType.SmallCaution);
            return false;
        }

        meal = found;
        return true;
    }

    private bool HasRepellent(WGHemophageComponent rules, EntityUid victim, BloodstreamComponent victimBlood)
    {
        return _solution.TryGetSolution(victim, victimBlood.ChemicalSolutionName, out _, out var chemicals)
               && chemicals.GetTotalPrototypeQuantity(rules.RepellentReagent) > FixedPoint2.Zero;
    }

    /// <summary>Anything but a person, monkeys and kobolds included: its blood is an animal's, whatever its reagent.</summary>
    private bool IsAnimal(WGHemophageComponent rules, EntityUid victim)
    {
        return !TryComp<HumanoidAppearanceComponent>(victim, out var humanoid)
               || rules.LesserSpecies.Contains(humanoid.Species);
    }

    private void OnDrainDoAfter(Entity<WGHemophageDrainerComponent> ent, ref WGHemophageDrainDoAfterEvent args)
    {
        if (args.Target is { } held)
            _held.Release(held, ent);

        if (args.Cancelled)
        {
            _popup.PopupEntity(Loc.GetString("wg-hemophage-drain-stopped"), ent, ent);
            return;
        }

        if (args.Handled || args.Target is not { } victim)
            return;

        if (!TryComp<PullerComponent>(ent, out var puller) || puller.Pulling != victim)
        {
            _popup.PopupEntity(Loc.GetString("wg-hemophage-drain-stopped"), ent, ent);
            return;
        }

        args.Handled = true;
        TryFeed(ent, victim);
    }

    /// <summary>One bite from the victim: their blood into the drinker, with everything it tells both of them.</summary>
    /// <returns>The blood taken from the victim.</returns>
    public FixedPoint2 TryFeed(EntityUid drinker, EntityUid victim)
    {
        return Feed(drinker, victim, 1f, willing: false);
    }

    /// <summary>
    /// One feed from a living donor, without any hold: up to a bite of their blood, of which
    /// <paramref name="yield"/> times the meal's fill reaches the drinker. A willing feed passes
    /// <see cref="WGHemophageComponent.WillingYield"/> and <paramref name="willing"/>, which changes only what the donor
    /// reads. Checks the same refusals as a bite, but not the consent toggle.
    /// </summary>
    /// <returns>The blood taken from the donor.</returns>
    public FixedPoint2 Feed(EntityUid drinker, EntityUid donor, float yield, bool willing)
    {
        if (!TryComp<BloodstreamComponent>(drinker, out var blood) || !TryComp<BloodstreamComponent>(donor, out var donorBlood))
            return FixedPoint2.Zero;

        if (!CanDrain(drinker, blood, donor, willing, out var meal, out var declined) || meal == null)
        {
            if (declined)
                Declined(drinker, donor);
            return FixedPoint2.Zero;
        }

        var rules = Rules(drinker);
        var bite = blood.BloodMaxVolume * rules.BiteRatio;
        var limit = BloodLimit(drinker, blood, meal);
        var drained = FixedPoint2.Min(BloodOf(donor, donorBlood), bite);
        var fill = meal.Fill * yield;
        if (fill > 0f)
            drained = FixedPoint2.Min(drained, (limit - BloodOf(drinker, blood)) / fill);
        if (drained <= FixedPoint2.Zero)
            return FixedPoint2.Zero;

        drained = Swallow((drinker, blood), (donor, donorBlood), meal, drained, yield, 1f);

        var donorLeft = BloodOf(donor, donorBlood);
        var how = willing ? "was given" : "drained";
        var mealId = meal.ID;
        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(drinker):player} {how} {drained}u of blood from {ToPrettyString(donor):target} (meal {mealId}, new blood volume: {donorLeft}u)");

        var donorMessage = willing ? "wg-hemophage-feed-donor" : "wg-hemophage-drain-victim";
        _popup.PopupEntity(Loc.GetString(donorMessage, ("user", drinker)), donor, donor, PopupType.MediumCaution);

        var taste = meal.Taste is { } tasteId ? Loc.GetString(tasteId) : string.Empty;
        _popup.PopupEntity(Loc.GetString("wg-hemophage-drain-drink", ("target", donor), ("taste", taste)), drinker, drinker);
        _audio.PlayPvs(DrinkSound, drinker, AudioParams.Default.WithVolume(-2f));

        if (drained < bite && BloodOf(drinker, blood) >= limit - bite * fill)
            _popup.PopupEntity(Loc.GetString("wg-hemophage-drain-slaked"), drinker, drinker);

        var donorNormal = donorBlood.BloodMaxVolume;
        if (donorLeft <= donorNormal * rules.PaleRatio)
        {
            _popup.PopupEntity(Loc.GetString("wg-hemophage-drain-pale"), drinker, drinker, PopupType.SmallCaution);
            _popup.PopupEntity(Loc.GetString("wg-hemophage-drain-pale-victim"), donor, donor, PopupType.MediumCaution);
        }

        var deathLine = donorNormal * rules.DeathRatio;
        if (donorLeft <= deathLine)
            _popup.PopupEntity(Loc.GetString("wg-hemophage-drain-dry", ("target", donor)), drinker, drinker, PopupType.LargeCaution);
        else if (donorLeft - bite <= deathLine)
            _popup.PopupEntity(Loc.GetString("wg-hemophage-drain-hesitate", ("target", donor)), drinker, drinker, PopupType.MediumCaution);

        return drained;
    }

    /// <summary>
    /// A small part of a bite from a donor who agreed to more of them, told to nobody: what came of it is the caller's to
    /// tell. Nothing but an empty donor stops it, so enough of them kill.
    /// </summary>
    /// <param name="share">How much of a full bite it is.</param>
    public WGSip Sip(EntityUid drinker, EntityUid donor, float share)
    {
        if (!TryComp<BloodstreamComponent>(drinker, out var blood)
            || !TryComp<BloodstreamComponent>(donor, out var donorBlood)
            || _mobState.IsDead(donor))
            return WGSip.Refused;

        var rules = Rules(drinker);
        var meal = DonorMeal(drinker, donor, donorBlood);
        if (meal.Refused
            || HasComp<BibleUserComponent>(donor)
            || HasComp<BibleUserImplantComponent>(donor)
            || HasRepellent(rules, donor, donorBlood))
            return WGSip.Refused;

        var room = BloodLimit(drinker, blood, meal) - BloodOf(drinker, blood);
        if (room <= FixedPoint2.Zero)
            return WGSip.Full;

        var left = BloodOf(donor, donorBlood);
        if (left <= FixedPoint2.Zero)
            return WGSip.Dry;

        var sip = FixedPoint2.Min(blood.BloodMaxVolume * rules.BiteRatio * share, left);
        var fill = meal.Fill * rules.WillingYield;
        if (fill > 0f)
            sip = FixedPoint2.Min(sip, room / fill);

        sip = Swallow((drinker, blood), (donor, donorBlood), meal, sip, rules.WillingYield, share);
        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(drinker):player} sipped {sip}u of blood from {ToPrettyString(donor):target} in a private interaction");
        return WGSip.Drank;
    }

    /// <summary>Moves blood from a donor to a drinker, with what else is in it, and leaves the mark.</summary>
    /// <param name="bite">How much of a full bite was meant, which its nausea goes by.</param>
    /// <returns>The blood taken from the donor.</returns>
    private FixedPoint2 Swallow(Entity<BloodstreamComponent> drinker, Entity<BloodstreamComponent> donor,
        WGBloodMealPrototype meal, FixedPoint2 amount, float yield, float bite)
    {
        var rules = Rules(drinker);
        amount = TakeBlood(donor, donor.Comp, amount);
        Intake(drinker, meal, amount, WGBloodIntake.LivingDonor, donor, yield, bite);
        SiphonChemicals(drinker, donor, rules, amount.Float() / (drinker.Comp.BloodMaxVolume * rules.BiteRatio).Float());
        MarkBitten(donor, rules.BiteMarkDuration);
        return amount;
    }

    /// <summary>Drink and drugs in the donor's blood come with it: <paramref name="bite"/> of a full bite's share.</summary>
    private void SiphonChemicals(Entity<BloodstreamComponent> drinker, Entity<BloodstreamComponent> donor,
        WGHemophageComponent rules, float bite)
    {
        if (!_solution.TryGetSolution(donor.Owner, donor.Comp.ChemicalSolutionName, out var from, out var carried)
            || !_solution.TryGetSolution(drinker.Owner, drinker.Comp.ChemicalSolutionName, out var into, out var held))
            return;

        var kept = rules.UnsiphonedReagents.Select(id => id.Id).ToArray();
        var volume = carried.Volume;
        foreach (var reagent in kept)
        {
            volume -= carried.GetTotalPrototypeQuantity(reagent);
        }

        var taken = FixedPoint2.Min(volume * rules.BiteChemicalShare * bite, held.AvailableVolume);
        if (taken > FixedPoint2.Zero)
            _solution.TryAddSolution(into.Value, _solution.SplitSolutionWithout(from.Value, taken, kept));
    }
}
