#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.Synthetics;
using Content.Server._WG.WolfChem.Narcotics;
using Content.Server._WG.WolfChem.Neuroware;
using Content.Server._WG.Wolfmed.Hud;
using Content.Server.Cargo.Systems;
using Content.Server.Examine;
using Content.Shared._NF.Bank.Components;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.WolfChem.Narcotics;
using Content.Shared._WG.WolfChem.Neuroware;
using Content.Shared._WG.Wolfmed.Hud;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Drunk;
using Content.Shared.EntityTable;
using Content.Shared.FixedPoint;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.StatusEffect;
using Content.Shared.Tag;
using Content.Shared.Traits.Assorted;
using Content.Shared.VendingMachines;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.WolfChem.Neuroware;

/// <summary>
/// Drinks and smokes on a stick: a host gets drunk and sobers up on a reboot, a blank reads a bar drink by its alcohol,
/// a use gives the share of a load it is set to, the pocket stick refills, and the panel mutes software faults.
/// </summary>
[TestFixture]
[TestOf(typeof(WGNeurowareSystem))]
public sealed class ViceStickTest
{
    private const string Slur = "SlurredSpeech";

    private static readonly string[] Drinks =
        { "WGNeurowareStickBooze", "WGNeurowareStickBoozeVintage", "WGNeurowareStickBoozeReserve", "WGNeurowareStickBoozeRotgut" };

    private static readonly string[] Smokes =
        { "WGNeurowareStickSmoke", "WGNeurowareStickSmokeMenthol", "WGNeurowareStickSmokePremium" };

    private static Entity<WGNeurowareStickComponent> Stick(IEntityManager entMan, string proto, EntityCoordinates at)
    {
        var uid = entMan.SpawnAttachedTo(proto, at);
        return (uid, entMan.GetComponent<WGNeurowareStickComponent>(uid));
    }

    [Test]
    public async Task DrunkAndRebootTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var neuro = server.System<WGNeurowareSystem>();
            var intox = server.System<WGIntoxicationSystem>();
            var alcohol = server.System<WGAlcoholSystem>();
            var status = server.System<StatusEffectsSystem>();
            var readout = server.System<WolfmedSyntheticHudSystem>();

            var ipc = entMan.SpawnAttachedTo("MobIPC", map.GridCoords);
            var organic = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var stick = Stick(entMan, "WGNeurowareStickBooze", map.GridCoords);

            void Run(int seconds)
            {
                for (var i = 0; i < seconds; i++)
                {
                    neuro.Tick(1f);
                    intox.Tick(1f);
                }
            }

            WolfmedSyntheticFault? Fault(string line)
            {
                readout.Refresh((ipc, entMan.EnsureComponent<WolfmedSyntheticHudComponent>(ipc)));
                var faults = entMan.GetComponent<WolfmedSyntheticHudComponent>(ipc).Faults;
                return faults.Any(f => f.Line == line) ? faults.First(f => f.Line == line) : null;
            }

            Assert.That(neuro.Load(stick, organic, organic), Is.False, "an organic has no port.");
            Assert.That(alcohol.DrunkPhase(ipc), Is.EqualTo(WGDrugPhase.None));

            Assert.That(neuro.Load(stick, ipc, ipc), Is.True);
            Run(16);
            TestContext.Out.WriteLine($"One load of drink: level {intox.GetLevel(ipc, "WGAlcohol"):0.00}, {alcohol.DrunkPhase(ipc)}");
            Assert.Multiple(() =>
            {
                Assert.That(alcohol.DrunkPhase(ipc), Is.EqualTo(WGDrugPhase.Heavy), "a full load makes a host drunk.");
                Assert.That(status.HasStatusEffect(ipc, Slur), Is.True, "a drunk host slurs.");
                Assert.That(Fault("wg-neuroware-booze-fault-1")?.Severity, Is.EqualTo(WolfmedSyntheticSeverity.Warn));
                Assert.That(Fault("wg-neuroware-booze-fault-1")?.Advice, Is.EqualTo("wg-neuroware-advice"));
                Assert.That(server.System<WGDrugCuesSystem>().GetCues(ipc, false).Body, Is.EqualTo("wg-drug-cue-synth-body-heavy"),
                    "a chassis doesn't blush.");
            });

