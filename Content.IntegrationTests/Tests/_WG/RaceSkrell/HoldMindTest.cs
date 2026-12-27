#nullable enable
using Content.Server._WG.RaceSkrell.Circle;
using Content.Server._WG.RaceSkrell.HoldMind;
using Content.Server._WG.RaceSkrell.Mind;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Temperature.Systems;
using Content.Shared._WG.RaceSkrell.HoldMind;
using Content.Shared._WG.Wolfmed.Life;
using Content.Shared.Actions.Events;
using Content.Shared.Damage.Components;
using Content.Shared.Stunnable;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RaceSkrell;

/// <summary>A held brain runs out of air at a fifth of the speed, never on top of CPR, and as before once let go.</summary>
[TestFixture]
[TestOf(typeof(WGSkrellHoldMindSystem))]
public sealed class HoldMindTest
{
    [Test]
    public async Task TheClockRunsAtAFifthAndGoesBack()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);

        await server.WaitAssertion(() =>
        {
            var life = entMan.System<WolfmedLifeSystem>();
            var holds = entMan.System<WGSkrellHoldMindSystem>();
            var skrell = SkrellTestKit.PlaceSafe(entMan, map, SkrellTestKit.Skrell, 1, 1);
            var human = SkrellTestKit.PlaceSafe(entMan, map, "MobHuman", 2, 1);
            var hold = (skrell, entMan.GetComponent<WGSkrellHoldMindComponent>(skrell));
            SkrellTestKit.SetWater(entMan, skrell, 900f);
            Assert.That(holds.TryHold(hold, human), Is.False, "someone on their feet was held");

            Assert.That(life.StartArrest(human, "oxygen", atOnce: true), Is.True);
            var brain = life.GetBrain(human)!.Value;
            var bare = life.DrainRate(human, brain);
            Assert.That(bare, Is.GreaterThan(0f));

            var oxygen = brain.Comp.Oxygenation;
            Assert.That(holds.TryHold(hold, human), Is.True);
            Assert.That(life.DrainRate(human, brain), Is.EqualTo(bare * 0.2f).Within(0.00001f));
            Assert.That(brain.Comp.Oxygenation, Is.EqualTo(oxygen), "the hold itself changed the clock");

            // The patient is out cold and hears the Skrell all the same.
            server.PlayerMan.SetAttachedEntity(pair.Player, human);
            var circles = entMan.System<WGSkrellCircleSystem>();
            Assert.That(circles.CanSpeak(human), Is.True);
            Assert.That(circles.GetListeners(skrell), Does.Contain(pair.Player));
            server.PlayerMan.SetAttachedEntity(pair.Player, null);

            // CPR with breaths slows it to a quarter. The better of the two counts, not both.
            Assert.That(entMan.System<WolfmedRevivalSystem>().StartCpr(human, TimeSpan.FromMinutes(5)), Is.True);
            Assert.That(life.DrainRate(human, brain), Is.EqualTo(bare * 0.2f).Within(0.00001f), "the hold and CPR add up");
            entMan.RemoveComponent<WolfmedCprComponent>(human);

            var shove = new DisarmAttemptEvent(skrell, human);
            entMan.EventBus.RaiseLocalEvent(skrell, shove);
            Assert.That(entMan.HasComponent<WGSkrellHoldingMindComponent>(skrell), Is.False, "a shove didn't end it");
            Assert.That(entMan.HasComponent<WGSkrellHeldMindComponent>(human), Is.False);
            Assert.That(entMan.HasComponent<WGSkrellMindVoiceComponent>(human), Is.False);
            Assert.That(life.DrainRate(human, brain), Is.EqualTo(bare).Within(0.00001f), "the clock stayed slow");
            Assert.That(entMan.System<WGSkrellMindSystem>().CanUse(skrell, WGSkrellPower.HoldTheMind, out _, out _), Is.False, "no rest after it");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ItWinsOverAColdBrainOnlyWhenItIsBetter()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);

        await server.WaitAssertion(() =>
        {
            var life = entMan.System<WolfmedLifeSystem>();
            var temperature = entMan.System<TemperatureSystem>();
            var skrell = SkrellTestKit.PlaceSafe(entMan, map, SkrellTestKit.Skrell, 1, 1);
            var human = SkrellTestKit.PlaceSafe(entMan, map, "MobHuman", 2, 1);
            SkrellTestKit.SetWater(entMan, skrell, 900f);
            Assert.That(life.StartArrest(human, "oxygen", atOnce: true), Is.True);
            var brain = life.GetBrain(human)!.Value;
            var bare = life.DrainRate(human, brain);

            temperature.ForceChangeTemperature(human, 298f);
            entMan.System<WolfmedBodyTemperatureSystem>().SetCore(human, 298f);
            var cool = life.DrainRate(human, brain);
            Assert.That(cool, Is.LessThan(bare), "cold does nothing for the brain");
            Assert.That(entMan.System<WGSkrellHoldMindSystem>()
                .TryHold((skrell, entMan.GetComponent<WGSkrellHoldMindComponent>(skrell)), human), Is.True);
            Assert.That(life.DrainRate(human, brain), Is.EqualTo(Math.Min(cool, bare * 0.2f)).Within(0.00001f), "the hold and the cold add up");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AHandOnTheDeadTellsNothingAtOnce()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);

        EntityUid skrell = default;
        await server.WaitAssertion(() =>
        {
            skrell = SkrellTestKit.PlaceSafe(entMan, map, SkrellTestKit.Skrell, 1, 1);
            var human = SkrellTestKit.PlaceSafe(entMan, map, "MobHuman", 2, 1);
            var far = SkrellTestKit.PlaceSafe(entMan, map, "MobHuman", 6, 1);
            SkrellTestKit.SetWater(entMan, skrell, 600f);
            Assert.That(entMan.System<WolfmedLifeSystem>().Kill(human), Is.True);

            var holds = entMan.System<WGSkrellHoldMindSystem>();
            var hold = (skrell, entMan.GetComponent<WGSkrellHoldMindComponent>(skrell));
            Assert.That(holds.TryHold(hold, far), Is.False);
            Assert.That(holds.TryHold(hold, human), Is.True, "it says at once that they are dead");
            Assert.That(entMan.HasComponent<WGSkrellHeldMindComponent>(human), Is.False);
        });
        await pair.RunSeconds(4f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGSkrellHoldingMindComponent>(skrell), Is.False, "it holds on to the dead");
            Assert.That(entMan.System<WGSkrellMindSystem>().CanUse(skrell, WGSkrellPower.HoldTheMind, out _, out _), Is.True, "it has to rest for nothing");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ItCostsWaterAndADeathTakesTheSkrellDown()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);
        var life = entMan.System<WolfmedLifeSystem>();

        EntityUid skrell = default, human = default;
        await server.WaitAssertion(() =>
        {
            skrell = SkrellTestKit.PlaceSafe(entMan, map, SkrellTestKit.Skrell, 1, 1);
            human = SkrellTestKit.PlaceSafe(entMan, map, "MobHuman", 2, 1);
            SkrellTestKit.SetWater(entMan, skrell, 600f);
            Assert.That(life.StartArrest(human, "oxygen", atOnce: true), Is.True);
            Assert.That(entMan.System<WGSkrellHoldMindSystem>()
                .TryHold((skrell, entMan.GetComponent<WGSkrellHoldMindComponent>(skrell)), human), Is.True);
        });
        await pair.RunSeconds(5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGSkrellHoldingMindComponent>(skrell), Is.True, "it ended by itself");
            Assert.That(SkrellTestKit.Water(entMan, skrell), Is.EqualTo(595f).Within(2f), "not 60 water a minute");

            // The kit's protection would keep the Skrell on its feet.
            entMan.RemoveComponent<GodmodeComponent>(skrell);
            Assert.That(life.Kill(human), Is.True);
            Assert.That(entMan.HasComponent<WGSkrellHoldingMindComponent>(skrell), Is.False);
            Assert.That(entMan.HasComponent<StunnedComponent>(skrell), Is.True, "the death left the Skrell standing");
        });
        await pair.CleanReturnAsync();
    }
}
