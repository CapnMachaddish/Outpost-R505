#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.BloodChemistry;
using Content.Shared._WG.BloodChemistry;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.BloodChemistry;

/// <summary>
/// The blood meal set is consistent: no reagent belongs to two meals, every chemistry's blood and the bloods no
/// chemistry names belong to one, and the two meals found by ID exist.
/// </summary>
[TestFixture]
public sealed class BloodMealPrototypeTest
{
    /// <summary>Bloods no chemistry names that still need a meal.</summary>
    private static readonly string[] Unnamed = { "ZombieBlood", "WGWolfmedHydraulicFluid", "WGUniversalGlobin" };

    [Test]
    public async Task EveryBloodHasOneMealTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ProtoMan;

        await server.WaitAssertion(() =>
        {
            var meals = new Dictionary<string, string>();
            Assert.Multiple(() =>
            {
                foreach (var meal in proto.EnumeratePrototypes<WGBloodMealPrototype>())
                {
                    foreach (var reagent in meal.Reagents)
                    {
                        Assert.That(meals.TryAdd(reagent.Id, meal.ID), Is.True,
                            $"{meal.ID}: reagent {reagent.Id} is already the meal of {meals.GetValueOrDefault(reagent.Id)}.");
                    }
                }

                var bloods = proto.EnumeratePrototypes<WGBloodChemistryPrototype>()
                    .SelectMany(c => c.OtherReagents.Prepend(c.Reagent).Select(r => (Chemistry: c.ID, Reagent: r.Id)))
                    .Concat(Unnamed.Select(r => (Chemistry: "none", Reagent: r)));
                foreach (var (chemistry, reagent) in bloods)
                {
                    Assert.That(meals.ContainsKey(reagent), Is.True,
                        $"No wgBloodMeal covers {reagent} (chemistry {chemistry}).");
                }

                Assert.That(proto.HasIndex(WGBloodMealSystem.AnimalMeal), Is.True, "The animal meal is missing.");
                Assert.That(proto.HasIndex(WGBloodMealSystem.UnknownMeal), Is.True, "The unknown meal is missing.");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SpecialMealsListNoReagentTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ProtoMan;

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(proto.Index(WGBloodMealSystem.AnimalMeal).Reagents, Is.Empty,
                    "The animal meal is found by ID and must not claim a reagent.");
                Assert.That(proto.Index(WGBloodMealSystem.UnknownMeal).Reagents, Is.Empty,
                    "The unknown meal is found by ID and must not claim a reagent.");
            });
        });

        await pair.CleanReturnAsync();
    }
}
