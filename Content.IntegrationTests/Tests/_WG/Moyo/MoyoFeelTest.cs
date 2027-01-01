#nullable enable
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Moyo;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Temperature.Components;
using Content.Server.Temperature.Systems;
using Content.Shared.Inventory;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._WG.Moyo;

/// <summary>
/// A Moyo feels its own body: the times it is told are the ones the body keeps, in what it wears and where it stands,
/// and it hears about a suit that will cook it once each time one goes on.
/// </summary>
[TestFixture]
[TestOf(typeof(WGMoyoFeelSystem))]
public sealed class MoyoFeelTest : WolfmedGameTest
{
    private const string Hardsuit = "ClothingOuterHardsuitBasic";
    private const string HardsuitHelmet = "ClothingHeadHelmetHardsuitBasic";
    private const string AbyssSuit = "WGClothingOuterHardsuitAbyss";
    private const string AbyssHelmet = "WGClothingHeadHelmetHardsuitAbyss";

    /// <summary>The time to burning in a basic hardsuit is right to half a minute.</summary>
    [Test]
    public async Task HardsuitBurnsWhenTheBodySaysTest()
    {
        var (moyo, _, _) = await Dress(Hardsuit, HardsuitHelmet);
        var feel = Server.System<WGMoyoFeelSystem>();
        await Pair.RunSeconds(2);

        var told = 0f;
        await Server.WaitAssertion(() =>
        {
            Assert.That(feel.Forecast(moyo) is not null, "The body reads no heat.");
            var seconds = feel.Forecast(moyo)!.Value.SecondsToBurn(WGMoyoFeelSystem.Horizon);
            Assert.That(seconds, Is.Not.Null, "The body does not see a hardsuit cooking it.");
            told = seconds!.Value;
            Assert.That(told, Is.InRange(60f, 210f), $"A hardsuit is said to burn a Moyo in {told} s; it takes about two minutes.");
        });

        var burned = 0;
        for (var second = 1; second <= 270 && burned == 0; second++)
        {
            await Pair.RunSeconds(1);
            await Server.WaitPost(() =>
            {
                var temperature = SEntMan.GetComponent<TemperatureComponent>(moyo);
                if (temperature.CurrentTemperature >= temperature.HeatDamageThreshold)
                    burned = second;
            });
        }

        Assert.That(burned, Is.EqualTo(told).Within(30f), $"The body said {told} s and burned after {burned} s.");
    }

