using Content.Client.Mining;
using Content.IntegrationTests.Fixtures;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Mining;

/// <summary>Ore vision keeps the place of the last ping, whose grid can be deleted before the next one.</summary>
[TestFixture]
[TestOf(typeof(MiningOverlay))]
public sealed class MiningPingLocationTest : GameTest
{
    [Test]
    public async Task DeletedGridIsSkipped()
    {
        var map = await Pair.CreateTestMap();
        await RunTicksSync(5);

        // The pair fails the test on any logged error, which the lookup used to give on every frame.
        await Client.WaitAssertion(() =>
        {
            var overlay = new MiningOverlay();
            Assert.That(overlay.WGFindOre(map.CGridCoords, 5f), Is.True, "A ping on a known grid finds nothing.");

            var gone = CEntMan.Spawn(null, MapCoordinates.Nullspace);
            var ping = new EntityCoordinates(gone, 0f, 0f);
            CEntMan.DeleteEntity(gone);
            Assert.That(overlay.WGFindOre(ping, 5f), Is.False);
            Assert.That(overlay.WGFindOre(EntityCoordinates.Invalid, 5f), Is.False);
        });
    }
}
