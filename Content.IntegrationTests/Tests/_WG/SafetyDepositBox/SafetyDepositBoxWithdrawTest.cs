#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Liquids;
using Content.Server._WG.SafetyDepositBox;
using Content.Server.Database;
using Content.Server.DeviceNetwork.Systems;
using Content.Server.GameTicking;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.Liquids;
using Content.Shared._WG.SafetyDepositBox.Components;
using Content.Shared._WG.SafetyDepositBox.Events;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Mind;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Timing;
using Robust.Shared.Containers;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.SafetyDepositBox;

/// <summary>
/// A withdrawal hands back all it can and always clears the record: an item the box no longer takes is put down at
/// the box, an item that won't load is skipped, and neither lets the box be withdrawn a second time.
/// </summary>
[TestFixture]
[TestOf(typeof(SafetyDepositBoxSystem))]
public sealed class SafetyDepositBoxWithdrawTest
{
    private const string ConsoleProto = "SafetyDepositConsole";
    private const string BoxProto = "WGSafetyDepositWithdrawTestBox";
    private const string PlayerProto = "MobHuman";
    private const string ChangedProto = "Crowbar";
    private const string KeptProto = "Wrench";
    private const string RefusedProto = "WGSafetyDepositWithdrawTestRefused";
    private const string MonitorProto = "HandheldCrewMonitor";
    private const string MissingProto = "WGSafetyDepositWithdrawTestRemoved";
    private const string DelayedProto = "WGSafetyDepositWithdrawTestDelayed";
    private const string PouchProto = "WGSafetyDepositWithdrawTestPouch";
    private const string DelayedChildProto = "WGSafetyDepositWithdrawTestDelayedChild";
    private const string PebbleProto = "WGSafetyDepositWithdrawTestPebble";
    private const string SquareProto = "WGSafetyDepositWithdrawTestSquare";

    private static readonly string[] ItemProtos = { ChangedProto, KeptProto };

    // The box's blacklist is the test's own. It has no SafetyDepositBox component, which the system adds on
    // withdrawal, so sweeps over the real boxes skip it. StorageSizeArbitrageTest sweeps test prototypes too, so the
    // box is as big as the items it takes.
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGSafetyDepositWithdrawTestBox
  parent: BaseStorageItem
  components:
  - type: Item
    size: Normal
  - type: Storage
    maxItemSize: Normal
    grid:
    - 0,0,3,3
    blacklist:
      tags:
      - SafetyDepositBlacklist
  - type: Tag
    tags:
    - SafetyDepositBox

- type: entity
  id: WGSafetyDepositWithdrawTestRefused
  parent: Crowbar
  components:
  - type: Tag
    tags:
    - SafetyDepositBlacklist

- type: entity
  id: WGSafetyDepositWithdrawTestDelayed
  parent: Crowbar
  components:
  - type: UseDelay
    delay: 1

- type: entity
  id: WGSafetyDepositWithdrawTestPouch
  parent: BaseStorageItem
  components:
  - type: Item
    size: Small
  - type: Storage
    maxItemSize: Tiny
    grid:
    - 0,0,0,0

- type: entity
  id: WGSafetyDepositWithdrawTestDelayedChild
  parent: BaseItem
  components:
  - type: Item
    size: Tiny
  - type: UseDelay
    delay: 1

- type: entity
  id: WGSafetyDepositWithdrawTestPebble
  parent: BaseItem
  components:
  - type: Item
    size: Tiny

- type: entity
  id: WGSafetyDepositWithdrawTestSquare
  parent: BaseItem
  components:
  - type: Item
    size: Normal
    shape:
    - 0,0,2,2
";

    [Test]
    public async Task RefusedItemIsLeftAtTheBox()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var bench = await Bench.Create(pair);
        var server = pair.Server;
        var entMan = bench.EntMan;

        // The stored crowbar's prototype is one the box refuses by the time it comes out, as after a port that makes
        // a stored item contraband.
        var boxId = await bench.DepositBox();
        await bench.ChangeSavedProto(boxId, RefusedProto);

