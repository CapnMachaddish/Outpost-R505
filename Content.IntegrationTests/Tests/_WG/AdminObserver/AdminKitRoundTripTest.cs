#nullable enable
using System.Linq;
using Content.Server._WG.AdminObserver;
using Content.Server.Station.Systems;
using Content.Shared._WG.AdminObserver;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Roles;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.AdminObserver;

/// <summary>An observer's kit comes back as it was left: slots, hands and where each item sat in the bag.</summary>
[TestFixture]
[TestOf(typeof(WGAdminObserverKitSystem))]
public sealed class AdminKitRoundTripTest
{
    [Test]
    public async Task LayoutSurvivesANewObserver()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var kit = server.System<WGAdminObserverKitSystem>();
        var store = server.System<WGAdminObserverStore>();
        var inventory = server.System<InventorySystem>();
        var hands = server.System<SharedHandsSystem>();
        var storage = server.System<SharedStorageSystem>();
        var gear = server.ProtoMan.Index(WGAdminObserverKitSystem.DefaultGear);

        var session = await AdminKitFixture.Admin(pair);
        var map = await pair.CreateTestMap();
        var first = await AdminKitFixture.Enter(pair, session, map.GridCoords);

        // A first observer gets the whole default kit.
        var expected = string.Empty;
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGAdminObserverComponent>(first).KitApplied);
            var carried = AdminKitFixture.Prototypes(kit.Snapshot(first, false));
            var wanted = gear.Equipment.Values.Concat(gear.Storage.Values.SelectMany(s => s)).Select(p => p.Id).ToList();

            // The kit is sorted into pouches, and a pouch brings what it is filled with.
            foreach (var id in wanted.ToList())
            {
                if (server.ProtoMan.Index<EntityPrototype>(id).TryComp<StorageFillComponent>(out var fill, entMan.ComponentFactory))
                    wanted.AddRange(fill.Contents.SelectMany(c => Enumerable.Repeat(c.PrototypeId!.Value.Id, c.Amount)));
            }

            Assert.That(wanted, Has.Count.GreaterThan(30), "The pouches should come filled.");
            Assert.That(carried, Is.EquivalentTo(wanted), "The default kit should all fit.");

            // Rearrange: one item to a pocket, one to a hand, one moved and turned inside the bag.
            Assert.That(inventory.TryGetSlotEntity(first, "back", out var bag));
            var bagStorage = entMan.GetComponent<StorageComponent>(bag!.Value);
            var stored = bagStorage.StoredItems.Keys.ToList();

            var pocketed = stored[0];
            Assert.That(inventory.TryEquip(first, pocketed, "pocket1", silent: true, force: true));
            Assert.That(hands.TryPickupAnyHand(first, stored[1], checkActionBlocker: false));

            var moved = bagStorage.StoredItems.Keys.Last();
            var before = bagStorage.StoredItems[moved];
            var placed = false;
            for (var y = 0; y < 12 && !placed; y++)
            {
                for (var x = 0; x < 30 && !placed; x++)
                {
                    var spot = new ItemStorageLocation(before.Rotation + Angle.FromDegrees(90), new Vector2i(x, y));
                    placed = spot.Position != before.Position
                             && storage.TrySetItemStorageLocation(moved, (bag.Value, bagStorage), spot);
                }
            }

            Assert.That(placed, "No free spot in the bag to move an item to.");
            Assert.That(bagStorage.StoredItems[moved], Is.Not.EqualTo(before));

            expected = AdminKitFixture.Text(kit.Snapshot(first, false));
        });

        // Leaving saves it and the observer goes.
        await AdminKitFixture.Leave(pair, session);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(first), "The observer should be deleted once left.");
            Assert.That(AdminKitFixture.Text(store.Get(session)!.Kit), Is.EqualTo(expected));
        });

        // The next one carries the same things in the same places.
        var second = await AdminKitFixture.Enter(pair, session, map.GridCoords);
        await server.WaitAssertion(() =>
        {
            Assert.That(AdminKitFixture.Text(kit.Snapshot(second, false)), Is.EqualTo(expected));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A container comes back with what was saved in it and nothing else, empty and partly emptied ones included. What
    /// it came filled with is saved even if it isn't a kit item, and below the last saved level its fill stays.
    /// </summary>
    [Test]
    public async Task ContainersComeBackAsTheyWereLeft()
    {
        const string emptied = "WGAdminKitPouchEngineering";
        const string thinned = "WGAdminKitPouchAccess";
        const string swapped = "WGAdminKitPouchMovement";
        const string tray = "WGAdminTechSurgeryTray";

        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var kit = server.System<WGAdminObserverKitSystem>();
        var inventory = server.System<InventorySystem>();
        var storage = server.System<SharedStorageSystem>();
        var spawning = server.System<StationSpawningSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            EntityUid Stored(EntityUid container, string id)
            {
                var found = entMan.GetComponent<StorageComponent>(container).StoredItems.Keys
                    .Where(e => entMan.GetComponent<MetaDataComponent>(e).EntityPrototype?.ID == id)
                    .ToList();
                Assert.That(found, Is.Not.Empty, $"There should be a {id} in {entMan.ToPrettyString(container)}.");
                return found[0];
            }

            EntityUid Bag(EntityUid observer)
            {
                Assert.That(inventory.TryGetSlotEntity(observer, "back", out var bag), "The observer should wear a satchel.");
                return bag!.Value;
            }

            int Count(EntityUid container) => entMan.GetComponent<StorageComponent>(container).StoredItems.Count;

            var first = entMan.SpawnAttachedTo(AdminKitFixture.Observer, map.GridCoords);
            spawning.EquipStartingGear(first, WGAdminObserverKitSystem.DefaultGear);
            var bag = Bag(first);

            foreach (var item in entMan.GetComponent<StorageComponent>(Stored(bag, emptied)).StoredItems.Keys.ToList())
            {
                entMan.DeleteEntity(item);
            }

            var access = Stored(bag, thinned);
            entMan.DeleteEntity(Stored(access, "EmagUnlimited"));
            entMan.DeleteEntity(Stored(access, "DoorRemoteAll"));
            var left = Count(access);

            // Two items go back in the other order, so each can sit where the fill puts the other.
            var movement = Stored(bag, swapped);
            var held = entMan.GetComponent<StorageComponent>(movement).StoredItems.Keys.Take(2).ToList();
            foreach (var item in held)
            {
                Assert.That(storage.Insert(bag, item, out _, playSound: false), "The satchel should have room for the moment.");
            }

            held.Reverse();
            foreach (var item in held)
            {
                Assert.That(storage.Insert(movement, item, out _, playSound: false), "The pouch should take its item back.");
            }

            // One tray straight in the satchel, short of a tool, and one a level deeper.
            var near = entMan.SpawnAttachedTo(tray, map.GridCoords);
            var tools = Count(near);
            Assert.That(tools, Is.GreaterThan(1), "The surgery tray should come filled.");
            Assert.That(storage.Insert(bag, near, out _, playSound: false), "The satchel should take the tray.");
            entMan.DeleteEntity(Stored(near, "Hemostat"));
            var deep = entMan.SpawnAttachedTo(tray, map.GridCoords);
            Assert.That(storage.Insert(Stored(bag, "WGAdminKitPouchFun"), deep, out _, playSound: false), "The pouch should take the tray.");

            var saved = kit.Snapshot(first, false);
            var second = entMan.SpawnAttachedTo(AdminKitFixture.Observer, map.GridCoords);
            var unplaced = kit.Restore(second, saved);
            var restored = Bag(second);

            Assert.Multiple(() =>
            {
                Assert.That(unplaced, Is.Empty, "Everything that fitted before should fit again.");
                Assert.That(AdminKitFixture.Text(kit.Snapshot(second, false)), Is.EqualTo(AdminKitFixture.Text(saved)), "The layout should be the one saved.");
                Assert.That(Count(Stored(restored, emptied)), Is.Zero, "A pouch saved empty should stay empty.");
                Assert.That(Count(Stored(restored, thinned)), Is.EqualTo(left), "A pouch saved partly empty should not be refilled.");
                Assert.That(Count(Stored(restored, tray)), Is.EqualTo(tools - 1), "The tray should have the tools that were left in it.");
                Assert.That(Count(Stored(Stored(restored, "WGAdminKitPouchFun"), tray)), Is.EqualTo(tools), "A tray too deep to be saved should come back filled.");
            });
        });

        await pair.CleanReturnAsync();
    }
}
