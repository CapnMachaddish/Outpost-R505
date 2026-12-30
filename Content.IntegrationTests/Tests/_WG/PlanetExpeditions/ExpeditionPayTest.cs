#nullable enable
using System.Linq;
using Content.Server.Storage.Components;
using Content.Shared._WG.Contracts;
using Content.Shared.Cargo.Components;
using Content.Shared.Random;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.PlanetExpeditions;

/// <summary>Expedition briefcases hold what their name and price say, more on each difficulty, and the easiest expedition offered beats a road survey.</summary>
[TestFixture]
public sealed class ExpeditionPayTest
{
    [Test]
    public async Task ExpeditionsPayMoreThanRoadSurveys()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var protos = server.ProtoMan;
        var factory = server.EntMan.ComponentFactory;

        await server.WaitAssertion(() =>
        {
            var pay = new int[5];
            for (var tier = 1; tier <= pay.Length; tier++)
            {
                var id = protos.Index<WeightedRandomEntityPrototype>($"ExpeditionRewardT{tier}").Weights.Keys.Single();
                var briefcase = protos.Index<EntityPrototype>(id);
                Assert.That(briefcase.TryComp<SpawnItemsOnUseComponent>(out var contents, factory), Is.True);
                var cash = 0;
                foreach (var entry in contents!.Items)
                {
                    Assert.That(protos.Index<EntityPrototype>(entry.PrototypeId!.Value).TryComp<StackComponent>(out var stack, factory), Is.True);
                    cash += stack!.Count * entry.Amount;
                }

                Assert.That(briefcase.TryComp<StaticPriceComponent>(out var price, factory), Is.True);
                Assert.That(price!.Price, Is.EqualTo((double) cash), $"{id} is priced at something other than what it holds.");
                Assert.That(briefcase.Name, Does.Contain(FormattableString.Invariant($"({cash:N0})")), $"{id} is named for another sum.");
                pay[tier - 1] = cash;
            }

            Assert.That(pay, Is.Ordered.Ascending);

            // Moderate, tier 3, is the easiest the console offers.
            var survey = protos.Index<WGContractPrototype>("WGContractColonialRoadSurvey");
            var sweep = (WGContractSweep) survey.Objective;
            Assert.That(pay[2], Is.GreaterThan(survey.Reward.Y + sweep.Points.Y * sweep.PerPoint), "A road survey pays more than an expedition.");
        });

        await pair.CleanReturnAsync();
    }
}