        await bench.Send(new SafetyDepositWithdrawMessage(boxId));

        var boxes = await bench.BoxesInWorld(boxId);
        Assert.That(boxes, Has.Count.EqualTo(1), "The withdrawal didn't hand out exactly one box.");
        Assert.That(await bench.ItemCount(boxes[0]), Is.EqualTo(ItemProtos.Length - 1),
            "The item the box still takes didn't come out in it.");

        var left = await bench.StoredItems(RefusedProto);
        Assert.That(left, Has.Count.EqualTo(1), "The item the box refuses was deleted.");

        await server.WaitAssertion(() =>
        {
            var xformSys = entMan.System<SharedTransformSystem>();
            Assert.That(entMan.System<SharedContainerSystem>().IsEntityInContainer(left[0]), Is.False,
                "The refused item isn't on the floor.");
            Assert.That(xformSys.GetMapCoordinates(left[0]).InRange(xformSys.GetMapCoordinates(boxes[0]), 0.5f), Is.True,
                "The refused item isn't at the box.");
        });

        var after = await bench.Db.GetSafetyDepositBox(boxId);
        Assert.That(after!.Items, Is.Empty, "The database still holds the items of a box that is in the world.");
        Assert.That(after.LastWithdrawn, Is.Not.Null, "The box isn't marked as withdrawn.");

        await bench.Send(new SafetyDepositWithdrawMessage(boxId));
        Assert.That(await bench.BoxesInWorld(boxId), Has.Count.EqualTo(1), "The box came out a second time.");
        Assert.That(await bench.StoredItems(RefusedProto), Has.Count.EqualTo(1), "The refused item came out a second time.");

        await bench.Db.DeleteSafetyDepositBox(boxId);
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Saved cooldowns hold the old round's clock; a withdrawn item and what it holds come out ready to use.
    /// </summary>
    [Test]
    public async Task WithdrawnItemsKeepNoCooldown()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var bench = await Bench.Create(pair);
        var server = pair.Server;
        var entMan = bench.EntMan;
        var delays = entMan.System<UseDelaySystem>();

        void LongCooldown(EntityUid uid)
        {
            var delay = entMan.GetComponent<UseDelayComponent>(uid);
            delays.SetLength((uid, delay), TimeSpan.FromHours(1));
            delays.TryResetDelay((uid, delay));
            Assert.That(delays.IsDelayed((uid, delay)), "The test cooldown didn't start.");
        }

        var boxId = await bench.DepositBox(new[] { DelayedProto, PouchProto }, item =>
        {
            if (entMan.HasComponent<UseDelayComponent>(item))
                LongCooldown(item);
            if (!entMan.TryGetComponent<StorageComponent>(item, out var pouch))
                return;
            var child = entMan.SpawnAttachedTo(DelayedChildProto, bench.Coords);
            LongCooldown(child);
            Assert.That(entMan.System<SharedStorageSystem>().Insert(item, child, out _, storageComp: pouch, playSound: false));
        });

        await bench.Send(new SafetyDepositWithdrawMessage(boxId));

        var tools = await bench.StoredItems(DelayedProto);
        var pouches = await bench.StoredItems(PouchProto);
        Assert.That(tools, Has.Count.EqualTo(1), "The tool didn't come out.");
        Assert.That(pouches, Has.Count.EqualTo(1), "The pouch didn't come out.");

        await server.WaitAssertion(() =>
        {
            Assert.That(delays.IsDelayed(tools[0]), Is.False, "The withdrawn tool is still on its saved cooldown.");
            var contents = entMan.GetComponent<StorageComponent>(pouches[0]).Container.ContainedEntities;
            Assert.That(contents, Has.Count.EqualTo(1), "The pouch lost what it held.");
            Assert.That(delays.IsDelayed(contents[0]), Is.False, "The item inside the pouch is still on its saved cooldown.");
        });

