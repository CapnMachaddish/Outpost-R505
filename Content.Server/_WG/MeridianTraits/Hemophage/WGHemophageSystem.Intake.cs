using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Shared._WG.BloodChemistry;
using Content.Shared._WG.MeridianTraits.Hemophage;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Mind.Components;

namespace Content.Server._WG.MeridianTraits.Hemophage;

/// <summary>How a blood reached a drinker, which decides how much of its meal it gets.</summary>
public enum WGBloodIntake : byte
{
    /// <summary>Straight from a living body, by a bite or a willing feed: full fill, and the meal's boon and cost.</summary>
    LivingDonor,

    /// <summary>Drunk or eaten: thin unless the meal says otherwise, and the drinker tastes it.</summary>
    Swallowed,

    /// <summary>Bagged, dripped or injected: thin unless the meal says otherwise, and never tasted.</summary>
    Infused,
}

/// <summary>
/// Blood intake: every blood, by every route, resolves to a blood meal and a volume and goes through
/// <see cref="Intake"/>.
/// </summary>
public sealed partial class WGHemophageSystem
{
    /// <summary>The reagent given blood counts as when the caller names none: a bottle or drip of red blood.</summary>
    public const string DonorBlood = "Blood";

    private readonly Dictionary<WGBloodMealPrototype, FixedPoint2> _swallowed = new();
    private readonly Dictionary<WGBloodMealPrototype, FixedPoint2> _infused = new();

    /// <summary>
    /// Takes in <paramref name="volume"/> of a blood. Applies the meal's fill (thin blood at
    /// <see cref="WGHemophageComponent.ThinFill"/> of it unless the meal is not <see cref="WGBloodMealPrototype.Thin"/>,
    /// a donor's times <paramref name="yield"/>) up to its cap, its
    /// nausea and its always effects; a living donor's blood also satiates when the meal does and the donor has a mind,
    /// and starts the meal's boon and cost. Swallowed blood tells its taste; a donor's taste is the caller's to tell.
    /// A refused meal does nothing, and a donor-only meal does nothing but from a living donor.
    /// </summary>
    /// <returns>The change in the drinker's blood: negative for a blood that costs blood.</returns>
    public FixedPoint2 Intake(EntityUid drinker, WGBloodMealPrototype meal, FixedPoint2 volume, WGBloodIntake source,
        EntityUid? donor = null, float yield = 1f, float bite = 1f)
    {
        if (meal.Refused || (meal.DonorOnly && source != WGBloodIntake.LivingDonor)
            || volume <= FixedPoint2.Zero || !TryComp<BloodstreamComponent>(drinker, out var blood))
            return FixedPoint2.Zero;

        var rules = Rules(drinker);
        var hemophage = CompOrNull<WGHemophageComponent>(drinker);
        var gain = volume * FillShare(rules, meal, source, yield);

        var change = FixedPoint2.Zero;
        if (gain > FixedPoint2.Zero)
            change = GiveBlood(drinker, blood, gain, BloodLimit(drinker, blood, meal));
        else if (gain < FixedPoint2.Zero)
            change = -TakeBlood(drinker, blood, -gain);

        if (hemophage != null && meal.Nausea > 0f)
        {
            // A bite brings the meal's full nausea, a sip its share of it; thin blood a share of it by how much of a bite it was.
            var share = source == WGBloodIntake.LivingDonor
                ? bite
                : MathF.Min(1f, volume.Float() / MathF.Max(1f, (blood.BloodMaxVolume * rules.BiteRatio).Float()));
            AddNausea((drinker, hemophage), meal.Nausea * share);
        }

        _meals.ApplyAlways(drinker, meal, volume.Float());

        if (source == WGBloodIntake.LivingDonor)
        {
            if (hemophage != null && meal.Satiates && donor is { } giver && HasMind(giver))
                Satiate((drinker, hemophage));

            _meals.Begin(drinker, meal, rules.BoonDuration, rules.CostDuration);
        }
        else if (source == WGBloodIntake.Swallowed && hemophage != null && meal.Taste is { } taste
                 && _timing.CurTime >= hemophage.NextTasteMessage)
        {
            hemophage.NextTasteMessage = _timing.CurTime + hemophage.TasteMessageInterval;
            _popup.PopupEntity(Loc.GetString(taste), drinker, drinker);
        }

        return change;
    }

    /// <summary>Share of the volume taken in that reaches the pool.</summary>
    private static float FillShare(WGHemophageComponent rules, WGBloodMealPrototype meal, WGBloodIntake source, float yield)
    {
        var share = meal.Fill * yield;
        return source == WGBloodIntake.LivingDonor || !meal.Thin ? share : share * rules.ThinFill;
    }

