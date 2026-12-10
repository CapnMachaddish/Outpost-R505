#nullable enable
using System.Collections.Generic;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Moyo;
using Content.Server.Atmos.EntitySystems;
using Content.Shared.Armor;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Inventory;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Temperature;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Moyo;

/// <summary>
/// The abyssal hardsuit (2026-12-09): a water vapour tank in its tank storage or its suit storage slot keeps a Moyo
/// wearing it watered, up to the Okay line, for as long as the tank holds vapour; it feeds no one else. It is lighter
/// than the basic hardsuit and lets the body's heat through.
/// </summary>
[TestFixture]
[TestOf(typeof(WGMoyoWaterFeedSystem))]
public sealed class MoyoHardsuitTest : WolfmedGameTest
{
    private const string Suit = "WGClothingOuterHardsuitAbyss";
    private const string Helmet = "WGClothingHeadHelmetHardsuitAbyss";
    private const string Tank = "WaterVaporTankFilled";

    /// <summary>From the Thirsty line, ten seconds at up to 2 thirst a second, less the body's own slow decay.</summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task WaterTankWatersTheMoyoTest(bool inTankStorage)
    {
        var (moyo, tank) = await Dress("WGMobMoyo", inTankStorage);
        var server = Pair.Server;
        var thirstBefore = 0f;
        var vapourBefore = 0f;
        await server.WaitAssertion(() =>
        {
            var thirst = SEntMan.GetComponent<ThirstComponent>(moyo);
            server.System<ThirstSystem>().SetThirst(moyo, thirst, thirst.ThirstThresholds[ThirstThreshold.Thirsty]);
            thirstBefore = thirst.CurrentThirst;
            vapourBefore = Vapour(tank);
        });

        await Pair.RunSeconds(10);
        await server.WaitAssertion(() =>
        {
            var gained = SEntMan.GetComponent<ThirstComponent>(moyo).CurrentThirst - thirstBefore;
            var used = vapourBefore - Vapour(tank);
            Assert.Multiple(() =>
            {
                Assert.That(gained, Is.InRange(14f, 23f), $"Ten seconds in the suit gave {gained} thirst; it should give up to 2 a second.");
                Assert.That(used, Is.InRange(0.1f, 0.17f), $"The tank lost {used} mol of vapour; 2 thirst a second is 1/72 mol.");
            });
        });
    }

    /// <summary>
    /// An open tank window follows the water the suit draws. The gas tank system only refreshes it for a tank that is
    /// connected or venting, and a water tank in the suit is usually neither.
    /// </summary>
    [Test]
    public async Task OpenTankWindowShowsTheDrawTest()
    {
        var (moyo, tank) = await Dress("WGMobMoyo", false);
        var server = Pair.Server;
        var ui = server.System<SharedUserInterfaceSystem>();
        await server.WaitAssertion(() =>
        {
            var thirst = SEntMan.GetComponent<ThirstComponent>(moyo);
            server.System<ThirstSystem>().SetThirst(moyo, thirst, thirst.ThirstThresholds[ThirstThreshold.Thirsty]);
            var gas = SEntMan.GetComponent<GasTankComponent>(tank);
            Assert.That(gas.IsConnected || gas.IsValveOpen, Is.False, "Precondition: the tank is closed and not connected.");
            ui.OpenUi(tank, SharedGasTankUiKey.Key, moyo);
            server.System<GasTankSystem>().UpdateUserInterface((tank, gas));
        });

        await Pair.RunSeconds(5);
        await server.WaitAssertion(() =>
        {
            var pressure = SEntMan.GetComponent<GasTankComponent>(tank).Air.Pressure;
            Assert.That(ui.TryGetUiState<GasTankBoundUserInterfaceState>(tank, SharedGasTankUiKey.Key, out var state), "The tank window has no state.");
            Assert.That(state!.TankPressure, Is.EqualTo(pressure).Within(0.01f), "The open tank window kept the pressure from before the suit drew water.");
        });
    }

    /// <summary>Once the Moyo is at the Okay line the suit draws only what keeps it there.</summary>
    [Test]
    public async Task WateredMoyoDrawsLittleTest()
    {
        var (moyo, tank) = await Dress("WGMobMoyo", true);
        var server = Pair.Server;
        var vapourBefore = 0f;
        await server.WaitAssertion(() =>
        {
            var thirst = SEntMan.GetComponent<ThirstComponent>(moyo);
            server.System<ThirstSystem>().SetThirst(moyo, thirst, thirst.ThirstThresholds[ThirstThreshold.Okay]);
            vapourBefore = Vapour(tank);
        });

        await Pair.RunSeconds(10);
        await server.WaitAssertion(() =>
        {
            var thirst = SEntMan.GetComponent<ThirstComponent>(moyo);
            var used = vapourBefore - Vapour(tank);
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
        var server = Pair.Server;
        var thirstBefore = 0f;
        await server.WaitAssertion(() =>
        {
            SEntMan.GetComponent<GasTankComponent>(tank).Air.SetMoles(Gas.WaterVapor, 0f);
            var thirst = SEntMan.GetComponent<ThirstComponent>(moyo);
            server.System<ThirstSystem>().SetThirst(moyo, thirst, thirst.ThirstThresholds[ThirstThreshold.Thirsty]);
            thirstBefore = thirst.CurrentThirst;
        });

        await Pair.RunSeconds(5);
        await server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<ThirstComponent>(moyo).CurrentThirst, Is.LessThanOrEqualTo(thirstBefore),
                "An empty tank watered the Moyo."));
    }

