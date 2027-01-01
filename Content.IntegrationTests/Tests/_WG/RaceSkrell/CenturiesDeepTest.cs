#nullable enable
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server._WG.RaceSkrell.Depth;
using Content.Server._WG.RaceSkrell.Mind;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._WG.RaceSkrell;

/// <summary>Every third insight deepens one power of one Skrell, twice each at most.</summary>
[TestFixture]
[TestOf(typeof(WGSkrellDepthSystem))]
public sealed class CenturiesDeepTest
{
    [Test]
    public async Task EveryThirdInsightDeepensAPower()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);

        await server.WaitAssertion(() =>
        {
            var depths = entMan.System<WGSkrellDepthSystem>();
            var minds = entMan.System<WGSkrellMindSystem>();
            var skrell = SkrellTestKit.PlaceSafe(entMan, map, SkrellTestKit.Skrell, 1, 1);
            var other = SkrellTestKit.PlaceSafe(entMan, map, SkrellTestKit.Skrell, 3, 1);
            var depth = entMan.GetComponent<WGSkrellDepthComponent>(skrell);

            Assert.That(depths.TryDeepen(skrell, "StillPoint-Reach"), Is.False, "a power deepens for nothing");
            depths.Gain(skrell, WGSkrellInsight.Circle);
            depths.Gain(skrell, WGSkrellInsight.Circle);
            depths.Gain(skrell, WGSkrellInsight.Study);
            Assert.That(depth.Insights, Has.Count.EqualTo(2), "one kind counts twice");
            Assert.That(depths.GetOpen(depth), Is.Zero);

            depths.Gain(skrell, WGSkrellInsight.Coda);
            Assert.That(depths.GetOpen(depth), Is.EqualTo(1));
            Assert.That(depths.TryDeepen(skrell, "SecondSkin-Reach"), Is.False, "Second Skin gets more than a shorter wait");
            Assert.That(depths.TryDeepen(skrell, "QuietCircle-People"), Is.True);
            Assert.That(minds.GetNumbers(skrell, WGSkrellPower.QuietCircle)!.People, Is.EqualTo(4));
            Assert.That(minds.GetNumbers(other, WGSkrellPower.QuietCircle)!.People, Is.EqualTo(3), "it deepened another Skrell's power too");
            Assert.That(depths.TryDeepen(skrell, "QuietCircle-People"), Is.False, "one insight too few");

            foreach (var insight in Enum.GetValues<WGSkrellInsight>())
            {
                depths.Gain(skrell, insight);
            }

            Assert.That(depths.GetOpen(depth), Is.EqualTo(3), "a round gives more or less than four");
            Assert.That(depths.TryDeepen(skrell, "HearRelic-Water"), Is.True);
            Assert.That(minds.GetNumbers(skrell, WGSkrellPower.AnswerRelic)!.Water, Is.EqualTo(112.5f).Within(0.01f));
            Assert.That(depths.TryDeepen(skrell, "HearRelic-Water"), Is.True);
            Assert.That(depths.TryDeepen(skrell, "HearRelic-Water"), Is.False, "a power deepens a third time");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EverythingItSaysHasWords()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);

        await server.WaitAssertion(() =>
        {
            var depths = entMan.System<WGSkrellDepthSystem>();
            var skrell = SkrellTestKit.PlaceSafe(entMan, map, SkrellTestKit.Skrell, 1, 1);
            foreach (var insight in Enum.GetValues<WGSkrellInsight>())
            {
                depths.Gain(skrell, insight);
            }

            var state = depths.GetState(skrell);
            Assert.That(state.Insights, Has.Count.EqualTo(Enum.GetValues<WGSkrellInsight>().Length));
            Assert.That(state.Insights.Concat(state.Offers.Select(offer => offer.Text)).Any(text => text.Contains("wg-")), Is.False, "a string is missing");
        });
        await pair.CleanReturnAsync();
    }
}
