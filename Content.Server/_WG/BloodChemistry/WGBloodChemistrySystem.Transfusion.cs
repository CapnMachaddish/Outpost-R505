using System.Linq;
using Content.Server._WG.BioAugments;
using Content.Server._WG.Moyo;
using Content.Server._WG.Wolfmed.Medical;
using Content.Server.Body.Components;
using Content.Shared._WG.BloodChemistry;
using Content.Shared._WG.MeridianTraits.Hemophage;
using Content.Shared._WG.Wolfmed.Compat;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.BloodChemistry;

public sealed partial class WGBloodChemistrySystem
{
    [Dependency] private WolfmedDamageableSystem _damageable = default!;
    [Dependency] private WolfmedIvDripSystem _ivDrip = default!;

    /// <summary>The fluid a universal globin pack holds, which any body a pack treats turns into its own blood.</summary>
    public static readonly ProtoId<ReagentPrototype> UniversalGlobin = "WGUniversalGlobin";

    /// <summary>What another chemistry's donor blood becomes in a body's chemical stream.</summary>
    public static readonly ProtoId<ReagentPrototype> AgglutinatedBlood = "WGAgglutinatedBlood";

    /// <summary>Bloodloss damage healed by each unit of matched donor blood; a pack heals 2.5 for its 30 u.</summary>
    public static readonly FixedPoint2 DonorBloodlossHealPerUnit = FixedPoint2.FromCents(30);

    private const string Bloodloss = "Bloodloss";

    private static readonly string[] GlobinReagents = { UniversalGlobin.Id };

    /// <summary>Only the globin in this successful injection goes straight from chemicals to blood.</summary>
    private void OnHyposprayInjected(Entity<HyposprayComponent> ent, ref WGHyposprayInjectedEvent args)
    {
        var injected = args.Dose.GetTotalPrototypeQuantity(UniversalGlobin.Id);
        if (injected <= FixedPoint2.Zero ||
            !TryComp(args.Target, out BloodstreamComponent? stream) ||
            TransfusionChemistry((args.Target, stream)) == null ||
            !_solutions.ResolveSolution(args.Target, stream.ChemicalSolutionName, ref stream.ChemicalSolution, out var chemicals))
            return;

        if (GiveAsVolume((args.Target, stream), chemicals, GlobinReagents, injected) > FixedPoint2.Zero)
            _solutions.UpdateChemicals(stream.ChemicalSolution.Value, needsReactionsProcessing: false);
    }

    /// <summary>The patient's chemistry if they accept ordinary transfusions.</summary>
    private WGBloodChemistryPrototype? TransfusionChemistry(Entity<BloodstreamComponent> patient)
    {
        if (HasComp<WGHemophageComponent>(patient) || HasComp<WGMoyoDeepBlueComponent>(patient) ||
            !_ivDrip.PacksCanTreat(patient))
            return null;

        return GetChemistry(patient, patient.Comp);
    }

    /// <summary>
    /// Takes what a needle puts straight into a body's blood out of <paramref name="incoming"/>, up to what fits: blood
    /// of the body's own chemistry as volume that also heals Bloodloss, universal globin as volume, and another
    /// chemistry's donor blood as agglutinated blood in the chemical stream. Everything else stays. Does nothing for a
    /// hemophage, a Moyo, a body whose blood has no chemistry or one blood packs don't treat.
    /// </summary>
    public void Transfuse(Entity<BloodstreamComponent> patient, Solution incoming)
    {
        if (incoming.Volume <= FixedPoint2.Zero || TransfusionChemistry(patient) is not { } chemistry)
            return;

        if (chemistry.Donor)
        {
            var matched = GiveAsVolume(patient, incoming, BloodsOf(chemistry));
            HealBloodloss(patient, matched * DonorBloodlossHealPerUnit);
        }

        GiveAsVolume(patient, incoming, GlobinReagents);
        Agglutinate(patient, incoming, chemistry);
    }