    /// <summary>The suit wets a Moyo's membrane; a human in it drinks nothing from the tank.</summary>
    [Test]
    public async Task OnlyAMoyoIsWateredTest()
    {
        var (human, tank) = await Dress("MobHuman", true);
        var server = Pair.Server;
        var vapourBefore = 0f;
        await server.WaitAssertion(() =>
        {
            var thirst = SEntMan.GetComponent<ThirstComponent>(human);
            server.System<ThirstSystem>().SetThirst(human, thirst, thirst.ThirstThresholds[ThirstThreshold.Thirsty]);
            vapourBefore = Vapour(tank);
        });

        await Pair.RunSeconds(5);
        await server.WaitAssertion(() =>
            Assert.That(Vapour(tank), Is.EqualTo(vapourBefore), "The suit watered a human from the tank."));
    }

    /// <summary>
    /// Every armour coefficient of the abyssal suit and helmet lets more through than the basic hardsuit's, and the pair
    /// insulates nothing: the heat a Moyo's vent and skin read through what it wears all gets out.
    /// </summary>
    [Test]
    public async Task LighterAndUninsulatedTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var inventory = server.System<InventorySystem>();
        var pieces = new Dictionary<string, EntityUid>();

        await server.WaitAssertion(() =>
        {
            foreach (var id in new[] { Suit, Helmet, "ClothingOuterHardsuitBasic", "ClothingHeadHelmetHardsuitBasic" })
                pieces[id] = SEntMan.SpawnEntity(id, map.GridCoords);

            Assert.Multiple(() =>
            {
                foreach (var (abyss, basic) in new[] { (Suit, "ClothingOuterHardsuitBasic"), (Helmet, "ClothingHeadHelmetHardsuitBasic") })
                {
                    var ours = SEntMan.GetComponent<ArmorComponent>(pieces[abyss]).Modifiers.Coefficients;
                    var theirs = SEntMan.GetComponent<ArmorComponent>(pieces[basic]).Modifiers.Coefficients;
                    foreach (var (type, coefficient) in theirs)
                    {
                        Assert.That(ours.GetValueOrDefault(type, 1f), Is.GreaterThan(coefficient),
                            $"{abyss} stops as much {type} as {basic}, or more.");
                    }
                }

                var moyo = SEntMan.SpawnEntity("WGMobMoyo", map.GridCoords);
                Assert.That(inventory.TryEquip(moyo, pieces[Suit], "outerClothing", force: true), "Could not put the suit on.");
                Assert.That(inventory.TryEquip(moyo, pieces[Helmet], "head", force: true), "Could not put the helmet on.");
                var probe = new ModifyChangedTemperatureEvent(-1f);
                SEntMan.EventBus.RaiseLocalEvent(moyo, probe);
                Assert.That(probe.TemperatureDelta, Is.EqualTo(-1f).Within(1e-4f), "The abyssal hardsuit holds a Moyo's heat in.");
            });
        });
    }

    /// <summary>A body in the abyssal hardsuit, with a filled water vapour tank in its tank storage or suit storage slot.</summary>
    private async Task<(EntityUid Body, EntityUid Tank)> Dress(string body, bool inTankStorage)
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var inventory = server.System<InventorySystem>();

        EntityUid mob = default, suit = default, tank = default;
        await server.WaitPost(() =>
        {
            mob = SEntMan.SpawnEntity(body, map.GridCoords);
            suit = SEntMan.SpawnEntity(Suit, map.GridCoords);
            tank = SEntMan.SpawnEntity(Tank, map.GridCoords);
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(inventory.TryEquip(mob, suit, "outerClothing", force: true), "Could not put the suit on.");
            Assert.That(inTankStorage
                ? server.System<SharedStorageSystem>().Insert(suit, tank, out _, playSound: false)
                : inventory.TryEquip(mob, tank, "suitstorage", force: true), "The water vapour tank does not go in.");
            Assert.That(Vapour(tank), Is.GreaterThan(1f), "The filled tank holds no water vapour.");
        });
        await Pair.RunTicksSync(5);
        return (mob, tank);
    }

    private float Vapour(EntityUid tank)
    {
        return SEntMan.GetComponent<GasTankComponent>(tank).Air.GetMoles(Gas.WaterVapor);
    }
}
