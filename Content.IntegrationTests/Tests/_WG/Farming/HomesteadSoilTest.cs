#nullable enable
using System.Linq;
using Content.Server.Botany.Components;
using Content.Shared.Construction.Components;
using Content.Shared.VendingMachines;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Farming;

/// <summary>Homestead Supply sells something to plant its seeds in.</summary>
[TestFixture]
public sealed class HomesteadSoilTest
{
    [Test]
    public async Task HomesteadSupplySellsFertileSoil()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var protos = server.ProtoMan;
            var factory = server.EntMan.ComponentFactory;
            var stock = protos.Index<VendingMachineInventoryPrototype>("WGHomesteadInventory").StartingInventory;
            var beds = stock.Keys
                .Select(id => protos.Index<EntityPrototype>(id).TryComp<FlatpackComponent>(out var pack, factory) ? pack.Entity : null)
                .Where(built => built != null)
                .Select(built => protos.Index(built!.Value).TryComp<PlantHolderComponent>(out var bed, factory) ? bed : null)
                .Where(bed => bed != null)
                .ToList();

            Assert.That(beds, Is.Not.Empty, "Homestead Supply sells seeds and nothing to plant them in.");
            Assert.That(beds, Has.All.Matches<PlantHolderComponent>(bed => bed.NutritionLevel > 0), "Its soil has nothing in it for a crop.");
        });

        await pair.CleanReturnAsync();
    }
}
