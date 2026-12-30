using Content.Shared.Storage.EntitySystems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Xenoborgs;

/// <summary>
/// The xenoborg material bag takes circuit boards by components that exist. A whitelist naming a component that
/// doesn't logs an error the first time it is tried, which fails whatever test is running, EntityTest included.
/// </summary>
[TestFixture]
public sealed class XenoborgBagWhitelistTest
{
    [Test]
    public async Task BagTakesBoardsAndNothingElse()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var storage = entMan.System<SharedStorageSystem>();
            var bag = entMan.SpawnAttachedTo("XenoborgMaterialBag", map.GridCoords);

            foreach (var id in new[] { "AutolatheMachineCircuitboard", "CommsComputerCircuitboard", "DoorElectronics", "SheetSteel1" })
                Assert.That(storage.CanInsert(bag, entMan.SpawnAttachedTo(id, map.GridCoords), out _), Is.True, $"The bag refuses {id}.");

            foreach (var id in new[] { "Crowbar", "FoodBreadPlain" })
                Assert.That(storage.CanInsert(bag, entMan.SpawnAttachedTo(id, map.GridCoords), out _), Is.False, $"The bag takes {id}.");
        });

        await pair.CleanReturnAsync();
    }
}
