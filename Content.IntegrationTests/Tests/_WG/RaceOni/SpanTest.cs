#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._WG.RaceOni.Span;
using Content.Server.Carrying;
using Content.Server.Shuttles.Components;
using Content.Server.Worldgen.Components.GC;
using Content.Shared._WG.RaceOni.Feats;
using Content.Shared._WG.RaceOni.Span;
using Content.Shared._WG.Tether;
using Content.Shared.Buckle;
using Content.Shared.Gravity;
using Content.Shared.Hands.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Tiles;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._WG.RaceOni;

/// <summary>An Oni holds two drifting hulls together for a while, hands people over the gap, and lets go when an engine starts.</summary>
[TestFixture]
[TestOf(typeof(WGOniSpanSystem))]
public sealed class SpanTest
{
    /// <summary>The Oni's player takes hold, an engine breaks the grip, and they go with the other ship.</summary>
    [Test]
    public async Task ThePlayerHoldsUntilAnEngineStarts()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (near, far) = await Hulls(pair, 2f);
        EntityUid oni = default;
        await server.WaitPost(() => oni = OniTestFloor.Body(entMan, "MobOni", new EntityCoordinates(near, 2.5f, 1.5f)));
        await OniTestClient.Enter(pair, oni);

        await OniTestClient.Act<WGOniSpanActionEvent>(pair);
        await server.WaitAssertion(() => Assert.That(entMan.HasComponent<WGOniSpanComponent>(oni), Is.False, "it took no time"));
        await pair.RunSeconds(3f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent<WGOniSpanComponent>(oni, out var span), Is.True, "never took hold");
            Assert.That(span!.Far, Is.EqualTo(far));
            Assert.That(entMan.GetComponent<HandsComponent>(oni).CountFreeHands(), Is.Zero);
            // Drifting apart, slowly.
            server.System<SharedPhysicsSystem>().SetLinearVelocity(far, new Vector2(0.4f, 0f));
        });
        await pair.RunSeconds(6f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGOniSpanComponent>(oni), Is.True, "a slow drift tore the ships away");
            Assert.That(Gap(entMan, near, far), Is.LessThan(3.4f), "the arms held nothing");
            entMan.GetComponent<ShuttleComponent>(far).ThrustDirections = DirectionFlag.East;
        });
        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGOniSpanComponent>(oni), Is.False, "held on to a ship under power");
            Assert.That(entMan.HasComponent<WGOniFeatComponent>(oni), Is.False);
            Assert.That(entMan.EntityQuery<RopeComponent>(), Is.Empty, "the arms are still there");
            Assert.That(entMan.GetComponent<TransformComponent>(oni).GridUid, Is.EqualTo(near));
        });

        await OniTestClient.ClickAlert(pair, "WGOniOtherHull");
        await server.WaitAssertion(() => Assert.That(entMan.GetComponent<TransformComponent>(oni).GridUid, Is.EqualTo(far), "can't go with the other ship"));

        await pair.CleanReturnAsync();
    }

    /// <summary>A player gets over through the menu, with a crate, and clicks the hand on the other hull to get back.</summary>
    [Test]
    public async Task APlayerIsHandedAcrossAndBack()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (near, far) = await Hulls(pair, 2f);
        EntityUid oni = default, human = default, crate = default;
        await server.WaitPost(() =>
        {
            oni = OniTestFloor.Body(entMan, "MobOni", new EntityCoordinates(near, 2.5f, 1.5f));
            human = OniTestFloor.Body(entMan, "MobHuman", new EntityCoordinates(near, 1.5f, 1.5f));
            crate = entMan.SpawnAttachedTo("CrateGenericSteel", new EntityCoordinates(near, 1.5f, 0.5f));
        });
        await OniTestClient.Enter(pair, human);
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<WGOniSpanSystem>().TrySpan((oni, entMan.GetComponent<WGOniSpannerComponent>(oni))), Is.True);
            Assert.That(server.System<PullingSystem>().TryStartPull(human, crate), Is.True);
        });
        await pair.RunTicksSync(10);

        await OniTestClient.Pick<InteractionVerb>(pair, oni, "wg-oni-span-verb-pass");
        await pair.RunSeconds(1.5f);
        EntityUid grip = default;
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<TransformComponent>(human).GridUid, Is.EqualTo(far), "never got across");
                Assert.That(entMan.GetComponent<TransformComponent>(crate).GridUid, Is.EqualTo(far), "left their crate behind");
                Assert.That(entMan.GetComponent<PullerComponent>(human).Pulling, Is.EqualTo(crate));
            });
            grip = entMan.GetComponent<WGOniSpanComponent>(oni).Grip;
            // With a hand free, a plain click will do.
            server.System<PullingSystem>().TryStopPull(crate, entMan.GetComponent<PullableComponent>(crate));
        });

        await OniTestClient.Click(pair, grip);
        await pair.RunSeconds(1.5f);
        await server.WaitAssertion(() => Assert.That(entMan.GetComponent<TransformComponent>(human).GridUid, Is.EqualTo(near), "never got back"));

        await pair.CleanReturnAsync();
    }

    /// <summary>A wall over there, a gap too wide, a moving ship or a heavy one: each is refused.</summary>
    [Test]
    public async Task RefusesWhatItCannotHold()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var (near, far) = await Hulls(pair, 2f);
        var system = server.System<WGOniSpanSystem>();
        var transform = server.System<SharedTransformSystem>();
        EntityUid oni = default;
        Entity<WGOniSpannerComponent> Spanner() => (oni, entMan.GetComponent<WGOniSpannerComponent>(oni));
        await server.WaitPost(() => oni = OniTestFloor.Body(entMan, "MobOni", new EntityCoordinates(near, 2.5f, 1.5f)));
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(system.CanSpan(Spanner(), out var reason, out _, out _), Is.True, reason);

            var heaviest = Spanner().Comp.MaxMass;
            Spanner().Comp.MaxMass = 0.01f;
            Assert.That(system.CanSpan(Spanner(), out _, out _, out _), Is.False, "held a ship of any weight");
            Spanner().Comp.MaxMass = heaviest;

            foreach (var hull in new[] { near, far })
            {
                entMan.EnsureComponent<ProtectedGridComponent>(hull);
                Assert.That(system.CanSpan(Spanner(), out _, out _, out _), Is.False, "held on to a depot");
                // A wreck carries the same mark, and may be held.
                var junk = entMan.AddComponent<GCAbleObjectComponent>(hull);
                Assert.That(system.CanSpan(Spanner(), out reason, out _, out _), Is.True, reason);
                entMan.RemoveComponent(hull, junk);
                entMan.RemoveComponent<ProtectedGridComponent>(hull);
            }

            var physics = server.System<SharedPhysicsSystem>();
            physics.SetLinearVelocity(far, new Vector2(0f, 2f));
            Assert.That(system.CanSpan(Spanner(), out _, out _, out _), Is.False, "caught a ship going past");
            physics.SetLinearVelocity(far, Vector2.Zero);

            var there = transform.GetWorldPosition(far);
            transform.SetWorldPosition(far, there + new Vector2(1.2f, 0f));
            Assert.That(system.CanSpan(Spanner(), out _, out _, out _), Is.False, "reached too far");
            transform.SetWorldPosition(far, there);

            for (var y = 0; y < 3; y++)
            {
                entMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(far, 0.5f, y + 0.5f));
            }
        });
        await pair.RunTicksSync(3);
        await server.WaitAssertion(() => Assert.That(system.CanSpan(Spanner(), out _, out _, out _), Is.False, "reached through a wall"));

        await pair.CleanReturnAsync();
    }

    /// <summary>A hull that turns and drifts on the end of the arms never picks up speed from them.</summary>
    [Test]
    public async Task AHeldPairStaysCalm()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var (near, far) = await Hulls(pair, 2f);
        EntityUid oni = default;
        await server.WaitPost(() => oni = OniTestFloor.Body(entMan, "MobOni", new EntityCoordinates(near, 2.5f, 1.5f)));
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<WGOniSpanSystem>().TrySpan((oni, entMan.GetComponent<WGOniSpannerComponent>(oni))), Is.True);
            var physics = server.System<SharedPhysicsSystem>();
            physics.SetLinearVelocity(far, new Vector2(0.4f, 0.2f));
            physics.SetAngularVelocity(far, 0.1f);
        });

        var fastest = 0f;
        for (var i = 0; i < 20; i++)
        {
            await pair.RunSeconds(0.5f);
            await server.WaitAssertion(() =>
            {
                // Without the arms between them any two hulls are calm.
                Assert.That(entMan.TryGetComponent<WGOniSpanComponent>(oni, out var span), Is.True,
                    $"lost the ships after {(i + 1) / 2f} seconds, {Gap(entMan, near, far)} tiles apart");
                Assert.That(entMan.EntityExists(span!.Grip), Is.True, "no hand on the far hull");
                Assert.That(entMan.HasComponent<RopeComponent>(span.Rope), Is.True, "no arms between them");
                foreach (var hull in new[] { near, far })
                {
                    var body = entMan.GetComponent<PhysicsComponent>(hull);
                    fastest = MathF.Max(fastest, MathF.Max(body.LinearVelocity.Length(), MathF.Abs(body.AngularVelocity)));
                }
            });
        }

        Assert.That(fastest, Is.LessThan(1.2f), "the arms flung the hulls about");
        await pair.CleanReturnAsync();
    }

    /// <summary>Whoever would be taken along without asking keeps the one who asked from crossing.</summary>
    [TestCase("arms")]
    [TestCase("bed")]
    [TestCase("locker")]
    [TestCase("bag")]
    public async Task NobodyCrossesUnasked(string how)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var (near, _) = await Hulls(pair, 2f);
        EntityUid oni = default, human = default, patient = default, load = default;
        await server.WaitPost(() =>
        {
            oni = OniTestFloor.Body(entMan, "MobOni", new EntityCoordinates(near, 2.5f, 1.5f));
            human = OniTestFloor.Body(entMan, "MobHuman", new EntityCoordinates(near, 1.5f, 1.5f));
            patient = OniTestFloor.Body(entMan, "MobHuman", new EntityCoordinates(near, 1.5f, 0.5f));
            if (how != "arms")
                load = entMan.SpawnAttachedTo(how switch { "bed" => "RollerBed", "locker" => "LockerSteel", _ => "BodyBag" }, new EntityCoordinates(near, 1.5f, 0.5f));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<WGOniSpanSystem>().TrySpan((oni, entMan.GetComponent<WGOniSpannerComponent>(oni))), Is.True);
            Assert.That(Pass(), Is.True, "can't cross alone");
        });
        await pair.RunSeconds(1.5f);
        await server.WaitPost(() => entMan.System<SharedTransformSystem>().SetCoordinates(human, new EntityCoordinates(near, 1.5f, 1.5f)));
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            switch (how)
            {
                case "arms":
                    // Whether a Human can lift this one isn't what this is about.
                    entMan.AddComponent<CarryingComponent>(human).Carried = patient;
                    break;
                case "bed":
                    Assert.That(server.System<SharedBuckleSystem>().TryBuckle(patient, patient, load, popup: false), Is.True);
                    break;
                default:
                    Assert.That(server.System<SharedEntityStorageSystem>().Insert(patient, load), Is.True);
                    break;
            }

            if (how != "arms")
                Assert.That(server.System<PullingSystem>().TryStartPull(human, load), Is.True);

            Assert.That(Pass(), Is.False, "took someone along who never asked");
        });

        await pair.CleanReturnAsync();

        bool Pass() => server.System<WGOniSpanSystem>().TryPass((oni, entMan.GetComponent<WGOniSpanComponent>(oni)), human, oni);
    }

    /// <summary>An Oni who goes with the other ship leaves whoever they drag behind, and stays while they do a feat with someone.</summary>
    [Test]
    public async Task GoingAlongTakesNobodyElse()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var (near, far) = await Hulls(pair, 2f);
        var system = server.System<WGOniSpanSystem>();
        var feats = server.System<WGOniFeatSystem>();
        EntityUid oni = default, human = default;
        await server.WaitPost(() =>
        {
            oni = OniTestFloor.Body(entMan, "MobOni", new EntityCoordinates(near, 2.5f, 1.5f));
            human = OniTestFloor.Body(entMan, "MobHuman", new EntityCoordinates(near, 1.5f, 1.5f));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(system.TrySpan((oni, entMan.GetComponent<WGOniSpannerComponent>(oni))), Is.True);
            system.End((oni, entMan.GetComponent<WGOniSpanComponent>(oni)), "wg-oni-span-torn", choice: true);

            // As when they hold a friend over their head.
            Assert.That(feats.TryBegin(oni, rooted: true, partner: human), Is.True);
            entMan.EventBus.RaiseLocalEvent(oni, new WGOniOtherHullAlertEvent());
            Assert.That(entMan.GetComponent<TransformComponent>(oni).GridUid, Is.EqualTo(near), "went along in the middle of a feat");
            feats.End(oni);
        });
        // What kept their hands full is gone at the end of the tick.
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<PullingSystem>().TryStartPull(oni, human), Is.True);
            entMan.EventBus.RaiseLocalEvent(oni, new WGOniOtherHullAlertEvent());
            Assert.That(entMan.GetComponent<TransformComponent>(oni).GridUid, Is.EqualTo(far), "never got across");
            Assert.That(entMan.GetComponent<PullerComponent>(oni).Pulling, Is.Null, "still drags them");
        });
        await pair.RunSeconds(1f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<TransformComponent>(human).GridUid, Is.EqualTo(near), "dragged someone over the gap");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Ships that were let go of have 30 seconds to leave, whichever Oni reaches for them.</summary>
    [Test]
    public async Task ALooseShipHasTimeToLeave()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var (near, far) = await Hulls(pair, 2f);
        var system = server.System<WGOniSpanSystem>();
        EntityUid oni = default, other = default;
        Entity<WGOniSpannerComponent> Spanner(EntityUid uid) => (uid, entMan.GetComponent<WGOniSpannerComponent>(uid));
        await server.WaitPost(() =>
        {
            oni = OniTestFloor.Body(entMan, "MobOni", new EntityCoordinates(near, 2.5f, 1.5f));
            other = OniTestFloor.Body(entMan, "MobOni", new EntityCoordinates(far, 0.5f, 0.5f));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(system.CanSpan(Spanner(other), out var reason, out _, out _), Is.True, reason);
            Assert.That(system.TrySpan(Spanner(oni)), Is.True);
            system.End((oni, entMan.GetComponent<WGOniSpanComponent>(oni)), "wg-oni-span-off");
            Assert.That(system.CanSpan(Spanner(oni), out _, out _, out _), Is.False, "caught it again at once");
            Assert.That(system.CanSpan(Spanner(other), out reason, out _, out _), Is.False, "another Oni caught it at once");
            Assert.That(reason, Is.EqualTo("wg-oni-span-loose"));

            entMan.GetComponent<WGOniLooseHullComponent>(near).Until = server.Timing.CurTime;
            entMan.GetComponent<WGOniLooseHullComponent>(far).Until = server.Timing.CurTime;
        });
        await pair.RunTicksSync(3);

        await server.WaitAssertion(() => Assert.That(system.CanSpan(Spanner(other), out var reason, out _, out _), Is.True, reason));

        await pair.CleanReturnAsync();
    }

    /// <summary>The space between the facing edges of the two hulls.</summary>
    private static float Gap(IEntityManager entMan, EntityUid near, EntityUid far)
    {
        var transform = entMan.System<SharedTransformSystem>();
        var one = transform.ToMapCoordinates(new EntityCoordinates(near, 3f, 1.5f)).Position;
        var two = transform.ToMapCoordinates(new EntityCoordinates(far, 0f, 1.5f)).Position;
        return (two - one).Length();
    }

    /// <summary>Two free hulls of three by three tiles, the second this far to the east of the first.</summary>
    private static async Task<(EntityUid Near, EntityUid Far)> Hulls(TestPair pair, float gap)
    {
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        EntityUid near = default, far = default;
        await server.WaitPost(() =>
        {
            near = Hull(server.EntMan, map, new Vector2(100f, 100f));
            far = Hull(server.EntMan, map, new Vector2(103f + gap, 100f));
        });
        await pair.RunTicksSync(5);
        return (near, far);
    }

    private static EntityUid Hull(IEntityManager entMan, TestMapData map, Vector2 at)
    {
        var maps = entMan.System<SharedMapSystem>();
        var grid = maps.CreateGridEntity(map.MapId);
        entMan.System<SharedTransformSystem>().SetWorldPosition(grid, at);
        var tiles = new List<(Vector2i, Tile)>();
        for (var x = 0; x < 3; x++)
        {
            for (var y = 0; y < 3; y++)
            {
                tiles.Add((new Vector2i(x, y), map.Tile.Tile));
            }
        }

        maps.SetTiles(grid, grid.Comp, tiles);
        var gravity = entMan.EnsureComponent<GravityComponent>(grid);
        gravity.Enabled = true;
        gravity.Inherent = true;
        entMan.EnsureComponent<ShuttleComponent>(grid);
        var physics = entMan.System<SharedPhysicsSystem>();
        var body = entMan.GetComponent<PhysicsComponent>(grid);
        physics.SetBodyType(grid, BodyType.Dynamic, body: body);
        physics.SetLinearDamping(grid, body, 0f);
        physics.SetAngularDamping(grid, body, 0f);
        return grid;
    }
}
