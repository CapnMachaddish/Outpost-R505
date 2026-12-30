#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.BloodChemistry;
using Content.Server.Body.Components;
using Content.Server.Chemistry.EntitySystems;
using Content.Server.Medical.Components;
using Content.Shared._WG.Wolfmed.Compat;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Interaction;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.BloodChemistry;

/// <summary>
/// Transfusion: universal globin becomes any body's own blood by needle and in the chemical stream, matched donor
/// blood refills and heals more Bloodloss than a pack, another chemistry's blood agglutinates and hurts, sugar is
/// neither, a pack pours into a beaker and still heals a patient, and the recipe makes globin.
/// </summary>
[TestFixture]
[TestOf(typeof(WGBloodChemistrySystem))]
public sealed class BloodChemistryTransfusionTest
{
    private const string Globin = "WGUniversalGlobin";
    private const string Agglutinated = "WGAgglutinatedBlood";
    private const string Pack = "Bloodpack";
    private const string Gingerbread = "MobGingerbread";

    /// <summary>The Moyo module owns deep-blue; a Moyo is never transfused.</summary>
    private const string MoyoSpecies = "WGMoyo";

    [Test]
    public async Task GlobinBecomesOwnBloodTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await BloodChemistryKit.CreateMap(pair);
        var chemistry = entMan.System<WGBloodChemistrySystem>();

