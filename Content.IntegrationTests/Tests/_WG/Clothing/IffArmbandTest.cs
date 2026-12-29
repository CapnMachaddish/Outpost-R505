using System.Linq;
using Content.Shared.Clothing.Components;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Clothing;

/// <summary>Every IFF strobe goes in the neck slot and both armband slots, and is drawn the same in each.</summary>
[TestFixture]
public sealed class IffArmbandTest
{
    private static readonly string[] Slots = { "neck", "leftarmband", "rightarmband" };

    private static readonly string[] Strobes =
    {
        "ClothingNeckIFFNeutral", "ClothingNeckIFFGreen", "ClothingNeckIFFRed", "ClothingNeckIFFBlue",
        "ClothingNeckIFFCyan", "ClothingNeckIFFOrange", "ClothingNeckIFFPurple",
    };

    [Test]
    public async Task StrobesGoOnTheArms()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var inventory = entMan.System<InventorySystem>();
            var wearer = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);

            Assert.Multiple(() =>
            {
                foreach (var id in Strobes)
                {
                    foreach (var slot in Slots)
                    {
                        var strobe = entMan.SpawnAttachedTo(id, map.GridCoords);
                        Assert.That(inventory.TryEquip(wearer, strobe, slot, silent: true), Is.True, $"{id} does not go in {slot}.");
                        Assert.That(Look(entMan, strobe, slot), Is.EqualTo(Look(entMan, strobe, "neck")), $"{id} is drawn differently in {slot}.");
                        entMan.DeleteEntity(strobe);
                    }
                }
            });

            entMan.DeleteEntity(wearer);
        });

        await pair.CleanReturnAsync();
    }

    private static string Look(IEntityManager entMan, EntityUid item, string slot)
    {
        var visuals = entMan.GetComponent<ClothingComponent>(item).ClothingVisuals;
        return visuals.TryGetValue(slot, out var layers)
            ? string.Join(", ", layers.Select(layer => $"{layer.State} {layer.Color} {layer.Shader}"))
            : "nothing";
    }
}