            Assert.That(neuro.Load(stick, ipc, ipc), Is.True);
            Run(16);
            TestContext.Out.WriteLine($"Two loads: level {intox.GetLevel(ipc, "WGAlcohol"):0.00}, {alcohol.DrunkPhase(ipc)}");
            Assert.Multiple(() =>
            {
                Assert.That(alcohol.DrunkPhase(ipc), Is.EqualTo(WGDrugPhase.Overdose), "two loads make a host blind drunk.");
                Assert.That(Fault("wg-neuroware-booze-fault-1")?.Severity, Is.EqualTo(WolfmedSyntheticSeverity.Crit));
            });

            server.System<WGChassisPanelSystem>().FinishReboot(ipc);
            Assert.Multiple(() =>
            {
                Assert.That(intox.GetLevel(ipc, "WGAlcohol"), Is.EqualTo(0f));
                Assert.That(status.HasStatusEffect(ipc, SharedDrunkSystem.DrunkKey), Is.False, "a reboot sobers a host up.");
                Assert.That(status.HasStatusEffect(ipc, Slur), Is.False);
            });

            // Different drinks add up.
            var mixed = entMan.SpawnAttachedTo("MobIPC", map.GridCoords);
            intox.AddLevel(mixed, "WGAlcohol", 4f);
            intox.AddLevel(mixed, "WGAlcoholVintage", 4f);
            neuro.Tick(1f);
            Assert.That(alcohol.DrunkPhase(mixed), Is.EqualTo(WGDrugPhase.Heavy), "two drinks count together.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ReadDrinkTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var neuro = server.System<WGNeurowareSystem>();
            var solutions = server.System<SharedSolutionContainerSystem>();
            var tags = server.System<TagSystem>();
            var ipc = entMan.SpawnAttachedTo("MobIPC", map.GridCoords);

            Entity<WGNeurowareStickComponent> Blank() => Stick(entMan, "WGNeurowareStick", map.GridCoords);

            float Left(EntityUid vessel, string reagent) => solutions.EnumerateSolutions(vessel)
                .Sum(s => s.Solution.Comp.Solution.GetTotalPrototypeQuantity(reagent).Float());

            // A 50 u beer yields 6 u of ethanol, a 100 u vodka 40.
            var beer = entMan.SpawnAttachedTo("DrinkBeerBottleFull", map.GridCoords);
            var light = Blank();
            Assert.That(neuro.TryStartEncode(light, ipc, beer), Is.False, "a capped bottle can't be read.");
            Assert.That(neuro.Encode(light, beer, null), Is.True);
            var vodka = entMan.SpawnAttachedTo("DrinkVodkaBottleFull", map.GridCoords);
            var strong = Blank();
            Assert.That(neuro.Encode(strong, vodka, null), Is.True);
            TestContext.Out.WriteLine($"Beer: {light.Comp.Loads} x {light.Comp.Amount}; vodka: {strong.Comp.Loads} x {strong.Comp.Amount}, {Left(vodka, "Vodka")} u left");
            Assert.Multiple(() =>
            {
                Assert.That(light.Comp.Profile?.Id, Is.EqualTo("WGAlcohol"));
                Assert.That(light.Comp.Loads, Is.EqualTo(1));
                Assert.That(light.Comp.Amount, Is.EqualTo(6f).Within(0.01f));
                Assert.That(Left(beer, "Beer"), Is.EqualTo(0f).Within(0.02f), "the drink is used up.");
                Assert.That(entMan.IsQueuedForDeletion(beer), Is.False, "the bottle stays.");
                Assert.That(strong.Comp.Loads, Is.EqualTo(3));
                Assert.That(strong.Comp.Amount, Is.EqualTo(8f).Within(0.01f));
                Assert.That(Left(vodka, "Vodka"), Is.EqualTo(40f).Within(0.02f), "a stick takes no more than it can hold.");
                Assert.That(tags.HasTag(light, WGNarcoticGoodsSystem.Tag), Is.False, "a drink is legal.");
            });

            var cigarette = entMan.SpawnAttachedTo("Cigarette", map.GridCoords);
            var smoke = Blank();
            Assert.That(neuro.Encode(smoke, cigarette, null), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(smoke.Comp.Profile?.Id, Is.EqualTo("WGNicotine"));
                Assert.That(smoke.Comp.Loads, Is.EqualTo(1));
                Assert.That(smoke.Comp.Amount, Is.EqualTo(10f).Within(0.01f), "a cigarette is one full load.");
                Assert.That(entMan.IsQueuedForDeletion(cigarette), Is.True, "a cigarette goes with its nicotine.");
                Assert.That(tags.HasTag(smoke, WGNarcoticGoodsSystem.Tag), Is.False, "a smoke is legal.");
            });

