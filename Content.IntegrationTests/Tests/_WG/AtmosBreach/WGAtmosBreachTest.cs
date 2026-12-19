#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._WG.AtmosBreach;
using Content.Server.Atmos;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Atmos.Piping.Components;
using Content.Shared._WG.AtmosBreach;
using Content.Shared.Atmos;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.AtmosBreach;

/// <summary>A room that refills into a hole has its air supply shut off until the hole is sealed.</summary>
[TestFixture]
[TestOf(typeof(AtmosphereSystem))]
public sealed class WGAtmosBreachTest
{
    /// <summary>The room's outer edge: walls at 0 and 6, floor between.</summary>
    private const int Edge = 6;

    private static readonly Vector2i Hole = new(Edge, 3);

    /// <summary>A gas miner in a holed room is shut off, stays off while the hole is open and starts once it is walled up.</summary>
    [Test]
    public async Task RefillingRoomIsShutOffUntilSealed()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var grid = await BuildRoom(pair, air: true);
        var miner = EntityUid.Invalid;
        server.CfgMan.SetCVar(WGAtmosBreachCVars.LoopSeconds, 10f);

        await server.WaitPost(() => miner = entMan.SpawnAttachedTo("GasMinerNitrogen", At(grid, new Vector2i(2, 3))));
        await pair.RunSeconds(5);
        await server.WaitAssertion(() => Assert.That(entMan.HasComponent<WGBreachShutoffComponent>(miner), Is.False,
            "The miner was shut off before the room had vented long enough."));

