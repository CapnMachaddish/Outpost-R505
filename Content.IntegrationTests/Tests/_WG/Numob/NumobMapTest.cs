using Content.Server._WG.Numob;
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