            // A pipe is a vessel, whatever it inherits from a cigarette.
            var pipe = entMan.SpawnAttachedTo("SmokingPipe", map.GridCoords);
            Assert.That(solutions.TryGetSolution(pipe, "smokable", out var bowl, out _), Is.True);
            solutions.RemoveAllSolution(bowl!.Value);
            solutions.TryAddReagent(bowl.Value, "Nicotine", FixedPoint2.New(5));
            Assert.That(neuro.Encode(Blank(), pipe, null), Is.True);
            Assert.That(entMan.IsQueuedForDeletion(pipe), Is.False, "a pipe is left empty.");

            var juice = entMan.SpawnAttachedTo("DrinkJuiceOrangeCarton", map.GridCoords);
            Assert.That(neuro.Encode(Blank(), juice, null), Is.False, "juice holds no alcohol.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DoseTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var neuro = server.System<WGNeurowareSystem>();
            var verbs = server.System<SharedVerbSystem>();
            var examine = server.System<ExamineSystem>();
            var ipc = entMan.SpawnAttachedTo("MobIPC", map.GridCoords);
            var stick = Stick(entMan, "WGNeurowareStickBooze", map.GridCoords);

            List<Verb> Verbs(EntityUid target) => verbs.GetLocalVerbs(target, ipc, typeof(AlternativeVerb), true)
                .Where(v => v.Category == VerbCategory.SetTransferAmount).ToList();
            string Examined() => examine.GetExamineText(stick, ipc).ToString();

            var offered = Verbs(stick);
            Assert.That(offered.Select(v => v.Text), Is.EquivalentTo(new[]
                { "Switch to a quarter load", "Quarter load", "Half load", "Full load" }));
            Assert.That(offered.First().Text, Does.StartWith("Switch to"), "alt-click steps through the sizes.");
            Assert.That(Verbs(Stick(entMan, "WGNeurowareStick", map.GridCoords)), Is.Empty, "a blank has no dose to set.");
            Assert.That(Examined(), Does.Contain("3 loads").And.Contain("a full load"));

            offered.First().Act!.Invoke();
            Assert.That(stick.Comp.DoseFraction, Is.EqualTo(0.25f));
            Assert.That(Verbs(stick).First().Text, Is.EqualTo("Switch to half a load"));

            Assert.That(neuro.Load(stick, ipc, ipc), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(stick.Comp.Loads, Is.EqualTo(2.75f));
                Assert.That(entMan.GetComponent<WGNeurowareComponent>(ipc).Programs.Single().Remaining, Is.EqualTo(2f).Within(0.001f),
                    "a quarter of a load of 8.");
                Assert.That(Examined(), Does.Contain("2.75 loads").And.Contain("a quarter of a load"));
                Assert.That(neuro.SetDose(stick, 5f, null), Is.False, "only the offered sizes are taken.");
            });

