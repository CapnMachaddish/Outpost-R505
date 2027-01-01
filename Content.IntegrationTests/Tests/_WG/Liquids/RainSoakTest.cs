#nullable enable
using Content.IntegrationTests.Tests._WG.GroundCover;
using Content.Server._WG.Liquids;
using Content.Server.Storage.EntitySystems;
using Content.Shared._WG.WolfWeather;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Liquids;

/// <summary>Rain wakes a dehydrated carp or cube left in the open, and none that is stored or under a roof (report 2593).</summary>
[TestFixture]
[TestOf(typeof(WGRainSoakSystem))]
public sealed class RainSoakTest
{
    [Test]
    public async Task OnlyLooseItemsInTheOpenRehydrate()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid carp = default, cube = default, bloodCube = default, roofed = default, stored = default;

        await server.WaitAssertion(() =>
        {
            GroundCoverTest.LayOpenGround(pair, map.Grid);
            carp = entities.SpawnAttachedTo("DehydratedSpaceCarp", new EntityCoordinates(map.Grid, 1.5f, 1.5f));
            cube = entities.SpawnAttachedTo("MonkeyCube", new EntityCoordinates(map.Grid, -2.5f, 1.5f));
            bloodCube = entities.SpawnAttachedTo("AbominationCube", new EntityCoordinates(map.Grid, -4.5f, 1.5f));
            // The one roofed tile that LayOpenGround lays.
            roofed = entities.SpawnAttachedTo("MonkeyCube", new EntityCoordinates(map.Grid, 2.5f, 2.5f));

            var locker = entities.SpawnAttachedTo("LockerSteel", new EntityCoordinates(map.Grid, -2.5f, -4.5f));
            stored = entities.SpawnAttachedTo("MonkeyCube", new EntityCoordinates(map.Grid, -2.5f, -4.5f));
            Assert.That(server.System<EntityStorageSystem>().Insert(stored, locker), Is.True);
        });

        await pair.RunSeconds(15);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.Deleted(carp), Is.False, "The carp woke with no rain.");
            server.System<SharedWolfWeatherSystem>().SetWeather(map.MapUid, "WGRainHeavy", null, 0);
        });

        await pair.RunSeconds(5);
        await server.WaitAssertion(() => Assert.That(entities.Deleted(carp), Is.False, "The carp woke at the first drops."));

        await pair.RunSeconds(15);
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entities.Deleted(carp), Is.True, "Rain left the carp dry.");
                Assert.That(entities.Deleted(cube), Is.True, "Rain left the cube dry.");
                Assert.That(entities.Deleted(bloodCube), Is.False, "Rain woke a cube that needs blood.");
                Assert.That(entities.Deleted(roofed), Is.False, "It rained on the cube under a roof.");
                Assert.That(entities.Deleted(stored), Is.False, "It rained on the cube in a locker.");
            });
        });

        await pair.CleanReturnAsync();
    }
}
