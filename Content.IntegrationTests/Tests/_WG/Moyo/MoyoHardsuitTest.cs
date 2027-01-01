#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Moyo;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Cargo.Systems;
using Content.Server.Temperature.Components;
using Content.Server.Temperature.Systems;
using Content.Server.VendingMachines;
using Content.Shared._WG.Moyo;
using Content.Shared.Armor;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Clothing;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Explosion.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Inventory;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Temperature;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Moyo;

/// <summary>
/// The abyssal hardsuit: it protects like the basic one; a Moyo whose internals draw on a water vapour tank is watered
/// up to the Okay line and kept cool in any heat, a closed tank does nothing, and neither the suit's own heat nor
/// space harms the Moyo inside.
/// </summary>
[TestFixture]
[TestOf(typeof(WGMoyoWaterFeedSystem))]
public sealed class MoyoHardsuitTest : WolfmedGameTest
{
    private const string Suit = "WGClothingOuterHardsuitAbyss";
    private const string Helmet = "WGClothingHeadHelmetHardsuitAbyss";
    private const string WaterTank = "WaterVaporTankFilled";
    private const string OxygenTank = "OxygenTankFilled";

    /// <summary>From the Thirsty line, ten seconds at up to 2 thirst a second, less the body's own slow decay.</summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task WaterTankWatersTheMoyoTest(bool inTankStorage)
    {
        var (moyo, tank) = await Dress("WGMobMoyo", inTankStorage);
        var (thirst, vapour) = await MakeThirsty(moyo, tank);

        await Pair.RunSeconds(10);
        await Server.WaitAssertion(() =>
        {
            var gained = SEntMan.GetComponent<ThirstComponent>(moyo).CurrentThirst - thirst;
            var used = vapour - Vapour(tank);
            Assert.Multiple(() =>
            {
                Assert.That(gained, Is.InRange(14f, 23f), $"Ten seconds in the suit gave {gained} thirst; it should give up to 2 a second.");
                Assert.That(used, Is.InRange(0.1f, 0.17f), $"The tank lost {used} mol of vapour; 2 thirst a second is 1/72 mol.");
            });
        });
    }

