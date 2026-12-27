#nullable enable
using System.Linq;
using Content.IntegrationTests.Tests._WG.BloodChemistry;
using Content.Server._WG.BloodChemistry;
using Content.Server._WG.InnateOrgans;
using Content.Server._WG.MeridianTraits.Hemophage;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Shared._WG.Augments;
using Content.Shared._WG.BloodChemistry;
using Content.Shared._WG.InnateOrgans;
using Content.Shared._WG.MeridianTraits.Hemophage;
using Content.Shared.Alert;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.MeridianTraits;

/// <summary>
/// Where a hemophage's blood comes from and what it does: a living donor's blood fills by its meal and starts the
/// meal's effects while the same blood from a cup fills thin and starts nothing, a new meal replaces the last, only a
/// donor with a mind satiates, animal blood caps and sickens, hydraulic fluid is refused, deep-blue costs blood, a
/// sugary drink is no blood at all, and universal globin fills fully but sickens.
/// </summary>
[TestFixture]
[TestOf(typeof(WGHemophageSystem))]
public sealed class HemophageFeedingTest
{
    private static readonly ProtoId<WGBloodMealPrototype> Haemocyanin = "WGBloodMealHaemocyanin";
    private static readonly ProtoId<WGBloodMealPrototype> Phytoglobin = "WGBloodMealPhytoglobin";
    private static readonly ProtoId<WGBloodMealPrototype> DeepBlue = "WGBloodMealDeepBlue";

    /// <summary>Units in a cup put straight into the stomach.</summary>
    private const int CupVolume = 20;

    /// <summary>A Human given Haemocyanin bitten fills by that meal and starts it; the same blood from a cup fills thin and starts nothing.</summary>
    [Test]
    public async Task LivingDonorStartsMealCupDoesNotTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var hemophages = entMan.System<WGHemophageSystem>();
        var meals = entMan.System<WGBloodMealSystem>();
        var map = await BloodChemistryKit.CreateMap(pair);

        EntityUid biter = default, sipper = default, donor = default;
        await server.WaitPost(() =>
        {
            biter = HemophageKit.Spawn(entMan, server.ProtoMan, map.GridCoords);
            sipper = HemophageKit.Spawn(entMan, server.ProtoMan, map.GridCoords);
            donor = entMan.SpawnAttachedTo(BloodChemistryKit.Human, map.GridCoords);
            entMan.System<WGBloodChemistrySystem>().Apply(donor, BloodChemistryKit.Haemocyanin);
        });

        await pair.RunSeconds(2);

