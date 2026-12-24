#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client._WG.Perch;
using Content.IntegrationTests.Tests._WG.RaceFelinid;
using Content.Server.Storage.EntitySystems;
using Content.Shared._WG.Perch;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.ActionBlocker;
using Content.Shared.Buckle;
using Content.Shared.CombatMode;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Gravity;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Standing;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Dynamics;
using Robust.Shared.Physics.Events;
using ServerPerchSystem = Content.Server._WG.Perch.WGPerchSystem;

namespace Content.IntegrationTests.Tests._WG.Perch;

/// <summary>Someone on a perch stays there, can't fight, is no harder to hit, and comes down where they went up.</summary>
[TestFixture]
[TestOf(typeof(ServerPerchSystem))]
public sealed class PerchTest
{
    private const string Cat = "MobFelinid";
    private const string Closet = "ClosetSteelBase";

    [Test]
    public async Task SitsAndLands()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        var perch = entMan.System<ServerPerchSystem>();
        var blocker = entMan.System<ActionBlockerSystem>();
        var from = new EntityCoordinates(grid, 1.5f, 2.5f);

        EntityUid cat = default, other = default, closet = default, item = default;
        await server.WaitAssertion(() =>
        {
            FelinidTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid);
            closet = FelinidTestKit.Place(entMan, grid, Closet, 2, 2);
            cat = FelinidTestKit.PlaceBody(entMan, grid, Cat, 1, 2);
            other = FelinidTestKit.PlaceBody(entMan, grid, Cat, 2, 1);
            item = FelinidTestKit.Place(entMan, grid, "DrinkMug", 0, 0);

            Assert.That(blocker.CanAttack(cat), Is.True);
            Assert.That(perch.TrySit(cat, item, from), Is.False, "sat on a mug");
            Assert.That(perch.TrySit(cat, closet, from), Is.True);
            Assert.That(perch.TrySit(other, closet), Is.False, "two sat on one closet");
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGPerchedComponent>(cat), Is.True, "pushed off by the closet");
            Assert.That(blocker.CanMove(cat), Is.False);
            Assert.That(blocker.CanAttack(cat), Is.False);
            Assert.That(blocker.CanThrow(cat, item), Is.False);
            Assert.That(blocker.CanInteract(cat, other), Is.True, "it can still use its hands");
            Assert.That(entMan.HasComponent<RequireProjectileTargetComponent>(closet), Is.True, "the closet shields it from shots");

            Assert.That(perch.Leave(cat), Is.True);
            Assert.That((entMan.GetComponent<TransformComponent>(cat).LocalPosition - from.Position).Length(), Is.LessThan(0.01f),
                "it came down somewhere else than it went up");
            Assert.That(blocker.CanMove(cat), Is.True);
            Assert.That(entMan.HasComponent<WGPerchTakenComponent>(closet), Is.False);
            Assert.That(entMan.HasComponent<RequireProjectileTargetComponent>(closet), Is.False, "the closet lets shots past for good");

            // Opening it tips the sitter off, and an open one is no perch.
            Assert.That(perch.TrySit(cat, closet, from), Is.True);
            entMan.System<EntityStorageSystem>().OpenStorage(closet);
            Assert.That(entMan.HasComponent<WGPerchedComponent>(cat), Is.False);
            Assert.That(perch.TrySit(cat, closet, from), Is.False);

