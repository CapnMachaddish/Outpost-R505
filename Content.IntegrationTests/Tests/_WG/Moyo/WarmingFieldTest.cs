#nullable enable
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Moyo;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Server.Temperature.Components;
using Content.Shared.Atmos;
using Content.Shared.Inventory;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Temperature;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Moyo;

/// <summary>
/// The warming field: a lizard inside one keeps its full speed in room air and in the Cold exped tier's, where one
/// without slows, and a human stays warm in the Tundra tier's; the Frozen tier overwhelms it. It lets a hot body cool, and does not run beside a cooling field.
/// </summary>
[TestFixture]
[TestOf(typeof(WGMoyoCoolingFieldSystem))]
public sealed class WarmingFieldTest : WolfmedGameTest
{
    public const string Field = "WGClothingNeckMoyoWarmingField";
    private const string CoolingField = "WGClothingNeckMoyoCoolingField";
    private const string Lizard = "MobReptilian";

    /// <summary>Station air, and the Cold, Tundra and Frozen exped tiers (Procedural/salvage_mods.yml).</summary>
    private const float Room = 293.15f;
    private const float Cold = 275.15f;
    private const float Tundra = 263.15f;
    private const float Frozen = 123.15f;

    /// <summary>Where the cold starts to slow a lizard (TemperatureSpeed in reptilian.yml).</summary>
    private const float Slowed = 298f;

    [TestCase(Lizard, Room)]
    [TestCase(Lizard, Cold)]
    [TestCase("MobHuman", Tundra)]
    public async Task FieldKeepsABodyWarmTest(string body, float air)
    {
        var (warmed, map) = await Dress(body, air);
        EntityUid without = default;
        await Server.WaitPost(() => without = SEntMan.SpawnAttachedTo(body, map.GridCoords));
        var warm = await Coldest(warmed, 90);
        var bare = Skin(without);
        TestContext.Out.WriteLine($"{body} in {air} K: {bare} K without the field, {warm} K inside it.");
        Assert.Multiple(() =>
        {
            Assert.That(bare, Is.LessThan(Slowed), $"{body} stayed at {bare} K in {air} K air without the field.");
            Assert.That(warm, Is.GreaterThan(Slowed), $"{body} fell to {warm} K in {air} K air inside the field.");
        });
    }

    [Test]
    public async Task FrozenAirOverwhelmsTheFieldTest()
    {
        var coldest = await Coldest((await Dress(Lizard, Frozen)).Body, 60);
        Assert.That(coldest, Is.LessThan(Slowed), $"The field kept a lizard at {coldest} K in {Frozen} K air.");
    }

    /// <summary>A chilled body warms to just under its normal temperature inside the field, and not past it.</summary>
    [Test]
    public async Task FieldWarmsAChilledBodyTest()
    {
        var (lizard, _) = await Dress(Lizard, Room);
        await Server.WaitPost(() => SEntMan.GetComponent<TemperatureComponent>(lizard).CurrentTemperature = 285f);
        await Pair.RunSeconds(60);
        await Server.WaitAssertion(() =>
        {
            var normal = SEntMan.GetComponent<ThermalRegulatorComponent>(lizard).NormalBodyTemperature;
            Assert.That(Skin(lizard), Is.InRange(normal - 5f, normal + 1f), "The field didn't bring the lizard back to normal.");
        });
    }

    /// <summary>The field holds nothing in a body over its normal temperature: it loses heat as fast as without one.</summary>
    [Test]
    public async Task FieldLetsAHotBodyCoolTest()
    {
        var (lizard, _) = await Dress(Lizard, Room);
        await Pair.RunSeconds(2); // the field's first step
        await Server.WaitAssertion(() =>
        {
            var temperature = SEntMan.GetComponent<TemperatureComponent>(lizard);
            var normal = SEntMan.GetComponent<ThermalRegulatorComponent>(lizard).NormalBodyTemperature;
            temperature.CurrentTemperature = normal + 5f;
            Assert.That(Loss(lizard), Is.EqualTo(100f).Within(0.1f), "The field held heat in a hot body.");
            temperature.CurrentTemperature = normal - 5f;
            Assert.That(Loss(lizard), Is.EqualTo(5f).Within(0.1f), "The field let a cold body lose its heat.");
        });
    }

