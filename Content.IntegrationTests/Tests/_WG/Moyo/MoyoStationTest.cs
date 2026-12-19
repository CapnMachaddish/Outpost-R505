#nullable enable
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.IntegrationTests.Tests._WG.Wolfmed.Scenarios;
using Content.Server._WG.Moyo;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Power.EntitySystems;
using Content.Server.Temperature.Components;
using Content.Server.Temperature.Systems;
using Content.Shared.Alert;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Power.Components;
using Content.Shared.Radiation.Components;
using Content.Shared.Stunnable;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Moyo;

/// <summary>
/// The Moyo at work on a station: deep-blue that only the body makes, antennae that taste and feel radiation, a
/// deep-core that charges what the hand holds as fast as the surroundings carry its heat off, and an artifact's pull
/// on that core.
/// </summary>
[TestFixture]
public sealed class MoyoStationTest : WolfmedGameTest
{
    [Test]
    public async Task DeepBlueOnlyComesFromTheBodyTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var blood = server.System<BloodstreamSystem>();

        EntityUid moyo = default, human = default;
        await server.WaitPost(() =>
        {
            moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords);
            human = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
        });
        await Pair.RunTicksSync(5);

        float Volume(EntityUid uid)
        {
            var stream = SEntMan.GetComponent<BloodstreamComponent>(uid);
            var max = stream.BloodMaxVolume;
            return blood.GetBloodLevelPercentage(uid, stream) * max.Float();
        }

        var drained = 0f;
        await server.WaitAssertion(() =>
        {
            foreach (var body in new[] { moyo, human })
                blood.TryModifyBloodLevel(body, -100);

            drained = Volume(moyo);
            var humanDrained = Volume(human);
            blood.TryModifyBloodLevel(moyo, 50);
            blood.TryModifyBloodLevel(human, 50);
            Assert.Multiple(() =>
            {
                Assert.That(Volume(moyo), Is.EqualTo(drained).Within(0.01f), "A transfusion refilled a Moyo's deep-blue.");
                Assert.That(Volume(human) - humanDrained, Is.EqualTo(50f).Within(0.5f), "A transfusion stopped refilling a human.");
            });
        });

        await Pair.RunSeconds(30);
        await server.WaitAssertion(() =>
        {
            Assert.That(Volume(moyo) - drained, Is.EqualTo(10f).Within(2.5f),
                $"Thirty seconds made {Volume(moyo) - drained} u of deep-blue; the body should make a third of a unit a second.");
        });
    }

    [Test]
    public async Task TastingReadsAndAbsorbsTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var solutions = server.System<SharedSolutionContainerSystem>();
        var taste = server.System<WGMoyoTasteSystem>();

        EntityUid moyo = default, beaker = default, can = default;
        await server.WaitPost(() =>
        {
            moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords);
            beaker = SEntMan.SpawnAttachedTo("Beaker", map.GridCoords);
            can = SEntMan.SpawnAttachedTo("DrinkColaCan", map.GridCoords);
        });
        await Pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var comp = SEntMan.GetComponent<WGMoyoTasteComponent>(moyo);
            Assert.That(taste.Taste((moyo, comp), beaker), Is.False, "An empty beaker had something to taste.");

            Assert.That(solutions.TryGetDrainableSolution(beaker, out var soln, out _), "The beaker cannot be poured from.");
            Assert.That(solutions.TryAddReagent(soln!.Value, "Water", 10), "The beaker did not take the water.");
            Assert.That(taste.Taste((moyo, comp), beaker), "The Moyo could not taste the beaker.");
            Assert.That(soln.Value.Comp.Solution.Volume.Float(), Is.EqualTo(9f).Within(0.01f), "A taste should take one unit out of the container.");

            // A lid is in the way until the can is opened.
            Assert.That(taste.Taste((moyo, comp), can), Is.False, "A Moyo tasted a drink through its lid.");
            server.System<OpenableSystem>().SetOpen(can, true);
            Assert.That(taste.Taste((moyo, comp), can), "The Moyo could not taste an opened can.");
        });
    }

    [Test]
    public async Task AntennaeFeelRadiationAndArtifactsShakeTheCoreTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var senses = server.System<WGMoyoSensesSystem>();
        var alerts = server.System<AlertsSystem>();

        EntityUid moyo = default, source = default;
        await server.WaitPost(() => moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords));
        await Pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var comp = SEntMan.GetComponent<WGMoyoSensesComponent>(moyo);
            Assert.Multiple(() =>
            {
                Assert.That(comp.Level, Is.EqualTo(GeigerDangerLevel.None));
                Assert.That(alerts.IsShowingAlert(moyo, comp.RadiationAlert), Is.False, "The radiation alert shows with nothing radioactive about.");
                Assert.That(WGMoyoSensesSystem.GetFlareChance(comp, 1, 0), Is.EqualTo(0.05f).Within(0.001f));
                Assert.That(WGMoyoSensesSystem.GetFlareChance(comp, 4, 2), Is.EqualTo(0.24f).Within(0.001f));
                Assert.That(WGMoyoSensesSystem.GetFlareChance(comp, 40, 9), Is.EqualTo(0.6f).Within(0.001f), "The chance should stop at its cap.");

                // The Sense action's two words, and a string behind every word it can pick.
                Assert.That(WGMoyoSensesSystem.PressureBand(101.3f), Is.EqualTo("steady"));
                Assert.That(WGMoyoSensesSystem.PressureBand(0.7f), Is.EqualTo("empty"));
                Assert.That(WGMoyoSensesSystem.PressureBand(900f), Is.EqualTo("crushing"));
                Assert.That(WGMoyoSensesSystem.TemperatureBand(20f), Is.EqualTo("neutral"));
                Assert.That(WGMoyoSensesSystem.TemperatureBand(42f), Is.EqualTo("searing"), "The heat line is where a Moyo starts to burn.");
                Assert.That(WGMoyoSensesSystem.TemperatureBand(-73.5f), Is.EqualTo("biting"), "The cold line is where a Moyo starts to freeze.");
                var loc = server.ResolveDependency<ILocalizationManager>();
                foreach (var kilopascals in new[] { 0f, 10f, 30f, 100f, 300f, 1000f })
                    Assert.That(loc.HasString($"wg-moyo-sense-pressure-{WGMoyoSensesSystem.PressureBand(kilopascals)}"), $"No string for the pressure word at {kilopascals} kPa.");
                foreach (var celsius in new[] { 50f, 35f, 25f, 20f, 5f, -40f, -200f })
                    Assert.That(loc.HasString($"wg-moyo-sense-temperature-{WGMoyoSensesSystem.TemperatureBand(celsius)}"), $"No string for the temperature word at {celsius} C.");
            });

            // A long hold, so the first reading can be checked before the antennae speak of it.
            comp.HoldSeconds = 30f;
            source = SEntMan.SpawnAttachedTo(null, map.GridCoords);
            SEntMan.AddComponent<RadiationSourceComponent>(source).Intensity = 20f;
        });

        await Pair.RunSeconds(4);
        await server.WaitAssertion(() =>
        {
            var comp = SEntMan.GetComponent<WGMoyoSensesComponent>(moyo);
            Assert.Multiple(() =>
            {
                Assert.That(comp.Level, Is.GreaterThan(GeigerDangerLevel.None), "The antennae felt nothing standing on a radiation source.");
                Assert.That(alerts.IsShowingAlert(moyo, comp.RadiationAlert), "The radiation alert did not show.");
                Assert.That(comp.Announced, Is.EqualTo(GeigerDangerLevel.None), "The antennae spoke of the radiation before the level had held.");
            });

            // No hold at all: the next reading is put into words.
            comp.HoldSeconds = 0f;
        });

        await Pair.RunSeconds(2);
        await server.WaitAssertion(() =>
        {
            var comp = SEntMan.GetComponent<WGMoyoSensesComponent>(moyo);
            Assert.That(comp.Announced, Is.EqualTo(comp.Level), "The antennae did not put the held level into words.");

            // Stilled, the antennae keep the alert and keep count of the level, and say nothing when the source goes.
            senses.SetReporting((moyo, comp), false);
            Assert.That(comp.Reporting, Is.False, "The antennae would not be stilled.");
            SEntMan.DeleteEntity(source);
        });

        await Pair.RunSeconds(4);
        await server.WaitAssertion(() =>
        {
            var comp = SEntMan.GetComponent<WGMoyoSensesComponent>(moyo);
            Assert.Multiple(() =>
            {
                Assert.That(comp.Level, Is.EqualTo(GeigerDangerLevel.None), "The antennae still feel a source that is gone.");
                Assert.That(alerts.IsShowingAlert(moyo, comp.RadiationAlert), Is.False, "The radiation alert stayed after the source went.");
                Assert.That(comp.Announced, Is.EqualTo(GeigerDangerLevel.None), "Stilled antennae lost count of the level.");
            });

            var before = SEntMan.GetComponent<TemperatureComponent>(moyo).CurrentTemperature;
            senses.Flare((moyo, comp));
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.HasComponent<StunnedComponent>(moyo), "A flaring deep-core should drop the body.");
                Assert.That(SEntMan.GetComponent<TemperatureComponent>(moyo).CurrentTemperature - before, Is.GreaterThan(4f),
                    "A flaring deep-core should put its heat through the body.");
            });
        });
    }

    /// <summary>
    /// Two Moyo open their cores over an empty cell for half a minute, one in station air and one on a sealed tile of
    /// air at -43 C. The core opens as far as the body is cool, so the cold one charges several times as much.
    /// </summary>
    [Test]
    public async Task CoreChargesAsFastAsTheHeatLeavesTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var atmosphere = server.System<AtmosphereSystem>();
        var battery = server.System<BatterySystem>();
        var charge = server.System<WGMoyoCoreChargeSystem>();
        var hands = server.System<SharedHandsSystem>();
        var mapSystem = server.System<SharedMapSystem>();
        var temperature = server.System<TemperatureSystem>();

        // As MoyoVentTest: the map's own tile gets a ring of walls and air of its own; a tile outside reads the map's air.
        var centre = map.Tile.GridIndices;
        var outside = centre + new Vector2i(4, 0);
        await server.WaitPost(() =>
        {
            SEntMan.EnsureComponent<GridAtmosphereComponent>(map.Grid);
            for (var x = -1; x <= 1; x++)
            {
                for (var y = -1; y <= 1; y++)
                {
                    if (x == 0 && y == 0)
                        continue;

                    var indices = centre + new Vector2i(x, y);
                    mapSystem.SetTile(map.Grid, indices, map.Tile.Tile);
                    SEntMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(map.Grid, indices.X + 0.5f, indices.Y + 0.5f));
                }
            }

            mapSystem.SetTile(map.Grid, outside, map.Tile.Tile);
        });
        await Pair.RunSeconds(2);

        await server.WaitAssertion(() =>
        {
            var air = atmosphere.GetTileMixture(map.Grid.Owner, map.MapUid, centre, true);
            Assert.That(air, Is.Not.Null, "The sealed tile has no air mixture.");
            Assert.That(air!.Immutable, Is.False, "The sealed tile reads the map's immutable air.");
            for (var i = 0; i < 4; i++)
                atmosphere.Merge(air, WolfmedScenario.Air());
            air.Temperature = 230f;
        });

        EntityUid cold = default, warm = default, coldCell = default, warmCell = default;
        await server.WaitPost(() =>
        {
            cold = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords);
            warm = SEntMan.SpawnAttachedTo("WGMobMoyo", new EntityCoordinates(map.Grid, outside.X + 0.5f, outside.Y + 0.5f));
            coldCell = SEntMan.SpawnAttachedTo("PowerCellHigh", map.GridCoords);
            warmCell = SEntMan.SpawnAttachedTo("PowerCellHigh", map.GridCoords);
        });
        await Pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            foreach (var (moyo, cell) in new[] { (cold, coldCell), (warm, warmCell) })
            {
                battery.SetCharge(cell, 0f);
                Assert.That(hands.TryPickupAnyHand(moyo, cell), $"{moyo} could not pick the cell up.");
            }

            // One second with the core wide open, by the numbers: 15 charge, 9 kJ of heat, 0.75 thirst.
            var comp = SEntMan.GetComponent<WGMoyoCoreChargeComponent>(warm);
            var thirst = SEntMan.GetComponent<ThirstComponent>(warm);
            var body = SEntMan.GetComponent<TemperatureComponent>(warm);
            var normal = SEntMan.GetComponent<ThermalRegulatorComponent>(warm).NormalBodyTemperature;
            temperature.ForceChangeTemperature(warm, normal - 0.5f);
            Assert.That(charge.GetThrottle((warm, comp)), Is.EqualTo(1f), "A body half a kelvin cool should open the core wide.");
            var thirstBefore = thirst.CurrentThirst;
            charge.Charge((warm, comp), 1f);
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<BatteryComponent>(warmCell).CurrentCharge, Is.EqualTo(15f).Within(0.01f));
                Assert.That(body.CurrentTemperature - normal, Is.GreaterThan(1f), "A second of open core should leave its heat in the body.");
                Assert.That(thirstBefore - thirst.CurrentThirst, Is.EqualTo(0.75f).Within(0.01f));
                Assert.That(charge.GetThrottle((warm, comp)), Is.EqualTo(0f), "A body a kelvin over normal should bank the core.");
            });

            // A span of nothing is a switch, not a division: shut past the start, wide open at it, never NaN.
            var span = comp.ThrottleSpan;
            comp.ThrottleSpan = 0f;
            Assert.That(charge.GetThrottle((warm, comp)), Is.EqualTo(0f), "With no span a body over the start should bank the core.");
            temperature.ForceChangeTemperature(warm, normal - 0.5f);
            Assert.That(charge.GetThrottle((warm, comp)), Is.EqualTo(1f), "With no span a body at the start should open the core wide.");
            comp.ThrottleSpan = span;

            battery.SetCharge(warmCell, 0f);
            temperature.ForceChangeTemperature(warm, normal);
            comp.Charging = true;
            SEntMan.GetComponent<WGMoyoCoreChargeComponent>(cold).Charging = true;
        });

        await Pair.RunSeconds(30);
        await server.WaitAssertion(() =>
        {
            var coldGain = SEntMan.GetComponent<BatteryComponent>(coldCell).CurrentCharge;
            var warmGain = SEntMan.GetComponent<BatteryComponent>(warmCell).CurrentCharge;
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<WGSealedMembraneComponent>(warm).Sealed, Is.False, "The warm Moyo stood in vacuum.");
                Assert.That(warmGain, Is.InRange(10f, 250f),
                    $"Half a minute in station air charged {warmGain}; it should be a trickle, well under the 450 of an open core.");
                Assert.That(coldGain, Is.GreaterThan(warmGain * 2f),
                    $"Half a minute at -43 C charged {coldGain} against {warmGain} in station air; the cold should carry far more heat off.");
            });
        });
    }
}
