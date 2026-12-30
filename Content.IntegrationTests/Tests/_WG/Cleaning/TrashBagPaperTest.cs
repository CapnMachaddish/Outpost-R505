#nullable enable
using System.Collections.Generic;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server.Hands.Systems;
using Content.Shared._WG.Cleaning;
using Content.Shared.Interaction;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Storage;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Cleaning;

/// <summary>Trash bags take flat paper by hand, and leave it when they pick things up themselves (report 2816).</summary>
[TestFixture]
[TestOf(typeof(WGHandInsertComponent))]
public sealed class TrashBagPaperTest
{
    private static bool Holds(IEntityManager em, EntityUid bag, EntityUid item)
    {
        return em.GetComponent<StorageComponent>(bag).Container.Contains(item);
    }

    private static async Task WaitUntilHeld(TestPair pair, EntityUid bag, EntityUid item, string message)
    {
        // The longest wait is one 0.5 s quick insert or magnet cooldown and a short do-after.
        for (var tick = 0; tick < 600 && !Holds(pair.Server.EntMan, bag, item); tick++)
            await pair.RunTicksSync(1);
        Assert.That(Holds(pair.Server.EntMan, bag, item), message);
    }

    [TestCase("TrashBag")]
    [TestCase("TrashBagBlue")]
    [TestCase("BagOfSummoningGarbage")]
    public async Task PaperGoesInByHand(string bagProto)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await WolfmedGameTest.CreateTestMap(pair);

        await server.WaitAssertion(() =>
        {
            var hands = server.System<HandsSystem>();
            var interaction = server.System<SharedInteractionSystem>();
            var user = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            var bag = em.SpawnAttachedTo(bagProto, map.GridCoords);

            var held = em.SpawnAttachedTo("Paper", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(user, held), "The paper wasn't picked up.");
            interaction.InteractUsing(user, held, bag, map.GridCoords);
            Assert.That(Holds(em, bag, held), $"{bagProto} refused paper from a hand.");

            // Cash shares the paper tag.
            var cash = em.SpawnAttachedTo("SpaceCash100", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(user, cash), "The cash wasn't picked up.");
            interaction.InteractUsing(user, cash, bag, map.GridCoords);
            Assert.That(Holds(em, bag, cash), Is.False, $"{bagProto} took cash.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ASweepLeavesPaperAndAClickOnItTakesIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await WolfmedGameTest.CreateTestMap(pair);
        EntityUid user = default, bag = default, paper = default, scrap = default;

        await server.WaitAssertion(() =>
        {
            user = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            bag = em.SpawnAttachedTo("TrashBag", map.GridCoords);
            paper = em.SpawnAttachedTo("Paper", map.GridCoords);
            scrap = em.SpawnAttachedTo("PaperScrap", map.GridCoords);
            Assert.That(server.System<HandsSystem>().TryPickupAnyHand(user, bag), "The bag wasn't picked up.");
        });

        async Task Click(EntityUid? target)
        {
            // The quick insert cooldown runs from the bag's map init and from every click.
            for (var tick = 0; tick < 300; tick++)
            {
                var handled = false;
                await server.WaitPost(() =>
                {
                    var click = new AfterInteractEvent(user, bag, target, map.GridCoords, canReach: true);
                    em.EventBus.RaiseLocalEvent(bag, click);
                    handled = click.Handled;
                });
                if (handled)
                    return;
                await pair.RunTicksSync(1);
            }

            Assert.Fail("The bag never answered the click.");
        }

        await Click(null);
        await WaitUntilHeld(pair, bag, scrap, "The sweep didn't take the crumpled paper.");
        Assert.That(Holds(em, bag, paper), Is.False, "The sweep took a flat sheet of paper.");

        await Click(paper);
        Assert.That(Holds(em, bag, paper), "Clicking the sheet with the bag didn't take it.");

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheMagnetLeavesPaper()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid bag = default, paper = default, scrap = default;

        await server.WaitAssertion(() =>
        {
            bag = em.SpawnAttachedTo("TrashBag", map.GridCoords);
            paper = em.SpawnAttachedTo("Paper", map.GridCoords);
            scrap = em.SpawnAttachedTo("PaperScrap", map.GridCoords);
            Assert.That(server.System<ItemToggleSystem>().TryActivate(bag), "The magnet didn't turn on.");
        });

        // One scan looks at everything in reach.
        await WaitUntilHeld(pair, bag, scrap, "The magnet didn't take the crumpled paper.");
        Assert.That(Holds(em, bag, paper), Is.False, "The magnet took a flat sheet of paper.");

        await pair.CleanReturnAsync();
    }
}