    /// <summary>A tank the internals don't draw on keeps its water (playtest of 2026-12-11: a closed tank drained).</summary>
    [Test]
    public async Task ClosedTankKeepsItsWaterTest()
    {
        var (moyo, tank) = await Dress("WGMobMoyo", true, connect: false);
        var (thirst, vapour) = await MakeThirsty(moyo, tank);

        await Pair.RunSeconds(5);
        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(Vapour(tank), Is.EqualTo(vapour), "The suit drew on a closed tank.");
                Assert.That(SEntMan.GetComponent<ThirstComponent>(moyo).CurrentThirst, Is.LessThanOrEqualTo(thirst), "A closed tank watered the Moyo.");
            });
        });
    }

    /// <summary>Once the Moyo is at the Okay line the suit draws only what keeps it there.</summary>
    [Test]
    public async Task WateredMoyoDrawsLittleTest()
    {
        var (moyo, tank) = await Dress("WGMobMoyo", true);
        var vapour = 0f;
        await Server.WaitAssertion(() =>
        {
            var thirst = SEntMan.GetComponent<ThirstComponent>(moyo);
            Server.System<ThirstSystem>().SetThirst(moyo, thirst, thirst.ThirstThresholds[ThirstThreshold.Okay]);
            vapour = Vapour(tank);
        });

        await Pair.RunSeconds(10);
        await Server.WaitAssertion(() =>
        {
            var thirst = SEntMan.GetComponent<ThirstComponent>(moyo);
            var used = vapour - Vapour(tank);
            Assert.Multiple(() =>
            {
                Assert.That(thirst.CurrentThirst, Is.GreaterThan(thirst.ThirstThresholds[ThirstThreshold.Okay] - 1f),
                    "The suit let a Moyo's thirst slip below the Okay line.");
                Assert.That(used, Is.LessThan(0.02f), $"Keeping a watered Moyo watered took {used} mol in ten seconds.");
            });
        });
    }

    [Test]
    public async Task EmptyTankWatersNothingTest()
    {
        var (moyo, tank) = await Dress("WGMobMoyo", true);
        await Server.WaitPost(() => SEntMan.GetComponent<GasTankComponent>(tank).Air.SetMoles(Gas.WaterVapor, 0f));
        var (thirst, _) = await MakeThirsty(moyo, tank);

        await Pair.RunSeconds(5);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<ThirstComponent>(moyo).CurrentThirst, Is.LessThanOrEqualTo(thirst),
                "An empty tank watered the Moyo."));
    }

    /// <summary>The suit wets a Moyo's membrane; a human in it drinks nothing from the tank.</summary>
    [Test]
    public async Task OnlyAMoyoIsWateredTest()
    {
        var (human, tank) = await Dress("MobHuman", true);
        var thirst = 0f;
        await Server.WaitAssertion(() =>
        {
            var comp = SEntMan.GetComponent<ThirstComponent>(human);
            Server.System<ThirstSystem>().SetThirst(human, comp, comp.ThirstThresholds[ThirstThreshold.Thirsty]);
            thirst = comp.CurrentThirst;
        });

        await Pair.RunSeconds(5);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<ThirstComponent>(human).CurrentThirst, Is.LessThanOrEqualTo(thirst), "The suit watered a human."));
    }

    /// <summary>
    /// The surface of Fervidus (100 C) and its caverns (140 C): two minutes in the suit on a water vapour tank, half of
    /// them at a run, leave a Moyo as it is in station air.
    /// </summary>
    [TestCase(373.15f)]
    [TestCase(413.15f)]
    public async Task WaterKeepsAMoyoCoolOnLavalandTest(float kelvin)
    {
        var (moyo, tank) = await Dress("WGMobMoyo", true, air: HotAir(kelvin));
        var exertion = Server.System<WGMoyoExertionSystem>();
        var hottest = 0f;
        // A body starts at a random thirst, and filling that up would be most of what the tank loses.
        await Server.WaitPost(() =>
        {
            var thirst = SEntMan.GetComponent<ThirstComponent>(moyo);
            Server.System<ThirstSystem>().SetThirst(moyo, thirst, thirst.ThirstThresholds[ThirstThreshold.Okay]);
        });
        for (var i = 0; i < 120; i++)
        {
            await Pair.RunSeconds(1);
            await Server.WaitPost(() =>
            {
                if (i >= 60)
                    exertion.Exert((moyo, SEntMan.GetComponent<WGMoyoExertionComponent>(moyo)), 1f);
                hottest = MathF.Max(hottest, Skin(moyo));
            });
        }

        await Server.WaitAssertion(() =>
        {
            var normal = SEntMan.GetComponent<ThermalRegulatorComponent>(moyo).NormalBodyTemperature;
            var vent = new WGMoyoVentComponent().ExhaustAbove;
            Assert.Multiple(() =>
            {
                Assert.That(hottest, Is.LessThan(normal + vent), $"The Moyo reached {hottest} K in {kelvin} K air.");
                Assert.That(Core(moyo), Is.LessThan(normal + vent), $"The Moyo's core reached {Core(moyo)} K.");
                Assert.That(Damage(moyo, "Heat"), Is.EqualTo(FixedPoint2.Zero), "The heat burned the Moyo.");
                Assert.That(Vapour(tank), Is.GreaterThan(1.7f), $"Two minutes left {Vapour(tank)} mol in the tank.");
            });
        });
    }

    /// <summary>Without a connected water vapour tank the suit stops no heat.</summary>
    [Test]
    public async Task ClosedTankCoolsNothingTest()
    {
        var (moyo, _) = await Dress("WGMobMoyo", true, connect: false, air: HotAir(373.15f));
        await Pair.RunSeconds(20);
        await Server.WaitAssertion(() =>
            Assert.That(Skin(moyo), Is.GreaterThan(330f), $"A Moyo with its tank closed is {Skin(moyo)} K after 20 s on lavaland."));
    }

    /// <summary>
    /// A minute in space with the helmet on: the suit holds pressure, so the membrane stays open, and the suit has to
    /// keep the cold out itself (playtest of 2026-12-11: turning an oxygen tank on froze the Moyo). A human too.
    /// </summary>
    [TestCase("WGMobMoyo", OxygenTank)]
    [TestCase("WGMobMoyo", WaterTank)]
    [TestCase("MobHuman", OxygenTank)]
    public async Task SpaceFreezesNoOneTest(string body, string tankId)
    {
        var (mob, _) = await Dress(body, true, tankId: tankId, vacuum: true);
        await Pair.RunSeconds(60);
        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(Skin(mob), Is.GreaterThan(300f), $"{body} is {Skin(mob)} K after a minute in space.");
                Assert.That(Damage(mob, "Cold"), Is.EqualTo(FixedPoint2.Zero), $"{body} took cold damage in the suit.");
            });
        });
    }

    /// <summary>
    /// A Moyo in its own hardsuit stays spaceworthy whatever its membrane does, for a minute in space with no tank:
    /// helmet on (the suit holds pressure and the membrane stays open) or off (the membrane seals), Parched (a sealed
    /// membrane fails), or with no macrochondria, as a heart augment leaves it (the membrane never seals).
    /// </summary>
    [Test]
    public async Task SuitIsSpaceworthyWhateverTheMembraneDoesTest([Values] bool helmet, [Values] bool parched, [Values] bool macrochondria)
    {
        await Server.WaitIdleAsync();
        var map = await CreateVacuumTestMap();
        EntityUid moyo = default;
        await Server.WaitAssertion(() =>
        {
            var inventory = Server.System<InventorySystem>();
            moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords);
            Assert.That(inventory.TryEquip(moyo, SEntMan.SpawnAttachedTo(Suit, map.GridCoords), "outerClothing", force: true), "Could not put the suit on.");
            if (helmet)
                Assert.That(inventory.TryEquip(moyo, SEntMan.SpawnAttachedTo(Helmet, map.GridCoords), "head", force: true), "Could not put the helmet on.");

            var thirst = SEntMan.GetComponent<ThirstComponent>(moyo);
            Server.System<ThirstSystem>().SetThirst(moyo, thirst,
                parched ? thirst.ThirstThresholds[ThirstThreshold.Parched] - 10f : thirst.ThirstThresholds[ThirstThreshold.Okay]);

            if (macrochondria)
                return;

            foreach (var (organ, _) in Server.System<SharedBodySystem>().GetBodyOrgans(moyo))
                SEntMan.RemoveComponent<WGMoyoMacrochondriaComponent>(organ);
        });

        await Pair.RunSeconds(60);
        await Server.WaitAssertion(() =>
        {
            var membrane = SEntMan.GetComponent<WGSealedMembraneComponent>(moyo);
            Assert.Multiple(() =>
            {
                Assert.That(membrane.Sealed, Is.EqualTo(!helmet && macrochondria), "The membrane isn't as this case means it to be.");
                Assert.That(Skin(moyo), Is.GreaterThan(305f), $"The Moyo is {Skin(moyo)} K after a minute in space in its own hardsuit.");
                Assert.That(Damage(moyo, "Cold"), Is.EqualTo(FixedPoint2.Zero), "The Moyo took cold damage in its own hardsuit.");
            });
        });
    }

    /// <summary>
    /// The suit and helmet protect like the basic hardsuit's. The suit lets out the heat a Moyo has over normal, all of
    /// it, and none once the Moyo is no warmer than that.
    /// </summary>
    [Test]
    public async Task BasicProtectionAndOpenToOwnHeatTest()
    {
        await Server.WaitIdleAsync();
        var map = await CreateTestMap();
        var inventory = Server.System<InventorySystem>();

        await Server.WaitAssertion(() =>
        {
            var pieces = new Dictionary<string, EntityUid>();
            foreach (var id in new[] { Suit, Helmet, "ClothingOuterHardsuitBasic", "ClothingHeadHelmetHardsuitBasic" })
                pieces[id] = SEntMan.SpawnAttachedTo(id, map.GridCoords);

            Assert.Multiple(() =>
            {
                foreach (var (abyss, basic) in new[] { (Suit, "ClothingOuterHardsuitBasic"), (Helmet, "ClothingHeadHelmetHardsuitBasic") })
                {
                    Assert.That(SEntMan.GetComponent<ArmorComponent>(pieces[abyss]).Modifiers.Coefficients,
                        Is.EquivalentTo(SEntMan.GetComponent<ArmorComponent>(pieces[basic]).Modifiers.Coefficients), $"{abyss} armours unlike {basic}.");
                }

                Assert.That(SEntMan.GetComponent<ExplosionResistanceComponent>(pieces[Suit]).DamageCoefficient,
                    Is.EqualTo(SEntMan.GetComponent<ExplosionResistanceComponent>(pieces["ClothingOuterHardsuitBasic"]).DamageCoefficient));
                Assert.That(SEntMan.GetComponent<ClothingSpeedModifierComponent>(pieces[Suit]).SprintModifier,
                    Is.EqualTo(SEntMan.GetComponent<ClothingSpeedModifierComponent>(pieces["ClothingOuterHardsuitBasic"]).SprintModifier));
            });

            var moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords);
            Assert.That(inventory.TryEquip(moyo, pieces[Suit], "outerClothing", force: true), "Could not put the suit on.");
            Assert.That(inventory.TryEquip(moyo, pieces[Helmet], "head", force: true), "Could not put the helmet on.");

            var normal = SEntMan.GetComponent<ThermalRegulatorComponent>(moyo).NormalBodyTemperature;
            Assert.Multiple(() =>
            {
                Assert.That(HeatOut(moyo, normal + 1f), Is.EqualTo(1f).Within(1e-4f), "The suit holds a warm Moyo's heat in.");
                Assert.That(HeatOut(moyo, normal - 1f), Is.LessThan(0.01f), "The suit lets a cool Moyo's heat out.");
            });
        });
    }

    /// <summary>
    /// The EVA vendor sells the suit beside the spatio, and so does Otho Kessler's shop, which stocks from the POI
    /// machine; it costs what the basic hardsuit would.
    /// </summary>
    [Test]
    public async Task EvaVendorSellsTheSuitTest()
    {
        await Server.WaitIdleAsync();
        var map = await CreateTestMap();
        var vending = Server.System<VendingMachineSystem>();
        var pricing = Server.System<PricingSystem>();
        var prototypes = Server.ResolveDependency<IPrototypeManager>();

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var machine in new[] { "VendingMachineAstroVend", "VendingMachineAstroVendPOI" })
                {
                    var vendor = SEntMan.SpawnAttachedTo(machine, map.GridCoords);
                    Assert.That(vending.GetAvailableInventory(vendor).Any(entry => entry.ID == Suit && entry.Amount > 0),
                        $"{machine} does not sell the abyssal hardsuit.");
                }

                var suit = prototypes.Index<EntityPrototype>(Suit);
                var basic = prototypes.Index<EntityPrototype>("ClothingOuterHardsuitBasic");
                var price = pricing.GetEstimatedPrice(suit);
                Assert.That(price, Is.GreaterThan(0), "The suit has no price, so the vendor would charge a stand-in.");
                Assert.That(price, Is.EqualTo(pricing.GetEstimatedPrice(basic)), "The suit is not priced like the basic hardsuit.");

                // A vendor charges the vending price over the price above.
                var vendPrice = pricing.GetEstimatedVendPrice(suit);
                Assert.That(vendPrice, Is.GreaterThan(0), "The suit has no vending price.");
                Assert.That(vendPrice, Is.EqualTo(pricing.GetEstimatedVendPrice(basic)), "A vendor charges more or less for the suit than for the basic hardsuit.");
            });
        });
    }

    /// <summary>The joules that get out of a body at this temperature for each joule it would lose bare.</summary>
    private float HeatOut(EntityUid body, float kelvin)
    {
        Server.System<TemperatureSystem>().ForceChangeTemperature(body, kelvin);
        var probe = new ModifyChangedTemperatureEvent(-1f);
        SEntMan.EventBus.RaiseLocalEvent(body, probe);
        return -probe.TemperatureDelta;
    }

    /// <summary>A body in the abyssal hardsuit and helmet, with a filled tank in the suit's tank storage or suit storage slot.</summary>
    private async Task<(EntityUid Body, EntityUid Tank)> Dress(string body, bool inTankStorage, bool connect = true,
        string tankId = WaterTank, GasMixture? air = null, bool vacuum = false)
    {
        await Server.WaitIdleAsync();
        var map = vacuum ? await CreateVacuumTestMap() : await CreateTestMap();
        var inventory = Server.System<InventorySystem>();

        EntityUid mob = default, suit = default, helmet = default, tank = default;
        await Server.WaitPost(() =>
        {
            if (air != null)
                Server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, air);

            mob = SEntMan.SpawnAttachedTo(body, map.GridCoords);
            suit = SEntMan.SpawnAttachedTo(Suit, map.GridCoords);
            helmet = SEntMan.SpawnAttachedTo(Helmet, map.GridCoords);
            tank = SEntMan.SpawnAttachedTo(tankId, map.GridCoords);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(inventory.TryEquip(mob, suit, "outerClothing", force: true), "Could not put the suit on.");
            Assert.That(inventory.TryEquip(mob, helmet, "head", force: true), "Could not put the helmet on.");
            Assert.That(inTankStorage
                ? Server.System<SharedStorageSystem>().Insert(suit, tank, out _, playSound: false)
                : inventory.TryEquip(mob, tank, "suitstorage", force: true), "The tank does not go in.");
            if (connect)
                Server.System<InternalsSystem>().ToggleInternals(mob, mob, true);
            Assert.That(SEntMan.GetComponent<GasTankComponent>(tank).IsConnected, Is.EqualTo(connect), "The tank isn't on the internals as it should be.");
        });
        await Pair.RunTicksSync(5);
        return (mob, tank);
    }

    /// <summary>Takes a Moyo's thirst down to the Thirsty line; returns it and the vapour in the tank.</summary>
    private async Task<(float Thirst, float Vapour)> MakeThirsty(EntityUid moyo, EntityUid tank)
    {
        var before = (0f, 0f);
        await Server.WaitPost(() =>
        {
            var thirst = SEntMan.GetComponent<ThirstComponent>(moyo);
            Server.System<ThirstSystem>().SetThirst(moyo, thirst, thirst.ThirstThresholds[ThirstThreshold.Thirsty]);
            before = (thirst.CurrentThirst, Vapour(tank));
        });
        return before;
    }

    /// <summary>The air of Fervidus at this temperature (Resources/Prototypes/_WG/Planets/kyphrus_planets.yml).</summary>
    private static GasMixture HotAir(float kelvin)
    {
        var air = new GasMixture(2500f) { Temperature = kelvin };
        air.SetMoles(Gas.Nitrogen, 75f);
        air.SetMoles(Gas.CarbonDioxide, 25f);
        return air;
    }

    private float Skin(EntityUid body) => SEntMan.GetComponent<TemperatureComponent>(body).CurrentTemperature;

    private float Core(EntityUid body) => Server.System<WolfmedBodyTemperatureSystem>().GetCore(body) ?? Skin(body);

    private FixedPoint2 Damage(EntityUid body, string type) =>
        SEntMan.GetComponent<DamageableComponent>(body).Damage.DamageDict.GetValueOrDefault(type);

    private float Vapour(EntityUid tank) => SEntMan.GetComponent<GasTankComponent>(tank).Air.GetMoles(Gas.WaterVapor);
}