    /// <summary>The suit is spoken of once while it is on, whatever the helmet does, and again once it is put on anew.</summary>
    [Test]
    public async Task SuitIsSpokenOfOnceEachTimeTest()
    {
        var (moyo, suit, helmet) = await Dress(Hardsuit, HardsuitHelmet);
        var inventory = Server.System<InventorySystem>();
        await Pair.RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Warnings(moyo), Is.EqualTo(1), "The hardsuit was not spoken of once.");
            Assert.That(inventory.TryUnequip(moyo, "head", force: true), "The helmet would not come off.");
            Assert.That(inventory.TryEquip(moyo, helmet, "head", force: true), "The helmet would not go back on.");
        });

        await Pair.RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Warnings(moyo), Is.EqualTo(1), "The helmet brought the same suit up again.");
            Assert.That(inventory.TryUnequip(moyo, "outerClothing", force: true), "The suit would not come off.");
            Assert.That(inventory.TryEquip(moyo, suit, "outerClothing", force: true), "The suit would not go back on.");
        });

        await Pair.RunSeconds(1);
        await Server.WaitAssertion(() => Assert.That(Warnings(moyo), Is.EqualTo(2), "The suit put on again was not spoken of."));
    }

    /// <summary>Stilled antennae say nothing of the suit, and nothing later either.</summary>
    [Test]
    public async Task StilledAntennaeSayNothingOfTheSuitTest()
    {
        var (moyo, suit, helmet) = await Dress(Hardsuit, HardsuitHelmet, stilled: true);
        var inventory = Server.System<InventorySystem>();
        var senses = Server.System<WGMoyoSensesSystem>();
        await Pair.RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Warnings(moyo), Is.Zero, "Stilled antennae spoke of the suit.");

            // Loosed again, the body judges the same suit once more as the helmet goes back on.
            senses.SetReporting((moyo, SEntMan.GetComponent<WGMoyoSensesComponent>(moyo)), true);
            Assert.That(inventory.TryUnequip(moyo, "head", force: true), "The helmet would not come off.");
            Assert.That(inventory.TryEquip(moyo, helmet, "head", force: true), "The helmet would not go back on.");
        });

        await Pair.RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            var feel = SEntMan.GetComponent<WGMoyoFeelComponent>(moyo);
            Assert.That(feel.JudgeAt, Is.Null, "The body has not judged the helmet.");
            Assert.That(feel.Warnings, Is.Zero, "The body brought up a suit it had kept quiet about.");
            Assert.That(inventory.TryUnequip(moyo, "outerClothing", force: true), "The suit would not come off.");
            Assert.That(inventory.TryEquip(moyo, suit, "outerClothing", force: true), "The suit would not go back on.");
        });

        await Pair.RunSeconds(1);
        await Server.WaitAssertion(() => Assert.That(Warnings(moyo), Is.EqualTo(1), "Loosed antennae did not speak of the suit put on anew."));
    }

    /// <summary>A suit put on by a Moyo that is burning already is said to be cooking it now, with no time.</summary>
    [Test]
    public async Task SuitOnABurningMoyoHasNoTimeTest()
    {
        var (moyo, suit, _) = await Dress(Hardsuit, HardsuitHelmet);
        var loc = Server.ResolveDependency<ILocalizationManager>();
        await Server.WaitPost(() =>
        {
            var limit = SEntMan.GetComponent<TemperatureComponent>(moyo).HeatDamageThreshold;
            Server.System<TemperatureSystem>().ForceChangeTemperature(moyo, limit + 20f);
        });

        await Pair.RunSeconds(1);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<WGMoyoFeelComponent>(moyo).LastWarning,
                Is.EqualTo(loc.GetString("wg-moyo-feel-suit-burning", ("suit", suit)))));
    }

    [Test]
    public async Task AbyssalHardsuitIsNeverSpokenOfTest()
    {
        var (moyo, _, _) = await Dress(AbyssSuit, AbyssHelmet);
        var feel = Server.System<WGMoyoFeelSystem>();
        await Pair.RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(Warnings(moyo), Is.Zero, "The abyssal hardsuit was spoken of.");
                Assert.That(feel.Forecast(moyo)?.SecondsToBurn(WGMoyoFeelSystem.Horizon), Is.Null, "The body expects to burn in its own hardsuit.");
            });
        });
    }

    /// <summary>In the void the water lasts as long as the body says.</summary>
    [Test]
    public async Task WaterLastsAsLongAsTheBodySaysTest()
    {
        await Server.WaitIdleAsync();
        var map = await CreateVacuumTestMap();
        var feel = Server.System<WGMoyoFeelSystem>();
        EntityUid moyo = default;
        await Server.WaitPost(() => moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords));
        await Pair.RunSeconds(2);

        var told = 0f;
        await Server.WaitAssertion(() =>
        {
            var thirst = SEntMan.GetComponent<ThirstComponent>(moyo);
            var parched = thirst.ThirstThresholds[ThirstThreshold.Parched];
            Server.System<ThirstSystem>().SetThirst(moyo, thirst, parched + 20f);
            told = feel.GetWaterSeconds(moyo, thirst);
            Assert.That(told, Is.InRange(15f, 21f), $"Twenty points of water are said to last {told} s in the void at about one a second.");
        });

        await Pair.RunSeconds(told - 4f);
        await Server.WaitAssertion(() => Assert.That(IsParched(moyo), Is.False, "The water ran out early."));
        await Pair.RunSeconds(8f);
        await Server.WaitAssertion(() => Assert.That(IsParched(moyo), "The water lasted longer than the body said."));
    }

    [Test]
    public async Task ReadingIsInWordsTest()
    {
        await Server.WaitIdleAsync();
        var map = await CreateTestMap();
        var feel = Server.System<WGMoyoFeelSystem>();
        var loc = Server.ResolveDependency<ILocalizationManager>();
        EntityUid moyo = default;
        await Server.WaitPost(() => moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords));
        await Pair.RunSeconds(2);

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(feel.GetTime(3f), Is.EqualTo(loc.GetString("wg-moyo-feel-time-half")));
                Assert.That(feel.GetTime(50f), Is.EqualTo(loc.GetString("wg-moyo-feel-time", ("minutes", 1))));
                Assert.That(feel.GetTime(100f), Is.EqualTo(loc.GetString("wg-moyo-feel-time-and-half", ("minutes", 1))));
                Assert.That(feel.GetTime(130f), Is.EqualTo(loc.GetString("wg-moyo-feel-time", ("minutes", 2))));
                Assert.That(feel.Describe(moyo).Split('\n'), Has.Length.EqualTo(3), "The body should speak of water, heat and deep-blue.");
                Assert.That(feel.Describe(moyo), Does.Not.Contain("wg-moyo"), "A line of the reading has no string.");
            });
        });
    }

    private int Warnings(EntityUid moyo) => SEntMan.GetComponent<WGMoyoFeelComponent>(moyo).Warnings;

    private bool IsParched(EntityUid moyo)
    {
        var thirst = SEntMan.GetComponent<ThirstComponent>(moyo);
        return thirst.CurrentThirst <= thirst.ThirstThresholds[ThirstThreshold.Parched];
    }

    private async Task<(EntityUid Moyo, EntityUid Suit, EntityUid Helmet)> Dress(string suitId, string helmetId, bool stilled = false)
    {
        await Server.WaitIdleAsync();
        var map = await CreateTestMap();
        var inventory = Server.System<InventorySystem>();
        var senses = Server.System<WGMoyoSensesSystem>();
        EntityUid moyo = default, suit = default, helmet = default;
        await Server.WaitPost(() =>
        {
            moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords);
            suit = SEntMan.SpawnAttachedTo(suitId, map.GridCoords);
            helmet = SEntMan.SpawnAttachedTo(helmetId, map.GridCoords);
        });
        await Pair.RunSeconds(1.5f);
        // A body's core is first read from its skin, up to two seconds after it spawns. Heated before that, it starts
        // in heat stroke and is out cold.
        var temperature = Server.System<WolfmedBodyTemperatureSystem>();
        await PoolManager.WaitUntil(Server, () => temperature.GetCore(moyo) != null, 60);
        await Server.WaitAssertion(() =>
        {
            if (stilled)
                senses.SetReporting((moyo, SEntMan.GetComponent<WGMoyoSensesComponent>(moyo)), false);
            Assert.That(inventory.TryEquip(moyo, suit, "outerClothing", force: true), "Could not put the suit on.");
            Assert.That(inventory.TryEquip(moyo, helmet, "head", force: true), "Could not put the helmet on.");
        });
        return (moyo, suit, helmet);
    }
}