#nullable enable
using Content.Server._WG.Defcon;
using Content.Server.Access.Components;
using Content.Server.Nutrition.EntitySystems;
using Content.Server.Nyanotrasen.Kitchen.Components;
using Content.Server.PDA;
using Content.Shared._WG.Defcon;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Clothing.Components;
using Content.Shared.Nutrition.Components;
using Content.Shared.PDA;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.VendingMachines;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Feedback;

/// <summary>Storage and UI bug reports from the 2026-12-05 feedback export.</summary>
[TestFixture]
public sealed class WGFeedbackBatch1205StorageUiTest
{
    private const string BoxProto = "SafetyDepositBoxLarge";

    /// <summary>#1616: a welder printed empty and then refuelled goes into a safety deposit box.</summary>
    [TestCase("WelderExperimentalEmpty")]
    [TestCase("WelderEmpty")]
    public async Task RefuelledWelderGoesInTheBoxTest(string welderProto)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var solutions = server.System<SharedSolutionContainerSystem>();
            var box = em.SpawnAttachedTo(BoxProto, map.GridCoords);
            var welder = em.SpawnAttachedTo(welderProto, map.GridCoords);

            Assert.That(solutions.TryGetSolution(welder, "Welder", out var fuel), Is.True, $"{welderProto} has no fuel tank.");
            Assert.That(solutions.TryAddReagent(fuel!.Value, "WeldingFuel", 50, out _), Is.True, $"Couldn't refuel {welderProto}.");
            Assert.That(server.System<SharedStorageSystem>().CanInsert(box, welder, out var reason), Is.True,
                $"{BoxProto} refused a refuelled {welderProto} ({reason}).");

            em.DeleteEntity(welder);
            em.DeleteEntity(box);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>#1727: MOD bluespace and holding storage modules are refused like bags of holding.</summary>
    [TestCase("ModsuitModuleStorageBluespace")]
    [TestCase("ModsuitModuleStorageHolding")]
    public async Task BluespaceModuleStaysOutTest(string moduleProto)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var box = em.SpawnAttachedTo(BoxProto, map.GridCoords);
            var module = em.SpawnAttachedTo(moduleProto, map.GridCoords);

            Assert.That(server.System<SharedStorageSystem>().CanInsert(box, module, out _), Is.False,
                $"{BoxProto} took a {moduleProto}.");

            em.DeleteEntity(module);
            em.DeleteEntity(box);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>#1832: a deep-fried item loaded with its saved original name doesn't gain another prefix.</summary>
    [Test]
    public async Task ReloadedDeepFriedItemKeepsItsNameTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var fried = em.SpawnAttachedTo("FoodDonkpocket", map.GridCoords);
            var original = em.GetComponent<MetaDataComponent>(fried).EntityName;
            em.EnsureComponent<DeepFriedComponent>(fried);
            var friedName = em.GetComponent<MetaDataComponent>(fried).EntityName;
            Assert.That(friedName, Is.Not.EqualTo(original), "Frying didn't change the item's name.");

            // A saved item comes back with its prefixed name and the original name in the component.
            var loaded = em.SpawnAttachedTo("FoodDonkpocket", map.GridCoords);
            server.System<MetaDataSystem>().SetEntityName(loaded, friedName);
            var comp = em.ComponentFactory.GetComponent<DeepFriedComponent>();
            comp.OriginalName = original;
            em.AddComponent(loaded, comp);

