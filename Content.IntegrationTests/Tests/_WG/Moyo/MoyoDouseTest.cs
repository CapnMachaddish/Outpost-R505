#nullable enable
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Liquids;
using Content.Server._WG.Moyo;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Body.Components;
using Content.Server.Fluids.EntitySystems;
using Content.Server.Temperature.Components;
using Content.Server.Temperature.Systems;
using Content.Shared._WG.Liquids;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Gravity;
using Content.Shared.Inventory;
using Content.Shared.Maps;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Moyo;

/// <summary>
/// Water on a Moyo's bare membrane waters it at half a drink's worth up to Okay and cools it to just over normal, and
/// does nothing through a sealed suit, in vacuum or for the dead. Standing in dirty water is no endless drink.
/// </summary>
[TestFixture]
[TestOf(typeof(WGMoyoDouseSystem))]
public sealed class MoyoDouseTest : WolfmedGameTest
{
    /// <summary>What a unit drunk is worth: Water's SatiateThirst at the default metabolism rate.</summary>
    private const float Drunk = 8f;

    [Test]
    public async Task WaterIsHalfADrinkAndStopsAtOkayTest()
    {
        var moyo = await SpawnMoyo();
        await Server.WaitAssertion(() =>
        {
            var thirst = SEntMan.GetComponent<ThirstComponent>(moyo);
            var okay = thirst.ThirstThresholds[ThirstThreshold.Okay];
            SetThirst(moyo, okay - 200f);
            Pour(moyo, 10);
            Assert.That(thirst.CurrentThirst, Is.EqualTo(okay - 200f + 10f * Drunk / 2f).Within(0.01f), "Ten units poured are not worth half of ten drunk.");

            SetThirst(moyo, okay - 5f);
            Pour(moyo, 10);
            Assert.That(thirst.CurrentThirst, Is.EqualTo(okay).Within(0.01f), "The water did not stop at the Okay line.");

            SetThirst(moyo, okay + 50f);
            Pour(moyo, 10);
            Assert.That(thirst.CurrentThirst, Is.EqualTo(okay + 50f).Within(0.01f), "Water changed a Moyo that had drunk its fill.");
        });
    }

    /// <summary>However much is poured in a moment, the membrane takes in what it can hold and no more.</summary>
    [Test]
    public async Task FloodOfWaterIsCappedTest()
    {
        var moyo = await SpawnMoyo();
        await Server.WaitAssertion(() =>
        {
            var thirst = SEntMan.GetComponent<ThirstComponent>(moyo);
            var douse = SEntMan.GetComponent<WGMoyoDouseComponent>(moyo);
            SetThirst(moyo, 100f);
            for (var i = 0; i < 20; i++)
                Pour(moyo, 10);

            Assert.That(thirst.CurrentThirst - 100f, Is.EqualTo(douse.MostUnits * douse.ThirstPerUnit).Within(0.01f),
                "The membrane took in more at once than it holds.");
        });
    }

    [Test]
    public async Task WaterCoolsToJustOverNormalTest()
    {
        var moyo = await SpawnMoyo();
        await Server.WaitAssertion(() =>
        {
            var temperature = SEntMan.GetComponent<TemperatureComponent>(moyo);
            var normal = SEntMan.GetComponent<ThermalRegulatorComponent>(moyo).NormalBodyTemperature;
            var line = normal + SEntMan.GetComponent<WGMoyoDouseComponent>(moyo).CoolAbove;
            var cores = Server.System<WolfmedBodyTemperatureSystem>();
            Server.System<TemperatureSystem>().ForceChangeTemperature(moyo, normal + 10f);
            cores.SetCore(moyo, normal + 10f);

            Pour(moyo, 10);
            Assert.Multiple(() =>
            {
                Assert.That(temperature.CurrentTemperature, Is.InRange(line, normal + 8f), "Ten units took too little or too much heat.");
                Assert.That(cores.GetCore(moyo), Is.LessThan(normal + 9f), "The core did not follow.");
            });

            Pour(moyo, 30);
            Assert.Multiple(() =>
            {
                Assert.That(temperature.CurrentTemperature, Is.EqualTo(line).Within(0.05f), "The water should stop just over normal.");
                Assert.That(cores.GetCore(moyo), Is.GreaterThanOrEqualTo(line - 0.05f), "The water took the core under its line.");
            });
        });
    }

    [Test]
    public async Task SealedSuitKeepsWaterOutTest()
    {
        var moyo = await SpawnMoyo();
        await Server.WaitAssertion(() =>
        {
            var inventory = Server.System<InventorySystem>();
            var at = SEntMan.GetComponent<TransformComponent>(moyo).Coordinates;
            var suit = SEntMan.SpawnAtPosition("ClothingOuterHardsuitBasic", at);
            var helmet = SEntMan.SpawnAtPosition("ClothingHeadHelmetHardsuitBasic", at);
            Assert.That(inventory.TryEquip(moyo, suit, "outerClothing", force: true), "Could not put the suit on.");
            Assert.That(inventory.TryEquip(moyo, helmet, "head", force: true), "Could not put the helmet on.");
            SetThirst(moyo, 200f);
            Pour(moyo, 10);
            Assert.That(SEntMan.GetComponent<ThirstComponent>(moyo).CurrentThirst, Is.EqualTo(200f).Within(0.01f), "Water got through a sealed suit.");

            Assert.That(inventory.TryUnequip(moyo, "head", force: true), "The helmet would not come off.");
            Pour(moyo, 10);
            Assert.That(SEntMan.GetComponent<ThirstComponent>(moyo).CurrentThirst, Is.GreaterThan(200f), "Water did nothing for a bare head.");
        });
    }

