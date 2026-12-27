#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._WG.RaceOni.HoldOn;
using Content.Server.Atmos.Components;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._WG.RaceOni.Breath;
using Content.Shared._WG.RaceOni.Feats;
using Content.Shared._WG.RaceOni.HoldOn;
using Content.Shared.ActionBlocker;
using Content.Shared.Atmos;
using Content.Shared.CombatMode;
using Content.Shared.Damage.Components;
using Content.Shared.Gravity;
using Content.Shared.Hands.Components;
using Content.Shared.Interaction;
using Content.Shared.Standing;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._WG.RaceOni;

/// <summary>An Oni takes hold of the deck, others hang on, and a crash moves none of them for as long as the Oni can pay.</summary>
[TestFixture]
[TestOf(typeof(WGHoldOnSystem))]
public sealed class HoldOnTest
{
    private const string ClingAlert = "WGOniClinging";

    /// <summary>The Oni's own player takes hold and lets go with the action, and someone else's click hangs on.</summary>
    [Test]
    public async Task ThePlayerTakesHoldAndLetsGo()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        await OniTestFloor.Ground(pair, map);
        var interaction = server.System<SharedInteractionSystem>();

        EntityUid oni = default;
        var friends = new List<EntityUid>();
        await server.WaitPost(() =>
        {
            oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, 0));
            friends.Add(OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, 1)));
            friends.Add(OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, -1)));
            friends.Add(OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, 0, 1)));
            friends.Add(OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, 0, -1)));
        });
        await OniTestClient.Enter(pair, oni);
        await OniTestClient.Act<WGOniHoldOnActionEvent>(pair);
        await server.WaitAssertion(() => Assert.That(entMan.HasComponent<WGOniAnchoredComponent>(oni), Is.False, "it took no time"));
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGOniAnchoredComponent>(oni), Is.True, "the action did nothing");
            foreach (var friend in friends)
            {
                interaction.InteractHand(friend, oni);
            }

            Assert.Multiple(() =>
            {
                Assert.That(friends.Count(uid => entMan.HasComponent<WGOniClingingComponent>(uid)), Is.EqualTo(3), "not three places");
                Assert.That(entMan.HasComponent<WGOniClingingComponent>(friends[3]), Is.False, "the fourth got a place");
                Assert.That(server.System<ActionBlockerSystem>().CanMove(oni), Is.False);
                Assert.That(server.System<ActionBlockerSystem>().CanMove(friends[0]), Is.False);
                Assert.That(server.System<ActionBlockerSystem>().CanAttack(friends[0], friends[3]), Is.False, "fought while hanging on");
                Assert.That(server.System<ActionBlockerSystem>().CanInteract(friends[0], friends[3]), Is.False, "used something while hanging on");
                Assert.That(entMan.GetComponent<HandsComponent>(oni).CountFreeHands(), Is.Zero);
            });
        });
        // Longer than the action's own wait, and nobody loses their grip by just standing there.
        await pair.RunSeconds(2f);
        await pair.Client.WaitAssertion(() =>
        {
            var seen = pair.Client.EntMan.GetEntity(entMan.GetNetEntity(oni));
            Assert.That(pair.Client.EntMan.GetComponent<WGOniFeatComponent>(seen).Sign, Is.Not.Null, "nothing shows that they hold on");
        });
        await server.WaitAssertion(() => Assert.That(friends.Count(uid => entMan.HasComponent<WGOniClingingComponent>(uid)), Is.EqualTo(3)));

        await OniTestClient.Act<WGOniHoldOnActionEvent>(pair);
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entMan.HasComponent<WGOniAnchoredComponent>(oni), Is.False, "the action didn't let go");
                Assert.That(friends.Any(uid => entMan.HasComponent<WGOniFeatComponent>(uid)), Is.False, "someone was left holding on to nobody");
                Assert.That(server.System<ActionBlockerSystem>().CanMove(friends[0]), Is.True);
                Assert.That(entMan.GetComponent<HandsComponent>(oni).CountFreeHands(), Is.EqualTo(2));
                Assert.That(entMan.GetComponent<HandsComponent>(friends[0]).CountFreeHands(), Is.EqualTo(2));
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The one who hangs on clicks the Oni to do it, and the alert to let go.</summary>
    [Test]
    public async Task TheFriendDecides()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        await OniTestFloor.Ground(pair, map);
        var system = server.System<WGHoldOnSystem>();

        EntityUid oni = default, human = default;
        await server.WaitPost(() =>
        {
            oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, 0));
            human = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, 1));
        });
        await OniTestClient.Enter(pair, human);
        await server.WaitAssertion(() => Assert.That(system.TryAnchor((oni, entMan.GetComponent<WGOniAnchorComponent>(oni))), Is.True));
        await pair.RunTicksSync(10);

        await OniTestClient.Click(pair, oni);
        await server.WaitAssertion(() => Assert.That(entMan.HasComponent<WGOniClingingComponent>(human), Is.True, "the click did nothing"));

        await OniTestClient.ClickAlert(pair, ClingAlert);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGOniClingingComponent>(human), Is.False, "the alert did nothing");
            Assert.That(entMan.HasComponent<WGOniFeatComponent>(human), Is.False);
            Assert.That(entMan.HasComponent<WGOniAnchoredComponent>(oni), Is.True, "it ended for the Oni too");
        });

        await OniTestClient.Pick<InteractionVerb>(pair, oni, "wg-oni-hold-verb");
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGOniClingingComponent>(human), Is.True, "the menu did nothing");
            entMan.DeleteEntity(oni);
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() => Assert.That(entMan.HasComponent<WGOniFeatComponent>(human), Is.False, "rooted by an Oni who is gone"));

        await pair.CleanReturnAsync();
    }

    /// <summary>Two ships meet at speed. The one with nobody to hold on to is thrown, and the Oni pays for those who had.</summary>
    [Test]
    public async Task ACrashMovesNobodyWhoHoldsOn()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var system = server.System<WGHoldOnSystem>();
        var standing = server.System<StandingStateSystem>();

        EntityUid ship = default, oni = default, friend = default, loner = default;
        await server.WaitPost(() =>
        {
            ship = Ship(server.EntMan, server.System<SharedMapSystem>(), map, new Vector2(500f, 500f));
            Ship(server.EntMan, server.System<SharedMapSystem>(), map, new Vector2(500f, 534f));
            oni = OniTestFloor.Body(entMan, "MobOni", new EntityCoordinates(ship, 16.5f, 3.5f));
            friend = OniTestFloor.Body(entMan, "MobHuman", new EntityCoordinates(ship, 17.5f, 3.5f));
            loner = OniTestFloor.Body(entMan, "MobHuman", new EntityCoordinates(ship, 13.5f, 3.5f));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(system.TryAnchor((oni, entMan.GetComponent<WGOniAnchorComponent>(oni))), Is.True);
            Assert.That(system.TryCling((oni, entMan.GetComponent<WGOniAnchoredComponent>(oni)), friend), Is.True);
            server.System<SharedPhysicsSystem>().SetLinearVelocity(ship, new Vector2(0f, 60f));
        });

        var thrown = false;
        var fell = false;
        for (var i = 0; i < 60; i++)
        {
            await pair.RunTicksSync(1);
            await server.WaitPost(() =>
            {
                thrown |= standing.IsDown(loner);
                fell |= standing.IsDown(oni) || standing.IsDown(friend);
            });

            if (thrown)
                break;
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(thrown, Is.True, "the crash threw nobody, so this proves nothing");
            Assert.Multiple(() =>
            {
                Assert.That(fell, Is.False, "someone fell while holding on");
                Assert.That(entMan.HasComponent<WGOniClingingComponent>(friend), Is.True);
                Assert.That(entMan.GetComponent<StaminaComponent>(oni).StaminaDamage, Is.InRange(25f, 31f), "one jolt, two people, 15 each");
                Assert.That((entMan.GetComponent<TransformComponent>(friend).LocalPosition - new Vector2(17.5f, 3.5f)).Length(), Is.LessThan(0.3f), "moved");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A gale over the whole deck carries off whoever holds on to nothing.</summary>
    [Test]
    public async Task WindMovesNobodyWhoHoldsOn()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (map, oni, friend, loner) = await Group(pair);
        var grid = map.Grid.Owner;
        await server.WaitPost(() => entMan.EnsureComponent<GridAtmosphereComponent>(grid));
        await pair.RunTicksSync(30);
        await Anchor(pair, oni, friend);

        var from = Vector2.Zero;
        await server.WaitPost(() => from = Spot(entMan, loner));
        var carried = false;
        for (var i = 0; i < 120 && !carried; i++)
        {
            await server.WaitPost(() =>
            {
                // What a breach does to a tile, on all of them, until the wind is worked out next.
#pragma warning disable RA0002
                var air = entMan.GetComponent<GridAtmosphereComponent>(grid);
                foreach (var tile in air.Tiles.Values)
                {
                    tile.PressureDifference = 20000f;
                    tile.PressureDirection = AtmosDirection.East;
                    air.HighPressureDelta.Add(tile);
                }
#pragma warning restore RA0002
            });
            await pair.RunTicksSync(1);
            await server.WaitPost(() => carried = (Spot(entMan, loner) - from).Length() > 0.5f);
        }

        Assert.That(carried, Is.True, "the wind moved nobody, so this proves nothing");
        await StillThere(pair, oni, friend);
        await pair.CleanReturnAsync();
    }

    /// <summary>The ship jumps. The one with nobody to hold on to goes down.</summary>
    [Test]
    public async Task AJumpKnocksNobodyDownWhoHoldsOn()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var target = await pair.CreateTestMap();
        var (map, oni, friend, loner) = await Group(pair);
        var standing = server.System<StandingStateSystem>();
        await Anchor(pair, oni, friend);

        await server.WaitAssertion(() =>
        {
            var shuttles = server.System<ShuttleSystem>();
            var ship = map.Grid.Owner;
            Assert.That(shuttles.TryAddFTLDestination(target.MapId, true, out _), Is.True);
            shuttles.FTLToCoordinates(ship, entMan.EnsureComponent<ShuttleComponent>(ship), new EntityCoordinates(target.MapUid, new Vector2(50f, 50f)), Angle.Zero,
                startupTime: 0.5f, hyperspaceTime: shuttles.DefaultArrivalTime + 2f);
        });

        var fell = false;
        for (var i = 0; i < 180 && !fell; i++)
        {
            await pair.RunTicksSync(1);
            await server.WaitPost(() => fell = standing.IsDown(loner));
        }

        Assert.That(fell, Is.True, "the jump knocked nobody down, so this proves nothing");
        await StillThere(pair, oni, friend);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PaysPerPersonUntilItGivesOut()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        await OniTestFloor.Ground(pair, map);
        var system = server.System<WGHoldOnSystem>();

        EntityUid oni = default, one = default, two = default;
        await server.WaitPost(() =>
        {
            oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, 0));
            one = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, 1));
            two = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, -1));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var stamina = entMan.GetComponent<StaminaComponent>(oni);
            Assert.That(system.TryEndure(oni, WGShipJolt.Crash), Is.False, "held on to nothing");
            Assert.That(system.TryAnchor((oni, entMan.GetComponent<WGOniAnchorComponent>(oni))), Is.True);
            var anchored = entMan.GetComponent<WGOniAnchoredComponent>(oni);
            Assert.That(system.TryCling((oni, anchored), one), Is.True);
            Assert.That(system.TryCling((oni, anchored), two), Is.True);
            Assert.That(system.TryCling((oni, anchored), two), Is.False, "took two places");

            Assert.That(system.TryEndure(one, WGShipJolt.Bump), Is.True);
            Assert.That(stamina.StaminaDamage, Is.Zero, "a bump cost something");
            Assert.That(system.TryEndure(one, WGShipJolt.Crash), Is.True);
            Assert.That(system.TryEndure(two, WGShipJolt.Crash), Is.True);
            Assert.That(system.TryEndure(oni, WGShipJolt.Crash), Is.True);
            Assert.That(stamina.StaminaDamage, Is.EqualTo(45f).Within(0.1f), "one crash was paid for more than once");
            Assert.That(system.TryEndure(two, WGShipJolt.Wind), Is.True);
            Assert.That(stamina.StaminaDamage, Is.EqualTo(90f).Within(0.1f), "the wind came free with the crash");

            // A breath pays for one more, whole.
            var breath = entMan.GetComponent<WGOniBreathComponent>(oni);
            Assert.That(server.System<WGOniBreathSystem>().TryGather((oni, breath)), Is.True);
            anchored.CrashPaid = TimeSpan.Zero;
            Assert.That(system.TryEndure(one, WGShipJolt.Crash), Is.True, "a breath paid for nothing");
            Assert.That(breath.Count, Is.Zero);
            Assert.That(stamina.StaminaDamage, Is.EqualTo(90f).Within(0.1f), "paid with both");

            anchored.CrashPaid = TimeSpan.Zero;
            Assert.That(system.TryEndure(one, WGShipJolt.Crash), Is.False, "held on with nothing left");
            Assert.Multiple(() =>
            {
                Assert.That(entMan.HasComponent<WGOniAnchoredComponent>(oni), Is.False);
                Assert.That(entMan.HasComponent<WGOniFeatComponent>(two), Is.False, "not all of them went");
                Assert.That(stamina.Critical, Is.False, "collapsed instead of letting go");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AShoveEndsIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        await OniTestFloor.Ground(pair, map);
        var system = server.System<WGHoldOnSystem>();

        EntityUid oni = default, friend = default, shover = default;
        await server.WaitPost(() =>
        {
            oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, 0));
            friend = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, 1));
            shover = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, -1));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(system.TryAnchor((oni, entMan.GetComponent<WGOniAnchorComponent>(oni))), Is.True);
            Assert.That(system.TryCling((oni, entMan.GetComponent<WGOniAnchoredComponent>(oni)), friend), Is.True);
            var shove = new DisarmedEvent(oni, shover, 0f);
            entMan.EventBus.RaiseLocalEvent(oni, ref shove);
            Assert.That(entMan.HasComponent<WGOniAnchoredComponent>(oni), Is.False, "held on through a shove");
            Assert.That(entMan.HasComponent<WGOniClingingComponent>(friend), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An Oni, a friend beside them and someone on their own, on a floor with gravity.</summary>
    private static async Task<(TestMapData Map, EntityUid Oni, EntityUid Friend, EntityUid Loner)> Group(TestPair pair)
    {
        var server = pair.Server;
        var map = await OniTestFloor.Lay(pair);
        await OniTestFloor.Ground(pair, map);
        EntityUid oni = default, friend = default, loner = default;
        await server.WaitPost(() =>
        {
            oni = OniTestFloor.Body(server.EntMan, "MobOni", OniTestFloor.At(map, 0));
            friend = OniTestFloor.Body(server.EntMan, "MobHuman", OniTestFloor.At(map, 1));
            loner = OniTestFloor.Body(server.EntMan, "MobHuman", OniTestFloor.At(map, -3, 1));
        });
        await pair.RunTicksSync(5);
        return (map, oni, friend, loner);
    }

    private static async Task Anchor(TestPair pair, EntityUid oni, EntityUid friend)
    {
        var entMan = pair.Server.EntMan;
        await pair.Server.WaitAssertion(() =>
        {
            var system = entMan.System<WGHoldOnSystem>();
            Assert.That(system.TryAnchor((oni, entMan.GetComponent<WGOniAnchorComponent>(oni))), Is.True);
            Assert.That(system.TryCling((oni, entMan.GetComponent<WGOniAnchoredComponent>(oni)), friend), Is.True);
        });
    }

    /// <summary>Both kept their feet, their places and their grip, and the Oni paid once for the two of them.</summary>
    private static async Task StillThere(TestPair pair, EntityUid oni, EntityUid friend)
    {
        var entMan = pair.Server.EntMan;
        await pair.Server.WaitAssertion(() =>
        {
            var standing = entMan.System<StandingStateSystem>();
            Assert.Multiple(() =>
            {
                Assert.That(standing.IsDown(oni), Is.False);
                Assert.That(standing.IsDown(friend), Is.False, "fell while holding on");
                Assert.That(entMan.HasComponent<WGOniClingingComponent>(friend), Is.True, "lost their grip");
                Assert.That((Spot(entMan, oni) - new Vector2(0.5f, 0.5f)).Length(), Is.LessThan(0.3f), "the Oni moved");
                Assert.That((Spot(entMan, friend) - new Vector2(1.5f, 0.5f)).Length(), Is.LessThan(0.3f), "the friend moved");
                Assert.That(entMan.GetComponent<StaminaComponent>(oni).StaminaDamage, Is.InRange(20f, 31f), "one jolt, two people, 15 each");
            });
        });
    }

    private static Vector2 Spot(IEntityManager entMan, EntityUid uid)
    {
        return entMan.GetComponent<TransformComponent>(uid).LocalPosition;
    }

    /// <summary>A long deck with a wall round it, free to move and with gravity.</summary>
    private static EntityUid Ship(IEntityManager entMan, SharedMapSystem maps, TestMapData map, Vector2 at)
    {
        const int width = 34;
        const int depth = 14;
        var grid = maps.CreateGridEntity(map.MapId);
        entMan.System<SharedTransformSystem>().SetWorldPosition(grid, at);
        var tiles = new List<(Vector2i, Tile)>();
        for (var x = 0; x < width; x++)
        {
            for (var y = 0; y < depth; y++)
            {
                tiles.Add((new Vector2i(x, y), map.Tile.Tile));
            }
        }

        maps.SetTiles(grid, grid.Comp, tiles);
        foreach (var (index, _) in tiles)
        {
            if (index.X is 0 or width - 1 || index.Y is 0 or depth - 1)
                entMan.SpawnAttachedTo("WallReinforced", new EntityCoordinates(grid, index.X + 0.5f, index.Y + 0.5f));
        }

        var gravity = entMan.EnsureComponent<GravityComponent>(grid);
        gravity.Enabled = true;
        gravity.Inherent = true;
        entMan.EnsureComponent<ShuttleComponent>(grid);
        var physics = entMan.System<SharedPhysicsSystem>();
        var body = entMan.GetComponent<PhysicsComponent>(grid);
        physics.SetBodyType(grid, BodyType.Dynamic, body: body);
        physics.SetLinearDamping(grid, body, 0f);
        return grid;
    }
}
