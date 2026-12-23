using System.Linq;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.RaceHuman.Greetings;
using Content.Shared._WG.RaceHuman.Greetings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._WG.RaceHuman;

/// <summary>Every playable race has a custom with all its lines, and the same two people greet once in a while.</summary>
[TestFixture]
[TestOf(typeof(WGGreetingSystem))]
public sealed class GreetingTest
{
    [Test]
    public async Task EveryRaceHasOne()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var loc = server.ResolveDependency<ILocalizationManager>();
            var greetings = server.ProtoMan.EnumeratePrototypes<WGGreetingPrototype>().ToArray();
            Assert.Multiple(() =>
            {
                foreach (var species in server.ProtoMan.EnumeratePrototypes<SpeciesPrototype>().Where(species => species.RoundStart))
                {
                    Assert.That(greetings.Count(greeting => greeting.Species?.Id == species.ID), Is.EqualTo(1), $"{species.ID} needs one greeting");
                }

                foreach (var greeting in greetings)
                {
                    foreach (var line in new[] { "", "-self", "-target", "-others" })
                    {
                        Assert.That(loc.HasString($"{greeting.Name}{line}"), Is.True, $"{greeting.ID} has no {line} line");
                    }
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GreetAndReturn()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var greetings = entMan.System<WGGreetingSystem>();
            var ask = entMan.System<WGPlayerAskSystem>();
            var human = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var tajaran = entMan.SpawnAttachedTo("MobTajaran", map.GridCoords);
            var moth = entMan.SpawnAttachedTo("MobMoth", map.GridCoords);

            Assert.That(greetings.GetGreeting(tajaran).ID, Is.EqualTo("WGGreetingTajaran"));
            Assert.That(greetings.TryGreet(moth, tajaran, "WGGreetingTajaran"), Is.False, "a moth used someone else's custom");
            Assert.That(greetings.TryGreet(moth, tajaran, "WGGreetingMoth"), Is.True);
            Assert.That(greetings.TryGreet(human, tajaran, "WGGreetingTajaran"), Is.True, "a human can't use another custom");
            Assert.That(greetings.TryGreet(human, tajaran, "WGGreetingHuman"), Is.False, "greeted twice in a row");
            Assert.That(greetings.TryGreet(tajaran, human, "WGGreetingTajaran"), Is.False, "greeted the greeter instead of returning it");
            Assert.That(ask.TryAccept(tajaran, "WGGreetingReturn"), Is.True, "nothing to return");
            Assert.That(ask.TryAccept(tajaran, "WGGreetingReturn"), Is.True, "the second greeter wiped the first one's");
            Assert.That(ask.TryAccept(tajaran, "WGGreetingReturn"), Is.False, "returned more than was given");

            var inventory = entMan.System<InventorySystem>();
            var hidden = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            Assert.That(greetings.GetGreeting(hidden).ID, Is.EqualTo("WGGreetingHuman"));
            Assert.That(inventory.TryEquip(hidden, entMan.SpawnAttachedTo("ClothingBalaclavaSkiMaskBlack", map.GridCoords), "balaclava", silent: true, force: true));
            Assert.That(inventory.TryEquip(hidden, entMan.SpawnAttachedTo("ClothingEyesGlassesSunglasses", map.GridCoords), "eyes", silent: true, force: true));
            Assert.That(greetings.GetGreeting(hidden).ID, Is.EqualTo("WGGreetingWave"), "a greeting gives away a hidden race");
        });

        await pair.CleanReturnAsync();
    }
}
