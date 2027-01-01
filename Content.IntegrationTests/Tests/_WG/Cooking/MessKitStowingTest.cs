#nullable enable
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Cooking;

/// <summary>The mess kit packs into a MODsuit's compact storage, full, and never into another mess kit.</summary>
[TestFixture]
public sealed class MessKitStowingTest
{
    [Test]
    public async Task KitGoesInCompactModsuitStorage()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid suit = default, kit = default, other = default;

        await server.WaitPost(() =>
        {
            suit = entMan.SpawnAttachedTo("ClothingModsuitStandardPowerCell", map.GridCoords);
            kit = entMan.SpawnAttachedTo("WGMessKit", map.GridCoords);
            other = entMan.SpawnAttachedTo("WGMessKit", map.GridCoords);
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            var storage = entMan.System<SharedStorageSystem>();
            Assert.That(entMan.GetComponent<StorageComponent>(kit).Container.ContainedEntities, Is.Not.Empty, "The kit came empty.");
            Assert.That(entMan.HasComponent<StorageComponent>(suit), Is.True, "Precondition: the suit comes with compact storage.");
            Assert.That(storage.CanInsert(kit, other, out _), Is.False, "A mess kit went inside another.");
            Assert.That(storage.Insert(suit, kit, out _, playSound: false), Is.True, "The suit's compact storage refused a packed mess kit.");

            foreach (var uid in new[] { suit, other })
                entMan.DeleteEntity(uid);
        });

        await pair.CleanReturnAsync();
    }
}