            // Less than a full load left: no copy, and a full dose gives what there is.
            stick.Comp.Loads = 0.5f;
            Assert.That(neuro.TryCopy(stick, Stick(entMan, "WGNeurowareStick", map.GridCoords), null), Is.False,
                "a copy takes a full load.");
            neuro.SetDose(stick, 1f, null);
            Assert.That(neuro.Load(stick, ipc, ipc), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(stick.Comp.Loads, Is.EqualTo(0f));
                Assert.That(entMan.GetComponent<WGNeurowareComponent>(ipc).Programs.Last().Remaining, Is.EqualTo(4f).Within(0.001f));
                Assert.That(stick.Comp.Profile, Is.Not.Null, "an ordinary stick stays spent.");
                Assert.That(neuro.Load(stick, ipc, ipc), Is.False);
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PocketStickTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var neuro = server.System<WGNeurowareSystem>();
            var appearance = server.System<SharedAppearanceSystem>();
            var ipc = entMan.SpawnAttachedTo("MobIPC", map.GridCoords);
            var pocket = Stick(entMan, "WGNeurowareStickPersonal", map.GridCoords);

            bool Lit() => appearance.TryGetData<bool>(pocket, WGNeurowareStickVisuals.Copied, out var lit) && lit;

            bool Offered(WGBiotype biotype) => new RoleLoadout("JobContractor").IsValid(
                HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBiotype(biotype), null,
                "WGContractorNeurowareStickPersonal", server.ResolveDependency<IDependencyCollection>(), out _);

            Assert.That(Offered(WGBiotype.Synthetic), Is.True, "a synthetic can pack one.");
            Assert.That(Offered(WGBiotype.Organic), Is.False, "an organic has no use for it.");
            Assert.That(server.ProtoMan.Index<LoadoutGroupPrototype>("ContractorTrinkets").Loadouts.Select(l => l.Id),
                Does.Contain("WGContractorNeurowareStickPersonal"));

            Assert.That(pocket.Comp.Profile, Is.Null, "it starts blank.");
            Assert.That(neuro.Encode(pocket, entMan.SpawnAttachedTo("WGBaggieCocaine", map.GridCoords), null), Is.False,
                "it takes no illegal drug.");
            Assert.That(neuro.TryCopy(Stick(entMan, "WGNeurowareStickWhiteline", map.GridCoords), pocket, null), Is.False,
                "nor an illegal copy.");

            Assert.That(neuro.Encode(pocket, entMan.SpawnAttachedTo("DrinkBeerBottleFull", map.GridCoords), null), Is.True);
            Assert.That(Lit(), Is.True);
            Assert.That(neuro.TryCopy(pocket, Stick(entMan, "WGNeurowareStick", map.GridCoords), null), Is.False,
                "nothing copies off it.");

            neuro.SetDose(pocket, 0.5f, null);
            Assert.That(neuro.Load(pocket, ipc, ipc), Is.True);
            Assert.That(pocket.Comp.Profile?.Id, Is.EqualTo("WGAlcohol"), "half is left.");
            Assert.That(neuro.Load(pocket, ipc, ipc), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(pocket.Comp.Profile, Is.Null, "empty, it goes back to blank.");
                Assert.That(Lit(), Is.False);
                Assert.That(entMan.GetComponent<WGNeurowareComponent>(ipc).Programs, Has.Count.EqualTo(2));
            });

