#nullable enable
using System.Collections.Generic;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Cooking;
using Content.Server._WG.Farming;
using Content.Server._WG.RaceDwarf;
using Content.Server.Body.Systems;
using Content.Server.Cargo.Systems;
using Content.Shared._WG.Cooking;
using Content.Shared._WG.Farming;
using Content.Shared.Chemistry.Components;
using Content.Shared.Drunk;
using Content.Shared.Interaction;
using Content.Shared.StatusEffect;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using static Content.IntegrationTests.Tests._WG.RaceDwarf.DwarfTestFloor;

namespace Content.IntegrationTests.Tests._WG.RaceDwarf;

/// <summary>Stone ale is a tea's worth of good to a dwarf and grit to anyone else, takes ore and a bottle, and makes no money.</summary>
[TestFixture]
[TestOf(typeof(WGStoneAle))]
public sealed class DwarfStoneAleTest : WolfmedGameTest
{
    private static readonly string[] Metals = { "Iron", "Silver", "Gold" };

    [Test]
    public async Task OnlyADwarfGetsTheGood()
    {
        var map = await CreateTestMap();
        EntityUid dwarf = default, human = default;

        await Server.WaitAssertion(() =>
        {
            Lay(SEntMan, map, -2, 2);
            dwarf = SEntMan.SpawnAtPosition("MobDwarf", At(map, -1));
            human = SEntMan.SpawnAtPosition("MobHuman", At(map, 1));
            Drink(dwarf);
            Drink(human);
        });
        await RunSeconds(5);

        await Server.WaitAssertion(() =>
        {
            var meals = SEntMan.System<WGMealSystem>();
            Assert.That(SEntMan.GetComponent<WGWarmCupComponent>(dwarf).Traits, Is.EqualTo(new[] { WGMealTrait.Numbed }));
            Assert.That(meals.TraitStrength(dwarf, WGMealTrait.Numbed), Is.EqualTo(0.8f).Within(0.001f), "it isn't a tea's strength.");
            Assert.That(SEntMan.HasComponent<WGWellFedComponent>(dwarf), Is.False, "it took the meal's place too.");
            Assert.That(SEntMan.HasComponent<WGWarmCupComponent>(human), Is.False, "a human got something from stone.");
            Assert.That(SEntMan.System<StatusEffectsSystem>().TryGetTime(human, SharedDrunkSystem.DrunkKey, out _), Is.True,
                "a human didn't get drunk.");

            // Drunk for as long as it works.
            Assert.That(SEntMan.System<StatusEffectsSystem>().TryGetTime(dwarf, SharedDrunkSystem.DrunkKey, out var drunk), Is.True);
            var until = SEntMan.GetComponent<WGWarmCupComponent>(dwarf).Until;
            Assert.That(drunk!.Value.Item2.TotalSeconds, Is.GreaterThanOrEqualTo(until.TotalSeconds - 1.5));

            // A cup of tea takes its place.
            var tea = new WGMealBuffEvent(dwarf, new List<WGMealTrait> { WGMealTrait.Steady }, 0.8f, 6f, true);
            SEntMan.EventBus.RaiseEvent(EventSource.Local, ref tea);
            Assert.That(meals.TraitStrength(dwarf, WGMealTrait.Numbed), Is.Zero, "ale and tea added up.");
        });
    }

    [Test]
    public async Task ABottleTakesOreAndGlassAndSellsForLess()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            Lay(SEntMan, map, -2, 2);
            var brewer = SEntMan.SpawnAtPosition("MobHuman", At(map, 0));
            var keg = SEntMan.SpawnAtPosition("WGFarmKeg", At(map, 1));
            var comp = SEntMan.GetComponent<WGProcessorComponent>(keg);

            void Use(string item)
            {
                var used = SEntMan.SpawnAtPosition(item, At(map, 0));
                SEntMan.EventBus.RaiseLocalEvent(keg, new InteractUsingEvent(brewer, used, keg, At(map, 1)));
            }

            Use("SilverOre1");
            Assert.That(comp.Recipe, Is.Null, "it brewed without a bottle.");
            Use("WGGlassBottle");
            Use("SilverOre1");
            Assert.That(comp.Recipe, Is.EqualTo("WGKegStoneAleSilver"));
            Assert.That(comp.Needed, Is.EqualTo(15f * 60f));

            var pricing = SEntMan.System<PricingSystem>();
            foreach (var metal in Metals)
            {
                var recipe = SProtoMan.Index<WGProcessRecipePrototype>("WGKegStoneAle" + metal);
                Assert.That(recipe.Outputs, Has.Count.EqualTo(1));
                Assert.That(recipe.Outputs[0].Count, Is.EqualTo(1));
                var bottle = pricing.GetPrice(SEntMan.SpawnAtPosition(recipe.Outputs[0].Id, At(map, 0)));
                var ore = pricing.GetPrice(SEntMan.SpawnAtPosition(recipe.Inputs[0], At(map, 0)));
                Assert.That(bottle, Is.LessThan(ore), $"{metal} ale sells for more than its ore.");
            }
        });
    }

    private void Drink(EntityUid mob)
    {
        // The stomach passes a drink on to the blood, where its organ metabolises it.
        Assert.That(SEntMan.System<BloodstreamSystem>().TryAddToChemicals(mob, new Solution("WGStoneAleGold", 20)), Is.True);
    }

}
