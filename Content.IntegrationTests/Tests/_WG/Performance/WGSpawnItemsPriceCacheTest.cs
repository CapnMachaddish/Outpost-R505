#nullable enable
using Content.Server.Cargo.Systems;
using Content.Server.Storage.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>
/// Pricing something that spawns items on use spawned and deleted a sample of each item every time. A sampled
/// price is kept, so the second pricing spawns nothing and gives the same price.
/// </summary>
[TestFixture]
[TestOf(typeof(SpawnItemsOnUseSystem))]
public sealed class WGSpawnItemsPriceCacheTest
{
    [Test]
    public async Task SecondPricingSpawnsNoSample()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var pricing = server.System<PricingSystem>();

        await server.WaitAssertion(() =>
        {
            var bushel = entMan.SpawnEntity("MeatwheatBushel", MapCoordinates.Nullspace);
            var first = pricing.GetPrice(bushel);

            // Entity ids are handed out in order, so a sample spawned between the two probes would leave a gap.
            var before = entMan.SpawnEntity(null, MapCoordinates.Nullspace);
            var second = pricing.GetPrice(bushel);
            var after = entMan.SpawnEntity(null, MapCoordinates.Nullspace);

            Assert.That(second, Is.EqualTo(first), "The kept price changed.");
            Assert.That(after.Id, Is.EqualTo(before.Id + 1), "The second pricing spawned a sample.");

            entMan.DeleteEntity(bushel);
            entMan.DeleteEntity(before);
            entMan.DeleteEntity(after);
        });

        await pair.CleanReturnAsync();
    }
}