        var meal = server.ProtoMan.Index(Haemocyanin);
        WGHemophageComponent sipperComp = default!;
        FixedPoint2 sipBefore = default;
        var bitePerUnit = 0f;
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<BloodstreamComponent>(donor).BloodReagent.Id, Is.EqualTo("CopperBlood"),
                "The donor was not given haemocyanin.");

            var full = HemophageKit.Full(entMan, biter);
            var before = hemophages.TotalBlood(full);
            var drained = hemophages.TryFeed(biter, donor);
            Assert.That(drained, Is.GreaterThan(FixedPoint2.Zero), "The bite took nothing.");

            var gained = (hemophages.TotalBlood(full) - before).Float();
            bitePerUnit = gained / drained.Float();
            Assert.That(gained, Is.EqualTo(drained.Float() * meal.Fill).Within(0.02f), "A living donor's blood fills by its meal's fill.");

            Assert.That(meals.TryGetActive(biter, out var active, out var boonLeft, out var costLeft), "The bite started no meal.");
            Assert.That(active?.ID, Is.EqualTo(Haemocyanin.Id));
            Assert.That(boonLeft, Is.EqualTo(full.Comp1.BoonDuration), "The boon runs its full time.");
            Assert.That(costLeft, Is.EqualTo(full.Comp1.CostDuration), "The cost runs its full time.");

            var sip = HemophageKit.Full(entMan, sipper);
            sipperComp = sip.Comp1;
            sipBefore = hemophages.TotalBlood(sip);
            HemophageKit.AddToStomach(entMan, sipper, "CopperBlood", CupVolume);
        });

        // A few hemophage ticks to take the cup from the stomach.
        await pair.RunSeconds(3);

        await server.WaitAssertion(() =>
        {
            var gained = (hemophages.TotalBlood(HemophageKit.Full(entMan, sipper)) - sipBefore).Float();
            var thin = CupVolume * meal.Fill * sipperComp.ThinFill;
            Assert.Multiple(() =>
            {
                Assert.That(gained, Is.GreaterThan(thin * 0.6f), "The cup of copper blood barely fed the hemophage.");
                Assert.That(gained, Is.LessThanOrEqualTo(thin + 0.02f), "A cup of blood filled more than thin blood does.");
                Assert.That(gained / CupVolume, Is.LessThan(bitePerUnit), "A cup filled as well as a bite.");
                Assert.That(meals.TryGetActive(sipper, out _, out _, out _), Is.False, "A cup of blood started a meal.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A full bite carries a tenth of the donor's drink over, and none of what spreads the Chimera infection.</summary>
    [Test]
    public async Task BiteCarriesChemicalsTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var bloodstreams = entMan.System<BloodstreamSystem>();
        var solutions = entMan.System<SharedSolutionContainerSystem>();
        var map = await BloodChemistryKit.CreateMap(pair);

        EntityUid biter = default, donor = default;
        await server.WaitPost(() =>
        {
            biter = HemophageKit.Spawn(entMan, server.ProtoMan, map.GridCoords);
            donor = entMan.SpawnAttachedTo(BloodChemistryKit.Human, map.GridCoords);
        });

        await pair.RunSeconds(2);

        await server.WaitAssertion(() =>
        {
            FixedPoint2 Held(EntityUid uid, string reagent)
            {
                var name = entMan.GetComponent<BloodstreamComponent>(uid).ChemicalSolutionName;
                Assert.That(solutions.TryGetSolution(uid, name, out _, out var chemicals), "The body has no chemical stream.");
                return chemicals!.GetTotalPrototypeQuantity(reagent);
            }

            Assert.That(bloodstreams.TryAddToChemicals(donor, new Solution("Ethanol", 50)));
            Assert.That(bloodstreams.TryAddToChemicals(donor, new Solution("NaturalLetoferol", 5)));
            Assert.That(entMan.System<WGHemophageSystem>().TryFeed(biter, donor), Is.GreaterThan(FixedPoint2.Zero));

            Assert.Multiple(() =>
            {
                Assert.That(Held(biter, "Ethanol").Float(), Is.EqualTo(5f).Within(0.1f));
                Assert.That(Held(donor, "Ethanol").Float(), Is.EqualTo(45f).Within(0.1f));
                Assert.That(Held(biter, "NaturalLetoferol"), Is.EqualTo(FixedPoint2.Zero));
                Assert.That(Held(donor, "NaturalLetoferol"), Is.EqualTo(FixedPoint2.New(5)));
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A second, different living-donor meal ends the first and takes back what the first granted.</summary>
    [Test]
    public async Task SecondMealReplacesFirstTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var hemophages = entMan.System<WGHemophageSystem>();
        var meals = entMan.System<WGBloodMealSystem>();
        var map = await BloodChemistryKit.CreateMap(pair);

        EntityUid biter = default, copper = default, diona = default;
        await server.WaitPost(() =>
        {
            biter = HemophageKit.Spawn(entMan, server.ProtoMan, map.GridCoords);
            copper = entMan.SpawnAttachedTo(BloodChemistryKit.Human, map.GridCoords);
            diona = entMan.SpawnAttachedTo("MobDiona", map.GridCoords);
            entMan.System<WGBloodChemistrySystem>().Apply(copper, BloodChemistryKit.Haemocyanin);
        });

        await pair.RunSeconds(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(hemophages.TryFeed(biter, copper), Is.GreaterThan(FixedPoint2.Zero));
            Assert.That(meals.TryGetActive(biter, out var first, out _, out _) && first?.ID == Haemocyanin.Id,
                "The haemocyanin bite started no haemocyanin meal.");
            Assert.That(entMan.HasComponent<WGBloodMealInsulationComponent>(biter), "Haemocyanin's boon was not granted.");
            Assert.That(entMan.TryGetComponent(biter, out WGBloodMealDrainModifierComponent? quick) && quick.Multiplier > 1f,
                "Haemocyanin's quick hunger was not granted.");

            Assert.That(entMan.GetComponent<BloodstreamComponent>(diona).BloodReagent.Id, Is.EqualTo("Sap"));
            Assert.That(hemophages.TryFeed(biter, diona), Is.GreaterThan(FixedPoint2.Zero), "Sap should feed.");

            Assert.Multiple(() =>
            {
                Assert.That(meals.TryGetActive(biter, out var second, out _, out _), "The sap bite left no meal.");
                Assert.That(second?.ID, Is.EqualTo(Phytoglobin.Id), "The sap bite did not replace the haemocyanin meal.");
                Assert.That(entMan.HasComponent<WGBloodMealInsulationComponent>(biter), Is.False,
                    "The haemocyanin boon outlived its meal.");
                Assert.That(entMan.TryGetComponent(biter, out WGBloodMealDrainModifierComponent? slow) && slow.Multiplier < 1f,
                    "The drain modifier should be phytoglobin's slow hunger, not haemocyanin's quick hunger.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Haemoglobin from a donor with a mind satiates and from one without does not; the fill is the same.</summary>
    [Test]
    public async Task SatiationNeedsAMindTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var hemophages = entMan.System<WGHemophageSystem>();
        var alerts = entMan.System<AlertsSystem>();
        var map = await BloodChemistryKit.CreateMap(pair);

        EntityUid withMind = default, withoutMind = default, minded = default, mindless = default;
        await server.WaitPost(() =>
        {
            withMind = HemophageKit.Spawn(entMan, server.ProtoMan, map.GridCoords);
            withoutMind = HemophageKit.Spawn(entMan, server.ProtoMan, map.GridCoords);
            minded = entMan.SpawnAttachedTo(BloodChemistryKit.Human, map.GridCoords);
            mindless = entMan.SpawnAttachedTo(BloodChemistryKit.Human, map.GridCoords);

            var minds = entMan.System<SharedMindSystem>();
            var mind = minds.CreateMind(null);
            minds.TransferTo(mind.Owner, minded, mind: mind.Comp);
        });

        await pair.RunSeconds(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<MindContainerComponent>(minded).HasMind,
                "The donor was given no mind.");

            var fed = HemophageKit.Full(entMan, withMind);
            var unfed = HemophageKit.Full(entMan, withoutMind);
            var fedBefore = hemophages.TotalBlood(fed);
            var unfedBefore = hemophages.TotalBlood(unfed);

            Assert.That(hemophages.TryFeed(withMind, minded), Is.GreaterThan(FixedPoint2.Zero));
            Assert.That(hemophages.TryFeed(withoutMind, mindless), Is.GreaterThan(FixedPoint2.Zero));

            Assert.Multiple(() =>
            {
                Assert.That(fed.Comp1.SatiatedUntil, Is.Not.Null, "Haemoglobin from a donor with a mind should satiate.");
                Assert.That(alerts.IsShowingAlert(withMind, fed.Comp1.SatiatedAlert), "The satiated alert should show.");
                Assert.That(unfed.Comp1.SatiatedUntil, Is.Null, "Haemoglobin from a mindless body should not satiate.");
                Assert.That(alerts.IsShowingAlert(withoutMind, unfed.Comp1.SatiatedAlert), Is.False);
                Assert.That(hemophages.TotalBlood(fed) - fedBefore, Is.EqualTo(hemophages.TotalBlood(unfed) - unfedBefore),
                    "A mind should change only satiation, not how much the blood fills.");
                Assert.That(fed.Comp1.Nausea, Is.EqualTo(unfed.Comp1.Nausea));
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An animal bite fills to one bloodstream at most, sickens, and starts no meal.</summary>
    [Test]
    public async Task AnimalBiteCapsAndSickensTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var hemophages = entMan.System<WGHemophageSystem>();
        var meals = entMan.System<WGBloodMealSystem>();
        var map = await BloodChemistryKit.CreateMap(pair);

        EntityUid hemophage = default, monkey = default;
        await server.WaitPost(() =>
        {
            hemophage = HemophageKit.Spawn(entMan, server.ProtoMan, map.GridCoords);
            monkey = entMan.SpawnAttachedTo("MobMonkey", map.GridCoords);
        });

        await pair.RunSeconds(2);

        await server.WaitAssertion(() =>
        {
            var full = HemophageKit.Full(entMan, hemophage);
            var normal = full.Comp2.BloodMaxVolume;
            var animal = meals.GetAnimalMeal();

            // Just under one bloodstream, so the first bite reaches the cap.
            HemophageKit.SetPool(hemophages, full, 290f);
            full.Comp1.Nausea = 0f;

            Assert.That(hemophages.TryFeed(hemophage, monkey), Is.GreaterThan(FixedPoint2.Zero), "The monkey bite took nothing.");
            var capped = hemophages.TotalBlood(full);
            Assert.Multiple(() =>
            {
                Assert.That(capped, Is.GreaterThan(FixedPoint2.New(290)), "Animal blood should still feed.");
                Assert.That(capped, Is.LessThanOrEqualTo(normal), "Animal blood filled past one bloodstream.");
                Assert.That(full.Comp1.Nausea, Is.EqualTo(animal.Nausea).Within(0.01f), "Animal blood should sicken.");
                Assert.That(meals.TryGetActive(hemophage, out _, out _, out _), Is.False, "Animal blood started a meal.");
            });

            Assert.That(hemophages.TryFeed(hemophage, monkey), Is.EqualTo(FixedPoint2.Zero), "A capped hemophage bit the monkey again.");
            Assert.That(hemophages.TotalBlood(full), Is.EqualTo(capped));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Hydraulic fluid is refused by a bite and takes nothing; deep-blue is drunk and costs the drinker blood.</summary>
    [Test]
    public async Task RefusedAndCostlyBloodsTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var hemophages = entMan.System<WGHemophageSystem>();
        var map = await BloodChemistryKit.CreateMap(pair);

        EntityUid hemophage = default, hydraulic = default, deepBlue = default;
        await server.WaitPost(() =>
        {
            hemophage = HemophageKit.Spawn(entMan, server.ProtoMan, map.GridCoords);
            hydraulic = entMan.SpawnAttachedTo(BloodChemistryKit.Human, map.GridCoords);
            deepBlue = entMan.SpawnAttachedTo(BloodChemistryKit.Human, map.GridCoords);
            var bloodstream = entMan.System<BloodstreamSystem>();
            bloodstream.ChangeBloodReagent(hydraulic, "WGWolfmedHydraulicFluid");
            bloodstream.ChangeBloodReagent(deepBlue, "WGDeepBlue");
        });

        await pair.RunSeconds(2);

        await server.WaitAssertion(() =>
        {
            var full = HemophageKit.Full(entMan, hemophage);
            var hydraulicBlood = entMan.GetComponent<BloodstreamComponent>(hydraulic);
            var before = hemophages.TotalBlood(full);
            var donorBefore = hemophages.BloodOf(hydraulic, hydraulicBlood);

            Assert.Multiple(() =>
            {
                Assert.That(hemophages.TryFeed(hemophage, hydraulic), Is.EqualTo(FixedPoint2.Zero), "Hydraulic fluid was drunk.");
                Assert.That(hemophages.TotalBlood(full), Is.EqualTo(before));
                Assert.That(hemophages.BloodOf(hydraulic, hydraulicBlood), Is.EqualTo(donorBefore), "A refused bite took fluid.");
            });

            var deep = server.ProtoMan.Index(DeepBlue);
            Assert.That(deep.Fill, Is.LessThan(0f), "The test expects deep-blue to cost blood.");
            var took = hemophages.TryFeed(hemophage, deepBlue);
            Assert.That(took, Is.GreaterThan(FixedPoint2.Zero), "Deep-blue should be drinkable.");
            var lost = (before - hemophages.TotalBlood(full)).Float();
            Assert.That(lost, Is.EqualTo(-deep.Fill * took.Float()).Within(0.02f), "Deep-blue should cost blood by its fill.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A cup of universal globin stays down, fills a hemophage by its full worth, starts no meal and sickens it; a cup
    /// of red blood beside it is still thin and does not sicken.
    /// </summary>
    [Test]
    public async Task GlobinFillsFullyDonorBloodStaysThinTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var hemophages = entMan.System<WGHemophageSystem>();
        var meals = entMan.System<WGBloodMealSystem>();
        var map = await BloodChemistryKit.CreateMap(pair);

        EntityUid globin = default, bottled = default;
        await server.WaitPost(() =>
        {
            globin = HemophageKit.Spawn(entMan, server.ProtoMan, map.GridCoords);
            bottled = HemophageKit.Spawn(entMan, server.ProtoMan, map.GridCoords);
        });

        await pair.RunSeconds(2);

        var globinReagent = WGBloodChemistrySystem.UniversalGlobin.Id;
        WGHemophageComponent globinComp = default!, bottledComp = default!;
        FixedPoint2 globinBefore = default, bottledBefore = default;
        await server.WaitAssertion(() =>
        {
            var globinFull = HemophageKit.Full(entMan, globin);
            var bottledFull = HemophageKit.Full(entMan, bottled);
            globinComp = globinFull.Comp1;
            bottledComp = bottledFull.Comp1;
            globinComp.Nausea = 0f;
            bottledComp.Nausea = 0f;
            globinBefore = hemophages.TotalBlood(globinFull);
            bottledBefore = hemophages.TotalBlood(bottledFull);

            // As DrinkSystem does: the tumor judges the sip, and the sip goes into the stomach.
            HemophageKit.Drink(entMan, globin, globinReagent, CupVolume);
            HemophageKit.Drink(entMan, bottled, WGHemophageSystem.DonorBlood, CupVolume);
        });

        await pair.RunSeconds(3);

        await server.WaitAssertion(() =>
        {
            var globinGain = (hemophages.TotalBlood(HemophageKit.Full(entMan, globin)) - globinBefore).Float();
            var bottledGain = (hemophages.TotalBlood(HemophageKit.Full(entMan, bottled)) - bottledBefore).Float();
            var thin = CupVolume * meals.GetMeal(WGHemophageSystem.DonorBlood).Fill * bottledComp.ThinFill;
            Assert.Multiple(() =>
            {
                Assert.That(globinGain, Is.EqualTo((float) CupVolume).Within(0.5f),
                    "A cup of globin should stay down and fill by its full worth.");
                Assert.That(HemophageKit.StomachQuantity(entMan, globin, globinReagent), Is.EqualTo(FixedPoint2.Zero),
                    "Globin was left in the stomach.");
                Assert.That(globinComp.Nausea, Is.GreaterThan(globinComp.MasqueradeNausea),
                    "Globin should leave the hemophage more nauseous than an ordinary meal does a masquerading one.");
                Assert.That(globinComp.Nausea, Is.LessThan(globinComp.VileNausea),
                    "The cup of globin was rejected as not blood.");
                Assert.That(meals.TryGetActive(globin, out _, out _, out _), Is.False, "Globin started a meal.");

                Assert.That(bottledGain, Is.GreaterThan(thin * 0.6f), "The cup of red blood barely fed the hemophage.");
                Assert.That(bottledGain, Is.LessThanOrEqualTo(thin + 0.02f), "A cup of red blood filled more than thin blood does.");
                Assert.That(bottledComp.Nausea, Is.EqualTo(0f), "A cup of red blood sickened the hemophage.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A cup of sugar water gives a hemophage no more blood than a cup of water. Sugar is gluten blood's reagent; this
    /// depends on the meal's donorOnly flag, which keeps it from counting as swallowed blood.
    /// </summary>
    [Test]
    public async Task SugaryDrinkGivesNoBloodTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var hemophages = entMan.System<WGHemophageSystem>();
        var map = await BloodChemistryKit.CreateMap(pair);

        EntityUid sweet = default, plain = default;
        await server.WaitPost(() =>
        {
            sweet = HemophageKit.Spawn(entMan, server.ProtoMan, map.GridCoords);
            plain = HemophageKit.Spawn(entMan, server.ProtoMan, map.GridCoords);
        });

        await pair.RunSeconds(2);

        FixedPoint2 sweetBefore = default, plainBefore = default;
        await server.WaitAssertion(() =>
        {
            sweetBefore = hemophages.TotalBlood(HemophageKit.Full(entMan, sweet));
            plainBefore = hemophages.TotalBlood(HemophageKit.Full(entMan, plain));
            HemophageKit.AddToStomach(entMan, sweet, "Sugar", CupVolume);
            HemophageKit.AddToStomach(entMan, plain, "Water", CupVolume);
        });

        await pair.RunSeconds(3);

        await server.WaitAssertion(() =>
        {
            var sweetGain = (hemophages.TotalBlood(HemophageKit.Full(entMan, sweet)) - sweetBefore).Float();
            var plainGain = (hemophages.TotalBlood(HemophageKit.Full(entMan, plain)) - plainBefore).Float();
            Assert.That(sweetGain, Is.LessThanOrEqualTo(plainGain + 0.05f),
                $"Sugar water fed a hemophage: {sweetGain}u against {plainGain}u for water.");
        });

        await pair.CleanReturnAsync();
    }
}

/// <summary>Spawning and measuring shared by the hemophage tests. Server thread only.</summary>
internal static class HemophageKit
{
    /// <summary>Builds a body with a tumor for a heart, which spreads a tick later, so run a second or two first.</summary>
    public static void Turn(IEntityManager entMan, EntityUid uid, string diet = "Strict")
    {
        entMan.System<InnateOrganSystem>().SetPicks(uid,
            new[] { new WGOrganPick("WGHemophageTumor", WGAugmentSlot.Chest).With("diet", diet) });
    }

    /// <summary>A human hemophage.</summary>
    public static EntityUid Spawn(IEntityManager entMan, IPrototypeManager protoMan, EntityCoordinates coords)
    {
        var uid = entMan.SpawnAttachedTo(BloodChemistryKit.Human, coords);
        Turn(entMan, uid);
        return uid;
    }

    public static Entity<WGHemophageComponent, BloodstreamComponent> Full(IEntityManager entMan, EntityUid uid)
    {
        Assert.That(entMan.TryGetComponent(uid, out WGHemophageComponent? comp), $"{entMan.ToPrettyString(uid)} is no hemophage.");
        return (uid, comp!, entMan.GetComponent<BloodstreamComponent>(uid));
    }

    /// <summary>Sets the pool, bloodstream and reserve together, to <paramref name="units"/>.</summary>
    public static void SetPool(WGHemophageSystem hemophages, Entity<WGHemophageComponent, BloodstreamComponent> full, float units)
    {
        var target = FixedPoint2.New(units);
        var total = hemophages.TotalBlood(full);
        if (total > target)
            hemophages.RemoveBlood(full, total - target);
        else if (total < target)
            hemophages.AddBlood(full, target - total);

        Assert.That(hemophages.TotalBlood(full).Float(), Is.EqualTo(units).Within(0.02f), $"Could not set the pool to {units}u.");
    }

    /// <summary>Puts a reagent straight into the stomach, as a drink would.</summary>
    public static void AddToStomach(IEntityManager entMan, EntityUid uid, string reagent, int amount)
    {
        var stomach = entMan.System<SharedBodySystem>().GetBodyOrganEntityComps<StomachComponent>(uid).First();
        var solutions = entMan.System<SharedSolutionContainerSystem>();
        Assert.That(solutions.TryGetSolution(stomach.Owner, StomachSystem.DefaultSolutionName, out var contents, out _),
            "The hemophage has no stomach solution.");
        Assert.That(solutions.TryAddReagent(contents!.Value, reagent, FixedPoint2.New(amount)),
            $"Could not put {amount}u of {reagent} in the stomach.");
    }

    /// <summary>Drinks a reagent as DrinkSystem does: the tumor judges the sip, then it goes into the stomach.</summary>
    public static void Drink(IEntityManager entMan, EntityUid uid, string reagent, int amount)
    {
        var drank = new WGDrankEvent(uid, new Solution(reagent, FixedPoint2.New(amount)));
        entMan.EventBus.RaiseLocalEvent(uid, ref drank);
        AddToStomach(entMan, uid, reagent, amount);
    }

    /// <summary>How much of a reagent is in the stomach.</summary>
    public static FixedPoint2 StomachQuantity(IEntityManager entMan, EntityUid uid, string reagent)
    {
        var stomach = entMan.System<SharedBodySystem>().GetBodyOrganEntityComps<StomachComponent>(uid).First();
        return entMan.System<SharedSolutionContainerSystem>()
            .TryGetSolution(stomach.Owner, StomachSystem.DefaultSolutionName, out _, out var contents)
            ? contents.GetTotalPrototypeQuantity(reagent)
            : FixedPoint2.Zero;
    }
}
