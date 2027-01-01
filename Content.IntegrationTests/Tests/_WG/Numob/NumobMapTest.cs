using System.Numerics;
using Content.Server._WG.Numob;
using Content.Server.Shuttles.Components;
using Content.Shared.Projectiles;
using Content.Shared.Throwing;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>Numob searches and dropped weapons stay on their own map.</summary>
[TestFixture]
public sealed class NumobMapTest
{
    /// <summary>A stranded mob cannot seek air aboard its home ship on another map.</summary>
    [Test]
    public async Task SafeAirSearchIgnoresRemoteHome()
    {
        await using var pair = await PoolManager.GetServerClient();
        var home = await pair.CreateTestMap();
        var away = await pair.CreateTestMap();
        var server = pair.Server;
        var em = server.EntMan;
        EntityUid mob = default;
        await server.WaitPost(() =>
        {
            mob = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(away.MapUid, 10f, 10f));
            em.EnsureComponent<MobLeashComponent>(mob).HomeGrid = home.Grid.Owner;
            em.EnsureComponent<MobEvaComponent>(mob);
            em.EnsureComponent<MobRoomSenseComponent>(mob);
        });

        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            var eva = em.GetComponent<MobEvaComponent>(mob);
            Assert.That(eva.NextCheck, Is.GreaterThan(System.TimeSpan.Zero));
            Assert.That(eva.Errand, Is.EqualTo(MobEvaStage.None));

            var rooms = server.System<MobRoomsSystem>();
            var here = server.System<SharedTransformSystem>().GetMapCoordinates(mob);
            Assert.That(rooms.Detour(mob, here, here), Is.Zero);
            Assert.That(rooms.NoWay(mob, here, here), Is.False);
            Assert.That(server.System<NumobSystem>().TryGetHomeReach(mob, out _, out _), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A home grid or ship with no tiles yet gives no search circle, so an item search uses the mob's own range and never
    /// asks the lookup for a radius of 0.
    /// </summary>
    [Test]
    public async Task EmptyGridGivesNoSearchCircle()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var em = server.EntMan;
        await server.WaitAssertion(() =>
        {
            var numob = server.System<NumobSystem>();
            var empty = server.System<SharedMapSystem>().CreateGridEntity(map.MapId);

            var mob = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            em.EnsureComponent<MobLeashComponent>(mob).HomeGrid = empty.Owner;
            Assert.That(numob.TryGetHomeReach(mob, out _, out _), Is.False, "A home grid with no tiles gave a search circle.");

            em.EnsureComponent<ShuttleComponent>(empty);
            var aboard = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(empty, Vector2.Zero));
            // With no tile under it the mob is moved to the test grid at its spot, so keep it on the empty one.
            em.GetComponent<TransformComponent>(aboard).GridTraversal = false;
            server.System<SharedTransformSystem>().SetCoordinates(aboard, new EntityCoordinates(empty, Vector2.Zero));
            Assert.That(em.GetComponent<TransformComponent>(aboard).GridUid, Is.EqualTo(empty.Owner), "The mob is not aboard the empty ship.");
            Assert.That(numob.TryGetShipReach(aboard, out _, out _, out _), Is.False, "A ship with no tiles gave a search circle.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>An embedded knife drops when its target goes away, but goes away with a deleted map.</summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task EmbeddedKnifeFollowsMapLifetime(bool deleteMap)
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var em = server.EntMan;
        await server.WaitAssertion(() =>
        {
            var target = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            var knife = em.SpawnAttachedTo("SurvivalKnife", map.GridCoords);
            var thrown = em.EnsureComponent<ThrownItemComponent>(knife);
            em.EventBus.RaiseLocalEvent(knife, new ThrowDoHitEvent(knife, target, thrown));
            Assert.That(em.GetComponent<EmbeddableProjectileComponent>(knife).EmbeddedIntoUid, Is.EqualTo(target));

            em.DeleteEntity(deleteMap ? map.MapUid : target);
            Assert.That(em.EntityExists(knife), Is.EqualTo(!deleteMap));
            if (!deleteMap)
                Assert.That(em.GetComponent<EmbeddableProjectileComponent>(knife).EmbeddedIntoUid, Is.Null);
        });
        await pair.CleanReturnAsync();
    }
}