        EntityUid human = default, picked = default;
        await server.WaitPost(() =>
        {
            human = BloodChemistryKit.Subject(entMan, BloodChemistryKit.Human, map);
            picked = BloodChemistryKit.Subject(entMan, BloodChemistryKit.Human, map, BloodChemistryKit.Haemocyanin);
        });

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var (mob, reagent) in new[] { (human, "Blood"), (picked, "CopperBlood") })
                {
                    var before = BloodChemistryKit.Blood(entMan, mob);
                    var incoming = new Solution(Globin, FixedPoint2.New(20));
                    chemistry.Transfuse((mob, entMan.GetComponent<BloodstreamComponent>(mob)), incoming);

                    Assert.That(incoming.Volume, Is.EqualTo(FixedPoint2.Zero), $"Globin was left over for {reagent}.");
                    Assert.That(BloodChemistryKit.Blood(entMan, mob), Is.EqualTo(before + FixedPoint2.New(20)),
                        $"20u of globin didn't become 20u of {reagent}.");
                    Assert.That(Held(entMan, mob), Is.EquivalentTo(new[] { reagent }),
                        $"{entMan.ToPrettyString(mob)} holds blood other than its own {reagent}.");
                    Assert.That(Chemicals(entMan, mob).GetTotalPrototypeQuantity(Globin), Is.EqualTo(FixedPoint2.Zero));
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A hypospray transfuses only the injected globin, even when the patient cannot metabolise it.</summary>
    [TestCase(5)]
    [TestCase(4)]
    public async Task HyposprayTransfusesGlobinIntoDeadSkrellTest(int globin)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await BloodChemistryKit.CreateMap(pair);

        await server.WaitAssertion(() =>
        {
            var patient = BloodChemistryKit.Subject(entMan, "RMCMobSkrell", map);
            var user = entMan.SpawnAttachedTo(BloodChemistryKit.Human, map.GridCoords);
            var states = entMan.System<MobStateSystem>();
            states.ChangeMobState(patient, MobState.Dead);
            Assert.That(states.IsDead(patient), Is.True);
            BloodChemistryKit.Inject(entMan, patient, Globin, 1);
            var before = BloodChemistryKit.Blood(entMan, patient);

            var hypo = entMan.SpawnAttachedTo("HypoMini", map.GridCoords);
            var component = entMan.GetComponent<HyposprayComponent>(hypo);
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(hypo, component.SolutionName, out var tank, out var contents));
            var saline = component.TransferAmount - FixedPoint2.New(globin);
            solutions.TryAddReagent(tank!.Value, Globin, FixedPoint2.New(globin));
            if (saline > FixedPoint2.Zero)
                solutions.TryAddReagent(tank.Value, "Saline", saline);
            Assert.That(entMan.System<HypospraySystem>().TryDoInject((hypo, component), patient, user));

            var chemicals = Chemicals(entMan, patient);
            Assert.Multiple(() =>
            {
                Assert.That(contents!.Volume, Is.EqualTo(FixedPoint2.Zero));
                Assert.That(BloodChemistryKit.Blood(entMan, patient), Is.EqualTo(before + FixedPoint2.New(globin)));
                Assert.That(chemicals.GetTotalPrototypeQuantity(Globin), Is.EqualTo(FixedPoint2.New(1)));
                Assert.That(chemicals.GetTotalPrototypeQuantity("Saline"), Is.EqualTo(saline));
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GlobinInTheChemicalStreamConvertsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await BloodChemistryKit.CreateMap(pair);

        EntityUid human = default, humanControl = default, picked = default, pickedControl = default;
        await server.WaitPost(() =>
        {
            human = BloodChemistryKit.Subject(entMan, BloodChemistryKit.Human, map, reagent: Globin);
            humanControl = BloodChemistryKit.Subject(entMan, BloodChemistryKit.Human, map);
            picked = BloodChemistryKit.Subject(entMan, BloodChemistryKit.Human, map, BloodChemistryKit.Pinnaglobin, Globin);
            pickedControl = BloodChemistryKit.Subject(entMan, BloodChemistryKit.Human, map, BloodChemistryKit.Pinnaglobin);
        });

        // 10u at 1u a second, with time to spare.
        await server.WaitRunTicks(pair.SecondsToTicks(20));

        await server.WaitAssertion(() =>
        {
            FixedPoint2 Blood(EntityUid mob) => BloodChemistryKit.Blood(entMan, mob);
            Assert.Multiple(() =>
            {
                Assert.That(Blood(human), Is.GreaterThan(Blood(humanControl) + FixedPoint2.New(7)),
                    $"Globin in a human's chemical stream didn't become blood: {Blood(human)} against {Blood(humanControl)}.");
                Assert.That(Blood(picked), Is.GreaterThan(Blood(pickedControl) + FixedPoint2.New(7)),
                    $"Globin in a pinnaglobin body didn't become blood: {Blood(picked)} against {Blood(pickedControl)}.");
                Assert.That(Held(entMan, picked), Is.EquivalentTo(new[] { "WGPinnaglobinBlood" }));
                Assert.That(Chemicals(entMan, human).GetTotalPrototypeQuantity(Globin), Is.EqualTo(FixedPoint2.Zero),
                    "Globin was still in the chemical stream.");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MatchedDonorBloodTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await BloodChemistryKit.CreateMap(pair);
        var chemistry = entMan.System<WGBloodChemistrySystem>();
        var damageable = entMan.System<WolfmedDamageableSystem>();

        EntityUid human = default, avali = default;
        await server.WaitPost(() =>
        {
            human = BloodChemistryKit.Subject(entMan, BloodChemistryKit.Human, map);
            avali = BloodChemistryKit.Subject(entMan, BloodChemistryKit.Avali, map);
        });

        await server.WaitAssertion(() =>
        {
            var pack = server.ProtoMan.Index<EntityPrototype>(Pack);
            Assert.That(pack.TryComp<HealingComponent>(out var healing, server.ResolveDependency<IComponentFactory>()));
            const float units = 30f;
            var packHeal = -healing!.Damage.DamageDict.GetValueOrDefault("Bloodloss").Float() * units / healing.ModifyBloodLevel;

            Assert.Multiple(() =>
            {
                // Vox blood is the avali's own chemistry, so it goes in as AvaliBlood.
                foreach (var (mob, donor, own) in new[] { (human, "Blood", "Blood"), (avali, "AmmoniaBlood", "AvaliBlood") })
                {
                    damageable.ChangeDamage(mob, new DamageSpecifier { DamageDict = { ["Bloodloss"] = FixedPoint2.New(40) } },
                        ignoreResistances: true, interruptsDoAfters: false);
                    var lossBefore = BloodChemistryKit.Damage(entMan, mob, "Bloodloss");
                    var before = BloodChemistryKit.Blood(entMan, mob);

                    var incoming = new Solution(donor, FixedPoint2.New(units));
                    chemistry.Transfuse((mob, entMan.GetComponent<BloodstreamComponent>(mob)), incoming);
                    var healed = (lossBefore - BloodChemistryKit.Damage(entMan, mob, "Bloodloss")).Float();

                    Assert.That(incoming.Volume, Is.EqualTo(FixedPoint2.Zero), $"{donor} was left over.");
                    Assert.That(BloodChemistryKit.Blood(entMan, mob), Is.EqualTo(before + FixedPoint2.New(units)),
                        $"{donor} didn't go in as volume.");
                    Assert.That(Held(entMan, mob), Is.EquivalentTo(new[] { own }));
                    Assert.That(healed, Is.EqualTo(units * WGBloodChemistrySystem.DonorBloodlossHealPerUnit.Float()).Within(0.5f),
                        $"{units}u of {donor} healed {healed} Bloodloss.");
                    Assert.That(healed, Is.GreaterThan(packHeal), $"{donor} healed no more than a pack's {packHeal}.");
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MismatchedDonorBloodTest()
    {
        // Each tick may bring on vomiting, which throws up 2.66u before it can act. Of 20u at least 3.5u still acts, even
        // when every tick does; 10u could run out at 2u.
        var dose = FixedPoint2.New(20);

        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await BloodChemistryKit.CreateMap(pair);
        var chemistry = entMan.System<WGBloodChemistrySystem>();

        EntityUid human = default, control = default;
        await server.WaitPost(() =>
        {
            human = BloodChemistryKit.Subject(entMan, BloodChemistryKit.Human, map);
            control = BloodChemistryKit.Subject(entMan, BloodChemistryKit.Human, map);
        });

        await server.WaitAssertion(() =>
        {
            var before = BloodChemistryKit.Blood(entMan, human);
            var incoming = new Solution("CopperBlood", dose);
            chemistry.Transfuse((human, entMan.GetComponent<BloodstreamComponent>(human)), incoming);

            Assert.Multiple(() =>
            {
                Assert.That(incoming.Volume, Is.EqualTo(FixedPoint2.Zero), "Mismatched blood was left over.");
                Assert.That(BloodChemistryKit.Blood(entMan, human), Is.EqualTo(before), "Mismatched blood added volume.");
                Assert.That(Chemicals(entMan, human).GetTotalPrototypeQuantity(Agglutinated), Is.EqualTo(dose),
                    "Mismatched blood didn't agglutinate unit for unit.");
            });
        });

        // About 7u metabolises, at 0.5u a second.
        await server.WaitRunTicks(pair.SecondsToTicks(15));

        await server.WaitAssertion(() =>
        {
            FixedPoint2 Blood(EntityUid mob) => BloodChemistryKit.Blood(entMan, mob);
            FixedPoint2 Poison(EntityUid mob) => BloodChemistryKit.Damage(entMan, mob, "Poison");
            Assert.Multiple(() =>
            {
                Assert.That(Poison(human), Is.GreaterThan(Poison(control) + FixedPoint2.New(5)),
                    $"Agglutinated blood dealt too little Poison: {Poison(human)} against {Poison(control)}.");
                Assert.That(Blood(human), Is.LessThan(Blood(control) - FixedPoint2.New(3)),
                    $"Agglutinated blood destroyed too little blood: {Blood(human)} against {Blood(control)}.");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SugarIsNotDonorBloodTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await BloodChemistryKit.CreateMap(pair);
        var chemistry = entMan.System<WGBloodChemistrySystem>();

        EntityUid human = default, gingerbread = default;
        await server.WaitPost(() =>
        {
            human = BloodChemistryKit.Subject(entMan, BloodChemistryKit.Human, map);
            gingerbread = BloodChemistryKit.Subject(entMan, Gingerbread, map);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(chemistry.IsDonorBlood("Sugar"), Is.False, "Sugar counts as donor blood.");
            Assert.That(entMan.GetComponent<BloodstreamComponent>(gingerbread).BloodReagent.Id, Is.EqualTo("Sugar"));
            Assert.Multiple(() =>
            {
                foreach (var mob in new[] { human, gingerbread })
                {
                    var before = BloodChemistryKit.Blood(entMan, mob);
                    var incoming = new Solution("Sugar", FixedPoint2.New(10));
                    chemistry.Transfuse((mob, entMan.GetComponent<BloodstreamComponent>(mob)), incoming);

                    Assert.That(incoming.GetTotalPrototypeQuantity("Sugar"), Is.EqualTo(FixedPoint2.New(10)),
                        $"Sugar was taken out for {entMan.ToPrettyString(mob)}.");
                    Assert.That(BloodChemistryKit.Blood(entMan, mob), Is.EqualTo(before),
                        $"Sugar changed the blood of {entMan.ToPrettyString(mob)}.");
                    Assert.That(Chemicals(entMan, mob).GetTotalPrototypeQuantity(Agglutinated), Is.EqualTo(FixedPoint2.Zero),
                        $"Sugar agglutinated in {entMan.ToPrettyString(mob)}.");
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PackPoursIntoABeakerAndStillHealsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await BloodChemistryKit.CreateMap(pair);
        var solutions = entMan.System<SharedSolutionContainerSystem>();

        EntityUid medic = default, patient = default, pack = default, beaker = default;
        await server.WaitPost(() =>
        {
            medic = entMan.SpawnAttachedTo(BloodChemistryKit.Human, map.GridCoords);
            patient = BloodChemistryKit.Subject(entMan, BloodChemistryKit.Human, map);
            pack = entMan.SpawnAttachedTo(Pack, map.GridCoords);
            beaker = entMan.SpawnAttachedTo("Beaker", map.GridCoords);
        });

        await pair.RunSeconds(1);

        var count = 0;
        var patientBefore = FixedPoint2.Zero;
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(medic, pack));
            var units = FixedPoint2.New(entMan.GetComponent<HealingComponent>(pack).ModifyBloodLevel);
            count = entMan.GetComponent<StackComponent>(pack).Count;
            Assert.That(solutions.TryGetRefillableSolution(beaker, out var soln, out var solution));

            var pour = new AfterInteractEvent(medic, pack, beaker, map.GridCoords, canReach: true);
            entMan.EventBus.RaiseLocalEvent(pack, pour);
            Assert.Multiple(() =>
            {
                Assert.That(pour.Handled, "The pack wasn't poured.");
                Assert.That(solution!.GetTotalPrototypeQuantity(Globin), Is.EqualTo(units), "One pack didn't give a pack's units.");
                Assert.That(entMan.GetComponent<StackComponent>(pack).Count, Is.EqualTo(count - 1), "No pack was spent.");
            });

            // A container without room for a whole pack takes none.
            solutions.TryAddReagent(soln!.Value, "Water", solution!.AvailableVolume - units + FixedPoint2.New(1));
            var full = solution.Volume;
            var refused = new AfterInteractEvent(medic, pack, beaker, map.GridCoords, canReach: true);
            entMan.EventBus.RaiseLocalEvent(pack, refused);
            Assert.Multiple(() =>
            {
                Assert.That(solution.Volume, Is.EqualTo(full), "Part of a pack went into a container without room.");
                Assert.That(entMan.GetComponent<StackComponent>(pack).Count, Is.EqualTo(count - 1), "A refused pour spent a pack.");
            });

            count = entMan.GetComponent<StackComponent>(pack).Count;
            patientBefore = BloodChemistryKit.Blood(entMan, patient);
            var heal = new AfterInteractEvent(medic, pack, patient, map.GridCoords, canReach: true);
            entMan.EventBus.RaiseLocalEvent(pack, heal);
            Assert.That(heal.Handled, "The pack didn't start on a patient.");
        });

        await pair.RunSeconds(4);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(BloodChemistryKit.Blood(entMan, patient), Is.GreaterThan(patientBefore + FixedPoint2.New(20)),
                    "A pack used on a patient didn't give them blood.");
                Assert.That(entMan.GetComponent<StackComponent>(pack).Count, Is.LessThan(count), "Healing spent no pack.");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RecipeMakesGlobinTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            Assert.That(server.ProtoMan.TryIndex<ReactionPrototype>(Globin, out var reaction), "The globin reaction is missing.");
            Assert.Multiple(() =>
            {
                Assert.That(reaction!.Products.GetValueOrDefault(Globin), Is.EqualTo(FixedPoint2.New(4)));
                Assert.That(reaction.Reactants.Keys, Is.EquivalentTo(new[] { "Saline", "Carbon", "Nitrogen", "Sugar" }));
                Assert.That(reaction.MinimumTemperature, Is.GreaterThan(300f), "The globin reaction needs no heat.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Every round-start species whose blood has a chemistry, but the Moyo, has organs that metabolise Medicine at the
    /// full rate (globin's blood a unit for a unit) and Poison (agglutinated blood) from its chemical stream.
    /// </summary>
    [Test]
    public async Task EverySpeciesMetabolisesGlobinAndAgglutinatedBloodTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await BloodChemistryKit.CreateMap(pair);
        var chemistry = entMan.System<WGBloodChemistrySystem>();
        var body = entMan.System<SharedBodySystem>();

        await server.WaitAssertion(() =>
        {
            var wrong = new List<string>();
            foreach (var species in server.ProtoMan.EnumeratePrototypes<SpeciesPrototype>()
                         .Where(s => s.RoundStart && s.ID != MoyoSpecies).OrderBy(s => s.ID))
            {
                var mob = entMan.SpawnAttachedTo(species.Prototype.Id, map.GridCoords);
                if (!entMan.TryGetComponent(mob, out BloodstreamComponent? stream) || chemistry.GetChemistry(mob, stream) == null)
                {
                    entMan.DeleteEntity(mob);
                    continue;
                }

                var groups = new Dictionary<string, FixedPoint2>();
                foreach (var (organ, _) in body.GetBodyOrgans(mob))
                {
                    if (!entMan.TryGetComponent(organ, out MetabolizerComponent? metabolizer) || !metabolizer.SolutionOnBody ||
                        metabolizer.SolutionName != stream.ChemicalSolutionName)
                        continue;

                    var entries = metabolizer.MetabolismGroups;
                    if (entries == null)
                        continue;

                    foreach (var entry in entries)
                        groups.TryAdd(entry.Id.Id, entry.MetabolismRateModifier);
                }

                if (!groups.TryGetValue("Medicine", out var medicine))
                    wrong.Add($"{species.ID} metabolises no Medicine");
                else if (medicine != FixedPoint2.New(1))
                    wrong.Add($"{species.ID} metabolises Medicine at {medicine}, so globin isn't a unit for a unit");

                if (!groups.ContainsKey("Poison"))
                    wrong.Add($"{species.ID} metabolises no Poison");

                entMan.DeleteEntity(mob);
            }

            Assert.That(wrong, Is.Empty, string.Join("; ", wrong));
        });

        await pair.CleanReturnAsync();
    }

    private static Solution Chemicals(IEntityManager entMan, EntityUid mob)
    {
        var stream = entMan.GetComponent<BloodstreamComponent>(mob);
        Assert.That(entMan.System<SharedSolutionContainerSystem>().TryGetSolution(mob, stream.ChemicalSolutionName, out _, out var chemicals),
            $"{entMan.ToPrettyString(mob)} has no chemical stream.");
        return chemicals!;
    }

    private static IEnumerable<string> Held(IEntityManager entMan, EntityUid mob)
    {
        return BloodChemistryKit.BloodSolution(entMan, mob).Contents.Select(r => r.Reagent.Prototype).Distinct();
    }
}