    /// <summary>The forecast counts the field's insulation under normal temperature only.</summary>
    [Test]
    public async Task ForecastLeavesTheFieldOutOverNormalTest()
    {
        var (lizard, _) = await Dress(Lizard, Room);
        await Pair.RunSeconds(2); // the field's first step
        await Server.WaitAssertion(() =>
        {
            var temperature = SEntMan.GetComponent<TemperatureComponent>(lizard);
            temperature.CurrentTemperature = SEntMan.GetComponent<ThermalRegulatorComponent>(lizard).NormalBodyTemperature - 5f;
            var forecast = Server.System<WGMoyoFeelSystem>().Forecast(lizard)!.Value;
            Assert.That(forecast.ShareOutCool, Is.EqualTo(0.05f).Within(0.001f), "The forecast left the field out of a cold body.");
            Assert.That(forecast.ShareOut, Is.EqualTo(1f).Within(0.001f), "The forecast kept the field on a warm body.");
        });
    }

    /// <summary>A body runs a cooling field or a warming one, not both.</summary>
    [Test]
    public async Task FieldsOfBothKindsDoNotRunTogetherTest()
    {
        var (lizard, _) = await Dress(Lizard, Room);
        await Server.WaitAssertion(() =>
        {
            var toggle = Server.System<ItemToggleSystem>();
            var inventory = Server.System<InventorySystem>();
            var cooling = SEntMan.SpawnAttachedTo(CoolingField, SEntMan.GetComponent<TransformComponent>(lizard).Coordinates);
            Assert.That(inventory.TryEquip(lizard, cooling, "neck2", force: true), "Could not put the cooling emitter on.");
            Assert.That(Server.System<WGMoyoCoolingFieldSystem>().IsCooled(lizard), Is.False, "The warming field counts as a cooling one.");
            Assert.That(toggle.TryActivate(cooling, lizard, predicted: false), Is.False, "The cooling field formed in the warming one.");

            Assert.That(inventory.TryGetSlotEntity(lizard, "neck", out var warming));
            Assert.That(toggle.TryDeactivate(warming!.Value, lizard, predicted: false), "The warming field won't stop.");
            Assert.That(toggle.TryActivate(cooling, lizard, predicted: false), "The cooling field won't form once the warming one is off.");
        });
    }

    /// <summary>What is left of 100 J the body would lose, after everything it wears.</summary>
    private float Loss(EntityUid body)
    {
        var ev = new ModifyChangedTemperatureEvent(-100f);
        SEntMan.EventBus.RaiseLocalEvent(body, ev);
        return -ev.TemperatureDelta;
    }

    private float Skin(EntityUid body) => SEntMan.GetComponent<TemperatureComponent>(body).CurrentTemperature;

    /// <summary>A body on a map of this air, with a running warming field on its neck.</summary>
    private async Task<(EntityUid Body, TestMapData Map)> Dress(string body, float kelvin)
    {
        await Server.WaitIdleAsync();
        var map = await CreateTestMap();
        EntityUid mob = default;
        await Server.WaitAssertion(() =>
        {
            var air = new GasMixture(2500f) { Temperature = kelvin };
            air.SetMoles(Gas.Oxygen, 21.8f);
            air.SetMoles(Gas.Nitrogen, 82.1f);
            Server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, air);

            mob = SEntMan.SpawnAttachedTo(body, map.GridCoords);
            var field = SEntMan.SpawnAttachedTo(Field, map.GridCoords);
            Assert.That(Server.System<InventorySystem>().TryEquip(mob, field, "neck", force: true), "Could not put the emitter on.");
            Assert.That(Server.System<ItemToggleSystem>().TryActivate(field, mob, predicted: false), "The field won't form.");
        });
        return (mob, map);
    }

    /// <summary>The coldest the body's skin gets in this many seconds.</summary>
    private async Task<float> Coldest(EntityUid body, int seconds)
    {
        var coldest = float.MaxValue;
        for (var i = 0; i < seconds; i++)
        {
            await Pair.RunSeconds(1);
            await Server.WaitPost(() => coldest = MathF.Min(coldest, Skin(body)));
        }

        return coldest;
    }
}