            // What blocks the view is no perch, nobody is buckled straight off one, and one destroyed under a sitter
            // leaves them on the floor.
            var shelf = FelinidTestKit.Place(entMan, grid, "Bookshelf", 2, 3);
            Assert.That(perch.TrySit(cat, shelf, from), Is.False, "sat on something it can see past only from up there");
            entMan.DeleteEntity(shelf);
            var locker = FelinidTestKit.Place(entMan, grid, Closet, 2, 3);
            var chair = FelinidTestKit.Place(entMan, grid, "Chair", 1, 3);
            Assert.That(perch.TrySit(cat, locker, from), Is.True);
            Assert.That(entMan.System<SharedBuckleSystem>().TryBuckle(cat, cat, chair), Is.False);
            Assert.That(entMan.HasComponent<WGPerchedComponent>(cat), Is.True);
            entMan.DeleteEntity(locker);
            Assert.That(entMan.EntityExists(cat), Is.True);
            Assert.That(entMan.HasComponent<WGPerchedComponent>(cat), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WallsStayAndAimedShotsHit()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        var perch = entMan.System<ServerPerchSystem>();

        await server.WaitAssertion(() =>
        {
            FelinidTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid);
            var closet = FelinidTestKit.Place(entMan, grid, Closet, 2, 2);
            var window = FelinidTestKit.Place(entMan, grid, "WindowDirectional", 2, 2);
            var wall = FelinidTestKit.Place(entMan, grid, "WallSolid", 3, 2);
            var cat = FelinidTestKit.PlaceBody(entMan, grid, Cat, 1, 2);
            var shot = FelinidTestKit.Place(entMan, grid, "BulletDebug", 0, 0);
            Assert.That(perch.TrySit(cat, closet), Is.True);

            var body = entMan.GetComponent<PhysicsComponent>(cat);
            var fixtures = entMan.GetComponent<FixturesComponent>(cat).Fixtures;
            var aim = fixtures[SharedWGPerchSystem.AimFixture];
            var own = fixtures["fix1"];

            Assert.That(Passes(closet, own), Is.True, "the closet pushes its sitter off");
            Assert.That(Passes(window, own), Is.False, "a sitter goes through a window");
            Assert.That(Passes(wall, own), Is.False, "a sitter goes through a wall");
            Assert.That(Passes(wall, aim), Is.True, "a wall runs into what is there for shots");
            Assert.That(Passes(shot, own), Is.False, "shots pass a sitter by");
            Assert.That(Passes(shot, aim), Is.True, "a shot aimed elsewhere hits the wider target");

            var target = entMan.EnsureComponent<TargetedProjectileComponent>(shot);
            typeof(TargetedProjectileComponent).GetField(nameof(TargetedProjectileComponent.Target))!.SetValue(target, cat);
            Assert.That(Passes(shot, aim), Is.False, "a shot aimed at where they are drawn misses");

            perch.Leave(cat);
            Assert.That(fixtures.ContainsKey(SharedWGPerchSystem.AimFixture), Is.False);

            bool Passes(EntityUid other, Fixture ours)
            {
                var ev = new PreventCollideEvent(cat, other, body, entMan.GetComponent<PhysicsComponent>(other), ours,
                    entMan.GetComponent<FixturesComponent>(other).Fixtures.Values.First());
                entMan.EventBus.RaiseLocalEvent(cat, ref ev);
                return ev.Cancelled;
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ShakenAndKnockedOff()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        var perch = entMan.System<ServerPerchSystem>();
        var standing = entMan.System<StandingStateSystem>();

        EntityUid cat = default, human = default, closet = default;
        await server.WaitAssertion(() =>
        {
            FelinidTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid);
            closet = FelinidTestKit.Place(entMan, grid, Closet, 2, 2);
            cat = FelinidTestKit.PlaceBody(entMan, grid, Cat, 1, 2);
            human = FelinidTestKit.PlaceBody(entMan, grid, "MobHuman", 3, 2);
            Assert.That(perch.TrySit(cat, closet), Is.True);
            Assert.That(perch.TryShake((closet, entMan.GetComponent<WGPerchTakenComponent>(closet)), cat), Is.False, "it shook itself off");
            Assert.That(perch.TryShake((closet, entMan.GetComponent<WGPerchTakenComponent>(closet)), human), Is.True);
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() => Assert.That(entMan.HasComponent<WGPerchedComponent>(cat), Is.True, "off before the shaking was done"));
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGPerchedComponent>(cat), Is.False, "shaking did nothing");
            Assert.That(standing.IsDown(cat), Is.False, "a cat lands on its feet");

            // A shove takes it off, and what it held out of its hand.
            var hands = entMan.System<SharedHandsSystem>();
            var mug = FelinidTestKit.Place(entMan, grid, "DrinkMug", 2, 1);
            Assert.That(perch.TrySit(cat, closet), Is.True);
            Assert.That(hands.TryPickupAnyHand(cat, mug), Is.True);
            var shove = new DisarmedEvent(cat, human, 0f);
            entMan.EventBus.RaiseLocalEvent(cat, ref shove);
            Assert.That(entMan.HasComponent<WGPerchedComponent>(cat), Is.False, "it can't be shoved off");
            Assert.That(hands.IsHolding(cat, mug), Is.False, "nobody can be disarmed on a perch");

            // A race that is knocked off by hits, and lies there after.
            entMan.System<SharedGodmodeSystem>().DisableGodmode(cat);
            var percher = entMan.GetComponent<WGPercherComponent>(cat);
            Hit(30);
            Assert.That(perch.TrySit(cat, closet), Is.True);
            Hit(30);
            Assert.That(entMan.HasComponent<WGPerchedComponent>(cat), Is.True, "a hit knocked off a race that hits don't");
            percher.HitToFall = 10;
            percher.FallKnockdown = TimeSpan.FromSeconds(2);
            Hit(5);
            Assert.That(entMan.HasComponent<WGPerchedComponent>(cat), Is.True, "a scratch knocked it off");
            Hit(10);
            Assert.That(entMan.HasComponent<WGPerchedComponent>(cat), Is.False);
            Assert.That(standing.IsDown(cat), Is.True);
        });

