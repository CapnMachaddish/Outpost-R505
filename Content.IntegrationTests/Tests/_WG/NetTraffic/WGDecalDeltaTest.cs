#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Shared.Decals;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using ServerDecals = Content.Server.Decals.DecalSystem;

namespace Content.IntegrationTests.Tests._WG.NetTraffic;

/// <summary>A player who has a decal chunk is sent only its changed decals, and still ends up with the server's chunk.</summary>
[TestFixture]
[TestOf(typeof(ServerDecals))]
public sealed class WGDecalDeltaTest
{
    private const string DecalId = "Dirt";
    private const string OtherDecalId = "DirtLight";
    private const int Length = 20;

    [Test]
    public async Task OneNewDecalSendsOneDecal()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var map = await Setup(pair);
        var decals = pair.Server.System<ServerDecals>();
        await Fill(pair, map, 400);

        var sent = decals.WgDecalsSent;
        var whole = decals.WgFullChunksSent;
        var changes = decals.WgDeltaChunksSent;
        await pair.Server.WaitAssertion(() => Add(decals, map, 3));
        await pair.RunTicksSync(15);

        Assert.Multiple(() =>
        {
            Assert.That(decals.WgDecalsSent - sent, Is.EqualTo(1), "More than the new decal was sent.");
            Assert.That(decals.WgFullChunksSent - whole, Is.Zero, "The whole chunk was sent again.");
            Assert.That(decals.WgDeltaChunksSent - changes, Is.EqualTo(1), "The change was not sent once.");
        });
        await AssertMatches(pair, map.Grid, 401);
        await Finish(pair);
    }

    [Test]
    public async Task EveryKindOfChangeReachesTheClient()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var map = await Setup(pair);
        var decals = pair.Server.System<ServerDecals>();
        var ids = await Fill(pair, map, 40);
        var whole = decals.WgFullChunksSent;
        var resyncs = decals.WgResyncs;
        var grid = map.Grid.Owner;

        await Change(40, () => Assert.That(decals.SetDecalColor(grid, ids[0], Color.Red)));
        await Change(40, () => Assert.That(decals.SetDecalRotation(grid, ids[1], Angle.FromDegrees(90))));
        await Change(40, () => Assert.That(decals.SetDecalZIndex(grid, ids[2], 5)));
        await Change(40, () => Assert.That(decals.SetDecalCleanable(grid, ids[3], false)));
        await Change(40, () => Assert.That(decals.SetDecalId(grid, ids[4], OtherDecalId)));
        await Change(40, () => Assert.That(decals.SetDecalPosition(grid, ids[5], new EntityCoordinates(grid, 7.25f, 0.25f))));
        await Change(39, () => Assert.That(decals.RemoveDecal(grid, ids[6])));
        // Added and removed between two sends.
        await Change(39, () => Assert.That(decals.RemoveDecal(grid, Add(decals, map, 2))));
        // Breaking a floor tile takes its four decals with it. The end tile, as one further in would split the grid.
        await Change(35, () => pair.Server.System<SharedMapSystem>().SetTile(map.Grid, Vector2i.Zero, Tile.Empty));

        Assert.Multiple(() =>
        {
            Assert.That(decals.WgFullChunksSent, Is.EqualTo(whole), "A change sent the whole chunk.");
            Assert.That(decals.WgResyncs, Is.EqualTo(resyncs), "The client's copy went wrong on the way.");
        });
        await Finish(pair);
        return;

        async Task Change(int count, Action change)
        {
            await pair.Server.WaitAssertion(change);
            await pair.RunTicksSync(15);
            await AssertMatches(pair, map.Grid, count);
        }
    }

    [Test]
    public async Task WrongCopyIsSentWhole()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var map = await Setup(pair);
        var decals = pair.Server.System<ServerDecals>();
        var ids = await Fill(pair, map, 40);
        var netGrid = pair.Server.EntMan.GetNetEntity(map.Grid.Owner);

        await pair.Client.WaitAssertion(() =>
        {
            var comp = pair.Client.EntMan.GetComponent<DecalGridComponent>(pair.Client.EntMan.GetEntity(netGrid));
            Assert.That(comp.ChunkCollection.ChunkCollection[Vector2i.Zero].Decals.Remove(ids[0]));
        });
        var resyncs = decals.WgResyncs;
        await pair.Server.WaitAssertion(() => Add(decals, map, 3));
        await pair.RunTicksSync(30);

        Assert.That(decals.WgResyncs - resyncs, Is.EqualTo(1), "The client did not ask once for the chunk.");
        await AssertMatches(pair, map.Grid, 41);
        await Finish(pair);
    }

    [Test]
    public async Task ChangesMadeOutOfViewAreThereOnReturn()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var map = await Setup(pair);
        var server = pair.Server;
        var decals = server.System<ServerDecals>();
        var ids = await Fill(pair, map, 40);
        var viewer = pair.Player!.AttachedEntity!.Value;
        var xforms = server.System<SharedTransformSystem>();

        await server.WaitPost(() => xforms.SetCoordinates(viewer, new EntityCoordinates(map.MapUid, 300f, 0f)));
        await pair.RunTicksSync(15);
        Assert.That(await ClientDecals(pair, map.Grid), Is.Empty, "The chunk did not leave the player's view.");

        await server.WaitAssertion(() =>
        {
            Assert.That(decals.RemoveDecal(map.Grid, ids[0]));
            Assert.That(decals.SetDecalColor(map.Grid, ids[1], Color.Red));
            Add(decals, map, 3);
            Add(decals, map, 4);
        });
        await pair.RunTicksSync(15);
        await server.WaitPost(() => xforms.SetCoordinates(viewer, new EntityCoordinates(map.MapUid, 5f, 3f)));
        await pair.RunTicksSync(15);

        await AssertMatches(pair, map.Grid, 41);
        await Finish(pair);
    }

    [Test]
    public async Task GridSplitReachesTheClient()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var map = await Setup(pair);
        var server = pair.Server;
        var decals = server.System<ServerDecals>();
        var splitting = server.CfgMan.GetCVar(CVars.GridSplitting);
        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(CVars.GridSplitting, true);
            for (var x = 0; x < Length; x++)
            {
                Add(decals, map, x);
            }
        });
        await pair.RunTicksSync(15);
        await AssertMatches(pair, map.Grid, Length);

        await server.WaitPost(() => server.System<SharedMapSystem>().SetTile(map.Grid, new Vector2i(8, 0), Tile.Empty));
        await pair.RunTicksSync(30);

        var grids = new List<EntityUid>();
        await server.WaitPost(() =>
        {
            var query = server.EntMan.AllEntityQueryEnumerator<DecalGridComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out _, out var xform))
            {
                if (xform.MapUid == map.MapUid)
                    grids.Add(uid);
            }
        });
        Assert.That(grids, Has.Count.EqualTo(2), "The grid did not split in two.");
        var total = 0;
        foreach (var grid in grids)
        {
            var count = ServerDecalsOn(pair, grid).Count;
            Assert.That(count, Is.GreaterThan(0), "A part has none of the decals.");
            total += count;
            await AssertMatches(pair, grid, count);
        }

        Assert.That(total, Is.EqualTo(Length - 1), "Only the broken tile's decal should be gone.");
        await server.WaitPost(() => server.CfgMan.SetCVar(CVars.GridSplitting, splitting));
        await Finish(pair);
    }

    /// <summary>A strip of floor with the player beside it, and PVS on: the pool runs with it off, which sends no chunks.</summary>
    private static async Task<TestMapData> Setup(TestPair pair)
    {
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(CVars.NetPVS, true);
            var maps = server.System<SharedMapSystem>();
            for (var x = 0; x < Length; x++)
            {
                maps.SetTile(map.Grid, new Vector2i(x, 0), map.Tile.Tile);
            }

            var viewer = server.EntMan.Spawn(null, new MapCoordinates(new Vector2(5f, 3f), map.MapId));
            server.PlayerMan.SetAttachedEntity(pair.Player!, viewer);
        });
        await pair.RunTicksSync(15);
        return map;
    }

    private static async Task Finish(TestPair pair)
    {
        await pair.Server.WaitPost(() =>
        {
            pair.Server.PlayerMan.SetAttachedEntity(pair.Player!, null);
            pair.Server.CfgMan.SetCVar(CVars.NetPVS, false);
        });
        await pair.CleanReturnAsync();
    }

    private static uint Add(ServerDecals decals, TestMapData map, int x)
    {
        Assert.That(decals.TryAddDecal(DecalId, new EntityCoordinates(map.Grid, x + 0.25f, 0.25f), out var id, cleanable: true));
        return id;
    }

    /// <summary>Lays decals over the first ten tiles in turn and waits for the client to have them.</summary>
    private static async Task<List<uint>> Fill(TestPair pair, TestMapData map, int count)
    {
        var decals = pair.Server.System<ServerDecals>();
        var ids = new List<uint>();
        await pair.Server.WaitAssertion(() =>
        {
            for (var i = 0; i < count; i++)
            {
                ids.Add(Add(decals, map, i % 10));
            }
        });
        await pair.RunTicksSync(15);
        await AssertMatches(pair, map.Grid, count);
        return ids;
    }

    private static async Task AssertMatches(TestPair pair, EntityUid grid, int count)
    {
        var server = ServerDecalsOn(pair, grid);
        Assert.That(server, Has.Count.EqualTo(count), "The server has another number of decals than expected.");
        Assert.That(await ClientDecals(pair, grid), Is.EquivalentTo(server), "The client's decals differ from the server's.");
    }

    private static List<string> ServerDecalsOn(TestPair pair, EntityUid grid)
    {
        return Describe(pair.Server.EntMan.GetComponent<DecalGridComponent>(grid));
    }

    private static async Task<List<string>> ClientDecals(TestPair pair, EntityUid grid)
    {
        var netGrid = pair.Server.EntMan.GetNetEntity(grid);
        var decals = new List<string>();
        await pair.Client.WaitAssertion(() =>
        {
            var comp = pair.Client.EntMan.GetComponent<DecalGridComponent>(pair.Client.EntMan.GetEntity(netGrid));
            decals = Describe(comp);
            Assert.That(comp.DecalIndex, Has.Count.EqualTo(decals.Count), "The client's decal index is off.");
        });
        return decals;
    }

    private static List<string> Describe(DecalGridComponent comp)
    {
        return comp.ChunkCollection.ChunkCollection
            .SelectMany(chunk => chunk.Value.Decals.Select(pair => (Chunk: chunk.Key, Id: pair.Key, Decal: pair.Value)))
            .Select(d => $"{d.Chunk} {d.Id}: {d.Decal.Id} {d.Decal.Coordinates} {d.Decal.Color} {d.Decal.Angle.Theta} "
                + $"{d.Decal.ZIndex} {d.Decal.Cleanable}")
            .ToList();
    }
}
