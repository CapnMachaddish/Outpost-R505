#nullable enable
using Content.Shared.VendingMachines;

namespace Content.IntegrationTests.Tests._WG.Clown;

/// <summary>Balloon animals need long balloons, which the CuddlyCritterVend sells without being emagged.</summary>
[TestFixture]
public sealed class BalloonStockTest
{
    [Test]
    public async Task CritterVendSellsLongBalloons()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var inventory = server.ProtoMan.Index<VendingMachineInventoryPrototype>("CuddlyCritterVendInventory");
            Assert.That(inventory.StartingInventory.Keys, Does.Contain("BoxBalloon"));
        });

        await pair.CleanReturnAsync();
    }
}
