#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._NF.Shipyard.Systems;
using Content.Server._WG.Shipyard;
using Content.Server.Shuttles.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._WG.Shipyard;

/// <summary>A sold hull is parked, copied and deleted over many ticks, and the copy has to come back whole.</summary>
[TestFixture]
[TestOf(typeof(WGHullRetireSystem))]
public sealed class WGHullRetireTest
{
    private const string Crate = "CrateGenericSteel";

    [Test]
    public async Task CopyLoadsUnpausedAndHullGoes()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var retire = entMan.System<WGHullRetireSystem>();
        var map = await pair.CreateTestMap();

        EntityUid hull = default;
        Task<string?> copy = default!;
        await server.WaitAssertion(() =>
        {
            hull = CreateHull(entMan, map.Tile.Tile, 300);
            copy = retire.RetireWithCopy(hull, new());
            Assert.That(entMan.GetComponent<MetaDataComponent>(hull).EntityPaused, "The hull should wait on a paused map.");
        });

        await RunUntil(pair, () => entMan.Deleted(hull) && copy.IsCompleted);
        Assert.That(copy.GetAwaiter().GetResult(), Is.Not.Null, "The copy failed.");

        await server.WaitAssertion(() =>
        {
            Assert.That(retire.Last.CopyTicks + retire.Last.DeleteTicks, Is.GreaterThan(1), "The hull went in one tick.");

            var shipyard = entMan.System<ShipyardSystem>();
            Assert.That(shipyard.TryAddSavedShip(copy.GetAwaiter().GetResult()!, out var loaded), Is.True);
            var crates = Crates(entMan, loaded!.Value);
            Assert.That(crates, Has.Count.EqualTo(300));
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<MetaDataComponent>(loaded.Value).EntityPaused, Is.False, "The copy loaded paused.");
                Assert.That(crates.Any(c => entMan.GetComponent<MetaDataComponent>(c).EntityPaused), Is.False, "A crate on the copy loaded paused.");
            });
            entMan.DeleteEntity(loaded.Value);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EntityGoneMidCopyStillCopies()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var retire = entMan.System<WGHullRetireSystem>();
        var map = await pair.CreateTestMap();

        EntityUid hull = default;
        Task<string?> copy = default!;
        await server.WaitPost(() =>
        {
            hull = CreateHull(entMan, map.Tile.Tile, 400);
            copy = retire.RetireWithCopy(hull, new());
        });

        await server.WaitRunTicks(1);
        await server.WaitPost(() =>
        {
            if (!entMan.Deleted(hull))
                entMan.DeleteEntity(Crates(entMan, hull).First());
        });

        await RunUntil(pair, () => entMan.Deleted(hull) && copy.IsCompleted);
        Assert.That(copy.GetAwaiter().GetResult(), Is.Not.Null, "The copy should start over without the deleted entity.");
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task UnwrittenEntityDeletedRestartsWithoutStripping()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var retire = entMan.System<WGHullRetireSystem>();
        var map = await pair.CreateTestMap();

        EntityUid hull = default;
        Task<string?> copy = default!;
        await server.WaitPost(() =>
        {
            hull = CreateHull(entMan, map.Tile.Tile, 1000);
            copy = retire.RetireWithCopy(hull, new());
        });

        // One slice in, a crate the copy hasn't reached yet goes.
        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            var crate = retire.Unwritten(hull)
                .LastOrDefault(e => entMan.GetComponent<MetaDataComponent>(e).EntityPrototype?.ID == Crate);
            Assert.That(crate, Is.Not.EqualTo(EntityUid.Invalid), "The copy finished in one tick, so no crate was left unwritten.");
            entMan.DeleteEntity(crate);
        });

        await RunUntil(pair, () => entMan.Deleted(hull) && copy.IsCompleted);
        Assert.That(copy.GetAwaiter().GetResult(), Is.Not.Null, "The copy should start over without the deleted crate.");
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(retire.Last.Restarts, Is.EqualTo(1), "The copy should have started over once.");
                Assert.That(retire.Last.Stripped, Is.False, "A deleted entity shouldn't make the copy strip what was fine.");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RestartsRunningOutFailTheCopyWithoutStripping()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var retire = entMan.System<WGHullRetireSystem>();
        var map = await pair.CreateTestMap();

        EntityUid hull = default;
        Task<string?> copy = default!;
        await server.WaitPost(() =>
        {
            hull = CreateHull(entMan, map.Tile.Tile, 1000);
            copy = retire.RetireWithCopy(hull, new());
        });

        // The failed copy logs an error by design, which would fail the pooled pair; restored before it goes back.
        var logLevel = retire.Log.Level;
        retire.Log.Level = LogLevel.Fatal;

        // Each time, the first crate still to write goes, so the next slice reaches it at once: three restarts, then a
        // fourth deletion with none left.
        for (var i = 0; i < 4; i++)
        {
            await RunUntil(pair, () => retire.Unwritten(hull).Count > 0);
            var deleted = EntityUid.Invalid;
            await server.WaitPost(() =>
            {
                deleted = retire.Unwritten(hull)
                    .First(e => entMan.GetComponent<MetaDataComponent>(e).EntityPrototype?.ID == Crate);
                entMan.DeleteEntity(deleted);
            });

            if (i == 3)
                break;

            // A restart rebuilds the list without the deleted crate, often within the same tick, so wait on that rather
            // than on the list ever being empty at a tick boundary.
            await RunUntil(pair, () => copy.IsCompleted || !retire.Unwritten(hull).Contains(deleted));
            Assert.That(copy.IsCompleted, Is.False, $"The copy ended after {i + 1} deletions instead of restarting.");
        }

        await RunUntil(pair, () => entMan.Deleted(hull) && copy.IsCompleted);
        Assert.That(copy.GetAwaiter().GetResult(), Is.Null, "A hull that kept losing entities should fail its copy.");
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(retire.Last.Restarts, Is.EqualTo(3), "The copy should have used every restart.");
                Assert.That(retire.Last.Stripped, Is.False, "Running out of restarts shouldn't strip entities that were fine.");
            });
        });

        retire.Log.Level = logLevel;
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HullDeletedMeanwhileEndsTheCopy()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        Task<string?> copy = default!;
        await server.WaitPost(() =>
        {
            var hull = CreateHull(entMan, map.Tile.Tile, 1);
            copy = entMan.System<WGHullRetireSystem>().RetireWithCopy(hull, new());
            entMan.DeleteEntity(hull);
        });

        await RunUntil(pair, () => copy.IsCompleted);
        Assert.That(copy.GetAwaiter().GetResult(), Is.Null);
        await pair.CleanReturnAsync();
    }

    /// <summary>From the moment it is sold a hull counts as gone: a card's deed gives no ship and a shipyard won't take it.</summary>
    [Test]
    public async Task ASoldHullIsNoLongerAShip()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var retire = entMan.System<WGHullRetireSystem>();
        var shipyard = entMan.System<ShipyardSystem>();
        var map = await pair.CreateTestMap();

        EntityUid hull = default;
        await server.WaitAssertion(() =>
        {
            hull = CreateHull(entMan, map.Tile.Tile, 300);
            entMan.EnsureComponent<ShuttleComponent>(hull);
            var card = entMan.SpawnAttachedTo("PassengerIDCard", map.GridCoords);
            Assert.That(shipyard.GrantDeed(hull, card, "Owner"), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(retire.IsRetiring(hull), Is.False);
                Assert.That(shipyard.TryGetDeedShip(card, out _), Is.True, "Precondition: the deed gives no ship.");
            });

            retire.Retire(hull);
            Assert.That(entMan.EntityExists(hull), Is.True, "Precondition: the hull went at once.");
            var sale = shipyard.TrySellShuttle(map.Grid.Owner, hull, card, out var bill);
            Assert.Multiple(() =>
            {
                Assert.That(retire.IsRetiring(hull), Is.True);
                Assert.That(shipyard.TryGetDeedShip(card, out _), Is.False, "The deed still gives the sold hull.");
                Assert.That(sale.Error, Is.EqualTo(ShipyardSystem.ShipyardSaleError.InvalidShip));
                Assert.That(bill, Is.Zero);
            });
        });

        await RunUntil(pair, () => entMan.Deleted(hull));
        await server.WaitAssertion(() => Assert.That(retire.IsRetiring(hull), Is.False));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GhostStaysBehind()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var players = server.ResolveDependency<ISharedPlayerManager>();
        var map = await pair.CreateTestMap();

        EntityUid hull = default;
        EntityUid ghost = default;
        await server.WaitPost(() =>
        {
            hull = CreateHull(entMan, map.Tile.Tile, 1);
            var xforms = entMan.System<SharedTransformSystem>();
            xforms.SetMapCoordinates(hull, new MapCoordinates(new Vector2(3000f, 0f), map.MapId));

            ghost = entMan.SpawnAttachedTo("MobObserver", new EntityCoordinates(hull, new Vector2(0.5f, 0.5f)));
            players.SetAttachedEntity(players.Sessions.First(), ghost);
            entMan.System<WGHullRetireSystem>().Retire(hull);
        });

        await RunUntil(pair, () => entMan.Deleted(hull));

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityExists(ghost), "The ghost was deleted with the hull.");
            var xform = entMan.GetComponent<TransformComponent>(ghost);
            Assert.That(xform.MapID, Is.EqualTo(map.MapId), "The ghost should stay on its map.");
        });

        await pair.CleanReturnAsync();
    }

    private static EntityUid CreateHull(IEntityManager entMan, Tile tile, int crates)
    {
        var maps = entMan.System<SharedMapSystem>();
        maps.CreateMap(out var mapId);
        var grid = maps.CreateGridEntity(mapId);
        maps.SetTile(grid.Owner, grid.Comp, Vector2i.Zero, tile);
        var coords = new EntityCoordinates(grid.Owner, new Vector2(0.5f, 0.5f));
        for (var i = 0; i < crates; i++)
        {
            entMan.SpawnAttachedTo(Crate, coords);
        }

        return grid.Owner;
    }

    private static List<EntityUid> Crates(IEntityManager entMan, EntityUid grid)
    {
        var crates = new List<EntityUid>();
        var children = entMan.GetComponent<TransformComponent>(grid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (entMan.GetComponent<MetaDataComponent>(child).EntityPrototype?.ID == Crate)
                crates.Add(child);
        }

        return crates;
    }

    private static async Task RunUntil(Pair.TestPair pair, Func<bool> done)
    {
        for (var i = 0; i < 1800 && !done(); i++)
        {
            await pair.Server.WaitRunTicks(1);
        }

        Assert.That(done(), "It didn't finish in a minute of game time.");
    }
}