    /// <summary>The most blood this meal can fill the drinker to: its whole pool, or less for a capped meal.</summary>
    private FixedPoint2 BloodLimit(EntityUid drinker, BloodstreamComponent blood, WGBloodMealPrototype meal)
    {
        var max = DrinkerMax(drinker, blood);
        return meal.Cap is { } cap ? FixedPoint2.Min(max, max * cap) : max;
    }

    /// <summary>Adds blood to any drinker up to <paramref name="limit"/>: a hemophage's pool, or anyone's bloodstream.</summary>
    /// <returns>The blood actually added.</returns>
    private FixedPoint2 GiveBlood(EntityUid drinker, BloodstreamComponent blood, FixedPoint2 amount, FixedPoint2 limit)
    {
        if (TryComp<WGHemophageComponent>(drinker, out var hemophage))
            return AddBlood((drinker, hemophage, blood), amount, limit);

        amount = FixedPoint2.Min(amount, limit - BloodOf(drinker, blood));
        return amount > FixedPoint2.Zero && _bloodstream.TryModifyBloodLevel(drinker, amount, blood)
            ? amount
            : FixedPoint2.Zero;
    }

    private bool HasMind(EntityUid uid)
    {
        return TryComp<MindContainerComponent>(uid, out var mind) && mind.HasMind;
    }

    /// <summary>A person's blood slows the tumor's hunger for a while and settles the stomach.</summary>
    private void Satiate(Entity<WGHemophageComponent> ent)
    {
        ent.Comp.SatiatedUntil = _timing.CurTime + ent.Comp.SatiatedDuration;
        ent.Comp.Nausea *= ent.Comp.SatiatedNauseaMultiplier;
        _alerts.ShowAlert(ent, ent.Comp.SatiatedAlert);
    }

    /// <summary>
    /// Whether a reagent is a blood some meal lists and that can be drunk; <paramref name="meal"/> is its meal. A
    /// donor-only meal's reagent, such as sugar, is not blood outside a living body.
    /// </summary>
    public bool IsDrinkableBlood(string reagent, out WGBloodMealPrototype meal)
    {
        meal = _meals.GetMeal(reagent);
        foreach (var listed in meal.Reagents)
        {
            if (listed.Id == reagent)
                return !meal.Refused && !meal.DonorOnly;
        }

        return false;
    }

    /// <summary>
    /// Every drinkable blood that reaches the stomach or the veins as a reagent goes into the pool by its meal, thin unless
    /// the meal says otherwise: swallowed from the stomach, infused from the chemical stream. Refused bloods are left
    /// where they are.
    /// </summary>
    private void AbsorbBlood(Entity<WGHemophageComponent, BloodstreamComponent> ent)
    {
        var (uid, comp, blood) = ent;
        _swallowed.Clear();
        _infused.Clear();

        if (TryComp<BodyComponent>(uid, out var body))
        {
            foreach (var stomach in _body.GetBodyOrganEntityComps<StomachComponent>((uid, body)))
            {
                if (_solution.TryGetSolution(stomach.Owner, StomachSystem.DefaultSolutionName, out var contents, out _))
                    TakeDrinkable(contents.Value, _swallowed);
            }
        }

        if (_solution.TryGetSolution(uid, blood.ChemicalSolutionName, out var chemicals, out _))
            TakeDrinkable(chemicals.Value, _infused);

        if (_swallowed.Count == 0 && _infused.Count == 0)
            return;

        var warming = FixedPoint2.Zero;
        foreach (var (meal, volume) in _swallowed)
        {
            if (Intake(uid, meal, volume, WGBloodIntake.Swallowed) > FixedPoint2.Zero)
                warming += volume;
        }

        foreach (var (meal, volume) in _infused)
        {
            if (Intake(uid, meal, volume, WGBloodIntake.Infused) > FixedPoint2.Zero)
                warming += volume;
        }

        _swallowed.Clear();
        _infused.Clear();

        // A later, smaller absorption never cuts short the warmth of an earlier one.
        var warmUntil = _timing.CurTime + TimeSpan.FromSeconds(warming.Float());
        if (warming > FixedPoint2.Zero && warmUntil > comp.BloodWarmthUntil)
            comp.BloodWarmthUntil = warmUntil;
    }

    /// <summary>Removes every drinkable blood from a solution, adding each volume to its meal's total.</summary>
    private void TakeDrinkable(Entity<SolutionComponent> solution, Dictionary<WGBloodMealPrototype, FixedPoint2> taken)
    {
        foreach (var quantity in solution.Comp.Solution.Contents.ToArray())
        {
            if (!IsDrinkableBlood(quantity.Reagent.Prototype, out var meal))
                continue;

            _solution.RemoveReagent(solution, quantity);
            taken[meal] = taken.GetValueOrDefault(meal) + quantity.Quantity;
        }
    }
}