            Assert.That(neuro.Encode(pocket, entMan.SpawnAttachedTo("Cigarette", map.GridCoords), null), Is.True, "and refills.");
            Assert.Multiple(() =>
            {
                Assert.That(pocket.Comp.Profile?.Id, Is.EqualTo("WGNicotine"));
                Assert.That(pocket.Comp.Loads, Is.EqualTo(1));
                Assert.That(pocket.Comp.DoseFraction, Is.EqualTo(0.5f), "the dose setting survives a refill.");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MuteSoftwareTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var intox = server.System<WGIntoxicationSystem>();
            var panel = server.System<WGChassisPanelSystem>();
            var readout = server.System<WolfmedSyntheticHudSystem>();
            var ipc = entMan.SpawnAttachedTo("MobIPC", map.GridCoords);
            var hud = entMan.EnsureComponent<WolfmedSyntheticHudComponent>(ipc);

            List<string> Lines()
            {
                readout.Refresh((ipc, hud));
                return hud.Faults.Select(f => f.Line).ToList();
            }

            var clean = Lines();
            intox.AddLevel(ipc, "WGNicotine", 10f);
            intox.AddLevel(ipc, "WGAlcohol", 4f);
            Assert.That(Lines(), Does.Contain("wg-neuroware-smoke-fault-1").And.Contain("wg-neuroware-booze-fault-1"));
            Assert.That(hud.Faults.Single(f => f.Line == "wg-neuroware-smoke-fault-1").Severity,
                Is.EqualTo(WolfmedSyntheticSeverity.Warn), "a smoke is never an overdose.");
            Assert.That(hud.Advice, Is.EqualTo("wg-neuroware-advice"));

            Assert.That(panel.SetMuteSoftware(ipc, true, ipc), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(hud.Faults.Select(f => f.Line), Is.EquivalentTo(clean), "the panel clears the lines at once.");
                Assert.That(hud.Advice, Is.Not.EqualTo("wg-neuroware-advice"), "and the reboot advice.");
                Assert.That(panel.SetMuteSoftware(ipc, true, ipc), Is.False);
            });

            intox.AddLevel(ipc, "WGAlcohol", 10f);
            Assert.That(Lines(), Does.Contain("wg-neuroware-booze-fault-1").And.Not.Contain("wg-neuroware-smoke-fault-1"),
                "an overdose shows through.");

            Assert.That(panel.SetMuteSoftware(ipc, false, ipc), Is.True);
            Assert.That(Lines(), Does.Contain("wg-neuroware-smoke-fault-1"));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The readout goes by how drunk a host is, not by any one drink, and an overdose shows through a mute.</summary>
    [TestCase(new[] { "WGAlcohol", "WGAlcoholVintage" }, 7f, false)]
    [TestCase(new[] { "WGAlcohol" }, 4f, true)]
    public async Task BlindDrunkShowsTest(string[] drinks, float level, bool lightweight)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var intox = server.System<WGIntoxicationSystem>();
            var readout = server.System<WolfmedSyntheticHudSystem>();
            var ipc = entMan.SpawnAttachedTo("MobIPC", map.GridCoords);
            var hud = entMan.EnsureComponent<WolfmedSyntheticHudComponent>(ipc);
            if (lightweight)
                entMan.EnsureComponent<LightweightDrunkComponent>(ipc);

            foreach (var drink in drinks)
                intox.AddLevel(ipc, drink, level);
            server.System<WGNeurowareSystem>().Tick(1f);
            Assert.That(server.System<WGAlcoholSystem>().DrunkPhase(ipc), Is.EqualTo(WGDrugPhase.Overdose));

            var lines = drinks.Select(d => server.ProtoMan.Index<WGDrugProfilePrototype>(d).Neuroware!.Faults[0].Id).ToList();
            readout.Refresh((ipc, hud));
            Assert.That(hud.Faults.Where(f => lines.Contains(f.Line)).Select(f => f.Severity),
                Is.EqualTo(lines.Select(_ => WolfmedSyntheticSeverity.Crit)), "blind drunk reads as an overdose.");

            server.System<WGChassisPanelSystem>().SetMuteSoftware(ipc, true, ipc);
            Assert.That(hud.Faults.Select(f => f.Line), Is.SupersetOf(lines), "and shows through a mute.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A glass of several drinks reads in by all the alcohol in it, at the grade they average.</summary>
    [Test]
    public async Task ReadMixedGlassTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var neuro = server.System<WGNeurowareSystem>();
            var solutions = server.System<SharedSolutionContainerSystem>();

            Entity<SolutionComponent> Glass(params (string Reagent, float Units)[] drinks)
            {
                var glass = entMan.SpawnAttachedTo("Beaker", map.GridCoords);
                Assert.That(solutions.TryGetSolution(glass, "beaker", out var soln, out _), Is.True);
                foreach (var (reagent, units) in drinks)
                    solutions.TryAddReagent(soln!.Value, reagent, FixedPoint2.New(units));
                return soln!.Value;
            }

            // Neither holds a whole level alone: 0.6 each.
            var small = Glass(("Beer", 5f), ("Wine", 5f), ("Water", 5f));
            var stick = Stick(entMan, "WGNeurowareStick", map.GridCoords);
            Assert.That(neuro.Encode(stick, entMan.GetComponent<TransformComponent>(small).ParentUid, null), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(stick.Comp.Loads, Is.EqualTo(1));
                Assert.That(stick.Comp.Amount, Is.EqualTo(1.2f).Within(0.01f));
                Assert.That(small.Comp.Solution.Volume.Float(), Is.EqualTo(5f).Within(0.03f), "only the water is left.");
            });

            // 20 u of ethanol and 20 u of vodka are 28 levels, four over what a stick holds, taken from both alike.
            var strong = Glass(("Ethanol", 20f), ("Vodka", 20f));
            strong.Comp.Solution.SetPurity("Vodka", 0.5f);
            var full = Stick(entMan, "WGNeurowareStick", map.GridCoords);
            Assert.That(neuro.Encode(full, entMan.GetComponent<TransformComponent>(strong).ParentUid, null), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(full.Comp.Loads, Is.EqualTo(3));
                Assert.That(full.Comp.Amount, Is.EqualTo(8f).Within(0.01f));
                Assert.That(full.Comp.Integrity, Is.EqualTo((20f + 8f * 0.5f) / 28f).Within(0.001f), "the grade is the mix's.");
                Assert.That(strong.Comp.Solution.GetTotalPrototypeQuantity("Ethanol").Float(), Is.EqualTo(20f * 4f / 28f).Within(0.03f));
                Assert.That(strong.Comp.Solution.GetTotalPrototypeQuantity("Vodka").Float(), Is.EqualTo(20f * 4f / 28f).Within(0.03f));
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The basics are on the front shelf for less than a drug's price, and never sell for more than they cost.</summary>
    [Test]
    public async Task VendorAndLootTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var protoMan = server.ProtoMan;
        var factory = server.ResolveDependency<IComponentFactory>();

        await server.WaitAssertion(() =>
        {
            var pricing = server.System<PricingSystem>();
            var tables = server.System<EntityTableSystem>();

            double Price(string id) => pricing.GetEstimatedPrice(protoMan.Index<EntityPrototype>(id));
            float Markup(string vendor) =>
                protoMan.Index<EntityPrototype>(vendor).TryComp<MarketModifierComponent>(out var mod, factory) ? mod.Mod : 1f;

            void Sold(string vendor, string inventory, params string[] ids)
            {
                var stock = protoMan.Index<VendingMachineInventoryPrototype>(inventory).StartingInventory;
                foreach (var id in ids)
                {
                    TestContext.Out.WriteLine($"{vendor}: {id} {Price(id) * Markup(vendor):0}, sells back for {Price(id):0}");
                    Assert.That(stock.Keys.Select(k => k.ToString()), Does.Contain(id));
                    Assert.That(Price(id) * Markup(vendor), Is.GreaterThan(Price(id)).And.LessThan(600));
                }
            }

            Sold("VendingMachineBooze", "BoozeOMatInventory", "WGNeurowareStickBooze");
            Sold("VendingMachineCigs", "CigaretteMachineInventory", "WGNeurowareStickSmoke", "WGNeurowareStick");

            List<string> Draw(string table, int times) => Enumerable.Range(0, times)
                .SelectMany(_ => tables.GetSpawns(protoMan.Index<EntityTablePrototype>(table).Table))
                .Select(id => id.Id).ToList();

            var vice = Draw("WGNeurowareStickVice", 600);
            Assert.That(vice.Distinct(), Is.EquivalentTo(Drinks.Skip(1).Concat(Smokes.Skip(1))), "every unusual one can turn up.");

            var loot = Draw("WGNeurowareStickLoot", 2000);
            Assert.That(loot, Does.Contain("WGNeurowareStick").And.Contain("WGNeurowareStickWhitelineCopy").And.Contain("WGNeurowareStickRedline"));
            TestContext.Out.WriteLine($"Stick loot: {loot.Count(vice.Contains) * 100f / loot.Count:0.0}% drinks and smokes");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Every drink and smoke has its own name, banner and fault lines, and its name is on the stick.</summary>
    [Test]
    public async Task NamesTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var loc = server.ResolveDependency<ILocalizationManager>();
            var seen = new HashSet<string>();
            foreach (var id in Drinks.Concat(Smokes))
            {
                var stick = Stick(entMan, id, map.GridCoords);
                var proto = server.ProtoMan.Index(stick.Comp.Profile!.Value);
                var twin = proto.Neuroware!;
                var name = loc.GetString(twin.Program);
                TestContext.Out.WriteLine($"{id}: {name}");
                Assert.Multiple(() =>
                {
                    Assert.That(entMan.GetComponent<MetaDataComponent>(stick).EntityName, Does.Contain(name));
                    Assert.That(entMan.GetComponent<MetaDataComponent>(stick).EntityDescription, Is.Not.Empty);
                    Assert.That(proto.Legal, Is.True);
                    Assert.That(twin.Faults, Has.Count.EqualTo(2));
                    foreach (var fault in twin.Faults)
                        Assert.That(loc.GetString(fault), Has.Length.LessThanOrEqualTo(25), "the readout cuts a longer line.");
                    foreach (var key in twin.Faults.Append(twin.Program).Append(twin.Banner!.Value))
                    {
                        Assert.That(loc.HasString(key), Is.True, $"{key} has no text.");
                        Assert.That(seen.Add(key), Is.True, $"{key} is used twice.");
                    }
                });
            }

            Assert.That(loc.HasString("wg-drug-family-alcohol"), Is.True, "the analyzer names the family.");
            Assert.That(loc.GetString("wg-withdrawal-host-craving-nicotine-1"), Does.Contain(loc.GetString("wg-neuroware-smoke")));
        });

        await pair.CleanReturnAsync();
    }
}
