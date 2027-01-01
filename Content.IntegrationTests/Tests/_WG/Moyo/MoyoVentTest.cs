#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.IntegrationTests.Tests._WG.Wolfmed.Scenarios;
using Content.Server._WG.Moyo;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Medical;
using Content.Server.Nutrition.Components;
using Content.Server.Nutrition.EntitySystems;
using Content.Server.Radiation.Components;
using Content.Server.Temperature.Components;
using Content.Server.Temperature.Systems;
using Content.Shared._Shitmed.Body.Organ;
using Content.Shared._WG.Moyo;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared._WG.Wolfmed.CCVar;
using Content.Shared._WG.Wolfmed.Compat;
using Content.Shared._WG.Wolfmed.Life;
using Content.Shared.Actions;
using Content.Shared.Alert;
using Content.Shared.Atmos;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Stacks;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Moyo;

/// <summary>
/// The Moyo diet and vent: uranium feeds a Moyo and irradiates a human, a plasma sheet is food to a Moyo alone, the
/// vent clears radiation on its own, clears toxin in the liver's place, sheds heat into the air and keeps quiet in
/// vacuum, the purge dumps the load on whoever stands nearby without dosing the Moyo back and fires by itself in a
/// toxic coma, and heat stroke cooks the deep-core rather than draining an oxygen a Moyo never had.
/// </summary>
[TestFixture]
[TestOf(typeof(WGMoyoVentSystem))]
public sealed class MoyoVentTest : WolfmedGameTest
{
    private static DamageSpecifier Radiation(float amount) =>
        new() { DamageDict = { [WolfmedRadiationSystem.Radiation] = FixedPoint2.New(amount) } };

    private static readonly ProtoId<AlertPrototype> ToxinsAlert = "Toxins";

    private static DamageSpecifier Poison(float amount) =>
        new() { DamageDict = { [WolfmedToxinSystem.Poison] = FixedPoint2.New(amount) } };

    [Test]
    public async Task UraniumFeedsMoyoAndIrradiatesHumanTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var blood = server.System<BloodstreamSystem>();
        var hunger = server.System<HungerSystem>();
        var radiation = server.System<WolfmedRadiationSystem>();

