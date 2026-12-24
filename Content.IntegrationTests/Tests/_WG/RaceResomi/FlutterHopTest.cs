#nullable enable
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server.Gravity;
using Content.Shared._WG.RaceResomi.FlutterHop;
using Content.Shared.Actions;
using Content.Shared.Damage.Components;
using Content.Shared.Gravity;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Stunnable;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceResomi;

/// <summary>A flutter hop clears low furniture and a small gap, stops at anything else, and stays on its own deck.</summary>
[TestFixture]
[TestOf(typeof(WGFlutterHopSystem))]
public sealed class FlutterHopTest
{
    /// <summary>What stands in the next tile, whether it is flown over, and whether it trips the Resomi.</summary>
    [TestCase(null, true, false)]
    [TestCase("Table", true, false)]
    [TestCase("Railing", true, false)]
    [TestCase("CrateGenericSteel", true, false)]
    [TestCase("WallSolid", false, true)]
    [TestCase("Window", false, true)]
    [TestCase("Airlock", false, true)]
    [TestCase("CMBarricadeMetal", false, true)]
    public async Task PassesLowThingsOnly(string? obstacle, bool over, bool tumbles)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await ResomiTestKit.Deck(pair);
        await Gravity(pair, map);
        EntityUid bird = default;

        await server.WaitAssertion(() =>
        {
            if (obstacle != null)
            {
                var piece = ResomiTestKit.Place(entMan, map, obstacle, 2, 2);
                // These take up one side of their tile, so they are turned across the way.
                if (obstacle is "Railing" or "CMBarricadeMetal")
                    entMan.System<SharedTransformSystem>().SetLocalRotation(piece, Angle.FromDegrees(-90));
            }

            bird = Bird(entMan, map);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<WGFlutterHopSystem>().TryHop(Wings(entMan, bird)), Is.True);
            Assert.That(entMan.GetComponent<StaminaComponent>(bird).StaminaDamage, Is.EqualTo(20f).Within(1f));
        });
        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            var x = entMan.GetComponent<TransformComponent>(bird).LocalPosition.X;
            Assert.Multiple(() =>
            {
                Assert.That(entMan.HasComponent<WGHoppingComponent>(bird), Is.False, "never came down");
                Assert.That(entMan.HasComponent<KnockedDownComponent>(bird), Is.EqualTo(tumbles));
                if (over)
                    Assert.That(x, Is.EqualTo(3.5f).Within(0.05f), "did not land where it meant to");
                else
                    Assert.That(x, Is.LessThan(2.5f), "went through it");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// One missing tile can be crossed, on a ship under way too. With more of them, a table or another ship behind it, there
    /// is nowhere to land.
    /// </summary>
    [TestCase(1, false, false, 0f, true)]
    [TestCase(1, false, false, 6f, true)]
    [TestCase(1, false, true, 0f, false)]
    [TestCase(3, false, false, 0f, false)]
    [TestCase(1, true, false, 0f, false)]
    public async Task StaysOnItsDeck(int gap, bool otherShip, bool table, float speed, bool expected)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await ResomiTestKit.Deck(pair);
        await Gravity(pair, map);
        EntityUid bird = default;

        await server.WaitPost(() =>
        {
            // From the far end inward, and with the first row left in place, as a deck cut in two becomes two grids.
            for (var x = (otherShip ? 8 : 2 + gap) - 1; x >= 2; x--)
            {
                for (var y = otherShip ? 0 : 1; y < 5; y++)
                {
                    ResomiTestKit.SetTile(entMan, map, x, y, 0);
                }
            }

            if (otherShip)
            {
                var ship = entMan.System<SharedMapSystem>().CreateGridEntity(map.MapId);
                var plating = server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId;
                entMan.System<SharedMapSystem>().SetTile(ship.Owner, ship.Comp, new Vector2i(2 + gap, 2), new Tile(plating));
            }

            if (table)
                ResomiTestKit.Place(entMan, map, "Table", 2 + gap, 2);

            if (speed > 0f)
            {
                var physics = server.System<SharedPhysicsSystem>();
                physics.SetBodyType(map.Grid.Owner, BodyType.Dynamic);
                physics.SetLinearVelocity(map.Grid.Owner, new Vector2(speed, 0f));
            }

            bird = Bird(entMan, map);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<WGFlutterHopSystem>().WhyNot(Wings(entMan, bird)), Is.Null);
            Assert.That(server.System<WGFlutterHopSystem>().TryHop(Wings(entMan, bird)), Is.EqualTo(expected));
            if (!expected)
                Assert.That(entMan.GetComponent<StaminaComponent>(bird).StaminaDamage, Is.Zero, "paid for a hop it didn't make");
        });
        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            var xform = entMan.GetComponent<TransformComponent>(bird);
            Assert.Multiple(() =>
            {
                Assert.That(xform.GridUid, Is.EqualTo(map.Grid.Owner), "left its deck");
                Assert.That(xform.LocalPosition.X, Is.EqualTo(expected ? 3.5f : 1.5f).Within(0.05f));
                Assert.That(entMan.HasComponent<KnockedDownComponent>(bird), Is.False);
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A wall goes up behind the table in mid-hop, or a locker shuts around the Resomi.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task WhatHappensOnTheWay(bool shutIn)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await ResomiTestKit.Deck(pair);
        await Gravity(pair, map);
        EntityUid bird = default, table = default;
        await server.WaitPost(() =>
        {
            table = ResomiTestKit.Place(entMan, map, "Table", 2, 2);
            bird = Bird(entMan, map);
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() => Assert.That(server.System<WGFlutterHopSystem>().TryHop(Wings(entMan, bird)), Is.True));
        await pair.RunTicksSync(3);

        var containers = server.System<SharedContainerSystem>();
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGHoppingComponent>(bird), Is.True, "Precondition: it has landed already.");
            if (shutIn)
                Assert.That(containers.Insert(bird, containers.EnsureContainer<Container>(table, "resomi-test")), Is.True);
            else
                ResomiTestKit.Place(entMan, map, "WallSolid", 3, 2);
        });
        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGHoppingComponent>(bird), Is.False);
            Assert.That(containers.IsEntityInContainer(bird), Is.EqualTo(shutIn), "pulled out of what it was shut into");
            if (shutIn)
                return;

            Assert.That(entMan.GetComponent<TransformComponent>(bird).LocalPosition.X, Is.EqualTo(1.5f).Within(0.05f), "left on top of the table");
            Assert.That(entMan.GetComponent<StaminaComponent>(bird).StaminaDamage, Is.Zero, "paid for a hop that didn't happen");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RefusesWithReasons()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await ResomiTestKit.Deck(pair);
        await Gravity(pair, map);
        EntityUid armed = default, suited = default, fallen = default;
        await server.WaitPost(() =>
        {
            armed = Bird(entMan, map);
            suited = Bird(entMan, map);
            fallen = Bird(entMan, map);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var hops = server.System<WGFlutterHopSystem>();
            Assert.That(hops.WhyNot(Wings(entMan, armed)), Is.Null);
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(armed, ResomiTestKit.Place(entMan, map, "Spear", 1, 2)), Is.True);
            Assert.That(hops.WhyNot(Wings(entMan, armed)), Is.EqualTo("wg-resomi-hop-hands"));

            var suit = ResomiTestKit.Place(entMan, map, "ClothingOuterHardsuitBasic", 1, 2);
            Assert.That(server.System<InventorySystem>().TryEquip(suited, suit, "outerClothing", silent: true, force: true), Is.True);
            Assert.That(hops.WhyNot(Wings(entMan, suited)), Is.EqualTo("wg-resomi-hop-suit"));

            server.System<SharedStunSystem>().TryKnockdown(fallen, TimeSpan.FromSeconds(5), true);
            Assert.That(hops.WhyNot(Wings(entMan, fallen)), Is.EqualTo("wg-resomi-hop-down"));

            var action = server.ProtoMan.Index<EntityPrototype>("WGActionFlutterHop");
            Assert.That(action.TryComp<InstantActionComponent>(out var instant, entMan.ComponentFactory), Is.True);
            Assert.That(instant?.UseDelay, Is.EqualTo(TimeSpan.FromSeconds(8)));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A Resomi in the second tile of the middle row, facing along the deck.</summary>
    private static EntityUid Bird(IEntityManager entMan, TestMapData map)
    {
        var bird = ResomiTestKit.PlaceBody(entMan, map, ResomiTestKit.Resomi, 1, 2);
        entMan.System<SharedTransformSystem>().SetLocalRotation(bird, Direction.East.ToAngle());
        return bird;
    }

    private static Entity<WGFlutterHopComponent> Wings(IEntityManager entMan, EntityUid uid)
    {
        return (uid, entMan.GetComponent<WGFlutterHopComponent>(uid));
    }

    private static async Task Gravity(TestPair pair, TestMapData map)
    {
        await pair.Server.WaitPost(() =>
        {
            var gravity = pair.Server.EntMan.EnsureComponent<GravityComponent>(map.Grid.Owner);
            pair.Server.System<GravitySystem>().EnableGravity(map.Grid.Owner, gravity);
        });
        await pair.RunTicksSync(3);
    }
}