            Assert.That(comp.OriginalName, Is.EqualTo(original), "Loading overwrote the saved original name.");
            Assert.That(em.GetComponent<MetaDataComponent>(loaded).EntityName, Is.EqualTo(friedName),
                "Loading a deep-fried item added another prefix to its name.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>#1785: using an agent ID card in hand opens its menu instead of quick-equipping it into a pocket.</summary>
    [Test]
    public async Task AgentIdCardsDontQuickEquipTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var factory = server.EntMan.ComponentFactory;
            var checkedCards = 0;
            Assert.Multiple(() =>
            {
                foreach (var proto in server.ProtoMan.EnumeratePrototypes<EntityPrototype>())
                {
                    if (proto.Abstract || !proto.TryComp<AgentIDCardComponent>(out _, factory)
                        || !proto.TryComp<ClothingComponent>(out var clothing, factory))
                        continue;

                    checkedCards++;
                    Assert.That(clothing.QuickEquip, Is.False, $"{proto.ID} quick-equips when used in hand.");
                }
            });
            Assert.That(checkedCards, Is.GreaterThan(0), "No agent ID cards were found.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>#1777: department drobes that sell recolourable items offer the colour picker.</summary>
    [TestCase("VendingMachineMediDrobe")]
    [TestCase("VendingMachineWinter")]
    [TestCase("VendingMachineLawDrobe")]
    [TestCase("VendingMachineSecDrobe")]
    [TestCase("VendingBarDrobe")]
    [TestCase("VendingMachineChapel")]
    [TestCase("VendingMachineCargoDrobe")]
    [TestCase("VendingMachineChefDrobe")]
    [TestCase("VendingMachineJaniDrobe")]
    [TestCase("VendingMachineGeneDrobe")]
    public async Task DrobeCanRecolorTest(string vendorProto)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            Assert.That(server.ProtoMan.Index<EntityPrototype>(vendorProto)
                    .TryGetComponent<VendingMachineComponent>(out var vendor, server.EntMan.ComponentFactory), Is.True,
                $"{vendorProto} is not a vending machine.");
            Assert.That(vendor!.CanRecolor, Is.True, $"{vendorProto} sells recolourable items without a colour picker.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>#1670: while DEFCON is on, the PDA's alert line shows it in place of the legacy alert level.</summary>
    [Test]
    public async Task PdaAlertLineShowsDefconTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var defcon = server.System<WGDefconSystem>();
            Assert.That(defcon.Profile(), Is.Not.Null);
            defcon.SetLevel(3, locked: false, announce: false);

            var pda = em.SpawnAttachedTo("PassengerPDA", map.GridCoords);
            server.System<PdaSystem>().UpdatePdaUi(pda);
            var comp = em.GetComponent<PdaComponent>(pda);
            Assert.That(comp.StationAlertLevel, Is.EqualTo("wgdefcon3"), "The PDA shows the legacy alert level, not DEFCON.");

            var loc = server.ResolveDependency<ILocalizationManager>();
            Assert.That(loc.TryGetString($"alert-level-{comp.StationAlertLevel}", out var name), Is.True);
            Assert.That(name, Does.Contain("DEFCON 3"));
            Assert.That(loc.GetString("alert-level-green"), Does.Not.Contain("5"), "A legacy alert level still carries a DEFCON number.");

            // Switched off, DEFCON leaves nothing of its own on the PDA.
            server.CfgMan.SetCVar(DefconCVars.Enabled, false);
            server.System<PdaSystem>().UpdatePdaUi(pda);
            Assert.That(comp.StationAlertLevel ?? string.Empty, Does.Not.StartWith(WGDefconSystem.PdaAlertPrefix),
                "The PDA kept the DEFCON level after DEFCON was switched off.");
            server.CfgMan.SetCVar(DefconCVars.Enabled, true);

            defcon.SetLevel(5, locked: false, announce: false);
            em.DeleteEntity(pda);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>#1774: cows burn hunger at a normal rate, so a fed cow can give milk.</summary>
    [Test]
    public async Task CowsAreNotAlwaysHungryTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            Assert.That(server.ProtoMan.Index<EntityPrototype>("MobCow")
                .TryGetComponent<HungerComponent>(out var hunger, server.EntMan.ComponentFactory), Is.True);
            Assert.That(hunger!.BaseDecayRate, Is.LessThan(1f), "Cows still lose hunger many times faster than other animals.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>#1774: a one-stomach chicken can eat raw wheat and oats.</summary>
    [TestCase("WheatBushel")]
    [TestCase("OatBushel")]
    public async Task ChickensEatRawGrainTest(string grainProto)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var chicken = em.SpawnAttachedTo("MobChicken", map.GridCoords);
            var grain = em.SpawnAttachedTo(grainProto, map.GridCoords);
            Assert.That(server.System<FoodSystem>().IsDigestibleBy(chicken, grain), Is.True,
                $"A chicken can't digest a {grainProto}.");

            em.DeleteEntity(grain);
            em.DeleteEntity(chicken);
        });

        await pair.CleanReturnAsync();
    }
}