        await pair.RunSeconds(45);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGBreachShutoffComponent>(miner), Is.True, "The miner feeding the hole wasn't shut off.");
            Assert.That(entMan.GetComponent<AtmosDeviceComponent>(miner).JoinedGrid, Is.Null, "The miner is still in the atmos loop.");
            Assert.That(Markers(entMan, grid), Is.Empty.Or.All.EqualTo(new Vector2(Hole.X + 0.5f, Hole.Y + 0.5f)), "A marker is away from the hole.");
            entMan.SpawnAttachedTo("WallSolid", At(grid, Hole));
        });

        await pair.RunSeconds(20);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGBreachShutoffComponent>(miner), Is.False, "The miner stayed off after the hole was sealed.");
            Assert.That(entMan.GetComponent<AtmosDeviceComponent>(miner).JoinedGrid, Is.EqualTo(grid.Owner), "The miner didn't rejoin the atmos loop.");
        });

        server.CfgMan.SetCVar(WGAtmosBreachCVars.LoopSeconds, WGAtmosBreachCVars.LoopSeconds.DefaultValue);
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Venting that starts from a different tile each time is one breach: it loops after the limit, quiets every tile and,
    /// with nothing to shut off, leaves one marker at the hole for the alert.
    /// </summary>
    [Test]
    public async Task RoomIsOneBreachWhicheverTileVents()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var atmos = server.System<AtmosphereSystem>();

        // Without air nothing vents but the calls below, so the only marker is the alert's.
        var grid = await BuildRoom(pair, air: false);
        server.CfgMan.SetCVar(WGAtmosBreachCVars.LoopSeconds, 20f);
        var tiles = new List<TileAtmosphere>();
        await server.WaitPost(() =>
        {
#pragma warning disable RA0002
            var all = entMan.GetComponent<GridAtmosphereComponent>(grid).Tiles;
#pragma warning restore RA0002
            for (var x = 1; x < Edge; x++)
            {
                for (var y = 1; y < Edge; y++)
                {
                    tiles.Add(all[new Vector2i(x, y)]);
                }
            }
        });

        var early = false;
        var late = false;
        for (var i = 0; i < 15; i++)
        {
            var tile = tiles[i * 7 % tiles.Count];
            await server.WaitPost(() =>
            {
                var looping = atmos.WGBreachLooping(grid, tile);
                if (i < 8)
                    early |= looping;
                else
                    late |= looping;
            });
            await pair.RunSeconds(2);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(early, Is.False, "The room was quieted too soon.");
            Assert.That(late, Is.True, "A room venting from a different tile each time was never quieted.");
            Assert.That(tiles.All(tile => atmos.WGBreachLooping(grid, tile)), Is.True, "Part of a quieted room may still vent.");
            Assert.That(Markers(entMan, grid), Is.EqualTo(new[] { new Vector2(Hole.X + 0.5f, Hole.Y + 0.5f) }), "The alert's marker isn't at the hole.");
        });

        server.CfgMan.SetCVar(WGAtmosBreachCVars.LoopSeconds, WGAtmosBreachCVars.LoopSeconds.DefaultValue);
        await pair.CleanReturnAsync();
    }

    /// <summary>A passive vent open to space is an exhaust: it keeps running and nobody is alerted.</summary>
    [Test]
    public async Task ExhaustKeepsRunning()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var atmos = server.System<AtmosphereSystem>();
        var grid = await BuildRoom(pair, air: false);
        var vent = EntityUid.Invalid;
        server.CfgMan.SetCVar(WGAtmosBreachCVars.LoopSeconds, 4f);

        await server.WaitPost(() => vent = entMan.SpawnAttachedTo("GasPassiveVent", At(grid, Hole)));
        var quieted = false;
        for (var i = 0; i < 5; i++)
        {
            await pair.RunSeconds(2);
            await server.WaitPost(() =>
            {
#pragma warning disable RA0002
                quieted |= atmos.WGBreachLooping(grid, entMan.GetComponent<GridAtmosphereComponent>(grid).Tiles[Hole]);
#pragma warning restore RA0002
            });
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(quieted, Is.True, "The exhaust's space wind wasn't quieted.");
            Assert.That(entMan.HasComponent<WGBreachShutoffComponent>(vent), Is.False, "The exhaust was shut off.");
            Assert.That(entMan.GetComponent<AtmosDeviceComponent>(vent).JoinedGrid, Is.EqualTo(grid.Owner), "The exhaust left the atmos loop.");
            Assert.That(Markers(entMan, grid), Is.Empty, "The exhaust alerted the admins.");
        });

        server.CfgMan.SetCVar(WGAtmosBreachCVars.LoopSeconds, WGAtmosBreachCVars.LoopSeconds.DefaultValue);
        await pair.CleanReturnAsync();
    }

    /// <summary>A walled 5 by 5 room with one wall missing.</summary>
    private static async Task<Entity<MapGridComponent>> BuildRoom(TestPair pair, bool air)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitPost(() =>
        {
            var tiles = new List<(Vector2i, Tile)>();
            for (var x = 0; x <= Edge; x++)
            {
                for (var y = 0; y <= Edge; y++)
                {
                    tiles.Add((new Vector2i(x, y), map.Tile.Tile));
                }
            }

            server.System<SharedMapSystem>().SetTiles(map.Grid, map.Grid.Comp, tiles);
            foreach (var (index, _) in tiles)
            {
                if ((index.X is 0 or Edge || index.Y is 0 or Edge) && index != Hole)
                    entMan.SpawnAttachedTo("WallSolid", At(map.Grid, index));
            }

            entMan.EnsureComponent<GridAtmosphereComponent>(map.Grid);
        });

        await server.WaitRunTicks(30);
        if (!air)
            return map.Grid;

        await server.WaitPost(() =>
        {
            var atmos = server.System<AtmosphereSystem>();
            for (var x = 1; x < Edge; x++)
            {
                for (var y = 1; y < Edge; y++)
                {
                    atmos.GetTileMixture(map.Grid.Owner, null, new Vector2i(x, y), true)!.AdjustMoles(Gas.Nitrogen, Atmospherics.MolesCellStandard);
                }
            }
        });

        return map.Grid;
    }

    private static EntityCoordinates At(EntityUid grid, Vector2i tile) => new(grid, new Vector2(tile.X + 0.5f, tile.Y + 0.5f));

    /// <summary>Where the grid's breach markers are.</summary>
    private static Vector2[] Markers(IEntityManager entMan, EntityUid grid)
    {
        var found = new List<Vector2>();
        var query = entMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
        while (query.MoveNext(out _, out var meta, out var xform))
        {
            if (meta.EntityPrototype?.ID == "WGAtmosBreachMarker" && xform.ParentUid == grid)
                found.Add(xform.LocalPosition);
        }

        return found.ToArray();
    }
}
