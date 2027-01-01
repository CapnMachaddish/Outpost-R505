#nullable enable
using System.Linq;
using Content.Shared._WG.SafetyDepositBox;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Client.Timing;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.SafetyDepositBox;

/// <summary>
/// A client keeps what the server put in a deposit box and in the bags inside it, even while it knows neither where the
/// items sit nor what is in their solutions.
/// </summary>
[TestFixture]
[TestOf(typeof(SafetyDepositAllowListSystem))]
public sealed class SafetyDepositStateTest
{
    private const string BoxProto = "SafetyDepositBoxLarge";
    private const string BagProto = "WGTestDepositBag";
    private const string ShortProto = "WGTestDepositShort";
    private const string LongProto = "WGTestDepositLong";
    private const string RefusedProto = "WGTestDepositRefused";

    // Two cells, a gap, then one. Placed first-fit, the short item takes one of the two and leaves the long one no room.
    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  parent: BaseStorageItem
  id: {BagProto}
  components:
  - type: Item
    size: Normal
  - type: Storage
    maxItemSize: Small
    grid:
    - 0,0,1,0
    - 3,0,3,0

- type: entity
  parent: BaseItem
  id: {ShortProto}
  components:
  - type: Item
    size: Small
    shape:
    - 0,0,0,0

- type: entity
  parent: BaseItem
  id: {LongProto}
  components:
  - type: Item
    size: Small
    shape:
    - 0,0,1,0

- type: entity
  parent: BaseItem
  id: {RefusedProto}
  components:
  - type: Item
    size: Small
  - type: Contraband
";

    /// <summary>A packed bag in a box reaches a client as the server packed it.</summary>
    [Test]
    public async Task APackedBagInABoxReachesTheClient()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        EntityUid box = default, bag = default, shortItem = default, longItem = default;

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var storage = entMan.System<SharedStorageSystem>();
            box = entMan.SpawnAttachedTo(BoxProto, map.GridCoords);
            bag = entMan.SpawnAttachedTo(BagProto, map.GridCoords);
            shortItem = entMan.SpawnAttachedTo(ShortProto, map.GridCoords);
            longItem = entMan.SpawnAttachedTo(LongProto, map.GridCoords);
            var beaker = entMan.SpawnAttachedTo("Beaker", map.GridCoords);

            Assert.That(storage.InsertAt(bag, shortItem, new ItemStorageLocation(Angle.Zero, new Vector2i(3, 0)), out _, playSound: false),
                "Couldn't put the short item in the bag's far cell.");
            Assert.That(storage.Insert(bag, longItem, out _, playSound: false), "The long item didn't fit beside it.");
            Assert.That(storage.Insert(box, beaker, out _, playSound: false), "The box refused a beaker.");
            Assert.That(storage.Insert(box, bag, out _, playSound: false), "The box refused the bag.");
        });

        await pair.RunTicksSync(10);

        await client.WaitAssertion(() =>
        {
            var boxStorage = client.EntMan.GetComponent<StorageComponent>(pair.ToClientUid(box));
            var bagStorage = client.EntMan.GetComponent<StorageComponent>(pair.ToClientUid(bag));
            var items = new[] { pair.ToClientUid(shortItem), pair.ToClientUid(longItem) };

            Assert.That(boxStorage.Container.ContainedEntities, Has.Count.EqualTo(2), "The box holds something else on the client.");
            Assert.That(bagStorage.Container.ContainedEntities, Is.EquivalentTo(items), "The bag holds something else on the client.");
            Assert.That(bagStorage.StoredItems.Keys, Is.EquivalentTo(items), "The client doesn't know where the bag's items sit.");
            Assert.That(bagStorage.StoredItems[items[0]].Position, Is.EqualTo(new Vector2i(3, 0)), "The short item sits elsewhere on the client.");
        });

        await server.WaitPost(() => server.EntMan.DeleteEntity(box));
        await pair.RunTicksSync(5);
        await pair.CleanReturnAsync();
    }

    /// <summary>While server state is applied, nothing is thrown out of a bag into its box, and the box doesn't judge it.</summary>
    [Test]
    public async Task ApplyingStateMovesAndRefusesNothing()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var client = pair.Client;
        var map = await pair.CreateTestMap();

        await client.WaitAssertion(() =>
        {
            var entMan = client.EntMan;
            var containers = entMan.System<SharedContainerSystem>();
            var box = entMan.SpawnAttachedTo(BoxProto, map.CGridCoords);
            var bag = entMan.SpawnAttachedTo(BagProto, map.CGridCoords);
            var shortItem = entMan.SpawnAttachedTo(ShortProto, map.CGridCoords);
            var longItem = entMan.SpawnAttachedTo(LongProto, map.CGridCoords);
            var refused = entMan.SpawnAttachedTo(RefusedProto, map.CGridCoords);
            var boxContainer = entMan.GetComponent<StorageComponent>(box).Container;
            var bagContainer = entMan.GetComponent<StorageComponent>(bag).Container;

            Assert.That(containers.CanInsert(refused, boxContainer), Is.False, "Precondition: the box takes contraband.");

            using (client.ResolveDependency<IClientGameTiming>().StartStateApplicationArea())
            {
                Assert.That(containers.CanInsert(refused, boxContainer), "The box judged an item the server put in it.");
                containers.Insert(bag, boxContainer, force: true);
                containers.Insert(shortItem, bagContainer, force: true);
                containers.Insert(longItem, bagContainer, force: true);
            }

            Assert.That(bagContainer.ContainedEntities, Is.EquivalentTo(new[] { shortItem, longItem }), "The bag lost an item.");
            Assert.That(boxContainer.ContainedEntities, Is.EquivalentTo(new[] { bag }), "An item fell out of the bag into the box.");

            entMan.DeleteEntity(refused);
            entMan.DeleteEntity(box);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A solution entity without its component yet is left out, not an error.</summary>
    [Test]
    public async Task ASolutionStillLoadingIsLeftOut()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            var beaker = entMan.SpawnAttachedTo("Beaker", map.GridCoords);
            Assert.That(solutions.EnumerateSolutions(beaker).Count(), Is.EqualTo(1), "Precondition: the beaker has one solution.");
            Assert.That(solutions.TryGetSolution(beaker, "beaker", out var solution), "The beaker has no solution.");

            entMan.RemoveComponent<SolutionComponent>(solution!.Value.Owner);
            Assert.That(solutions.EnumerateSolutions(beaker).Count(), Is.Zero);

            entMan.DeleteEntity(beaker);
        });

        await pair.CleanReturnAsync();
    }
}
