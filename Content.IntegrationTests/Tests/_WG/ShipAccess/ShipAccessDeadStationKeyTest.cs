#nullable enable
using Content.Shared._WG.ShipAccess;
using Content.Shared.StationRecords;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.ShipAccess;

/// <summary>A card whose record's station is gone, such as a sold ship's crew card, carries no access key.</summary>
[TestFixture]
[TestOf(typeof(WGShipAccessSystem))]
public sealed class ShipAccessDeadStationKeyTest
{
    [Test]
    public async Task CardFromADeletedStationHasNoKey()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var access = server.System<WGShipAccessSystem>();

        await server.WaitAssertion(() =>
        {
            var station = entMan.SpawnEntity(null, MapCoordinates.Nullspace);
            var card = entMan.SpawnEntity(null, MapCoordinates.Nullspace);
            entMan.AddComponent<StationRecordKeyStorageComponent>(card);
            server.System<StationRecordKeyStorageSystem>().AssignKey(card, new StationRecordKey(7, station));

            Assert.That(access.TryGetKey(card, out var key), Is.True, "A card from a live station should have a key.");
            Assert.That(key.Id, Is.EqualTo(7u));

            // Before the fix this resolved the dead station and logged an error, which fails the pooled pair.
            entMan.DeleteEntity(station);
            Assert.That(access.TryGetKey(card, out _), Is.False, "A card from a deleted station should have no key.");
            entMan.DeleteEntity(card);
        });

        await pair.CleanReturnAsync();
    }
}
