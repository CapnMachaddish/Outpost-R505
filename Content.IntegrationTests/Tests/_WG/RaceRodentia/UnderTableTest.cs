#nullable enable
using System.Numerics;
using Content.Shared._DV.Abilities;
using Content.Shared._WG.RaceRodentia.UnderTable;
using Content.Shared.ActionBlocker;
using Content.Shared.Climbing.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Standing;
using Content.Shared.Weapons.Melee;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._WG.RaceRodentia;

/// <summary>A sneaking Rodentia that carries nothing runs under tables and nothing else, with no use of its hands.</summary>
[TestFixture]
[TestOf(typeof(WGUnderTableSystem))]
public sealed class UnderTableTest
{
    [TestCase("Table", false, true)]
    [TestCase("Table", true, false)]
    [TestCase("TableCounterWood", false, false)]
    [TestCase("Railing", false, false)]
    [TestCase("Window", false, false)]
    public async Task RunsUnderTables(string obstacle, bool carries, bool through)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await RodentiaTestKit.Deck(pair);
        var physics = server.System<SharedPhysicsSystem>();
        var transform = server.System<SharedTransformSystem>();

        EntityUid rat = default;
        await server.WaitAssertion(() =>
        {
            // A row, so that there is no way round.
            for (var y = 0; y < 5; y++)
            {
                var piece = RodentiaTestKit.Place(entMan, map, obstacle, 3, y);
                // A railing takes up one side of its tile, so it is turned to face the Rodentia.
                if (obstacle == "Railing")
                    transform.SetLocalRotation(piece, Angle.FromDegrees(-90));
            }

            rat = RodentiaTestKit.PlaceBody(entMan, map, RodentiaTestKit.Rodentia, 1, 2);
            if (carries)
            {
                var paper = RodentiaTestKit.Place(entMan, map, "Paper", 1, 2);
                Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(rat, paper), Is.True);
            }

            Assert.That(Sneak(server.EntMan, rat, true), Is.True);
            Assert.That(entMan.GetComponent<WGUnderTableComponent>(rat).Flat, Is.EqualTo(!carries));
        });

        var start = 0f;
        await server.WaitPost(() => start = transform.GetWorldPosition(rat).X);
        var moved = 0f;
        for (var tick = 0; tick < 150 && moved < 3f; tick++)
        {
            await server.WaitPost(() =>
            {
                physics.SetLinearVelocity(rat, new Vector2(3f, 0f));
                moved = transform.GetWorldPosition(rat).X - start;
            });
            await pair.RunTicksSync(1);
        }

        // From the middle of tile 1, the far side of tile 3 is 2.5 away, and its near side 1.5.
        await server.WaitAssertion(() =>
        {
            if (through)
                Assert.That(moved, Is.GreaterThan(2.7f), "it is still solid");
            else
                Assert.That(moved, Is.LessThan(1.7f), "it went through");

            Assert.That(Sneak(server.EntMan, rat, false), Is.True, "could not stand up in the open");
            Assert.That(entMan.GetComponent<WGUnderTableComponent>(rat).Flat, Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HandsOffAndDraggedOut()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await RodentiaTestKit.Deck(pair);
        var transform = server.System<SharedTransformSystem>();

        EntityUid rat = default, human = default;
        await server.WaitAssertion(() =>
        {
            rat = RodentiaTestKit.PlaceBody(entMan, map, RodentiaTestKit.Rodentia, 1, 2);
            human = RodentiaTestKit.PlaceBody(entMan, map, "MobHuman", 4, 2);
            RodentiaTestKit.Place(entMan, map, "Table", 3, 2);
            var paper = RodentiaTestKit.Place(entMan, map, "Paper", 1, 2);
            var blocker = server.System<ActionBlockerSystem>();
            var flat = entMan.GetComponent<WGUnderTableComponent>(rat);

            Assert.That(blocker.CanAttack(rat, human), Is.True, "Precondition: it can't attack at all.");
            Assert.That(Sneak(entMan, rat, true), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(flat.Flat, Is.True);
                Assert.That(blocker.CanPickup(rat, paper), Is.False, "took something while flat");
                Assert.That(blocker.CanInteract(rat, paper), Is.False, "used something while flat");
                Assert.That(blocker.CanAttack(rat, human), Is.False, "attacked while flat");
                Assert.That(blocker.CanInteract(rat, null), Is.True, "the action to stand up again is blocked");
                Assert.That(entMan.GetComponent<ClimbingComponent>(rat).CanClimb, Is.False, "climbs while it sneaks");
            });

            transform.SetCoordinates(rat, new EntityCoordinates(map.Grid.Owner, 3.5f, 2.5f));
            Assert.That(server.System<WGUnderTableSystem>().IsUnderTable(rat), Is.True);
            Assert.That(Sneak(entMan, rat, false), Is.False, "stood up under a table");

            Assert.That(server.System<PullingSystem>().TryStartPull(human, rat), Is.True, "nobody can drag it out");
            Assert.Multiple(() =>
            {
                Assert.That(flat.Flat, Is.False);
                Assert.That(flat.Leaving, Has.Count.EqualTo(1), "stuck in the table");
                Assert.That(entMan.GetComponent<CrawlUnderObjectsComponent>(rat).Enabled, Is.False);
                Assert.That(entMan.GetComponent<ClimbingComponent>(rat).CanClimb, Is.True);
            });

            transform.SetCoordinates(rat, new EntityCoordinates(map.Grid.Owner, 4.5f, 3.5f));
        });
        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
            Assert.That(entMan.GetComponent<WGUnderTableComponent>(rat).Leaving, Is.Empty, "tables stay open to it"));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NoStandingUpAfterLyingDown()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await RodentiaTestKit.Deck(pair);
        var transform = server.System<SharedTransformSystem>();
        var standing = server.System<StandingStateSystem>();

        await server.WaitAssertion(() =>
        {
            var rat = RodentiaTestKit.PlaceBody(entMan, map, RodentiaTestKit.Rodentia, 1, 2);
            RodentiaTestKit.Place(entMan, map, "Table", 3, 2);
            Assert.That(Sneak(entMan, rat, true), Is.True);
            transform.SetCoordinates(rat, new EntityCoordinates(map.Grid.Owner, 3.5f, 2.5f));

            Assert.That(standing.Down(rat), Is.True);
            Assert.That(entMan.GetComponent<WGUnderTableComponent>(rat).Flat, Is.False);
            Assert.That(standing.Stand(rat), Is.False, "stood up under a table after lying down");
            Assert.That(standing.IsDown(rat), Is.True);

            transform.SetCoordinates(rat, new EntityCoordinates(map.Grid.Owner, 1.5f, 2.5f));
            Assert.That(standing.Stand(rat), Is.True, "could not stand up in the open");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OnlyTheTableOverItLetsItOut()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await RodentiaTestKit.Deck(pair);
        var transform = server.System<SharedTransformSystem>();
        var blocker = server.System<ActionBlockerSystem>();

        EntityUid rat = default, human = default;
        await server.WaitAssertion(() =>
        {
            var first = RodentiaTestKit.Place(entMan, map, "Table", 3, 2);
            RodentiaTestKit.Place(entMan, map, "Table", 4, 2);
            RodentiaTestKit.Place(entMan, map, "Table", 5, 2);
            rat = RodentiaTestKit.PlaceBody(entMan, map, RodentiaTestKit.Rodentia, 1, 2);
            human = RodentiaTestKit.PlaceBody(entMan, map, "MobHuman", 3, 0);
            Assert.That(Sneak(entMan, rat, true), Is.True);
            transform.SetCoordinates(rat, new EntityCoordinates(map.Grid.Owner, 3.5f, 2.5f));

            // Handed something, which gets it up.
            var paper = RodentiaTestKit.Place(entMan, map, "Paper", 3, 2);
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(rat, paper, checkActionBlocker: false), Is.True);
            var under = entMan.GetComponent<WGUnderTableComponent>(rat);
            Assert.Multiple(() =>
            {
                Assert.That(under.Flat, Is.False);
                Assert.That(under.Leaving, Is.EquivalentTo(new[] { first }));
                Assert.That(blocker.CanAttack(rat, human), Is.False, "fights from under the table");
                Assert.That(blocker.CanInteract(rat, human), Is.False, "uses its hands under the table");
            });
        });

        Assert.That(await Push(3f), Is.LessThan(0.6f), "walked on under the next table");
        Assert.That(await Push(-3f), Is.LessThan(-1f), "could not get out from under the first");
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGUnderTableComponent>(rat).Leaving, Is.Empty);
            Assert.That(blocker.CanAttack(rat, human), Is.True, "still can't fight out in the open");
        });

        await pair.CleanReturnAsync();

        // Pushes the Rodentia along the row for up to three seconds, and says where it is from the middle of the first table.
        async Task<float> Push(float speed)
        {
            var x = 0f;
            for (var tick = 0; tick < 90 && MathF.Abs(x) < 1.5f; tick++)
            {
                await server.WaitPost(() => server.System<SharedPhysicsSystem>().SetLinearVelocity(rat, new Vector2(speed, 0f)));
                await pair.RunTicksSync(1);
                await server.WaitPost(() => x = entMan.GetComponent<TransformComponent>(rat).LocalPosition.X - 3.5f);
            }

            await server.WaitPost(() => server.System<SharedPhysicsSystem>().SetLinearVelocity(rat, Vector2.Zero));
            return x;
        }
    }

    [Test]
    public async Task OthersCanReachIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await RodentiaTestKit.Deck(pair);
        var transform = server.System<SharedTransformSystem>();

        await server.WaitAssertion(() =>
        {
            RodentiaTestKit.Place(entMan, map, "Table", 3, 2);
            var human = RodentiaTestKit.PlaceBody(entMan, map, "MobHuman", 2, 2);
            var rat = RodentiaTestKit.PlaceBody(entMan, map, RodentiaTestKit.Rodentia, 1, 4);
            Assert.That(Sneak(entMan, rat, true), Is.True);
            transform.SetCoordinates(rat, new EntityCoordinates(map.Grid.Owner, 3.5f, 2.5f));

            var hit = server.System<SharedMeleeWeaponSystem>().ArcRayCast(transform.GetWorldPosition(human), new Vector2(1f, 0f).ToWorldAngle(),
                Angle.FromDegrees(60), 1.5f, map.MapId, human);
            Assert.That(hit, Does.Contain(rat), "a wide swing stops at the table");

            // The table is drawn at depth 0 and covers it.
            var system = server.System<WGUnderTableSystem>();
            Assert.That(system.ClickDepth(rat, -3), Is.GreaterThan(0), "a click only finds the table");
            Assert.That(system.ClickDepth(human, -3), Is.EqualTo(-3));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NotWithABag()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await RodentiaTestKit.Deck(pair);

        await server.WaitAssertion(() =>
        {
            foreach (var (slot, item, reason) in new[]
                     {
                         ("back", "ClothingBackpack", "wg-rodentia-flat-back"),
                         ("outerClothing", "ClothingOuterHardsuitEVA", "wg-rodentia-flat-suit"),
                     })
            {
                var rat = RodentiaTestKit.PlaceBody(entMan, map, RodentiaTestKit.Rodentia, 1, 2);
                var flat = (rat, entMan.GetComponent<WGUnderTableComponent>(rat));
                var system = server.System<WGUnderTableSystem>();
                Assert.That(system.WhyNotFlat(flat), Is.Null);
                Assert.That(server.System<InventorySystem>().TryEquip(rat, RodentiaTestKit.Place(entMan, map, item, 1, 2), slot, force: true), Is.True);
                Assert.That(system.WhyNotFlat(flat), Is.EqualTo(reason));
            }
        });

        await pair.CleanReturnAsync();
    }

    private static bool Sneak(IEntityManager entMan, EntityUid uid, bool on)
    {
        return entMan.System<SharedCrawlUnderObjectsSystem>().TrySetEnabled((uid, entMan.GetComponent<CrawlUnderObjectsComponent>(uid)), on);
    }
}
