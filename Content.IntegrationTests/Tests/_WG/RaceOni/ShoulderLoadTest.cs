#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client.Clickable;
using Content.Server._WG.BulkCargo;
using Content.Server._WG.Contracts;
using Content.Server._WG.RaceOni.ShoulderLoad;
using Content.Server.Storage.Components;
using Content.Server.Storage.EntitySystems;
using Content.Shared._WG.RaceOni.ShoulderLoad;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.ActionBlocker;
using Content.Shared.CombatMode;
using Content.Shared.Damage.Components;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Physics;
using Content.Shared.Standing;
using Content.Shared.Teleportation.Systems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._WG.RaceOni;

/// <summary>An Oni carries a closed crate on the shoulder, and the crate and all in it come through whatever happens to the Oni.</summary>
[TestFixture]
[TestOf(typeof(WGShoulderLoadSystem))]
public sealed class ShoulderLoadTest
{
    private const string Crate = "CrateGenericSteel";

    [Test]
    public async Task LiftsCarriesAndSetsDown()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        var system = server.System<WGShoulderLoadSystem>();
        var storage = server.System<EntityStorageSystem>();

        EntityUid oni = default, crate = default, tool = default;
        var speed = 0f;
        await server.WaitPost(() =>
        {
            oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, 0));
            crate = entMan.SpawnAttachedTo(Crate, OniTestFloor.At(map, 1));
            tool = entMan.SpawnAttachedTo("Crowbar", OniTestFloor.At(map, 1));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(storage.Insert(tool, crate), Is.True);
            speed = entMan.GetComponent<MovementSpeedModifierComponent>(oni).CurrentSprintSpeed;
            Assert.That(system.TryStart(Lifter(entMan, oni), crate), Is.True);
        });
        await pair.RunSeconds(2);
        await server.WaitAssertion(() => Assert.That(entMan.HasComponent<WGShoulderingComponent>(oni), Is.False, "lifted it too fast"));
        await pair.RunSeconds(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent<WGShoulderingComponent>(oni, out var carrying), Is.True, "never lifted it");
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<TransformComponent>(crate).ParentUid, Is.EqualTo(oni));
                Assert.That(entMan.GetComponent<HandsComponent>(oni).CountFreeHands(), Is.Zero);
                Assert.That(entMan.GetComponent<MovementSpeedModifierComponent>(oni).CurrentSprintSpeed, Is.EqualTo(speed * 0.6f).Within(0.05f));
                Assert.That(storage.TryOpenStorage(oni, crate), Is.False, "opened it on the shoulder");
                Assert.That(entMan.GetComponent<EntityStorageComponent>(crate).Contents.Contains(tool), Is.True);
            });

            Assert.That(system.TryPlace((oni, carrying!), OniTestFloor.At(map, 1)), Is.True);
            AssertOnFloor(entMan, map, oni, crate);
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<EntityStorageComponent>(crate).Contents.Contains(tool), Is.True, "lost what was inside");
                Assert.That(entMan.GetComponent<PhysicsComponent>(crate).CanCollide, Is.True);
                Assert.That(entMan.GetComponent<MovementSpeedModifierComponent>(oni).CurrentSprintSpeed, Is.EqualTo(speed).Within(0.05f));
            });
        });
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<HandsComponent>(oni).CountFreeHands(), Is.EqualTo(2));
            Assert.That(storage.TryOpenStorage(oni, crate), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NoFightingAndNoShield()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        var system = server.System<WGShoulderLoadSystem>();
        var blocker = server.System<ActionBlockerSystem>();
        var pulling = server.System<PullingSystem>();

        EntityUid oni = default, crate = default, other = default;
        await server.WaitPost(() =>
        {
            oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, 0));
            crate = entMan.SpawnAttachedTo(Crate, OniTestFloor.At(map, 1));
            other = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, -1));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(blocker.CanAttack(oni, other), Is.True);
            Assert.That(pulling.CanPull(oni, other), Is.True);
            Assert.That(system.TryLift(Lifter(entMan, oni), crate), Is.True);
            Assert.That(blocker.CanAttack(oni, other), Is.False, "fought with a crate on the shoulder");
            Assert.That(blocker.CanAttack(oni, other, disarm: true), Is.False, "shoved with a crate on the shoulder");
            Assert.That(pulling.CanPull(oni, other), Is.False, "grabbed with a crate on the shoulder");
        });
        await pair.RunTicksSync(5);

        // A shot at the pair meets the carrier, and a click on the crate is no click on it.
        await server.WaitAssertion(() =>
        {
            var from = server.System<SharedTransformSystem>().ToMapCoordinates(OniTestFloor.At(map, 3));
            var ray = new CollisionRay(from.Position, new Vector2(-1f, 0f), (int) CollisionGroup.BulletImpassable);
            var hits = server.System<SharedPhysicsSystem>().IntersectRay(map.MapId, ray, 4f, returnOnFirstHit: false).Select(hit => hit.HitEntity).ToList();
            Assert.That(hits, Does.Contain(oni));
            Assert.That(hits, Does.Not.Contain(crate));
        });
        await client.WaitAssertion(() => Assert.That(client.EntMan.HasComponent<ClickableComponent>(pair.ToClientUid(crate)), Is.False));

        await server.WaitAssertion(() =>
            Assert.That(system.SetDown((oni, entMan.GetComponent<WGShoulderingComponent>(oni))), Is.True));
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() => Assert.That(blocker.CanAttack(oni, other), Is.True));
        await client.WaitAssertion(() => Assert.That(client.EntMan.HasComponent<ClickableComponent>(pair.ToClientUid(crate)), Is.True));

        await pair.CleanReturnAsync();
    }

    [TestCase("open", "wg-oni-shoulder-refuse-open")]
    [TestCase("anchored", "wg-oni-shoulder-refuse-anchored")]
    [TestCase("contract", "wg-oni-shoulder-refuse-contract")]
    [TestCase("contract inside", "wg-oni-shoulder-refuse-contract")]
    [TestCase("bulk", "wg-oni-shoulder-refuse-contract")]
    [TestCase("someone inside", "wg-oni-shoulder-refuse-inside")]
    [TestCase("tired", "wg-oni-refuse-tired")]
    [TestCase("hand full", "wg-oni-refuse-hands")]
    [TestCase("nothing", null)]
    public async Task RefusesWithAReason(string trouble, string? expected)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        var system = server.System<WGShoulderLoadSystem>();
        var storage = server.System<EntityStorageSystem>();

        EntityUid oni = default, crate = default;
        await server.WaitPost(() =>
        {
            oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, 0));
            crate = entMan.SpawnAttachedTo(Crate, OniTestFloor.At(map, 1));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            switch (trouble)
            {
                case "open":
                    storage.OpenStorage(crate);
                    break;
                case "anchored":
                    Assert.That(server.System<SharedTransformSystem>().AnchorEntity(crate), Is.True);
                    break;
                case "contract":
                    entMan.EnsureComponent<WGContractItemComponent>(crate);
                    break;
                case "contract inside":
                    var parcel = entMan.SpawnAttachedTo("Crowbar", OniTestFloor.At(map, 1));
                    entMan.EnsureComponent<WGContractItemComponent>(parcel);
                    Assert.That(storage.Insert(parcel, crate), Is.True);
                    break;
                case "bulk":
                    entMan.EnsureComponent<WGBulkPurchasedComponent>(crate);
                    break;
                case "someone inside":
                    Assert.That(storage.Insert(entMan.SpawnAttachedTo("MobMouse", OniTestFloor.At(map, 1)), crate), Is.True);
                    break;
                case "tired":
                    entMan.GetComponent<StaminaComponent>(oni).StaminaDamage = 120f;
                    break;
                case "hand full":
                    Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(oni, entMan.SpawnAttachedTo("Crowbar", OniTestFloor.At(map, 0))), Is.True);
                    break;
            }

            Assert.That(system.CanLift(Lifter(entMan, oni), crate, out var reason), Is.EqualTo(expected == null));
            Assert.That(reason, Is.EqualTo(expected));
            Assert.That(system.TryLift(Lifter(entMan, oni), crate), Is.EqualTo(expected == null));
        });

        await pair.CleanReturnAsync();
    }

    [TestCase("down")]
    [TestCase("shoved")]
    [TestCase("hit")]
    [TestCase("put away")]
    [TestCase("deleted")]
    [TestCase("whisked off")]
    [TestCase("portal")]
    [TestCase("worn out")]
    public async Task ComesOffSafely(string how)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        var far = await pair.CreateTestMap();
        var system = server.System<WGShoulderLoadSystem>();
        var containers = server.System<SharedContainerSystem>();

        EntityUid oni = default, crate = default, tool = default, other = default;
        await server.WaitPost(() =>
        {
            oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, 0));
            other = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, 2));
            crate = entMan.SpawnAttachedTo(Crate, OniTestFloor.At(map, 1));
            tool = entMan.SpawnAttachedTo("Crowbar", OniTestFloor.At(map, 1));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<EntityStorageSystem>().Insert(tool, crate), Is.True);
            Assert.That(system.TryLift(Lifter(entMan, oni), crate), Is.True);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGShoulderingComponent>(oni), Is.True, "put it down by itself");
            switch (how)
            {
                case "down":
                    server.System<StandingStateSystem>().Down(oni);
                    break;
                case "shoved":
                    var shove = new DisarmedEvent(oni, other, 0f);
                    entMan.EventBus.RaiseLocalEvent(oni, ref shove);
                    break;
                case "hit":
                    var light = new WolfmedBodyHitEvent(14);
                    entMan.EventBus.RaiseLocalEvent(oni, ref light);
                    Assert.That(entMan.HasComponent<WGShoulderingComponent>(oni), Is.True, "a light hit knocked it off");
                    // What lands in the same tick is one blow.
                    var rest = new WolfmedBodyHitEvent(1);
                    entMan.EventBus.RaiseLocalEvent(oni, ref rest);
                    break;
                case "put away":
                    Assert.That(containers.Insert(oni, containers.EnsureContainer<Container>(other, "oni-test")), Is.True);
                    break;
                case "deleted":
                    entMan.DeleteEntity(oni);
                    break;
                case "whisked off":
                    server.System<SharedTransformSystem>().SetCoordinates(oni, far.GridCoords);
                    break;
                case "portal":
                    // Both ends nearer than the longest step that counts as walking.
                    var way = entMan.SpawnAttachedTo("PortalBlue", OniTestFloor.At(map, 1));
                    var end = entMan.SpawnAttachedTo("PortalRed", OniTestFloor.At(map, 3));
                    Assert.That(server.System<LinkedEntitySystem>().TryLink(way, end), Is.True);
                    server.System<SharedTransformSystem>().SetCoordinates(oni, OniTestFloor.At(map, 1));
                    // A body at rest touches nothing. One that walks in is awake.
                    server.System<SharedPhysicsSystem>().WakeBody(oni);
                    break;
                case "worn out":
                    entMan.GetComponent<StaminaComponent>(oni).StaminaDamage = 124.5f;
                    break;
            }
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityExists(crate), Is.True, "the crate is gone");
            if (how == "portal")
                Assert.That(entMan.GetComponent<TransformComponent>(oni).LocalPosition.X, Is.EqualTo(OniTestFloor.At(map, 3).X).Within(0.6f), "Precondition: it didn't go through.");
            AssertOnFloor(entMan, map, oni, crate);
            Assert.That(entMan.GetComponent<EntityStorageComponent>(crate).Contents.ContainedEntities.Single(), Is.EqualTo(tool));
        });

        await pair.CleanReturnAsync();
    }

    private static Entity<WGShoulderLifterComponent> Lifter(IEntityManager entMan, EntityUid oni)
    {
        return (oni, entMan.GetComponent<WGShoulderLifterComponent>(oni));
    }

    private static void AssertOnFloor(IEntityManager entMan, TestMapData map, EntityUid oni, EntityUid crate)
    {
        Assert.Multiple(() =>
        {
            Assert.That(entMan.GetComponent<TransformComponent>(crate).ParentUid, Is.EqualTo(map.Grid.Owner));
            Assert.That(entMan.HasComponent<WGShoulderedComponent>(crate), Is.False);
            Assert.That(entMan.HasComponent<WGShoulderingComponent>(oni), Is.False);
        });
    }
}