        await bench.Db.DeleteSafetyDepositBox(boxId);
        await pair.CleanReturnAsync();
    }

    /// <summary>A stain must survive storage without losing the item or its enclosing pouch.</summary>
    [Test]
    public async Task BloodyItemsSurviveDepositLooseAndInsideAPouch()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var bench = await Bench.Create(pair);
        var em = bench.EntMan;
        var coats = em.System<WGCoatingSystem>();
        var boxId = await bench.DepositBox(new[] { PebbleProto, PouchProto }, item =>
        {
            if (em.HasComponent<StorageComponent>(item))
            {
                var child = em.SpawnAttachedTo(PebbleProto, bench.Coords);
                Assert.That(em.System<SharedStorageSystem>().Insert(item, child, out _, playSound: false));
                item = child;
            }
            coats.Stain(item, Color.Red, WGFinish.Blood, 0.5f, "Blood");
            Assert.That(em.GetComponent<WGCoatingComponent>(item).Visible.Finish, Is.EqualTo(WGFinish.Blood));
        });

        await bench.Send(new SafetyDepositWithdrawMessage(boxId));
        var loose = await bench.StoredItems(PebbleProto);
        var pouches = await bench.StoredItems(PouchProto);
        Assert.That(loose, Has.Count.EqualTo(1));
        Assert.That(pouches, Has.Count.EqualTo(1));
        await pair.Server.WaitAssertion(() =>
        {
            var child = em.GetComponent<StorageComponent>(pouches[0]).Container.ContainedEntities.Single();
            foreach (var item in new[] { loose[0], child })
            {
                var coat = em.GetComponent<WGCoatingComponent>(item);
                Assert.That(coat.Own.Finish, Is.EqualTo(WGFinish.Blood));
                Assert.That(coat.Own.Coverage, Is.EqualTo(0.5f));
                Assert.That(coat.Own.WetUntil, Is.GreaterThan(pair.Server.ResolveDependency<IGameTiming>().CurTime));
                Assert.That(coat.Visible, Is.EqualTo(coat.Own));
                Assert.That(coat.Reagent, Is.EqualTo("Blood"));
                coats.Wash(item);
                Assert.That(em.HasComponent<WGCoatingComponent>(item), Is.False);
            }
        });
        await bench.Db.DeleteSafetyDepositBox(boxId);
        await pair.CleanReturnAsync();
    }

    /// <summary>A stored device joins its network again, which map init does only once in an item's life.</summary>
    [Test]
    public async Task WithdrawnDevicesRejoinTheirNetwork()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var bench = await Bench.Create(pair);

        var boxId = await bench.DepositBox(new[] { MonitorProto });
        await bench.Send(new SafetyDepositWithdrawMessage(boxId));

        var monitors = await bench.StoredItems(MonitorProto);
        Assert.That(monitors, Has.Count.EqualTo(1), "The crew monitor didn't come out.");
        await pair.Server.WaitAssertion(() =>
            Assert.That(bench.EntMan.System<DeviceNetworkSystem>().IsDeviceConnected(monitors[0], null), Is.True,
                "The withdrawn crew monitor isn't on its network, so it hears nothing from the server."));

        await bench.Db.DeleteSafetyDepositBox(boxId);
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Items packed around a big one come back where they were, so the big one still fits however they load.
    /// </summary>
    [Test]
    public async Task WithdrawnItemsKeepTheirPlaces()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var bench = await Bench.Create(pair);
        var server = pair.Server;
        var entMan = bench.EntMan;
        var square = new ItemStorageLocation(Angle.Zero, new Vector2i(1, 1));

        // The pebbles go in first, down the left edge and along the top, then the square in the corner they leave.
        // Put back in that order wherever they first fit, the pebbles take the top two rows and the square has no room.
        var boxId = await bench.DepositBox(new[] { PebbleProto, PebbleProto, PebbleProto, PebbleProto, PebbleProto,
            PebbleProto, PebbleProto, SquareProto }, fill: (box, storage) =>
        {
            var at = new List<Vector2i>();
            for (var y = 0; y < 4; y++)
                at.Add(new Vector2i(0, y));
            for (var x = 1; x < 4; x++)
                at.Add(new Vector2i(x, 0));

            foreach (var position in at)
            {
                var pebble = entMan.SpawnAttachedTo(PebbleProto, bench.Coords);
                Assert.That(storage.InsertAt(box, pebble, new ItemStorageLocation(Angle.Zero, position), out _, playSound: false),
                    $"A pebble didn't go in at {position}.");
            }

            var big = entMan.SpawnAttachedTo(SquareProto, bench.Coords);
            Assert.That(storage.InsertAt(box, big, square, out _, playSound: false), "The square didn't go in.");
        });

        await bench.Send(new SafetyDepositWithdrawMessage(boxId));

        var boxes = await bench.BoxesInWorld(boxId);
        Assert.That(boxes, Has.Count.EqualTo(1), "The withdrawal didn't hand out exactly one box.");
        Assert.That(await bench.ItemCount(boxes[0]), Is.EqualTo(8), "Not everything came back in the box.");

        var squares = await bench.StoredItems(SquareProto);
        Assert.That(squares, Has.Count.EqualTo(1), "The square didn't come out.");
        await server.WaitAssertion(() =>
        {
            var storage = entMan.GetComponent<StorageComponent>(boxes[0]);
            Assert.That(storage.StoredItems.TryGetValue(squares[0], out var location), "The square isn't in the box.");
            Assert.That(location.Position, Is.EqualTo(square.Position), "The square came back somewhere else.");
            Assert.That(entMan.HasComponent<SafetyDepositSlotComponent>(squares[0]), Is.False,
                "The square kept its saved place after it was put back.");
        });

        await bench.Db.DeleteSafetyDepositBox(boxId);
        await pair.CleanReturnAsync();
    }

    /// <summary>A failed item save must leave the entire box in the console for a safe retry.</summary>
    [Test]
    public async Task FailedSaveLeavesBoxAndContentsInConsole()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var bench = await Bench.Create(pair);
        var em = bench.EntMan;
        var loader = em.System<MapLoaderSystem>();
        var items = new List<EntityUid>();
        var boxId = await bench.PrepareBox(new[] { PebbleProto, PouchProto }, items.Add);
        void RefusePouch(Entity<MetaDataComponent> ent, ref bool allowed)
        {
            if (ent.Owner == items[1])
                allowed = false;
        }

        var failureLevel = pair.ServerLogHandler.FailureLevel;
        pair.ServerLogHandler.FailureLevel = LogLevel.Fatal;
        loader.OnIsSerializable += RefusePouch;
        try
        {
            await bench.Send(new SafetyDepositDepositMessage());
        }
        finally
        {
            loader.OnIsSerializable -= RefusePouch;
            pair.ServerLogHandler.FailureLevel = failureLevel;
        }

        var saved = await bench.Db.GetSafetyDepositBox(boxId);
        Assert.That(saved!.Items, Is.Empty);
        Assert.That(saved.LastWithdrawn, Is.Not.Null);
        var box = (await bench.BoxesInWorld(boxId)).Single();
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<SafetyDepositConsoleComponent>(bench.Console).BoxSlot.Item, Is.EqualTo(box));
            Assert.That(em.GetComponent<StorageComponent>(box).Container.ContainedEntities, Is.EquivalentTo(items));
            foreach (var item in items)
                Assert.That(em.HasComponent<SafetyDepositSlotComponent>(item), Is.False);
        });

        await bench.Send(new SafetyDepositDepositMessage());
        Assert.That((await bench.Db.GetSafetyDepositBox(boxId))!.Items, Has.Count.EqualTo(2));
        Assert.That(await bench.BoxesInWorld(boxId), Is.Empty);
        await bench.Db.DeleteSafetyDepositBox(boxId);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task UnloadableItemAllowsNoSecondWithdrawal()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var bench = await Bench.Create(pair);

        // The stored crowbar's prototype no longer exists, and it is saved ahead of an item that still loads.
        var boxId = await bench.DepositBox();
        await bench.ChangeSavedProto(boxId, MissingProto);

        // The loader and the system both log the item that can't load as an error, which would fail the test.
        var failureLevel = pair.ServerLogHandler.FailureLevel;
        pair.ServerLogHandler.FailureLevel = LogLevel.Fatal;
        try
        {
            await bench.Send(new SafetyDepositWithdrawMessage(boxId));
        }
        finally
        {
            pair.ServerLogHandler.FailureLevel = failureLevel;
        }

        var boxes = await bench.BoxesInWorld(boxId);
        Assert.That(boxes, Has.Count.EqualTo(1), "The withdrawal didn't hand out exactly one box.");
        Assert.That(await bench.ItemCount(boxes[0]), Is.EqualTo(ItemProtos.Length - 1),
            "The item after the broken one didn't come out.");

        var after = await bench.Db.GetSafetyDepositBox(boxId);
        Assert.That(after!.Items, Is.Empty, "The database still holds the items of a box that is in the world.");
        Assert.That(after.LastWithdrawn, Is.Not.Null, "The box isn't marked as withdrawn.");

        await bench.Send(new SafetyDepositWithdrawMessage(boxId));
        Assert.That(await bench.BoxesInWorld(boxId), Has.Count.EqualTo(1), "The box came out a second time.");

        await bench.Db.DeleteSafetyDepositBox(boxId);
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A console, a body the player owns and the calls the tests share.
    /// </summary>
    private sealed class Bench
    {
        public TestPair Pair = default!;
        public IEntityManager EntMan = default!;
        public IServerDbManager Db = default!;
        public EntityCoordinates Coords;
        public MapId TestMap;
        public EntityUid Console;
        public EntityUid Body;
        public Guid UserId;
        public int Character;
        public int Round;

        public static async Task<Bench> Create(TestPair pair)
        {
            var server = pair.Server;
            var map = await pair.CreateTestMap();
            var player = pair.Player!;

            var bench = new Bench
            {
                Pair = pair,
                EntMan = server.EntMan,
                Db = server.ResolveDependency<IServerDbManager>(),
                Coords = map.GridCoords,
                TestMap = map.MapId,
                UserId = player.UserId.UserId,
            };

            await server.WaitAssertion(() =>
            {
                var entMan = bench.EntMan;
                var mindSys = entMan.System<SharedMindSystem>();

                bench.Console = entMan.SpawnAttachedTo(ConsoleProto, bench.Coords);
                bench.Body = entMan.SpawnAttachedTo(PlayerProto, bench.Coords);
                mindSys.TransferTo(mindSys.CreateMind(player.UserId).Owner, bench.Body);
                Assert.That(player.AttachedEntity, Is.EqualTo(bench.Body), "The player didn't get the body.");

                bench.Character = server.ResolveDependency<IServerPreferencesManager>()
                    .GetPreferences(player.UserId)
                    .SelectedCharacterIndex;
                bench.Round = entMan.System<GameTicker>().RoundId;
            });

            return bench;
        }

        /// <summary>
        /// Sends a console message from the player and lets it finish.
        /// </summary>
        public async Task Send<T>(T message) where T : BoundUserInterfaceMessage
        {
            await Pair.Server.WaitPost(() =>
            {
                message.Actor = Body;
                EntMan.EventBus.RaiseLocalEvent(Console, message);
            });

            await Pair.RunTicksSync(5);
        }

        /// <summary>
        /// Buys a box, fills it and deposits it through the console, so the saved data is what the game writes.
        /// </summary>
        /// <param name="fill">Fills the box in place of inserting <paramref name="protos"/>, which then only counts them.</param>
        public async Task<Guid> DepositBox(string[]? protos = null, Action<EntityUid>? prepare = null,
            Action<EntityUid, SharedStorageSystem>? fill = null)
        {
            protos ??= ItemProtos;
            var boxId = await PrepareBox(protos, prepare, fill);
            await Send(new SafetyDepositDepositMessage());

            var saved = await Db.GetSafetyDepositBox(boxId);
            Assert.That(saved, Is.Not.Null);
            Assert.That(saved!.Items, Has.Count.EqualTo(protos.Length), "The deposit didn't save the box's items.");
            Assert.That(saved.LastWithdrawn, Is.Null, "The deposit didn't mark the box as stored.");
            Assert.That(await BoxesInWorld(boxId), Is.Empty, "The deposited box is still in the world.");
            return boxId;
        }

        /// <summary>Put a filled, checked-out box in the console without sending the deposit request.</summary>
        public async Task<Guid> PrepareBox(string[] protos, Action<EntityUid>? prepare = null,
            Action<EntityUid, SharedStorageSystem>? fill = null)
        {
            var record = await Db.PurchaseSafetyDepositBox(UserId, Character, "Tester", BoxProto);
            var boxId = record.BoxId;
            await Db.ClearSafetyDepositBoxItems(boxId, Round);

            await Pair.Server.WaitAssertion(() =>
            {
                var box = EntMan.SpawnAttachedTo(BoxProto, Coords);
                var comp = EntMan.EnsureComponent<SafetyDepositBoxComponent>(box);
                comp.BoxId = boxId;
                comp.OwnerId = UserId;
                comp.CharacterIndex = Character;

                var storage = EntMan.System<SharedStorageSystem>();
                fill?.Invoke(box, storage);
                foreach (var proto in fill == null ? protos : Array.Empty<string>())
                {
                    var item = EntMan.SpawnAttachedTo(proto, Coords);
                    prepare?.Invoke(item);
                    Assert.That(storage.Insert(box, item, out _, playSound: false), Is.True,
                        $"{proto} doesn't go in {BoxProto}; pick an item that does.");
                }

                var console = EntMan.GetComponent<SafetyDepositConsoleComponent>(Console);
                Assert.That(EntMan.System<ItemSlotsSystem>().TryInsert(Console, console.BoxSlot, box, null), Is.True,
                    "The console didn't take the box.");
            });

            return boxId;
        }

        /// <summary>
        /// Rewrites the saved crowbar to another prototype and moves it ahead of the other items.
        /// </summary>
        public async Task ChangeSavedProto(Guid boxId, string proto)
        {
            var saved = await Db.GetSafetyDepositBox(boxId);
            var data = saved!.Items.Select(item => item.EntityData).ToList();

            var index = data.FindIndex(entry => entry.Contains($"proto: {ChangedProto}"));
            Assert.That(index, Is.GreaterThanOrEqualTo(0), "The saved item data no longer names its prototype as 'proto: X'.");

            var changed = data[index].Replace($"proto: {ChangedProto}", $"proto: {proto}");
            data.RemoveAt(index);
            data.Insert(0, changed);
            await Db.DepositSafetyDepositBoxItems(boxId, data);
        }

        public async Task<List<EntityUid>> BoxesInWorld(Guid boxId)
        {
            var found = new List<EntityUid>();
            await Pair.Server.WaitPost(() =>
            {
                var query = EntMan.AllEntityQueryEnumerator<SafetyDepositBoxComponent>();
                while (query.MoveNext(out var uid, out var comp))
                {
                    if (comp.BoxId == boxId)
                        found.Add(uid);
                }
            });

            return found;
        }

        public async Task<int> ItemCount(EntityUid box)
        {
            var count = 0;
            await Pair.Server.WaitPost(() => count = EntMan.GetComponent<StorageComponent>(box).Container.ContainedEntities.Count);
            return count;
        }

        /// <summary>
        /// The items of a prototype on the test map that came out of a box.
        /// </summary>
        public async Task<List<EntityUid>> StoredItems(string proto)
        {
            var found = new List<EntityUid>();
            await Pair.Server.WaitPost(() =>
            {
                var query = EntMan.AllEntityQueryEnumerator<SafetyDepositStoredComponent, MetaDataComponent, TransformComponent>();
                while (query.MoveNext(out var uid, out _, out var meta, out var xform))
                {
                    if (meta.EntityPrototype?.ID == proto && xform.MapID == TestMap)
                        found.Add(uid);
                }
            });

            return found;
        }
    }
}