        await pair.CleanReturnAsync();

        void Hit(int damage)
        {
            var hit = new WolfmedBodyHitEvent(damage);
            entMan.EventBus.RaiseLocalEvent(cat, ref hit);
        }
    }

    [Test]
    public async Task DrawnAboveItForOneFrameAtATime()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var perch = entMan.System<ServerPerchSystem>();

        EntityUid cat = default;
        await server.WaitAssertion(() =>
        {
            FelinidTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid);
            // Without it the body bobs up and down, which moves its sprite as well.
            var gravity = entMan.EnsureComponent<GravityComponent>(map.Grid.Owner);
            gravity.Enabled = true;
            entMan.Dirty(map.Grid.Owner, gravity);
            var closet = FelinidTestKit.Place(entMan, map.Grid.Owner, Closet, 2, 2);
            cat = FelinidTestKit.PlaceBody(entMan, map.Grid.Owner, Cat, 1, 2);
            server.PlayerMan.SetAttachedEntity(pair.Player!, cat);
            Assert.That(perch.TrySit(cat, closet), Is.True);
        });
        await pair.RunTicksSync(10);

        var raise = 0f;
        var depth = 0;
        await client.WaitAssertion(() =>
        {
            var uid = pair.ToClientUid(cat);
            var sprite = client.EntMan.GetComponent<SpriteComponent>(uid);
            raise = client.EntMan.GetComponent<WGPerchedComponent>(uid).Raise;
            depth = sprite.DrawDepth;
            Assert.That(raise, Is.GreaterThan(0f));

            // Between two frames, take the raise off and end any bob begun before the client knew of the gravity.
            client.EntMan.System<WGPerchRestoreSystem>().FrameUpdate(0f);
            client.EntMan.System<AnimationPlayerSystem>().Stop(uid, client.EntMan.GetComponent<FloatingVisualsComponent>(uid).AnimationKey);
            client.EntMan.System<SpriteSystem>().SetOffset((uid, sprite), Vector2.Zero);
        });

        // The client draws a frame each tick.
        await pair.RunTicksSync(5);
        await client.WaitAssertion(() =>
        {
            var sprite = client.EntMan.GetComponent<SpriteComponent>(pair.ToClientUid(cat));
            Assert.That((sprite.Offset - new Vector2(0f, raise)).Length(), Is.LessThan(0.001f),
                "not drawn above the closet, or higher with each frame");
            Assert.That(sprite.DrawDepth, Is.EqualTo(depth));
        });

        await server.WaitPost(() => perch.Leave(cat));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            var uid = pair.ToClientUid(cat);
            Assert.That(client.EntMan.HasComponent<WGPerchedComponent>(uid), Is.False);
            Assert.That(client.EntMan.GetComponent<SpriteComponent>(uid).Offset.Length(), Is.LessThan(0.001f), "still drawn in the air");
        });
        await pair.CleanReturnAsync();
    }
}
