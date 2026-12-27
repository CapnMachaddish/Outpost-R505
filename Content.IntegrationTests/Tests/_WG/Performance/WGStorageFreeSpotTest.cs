#nullable enable
using Content.Shared.Item;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>The free spot found for an item is the first one the square-by-square check allows.</summary>
[TestFixture]
[TestOf(typeof(SharedStorageSystem))]
public sealed class WGStorageFreeSpotTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGTestFreeSpotBox
  components:
  - type: Storage
    maxItemSize: Ginormous
    grid:
    - 0,0,6,3
    - 0,4,2,5
  - type: ContainerContainer
    containers:
      storagebase: !type:Container
        ents: []

- type: entity
  id: WGTestFreeSpotCorner
  components:
  - type: Item
    size: Normal
    shape:
    - 0,0,1,0
    - 0,1,0,2

- type: entity
  id: WGTestFreeSpotBar
  components:
  - type: Item
    size: Normal
    shape:
    - 0,0,2,0
";

    [Test]
    public async Task FindsTheFirstSpotThatFits()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var storage = server.System<SharedStorageSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var box = entMan.SpawnAttachedTo("WGTestFreeSpotBox", map.GridCoords);
            var comp = entMan.GetComponent<StorageComponent>(box);
            var stored = 0;
            for (var i = 0; i < 20; i++)
            {
                var item = entMan.SpawnAttachedTo(i % 2 == 0 ? "WGTestFreeSpotCorner" : "WGTestFreeSpotBar", map.GridCoords);
                var itemComp = entMan.GetComponent<ItemComponent>(item);
                var found = storage.TryGetAvailableGridSpace((box, comp), (item, itemComp), out var spot);
                var expected = Search(storage, (box, comp), (item, itemComp));
                Assert.That(spot, Is.EqualTo(expected), $"Item {i} got another spot.");
                Assert.That(storage.Insert(box, item, out _, storageComp: comp, playSound: false), Is.EqualTo(found));
                if (found)
                    stored++;
                else
                    entMan.DeleteEntity(item);
            }

            Assert.That(stored, Is.InRange(3, 19), "The box should take some items and fill up.");
            entMan.DeleteEntity(box);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The search as it was: every square, every turn, asked of every stored item.</summary>
    private static ItemStorageLocation? Search(SharedStorageSystem storage, Entity<StorageComponent?> box, Entity<ItemComponent?> item)
    {
        var bounds = box.Comp!.Grid.GetBoundingBox();
        for (var y = bounds.Bottom; y <= bounds.Top; y++)
        {
            for (var x = bounds.Left; x <= bounds.Right; x++)
            {
                for (var turn = 0; turn < 4; turn++)
                {
                    var location = new ItemStorageLocation(Angle.FromDegrees(90 * turn), new Vector2i(x, y));
                    if (storage.ItemFitsInGridLocation(item, box, location))
                        return location;
                }
            }
        }

        return null;
    }
}