        EntityUid moyo = default, human = default;
        var hungerBefore = 0f;
        await server.WaitPost(() =>
        {
            moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords);
            human = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
        });
        await Pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            hungerBefore = hunger.GetHunger(SEntMan.GetComponent<HungerComponent>(moyo));
            // A sheet's worth: Radium inherits the Moyo conditions from Uranium and has to stay harmless too.
            foreach (var mob in new[] { moyo, human })
            {
                var sheet = new Solution();
                sheet.AddReagent("Uranium", 8);
                sheet.AddReagent("Radium", 2);
                Assert.That(blood.TryAddToChemicals(mob, sheet), $"Could not feed uranium to {mob}.");
            }
        });

        await Pair.RunSeconds(12);
        await server.WaitAssertion(() =>
        {
            var hungerAfter = hunger.GetHunger(SEntMan.GetComponent<HungerComponent>(moyo));
            var moyoDamage = SEntMan.GetComponent<DamageableComponent>(moyo).Damage.DamageDict;
            var humanDamage = SEntMan.GetComponent<DamageableComponent>(human).Damage.DamageDict;
            Assert.Multiple(() =>
            {
                Assert.That(radiation.GetRadiation(moyo), Is.EqualTo(0f), "Uranium irradiated the Moyo.");
                Assert.That(moyoDamage.GetValueOrDefault("Radiation"), Is.EqualTo(FixedPoint2.Zero), "Uranium irradiated the Moyo.");
                Assert.That(hungerAfter - hungerBefore, Is.GreaterThan(5f),
                    $"Uranium fed the Moyo {hungerAfter - hungerBefore} hunger; a sheet should be a snack.");
                Assert.That(humanDamage.GetValueOrDefault("Radiation"), Is.GreaterThan(FixedPoint2.Zero),
                    "Uranium stopped irradiating the human.");
            });
        });
    }

    /// <summary>
    /// The vent took over the lungs' gas reagents, and plasma's gas effects had no Moyo exemption: the vent poisoned
    /// the Moyo with every unit it handled and fed it nothing (playtest of 2026-11-30). A dose now feeds a Moyo the
    /// same whichever organ takes it and raises no toxin alert, and still poisons a human.
    /// </summary>
    [Test]
    public async Task PlasmaFeedsMoyoThroughTheVentTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var alerts = server.System<AlertsSystem>();
        var blood = server.System<BloodstreamSystem>();
        var hunger = server.System<HungerSystem>();

        EntityUid moyo = default, human = default;
        var hungerBefore = 0f;
        await server.WaitPost(() =>
        {
            moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords);
            human = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
        });
        await Pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            hungerBefore = hunger.GetHunger(SEntMan.GetComponent<HungerComponent>(moyo));
            // A sheet's worth, or one plasma ration.
            foreach (var mob in new[] { moyo, human })
            {
                var dose = new Solution();
                dose.AddReagent("Plasma", 10);
                Assert.That(blood.TryAddToChemicals(mob, dose), $"Could not feed plasma to {mob}.");
            }
        });

        await Pair.RunSeconds(14);
        await server.WaitAssertion(() =>
        {
            var fed = hunger.GetHunger(SEntMan.GetComponent<HungerComponent>(moyo)) - hungerBefore;
            var moyoDamage = SEntMan.GetComponent<DamageableComponent>(moyo).Damage.DamageDict;
            var humanDamage = SEntMan.GetComponent<DamageableComponent>(human).Damage.DamageDict;
            Assert.Multiple(() =>
            {
                Assert.That(moyoDamage.GetValueOrDefault("Poison"), Is.EqualTo(FixedPoint2.Zero), "Plasma poisoned the Moyo.");
                Assert.That(alerts.IsShowingAlert(moyo, ToxinsAlert), Is.False, "Plasma raised the toxin alert on the Moyo.");
                Assert.That(fed, Is.InRange(13f, 16.5f),
                    $"10 u of plasma fed the Moyo {fed} hunger; at 1.5 a unit through either organ it should be 15.");
                Assert.That(humanDamage.GetValueOrDefault("Poison"), Is.GreaterThan(FixedPoint2.Zero),
                    "Plasma stopped poisoning the human.");
            });
        });
    }

    /// <summary>
    /// Liquid plasma fed a Moyo but a plasma sheet could not be eaten (playtest of 2026-12-03). A Moyo now eats sheets
    /// off a stack, a whole sheet a bite, and still eats what a human eats; a human refuses the sheet. Raw plasma ore
    /// is food the same way, one ore a bite (2026-12-09).
    /// </summary>
    [TestCase("SheetPlasma10")]
    [TestCase("PlasmaOre")]
    public async Task PlasmaSheetIsMoyoFoodTest(string plasma)
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var body = server.System<SharedBodySystem>();
        var food = server.System<FoodSystem>();
        var solutions = server.System<SharedSolutionContainerSystem>();

        EntityUid moyo = default, human = default, sheets = default, bread = default;
        await server.WaitPost(() =>
        {
            moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords);
            human = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            sheets = SEntMan.SpawnAttachedTo(plasma, map.GridCoords);
            server.System<SharedStackSystem>().SetCount(sheets, 10);
            bread = SEntMan.SpawnAttachedTo("FoodBreadPlainSlice", map.GridCoords);
        });
        await Pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            var sheetFood = SEntMan.GetComponent<FoodComponent>(sheets);
            Assert.Multiple(() =>
            {
                Assert.That(food.IsDigestibleBy(moyo, sheets), $"A Moyo cannot eat {plasma}.");
                Assert.That(food.IsDigestibleBy(moyo, bread), "The Deep-Blue sac's whitelist stopped a Moyo eating bread.");
                Assert.That(food.IsDigestibleBy(human, sheets), Is.False, $"A human can eat {plasma}.");
                Assert.That(food.TryFeed(human, human, sheets, sheetFood).Success, Is.False,
                    $"A human started eating {plasma}.");
            });
            Assert.That(food.TryFeed(moyo, moyo, sheets, sheetFood).Success, "The Moyo did not start eating the sheets.");
        });

        // A bite takes a second (FoodComponent.Delay); the sac holds what it eats for 20 before the body takes it.
        await Pair.RunSeconds(1.5f);
        await server.WaitAssertion(() =>
        {
            var left = SEntMan.GetComponent<StackComponent>(sheets).Count;
            Assert.That(body.TryGetBodyOrganEntityComps<StomachComponent>(moyo, out var stomachs), "The Moyo has no stomach.");
            Assert.That(solutions.TryGetSolution(stomachs![0].Owner, StomachSystem.DefaultSolutionName, out _, out var sac),
                "The Deep-Blue sac holds no solution.");
            Assert.Multiple(() =>
            {
                Assert.That(left, Is.LessThan(10), "The Moyo ate no plasma sheet.");
                Assert.That(sac!.GetTotalPrototypeQuantity("Plasma"), Is.EqualTo(FixedPoint2.New(10 * (10 - left))),
                    "A bite should take a whole sheet, 10 u of plasma.");
            });
        });
    }

    [Test]
    public async Task VentClearsRadiationTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var damageable = server.System<WolfmedDamageableSystem>();
        var radiation = server.System<WolfmedRadiationSystem>();

        EntityUid moyo = default;
        await server.WaitPost(() => moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords));
        await Pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            damageable.ChangeDamage(moyo, Radiation(30f), ignoreResistances: true);
            Assert.That(radiation.GetRadiation(moyo), Is.GreaterThanOrEqualTo(29f), "The radiation did not land on the Moyo.");
        });

        await Pair.RunSeconds(10);
        await server.WaitAssertion(() =>
        {
            var left = radiation.GetRadiation(moyo);
            Assert.That(left, Is.InRange(20f, 26.5f),
                $"The vent left {left} of 30 radiation after ten seconds; it should clear about half a point a second.");
        });
    }

    /// <summary>
    /// A Moyo has no liver: the vent is the clearing organ, at the liver's rate, half of it impaired and none once it
    /// is out of the body, when the analyzer says "No filtration organ" where a human would read "No liver".
    /// </summary>
    [Test]
    public async Task VentClearsToxinTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var analyzer = server.System<HealthAnalyzerSystem>();
        var body = server.System<SharedBodySystem>();
        var damageable = server.System<WolfmedDamageableSystem>();
        var toxin = server.System<WolfmedToxinSystem>();
        var rate = server.ResolveDependency<IConfigurationManager>().GetCVar(WolfmedCVars.ToxinClearance);

        EntityUid moyo = default;
        await server.WaitPost(() => moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords));
        await Pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(body.GetBodyOrganEntityComps<LiverComponent>(moyo), Is.Empty, "A Moyo should have no liver.");
                Assert.That(toxin.GetLiver(moyo), Is.EqualTo(WolfmedLiverState.Working), "The vent does not count as the clearing organ.");
                Assert.That(toxin.GetClearanceRate(moyo), Is.EqualTo(rate).Within(0.001f), "The vent clears toxin at the wrong rate.");
            });
            damageable.ChangeDamage(moyo, Poison(30f), ignoreResistances: true);
        });

        await Pair.RunSeconds(10);
        await server.WaitAssertion(() =>
        {
            var left = toxin.GetLoad(moyo);
            Assert.That(left, Is.InRange(30f - rate * 12f, 30f - rate * 8f),
                $"The vent left {left} of 30 Poison after ten seconds; it should clear {rate} a second.");

            // A quarter of its health: impaired, and half the rate.
            EntityUid vent = body.GetBodyOrganEntityComps<WGMoyoVentComponent>(moyo).Single();
            SEntMan.GetComponent<WolfmedOrganComponent>(vent).Health = FixedPoint2.New(5);
            Assert.Multiple(() =>
            {
                Assert.That(toxin.GetLiver(moyo), Is.EqualTo(WolfmedLiverState.Impaired), "A vent at a quarter of its health is not impaired.");
                Assert.That(toxin.GetClearanceRate(moyo), Is.EqualTo(rate / 2f).Within(0.001f), "An impaired vent should clear at half the rate.");
            });

            // Out of the body: nothing clears, and the analyzer names what is missing in Moyo words.
            Assert.That(body.RemoveOrgan(vent), "The vent could not be removed.");
            var report = analyzer.BuildVitals(moyo);
            Assert.That(report, Is.Not.Null, "The analyzer has no vitals for a Moyo.");
            Assert.Multiple(() =>
            {
                Assert.That(toxin.GetLiver(moyo), Is.EqualTo(WolfmedLiverState.None), "A Moyo without its vent still has a clearing organ.");
                Assert.That(toxin.GetClearanceRate(moyo), Is.EqualTo(0f), "A Moyo without its vent still clears toxin.");
                Assert.That(report!.ClearanceSlot, Is.EqualTo("vent"), "The report does not name the vent slot as the clearing organ's.");
                Assert.That(WolfmedVitalsText.VitalsLine(report), Does.Contain("No filtration organ").And.Not.Contain("No liver"),
                    "The analyzer should say what a Moyo is missing in Moyo words.");
            });
        });
    }

    [Test]
    public async Task PurgeVentsTheLoadOntoNeighboursTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var damageable = server.System<WolfmedDamageableSystem>();
        var radiation = server.System<WolfmedRadiationSystem>();

        EntityUid moyo = default, human = default;
        await server.WaitPost(() =>
        {
            moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords);
            human = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(1f, 0f)));
        });
        await Pair.RunTicksSync(5);
        await server.WaitAssertion(() => damageable.ChangeDamage(moyo, Radiation(100f), ignoreResistances: true));

        // The purge system gates the action once a second.
        await Pair.RunSeconds(2);
        await server.WaitAssertion(() =>
        {
            var purge = SEntMan.GetComponent<WGMoyoPurgeComponent>(moyo);
            Assert.That(purge.ActionEntity, Is.Not.Null, "The vent granted no purge action.");
            Assert.That(SEntMan.GetComponent<InstantActionComponent>(purge.ActionEntity!.Value).Enabled,
                "The purge stayed disabled at 100 radiation.");

            var ev = new WGMoyoPurgeActionEvent { Performer = moyo };
            SEntMan.EventBus.RaiseLocalEvent(moyo, ev);
            Assert.Multiple(() =>
            {
                Assert.That(ev.Handled, "The purge did not go ahead.");
                Assert.That(radiation.GetRadiation(moyo), Is.LessThan(1f), "The purge left radiation in the Moyo.");
                Assert.That(SEntMan.HasComponent<RadiationReceiverComponent>(moyo), Is.False,
                    "The Moyo kept its radiation receiver through its own burst.");
            });
        });

        await Pair.RunSeconds(3);
        await server.WaitAssertion(() =>
        {
            var humanDamage = SEntMan.GetComponent<DamageableComponent>(human).Damage.DamageDict;
            Assert.Multiple(() =>
            {
                Assert.That(humanDamage.GetValueOrDefault("Radiation"), Is.GreaterThan(FixedPoint2.Zero),
                    "The purge's burst did not reach the human a tile away.");
                Assert.That(radiation.GetRadiation(moyo), Is.LessThan(5f), "The Moyo breathed its own burst back in.");
            });
        });

        await Pair.RunSeconds(3);
        await server.WaitAssertion(() =>
            Assert.That(SEntMan.HasComponent<RadiationReceiverComponent>(moyo),
                "The Moyo did not get its radiation receiver back after the burst."));
    }

    [Test]
    public async Task ToxicComaPurgesByReflexTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var actions = server.System<SharedActionsSystem>();
        var damageable = server.System<WolfmedDamageableSystem>();
        var toxin = server.System<WolfmedToxinSystem>();

        EntityUid moyo = default;
        await server.WaitPost(() => moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords));
        await Pair.RunTicksSync(5);

        // Downed but awake: the action is theirs to use, and nothing fires on its own.
        await server.WaitAssertion(() => damageable.ChangeDamage(moyo, Poison(100f), ignoreResistances: true));
        await Pair.RunSeconds(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(toxin.InComa(moyo), Is.False, "100 Poison counted as a toxic coma.");
            Assert.That(toxin.GetLoad(moyo), Is.GreaterThan(90f),
                $"The Moyo carries {toxin.GetLoad(moyo)} Poison three seconds after taking 100 while awake; only the vent's slow clearance should have touched it.");

            // Past the coma line (120): the body cannot use the action, so the vent has to go on its own.
            damageable.ChangeDamage(moyo, Poison(60f), ignoreResistances: true);
            Assert.That(toxin.InComa(moyo), "160 Poison did not put the Moyo in a toxic coma.");
        });

        await Pair.RunSeconds(3);
        await server.WaitAssertion(() =>
        {
            var purge = SEntMan.GetComponent<WGMoyoPurgeComponent>(moyo);
            Assert.That(actions.TryGetActionData(purge.ActionEntity, out var action), "The vent granted no purge action.");
            Assert.Multiple(() =>
            {
                Assert.That(toxin.GetLoad(moyo), Is.LessThan(100f),
                    $"The Moyo still carries {toxin.GetLoad(moyo)} Poison three seconds into a toxic coma; the reflex should have vented half.");
                Assert.That(action!.Cooldown, Is.Not.Null, "The reflex purge started no cooldown.");
            });
        });
    }

    [Test]
    public async Task VentShedsHeatIntoTheAirTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var atmosphere = server.System<AtmosphereSystem>();
        var bodyTemperature = server.System<WolfmedBodyTemperatureSystem>();
        var mapSystem = server.System<SharedMapSystem>();
        var temperature = server.System<TemperatureSystem>();

        // The test map's one tile carries the one air mixture of its own; the map's air around it is immutable and the
        // exhaust would have nothing to warm there. A ring of walls seals the tile. Two Moyo stand on it, one with its
        // vent switched off as a control: same air, same ordinary exchange with it (which warms nothing) and same
        // Wolfmed core recovery, so whatever the two differ by is the exhaust.
        var centre = map.Tile.GridIndices;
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
        });
        await Pair.RunSeconds(2);

        await server.WaitAssertion(() =>
        {
            var air = atmosphere.GetTileMixture(map.Grid.Owner, map.MapUid, centre, true);
            Assert.That(air, Is.Not.Null, "The sealed tile has no air mixture.");
            Assert.That(air!.Immutable, Is.False, "The sealed tile reads the map's immutable air.");
            // Several tiles' worth of air, so eight seconds of exhaust warm it by ten kelvin or so, never up to the skin.
            for (var i = 0; i < 4; i++)
                atmosphere.Merge(air, WolfmedScenario.Air());
            Assert.That(air.TotalMoles, Is.GreaterThan(400f), "The sealed tile did not take the air.");
        });

        EntityUid moyo = default, control = default;
        await server.WaitPost(() =>
        {
            moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords);
            control = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords);
        });
        await Pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            var vents = SEntMan.EntityQueryEnumerator<WGMoyoVentComponent, OrganComponent>();
            var found = false;
            while (vents.MoveNext(out _, out var vent, out var organ))
            {
                if (organ.Body != control)
                    continue;

                vent.ExhaustAbove = 1000f;
                found = true;
            }

            Assert.That(found, "The control Moyo has no vent to switch off.");

            // Both fresh out of a hardsuit: skin and core at 53 C.
            foreach (var body in new[] { moyo, control })
            {
                temperature.ForceChangeTemperature(body, 326f);
                bodyTemperature.SetCore(body, 326f);
            }
        });

        await Pair.RunSeconds(8);
        await server.WaitAssertion(() =>
        {
            var core = bodyTemperature.GetCore(moyo);
            var controlCore = bodyTemperature.GetCore(control);
            Assert.That(controlCore, Is.Not.Null, "The control Moyo has no core temperature.");
            var air = atmosphere.GetTileMixture(map.Grid.Owner, map.MapUid, centre);
            Assert.Multiple(() =>
            {
                Assert.That(air?.Temperature, Is.GreaterThan(Atmospherics.T20C + 4f),
                    $"The tile's air is at {air?.Temperature} K after eight seconds; the exhaust should have warmed it by ten or so.");
                Assert.That(core, Is.LessThan(controlCore!.Value - 3f),
                    $"The vented core is at {core} K against the control's {controlCore} K; the exhaust should pull it toward the skin over about ten seconds.");
            });
        });
    }

    [Test]
    public async Task HeatStrokeCooksTheDeepCoreNotOxygenTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var bodyTemperature = server.System<WolfmedBodyTemperatureSystem>();
        var life = server.System<WolfmedLifeSystem>();

        EntityUid moyo = default, human = default;
        await server.WaitPost(() =>
        {
            moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords);
            human = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
        });
        await Pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            var deepCore = life.GetBrainOrgan(moyo);
            var brain = life.GetBrainOrgan(human);
            Assert.That(deepCore, Is.Not.Null, "The Moyo has no deep-core.");
            Assert.That(brain, Is.Not.Null, "The human has no brain.");
            var coreBefore = deepCore!.Value.Comp.Health;
            var brainBefore = brain!.Value.Comp.Health;

            // Both cores past their heat lines (315 K and 360 K), then a minute of heat stroke in one step, so nothing
            // cools off in between.
            bodyTemperature.SetCore(moyo, 320f);
            bodyTemperature.SetCore(human, 365f);
            Assert.That(bodyTemperature.InHeatStroke(moyo), "320 K is not heat stroke for a Moyo.");
            Assert.That(bodyTemperature.InHeatStroke(human), "365 K is not heat stroke for a human.");
            life.Tick(moyo, 60f);
            life.Tick(human, 60f);

            Assert.Multiple(() =>
            {
                Assert.That(life.GetOxygenation(moyo), Is.EqualTo(1f).Within(0.01f),
                    "Heat stroke drained the Moyo's oxygenation; a Moyo does not breathe.");
                Assert.That((coreBefore - deepCore.Value.Comp.Health).Float(), Is.EqualTo(3f).Within(0.1f),
                    $"A minute of heat stroke cost the deep-core {coreBefore - deepCore.Value.Comp.Health} health; it should cook at 0.05 a second.");
                Assert.That(life.GetOxygenation(human), Is.EqualTo(0.8f).Within(0.02f),
                    "Heat stroke stopped draining a human's oxygenation.");
                Assert.That(brain.Value.Comp.Health, Is.EqualTo(brainBefore), "Heat stroke cooked a human's brain outright.");
            });
        });
    }
}