    /// <summary>Whether a reagent is donor blood: the blood of a chemistry that counts as donor blood.</summary>
    public bool IsDonorBlood(string reagent)
    {
        return _byReagent.TryGetValue(reagent, out var chemistry) && chemistry.Donor;
    }

    /// <summary>Destroys up to <paramref name="amount"/> of a body's blood without spilling it.</summary>
    public void DestroyBlood(EntityUid uid, FixedPoint2 amount)
    {
        if (amount <= FixedPoint2.Zero || !TryComp(uid, out BloodstreamComponent? bloodstream) ||
            !_solutions.ResolveSolution(uid, bloodstream.BloodSolutionName, ref bloodstream.BloodSolution, out _))
            return;

        _solutions.SplitSolution(bloodstream.BloodSolution.Value, amount);
    }

    private static string[] BloodsOf(WGBloodChemistryPrototype chemistry)
    {
        return chemistry.OtherReagents.Select(reagent => reagent.Id).Prepend(chemistry.Reagent.Id).ToArray();
    }

    /// <summary>As much of these reagents as fits goes into the body as its own blood. Returns the units given.</summary>
    private FixedPoint2 GiveAsVolume(Entity<BloodstreamComponent> patient, Solution incoming, string[] reagents,
        FixedPoint2? limit = null)
    {
        var present = incoming.GetTotalPrototypeQuantity(reagents);
        if (present <= FixedPoint2.Zero ||
            !_solutions.ResolveSolution(patient.Owner, patient.Comp.BloodSolutionName, ref patient.Comp.BloodSolution,
                out var blood))
            return FixedPoint2.Zero;

        var fits = FixedPoint2.Min(present, blood.AvailableVolume, limit ?? present);
        if (fits <= FixedPoint2.Zero || !_bloodstream.TryModifyBloodLevel(patient, fits, patient.Comp))
            return FixedPoint2.Zero;

        incoming.SplitSolutionWithOnly(fits, reagents);
        return fits;
    }

    /// <summary>Heals up to this much Bloodloss, as the bloodstream heals it, never below none.</summary>
    private void HealBloodloss(EntityUid uid, FixedPoint2 amount)
    {
        if (amount <= FixedPoint2.Zero || !TryComp(uid, out DamageableComponent? damageable))
            return;

        var heal = FixedPoint2.Min(amount, damageable.Damage.DamageDict.GetValueOrDefault(Bloodloss));
        if (heal <= FixedPoint2.Zero)
            return;

        _damageable.ChangeDamage((uid, damageable), new DamageSpecifier { DamageDict = { [Bloodloss] = -heal } },
            ignoreResistances: true, interruptsDoAfters: false);
    }

    /// <summary>Another chemistry's donor blood, as much as the chemical stream holds, becomes agglutinated blood there.</summary>
    private void Agglutinate(Entity<BloodstreamComponent> patient, Solution incoming, WGBloodChemistryPrototype chemistry)
    {
        var foreign = new List<string>();
        foreach (var quantity in incoming.Contents)
        {
            var id = quantity.Reagent.Prototype;
            if (_byReagent.TryGetValue(id, out var other) && other.Donor && other.ID != chemistry.ID && !foreign.Contains(id))
                foreign.Add(id);
        }

        if (foreign.Count == 0 ||
            !_solutions.ResolveSolution(patient.Owner, patient.Comp.ChemicalSolutionName, ref patient.Comp.ChemicalSolution,
                out var chemicals))
            return;

        var reagents = foreign.ToArray();
        var fits = FixedPoint2.Min(incoming.GetTotalPrototypeQuantity(reagents), chemicals.AvailableVolume);
        if (fits <= FixedPoint2.Zero)
            return;

        var clumped = incoming.SplitSolutionWithOnly(fits, reagents);
        _bloodstream.TryAddToChemicals(patient, new Solution(AgglutinatedBlood.Id, clumped.Volume), patient.Comp);
    }
}