    [Test]
    public async Task VacuumBoilsWaterOffTest()
    {
        var moyo = await SpawnMoyo(vacuum: true);
        await Server.WaitAssertion(() =>
        {
            SetThirst(moyo, 200f);
            Pour(moyo, 10);
            Assert.That(SEntMan.GetComponent<ThirstComponent>(moyo).CurrentThirst, Is.EqualTo(200f).Within(0.01f), "Water soaked in in vacuum.");
        });
    }

    [Test]
    public async Task DeadMoyoGainsNothingTest()
    {
        var moyo = await SpawnMoyo();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<WolfmedLifeSystem>().Kill(moyo), "The fixture could not kill the Moyo.");
            SetThirst(moyo, 200f);
            Pour(moyo, 10);
            Assert.That(SEntMan.GetComponent<ThirstComponent>(moyo).CurrentThirst, Is.EqualTo(200f).Within(0.01f), "Water did a dead Moyo good.");
        });
    }

    /// <summary>Smoke and foam are not used up by who they touch, so water in them does nothing.</summary>
    [Test]
    public async Task WaterSmokeIsNoDrinkTest()
    {
        var moyo = await SpawnMoyo();
        await Server.WaitAssertion(() =>
        {
            var smokes = Server.System<SmokeSystem>();
            var smoke = SEntMan.SpawnAtPosition("Smoke", SEntMan.GetComponent<TransformComponent>(moyo).Coordinates);
            smokes.StartSmoke(smoke, new Solution("Water", FixedPoint2.New(50)), 10f, 0);
            SetThirst(moyo, 200f);
            for (var i = 0; i < 10; i++)
                smokes.SmokeReact(moyo, smoke);

            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<ThirstComponent>(moyo).CurrentThirst, Is.EqualTo(200f).Within(0.01f), "Water smoke watered the Moyo.");
                Assert.That(SEntMan.GetComponent<WGMoyoDouseComponent>(moyo).Soaked, Is.Zero, "Water smoke soaked in.");
            });
            SEntMan.DeleteEntity(smoke);
        });
    }

    /// <summary>A dirty pool touches a wader over and over and gives nothing. The smallest puff of a spray bottle still does.</summary>
    [Test]
    public async Task StandingInWaterIsNoDrinkTest()
    {
        await Server.WaitIdleAsync();
        var map = await CreateTestMap();
        var liquid = Server.System<WGLiquidSystem>();
        var maps = Server.System<SharedMapSystem>();
        var tiles = Server.ResolveDependency<ITileDefinitionManager>();
        EntityUid moyo = default;
        await Server.WaitAssertion(() =>
        {
            var gravity = SEntMan.EnsureComponent<GravityComponent>(map.Grid);
            gravity.Enabled = gravity.Inherent = true;
            var cell = map.Tile.GridIndices;
            maps.SetTile(map.Grid, cell, new Tile(((ContentTileDefinition) tiles["WGBasinShallow"]).TileId));
            var tile = maps.GetTileRef(map.Grid, map.Grid.Comp, cell);
            var dirty = new Solution("Water", FixedPoint2.New(900));
            dirty.AddReagent("Blood", FixedPoint2.New(100));
            Assert.That(Server.System<WGBasinSystem>().TryPour(tile, dirty), "The basin took no water.");
            moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", maps.GridTileToLocal(map.Grid, map.Grid.Comp, cell));
            Assert.That(liquid.Contact(moyo).Depth, Is.GreaterThan(0f), "The Moyo is not standing in water.");

            var sea = Server.System<WGSeaSpillSystem>();
            var sample = sea.Sample(moyo, liquid.Contact(moyo));
            Assert.That(sample.Clean, Is.False, "The pool is not dirty, so it touches nobody.");
            Assert.That(sample.Mix?.GetTotalPrototypeQuantity("Water") > FixedPoint2.Zero, "The pool holds no water.");
            SetThirst(moyo, 200f);
            sea.Expose(moyo, liquid.Contact(moyo));
            Assert.That(sea.Sampling, Is.False, "The sample did not end.");
            Assert.That(SEntMan.GetComponent<ThirstComponent>(moyo).CurrentThirst, Is.EqualTo(200f).Within(0.01f), "A sample of the pool watered the Moyo.");

            // The weakest bottle sprays a unit, and mist lands half of it.
            Pour(moyo, 0.5f);
            Assert.That(SEntMan.GetComponent<ThirstComponent>(moyo).CurrentThirst, Is.EqualTo(202f).Within(0.01f), "A puff of spray did nothing for a wading Moyo.");
        });
    }

    private void Pour(EntityUid moyo, float units)
    {
        Server.System<ReactiveSystem>().DoEntityReaction(moyo, new Solution("Water", FixedPoint2.New(units)), ReactionMethod.Touch);
    }

    private void SetThirst(EntityUid moyo, float amount)
    {
        Server.System<ThirstSystem>().SetThirst(moyo, SEntMan.GetComponent<ThirstComponent>(moyo), amount);
    }

    private async Task<EntityUid> SpawnMoyo(bool vacuum = false)
    {
        await Server.WaitIdleAsync();
        var map = vacuum ? await CreateVacuumTestMap() : await CreateTestMap();
        EntityUid moyo = default;
        await Server.WaitPost(() => moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords));
        // The core takes its first reading from the skin at its first tick.
        await Pair.RunSeconds(1.5f);
        return moyo;
    }
}