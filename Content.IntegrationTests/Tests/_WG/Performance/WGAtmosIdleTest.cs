#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Atmos.Piping.Binary.EntitySystems;
using Content.Server.NodeContainer.EntitySystems;
using Content.Server.NodeContainer.Nodes;
using Content.Shared._WG.Performance;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>Atmos does less where nothing happens: devices with no gas to move let their tile sleep, and far grids run slower.</summary>
[TestFixture]
public sealed class WGAtmosIdleTest
{
    private const int Edge = 6;

    private static readonly Vector2i Spot = new(3, 3);

    /// <summary>A vent in a full room leaves it asleep, and still refills it once it has lost air.</summary>
    [Test]
    public async Task VentRestsAndStillFills()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = await BuildRoom(pair, "GasVentPump");
        var atmos = server.System<AtmosphereSystem>();

        // Feed it through its own pipe.
        await server.WaitPost(() =>
        {
            Assert.That(server.System<NodeContainerSystem>().TryGetNode(grid.Device, "pipe", out PipeNode? pipe), Is.True);
            pipe!.Air.AdjustMoles(Gas.Nitrogen, 5000f);
            pipe.Air.Temperature = Atmospherics.T20C;
        });

        await pair.RunSeconds(40);
        Assert.That(await ShareAwake(pair, grid.Grid), Is.LessThan(0.1f), "An idle vent kept its room awake.");
        await server.WaitAssertion(() =>
        {
            for (var x = 1; x < Edge; x++)
            {
                for (var y = 1; y < Edge; y++)
                {
                    atmos.GetTileMixture(grid.Grid, null, new Vector2i(x, y), true)!.RemoveRatio(0.1f);
                }
            }
        });

        // The last of it goes in a little at a time.
        await pair.RunSeconds(300);
        await server.WaitAssertion(() =>
        {
            Assert.That(Pressure(atmos, grid.Grid, new Vector2i(1, 1)), Is.GreaterThan(100f), "The vent didn't refill the room's far corner.");
        });
        Assert.That(await ShareAwake(pair, grid.Grid), Is.LessThan(0.1f), "The vent kept the room awake once it was full again.");

        await pair.CleanReturnAsync();
    }

    /// <summary>A scrubber in clean air leaves the room asleep, and still clears carbon dioxide from all of it.</summary>
    [Test]
    public async Task ScrubberRestsAndStillScrubs()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = await BuildRoom(pair, "GasVentScrubber");
        var atmos = server.System<AtmosphereSystem>();

        await pair.RunSeconds(40);
        Assert.That(await ShareAwake(pair, grid.Grid), Is.LessThan(0.1f), "An idle scrubber kept its room awake.");
        await server.WaitAssertion(() =>
        {
            atmos.GetTileMixture(grid.Grid, null, new Vector2i(1, 1), true)!.AdjustMoles(Gas.CarbonDioxide, 25f);
        });

        await pair.RunSeconds(120);
        await server.WaitAssertion(() =>
        {
            var left = 0f;
            for (var x = 1; x < Edge; x++)
            {
                for (var y = 1; y < Edge; y++)
                {
                    left += atmos.GetTileMixture(grid.Grid, null, new Vector2i(x, y))!.GetMoles(Gas.CarbonDioxide);
                }
            }

            Assert.That(left, Is.LessThan(5f), "The scrubber left carbon dioxide in the room.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Report 2453: a pump fed by a passive vent fills a closed pipe to far more than the room's own pressure.</summary>
    [Test]
    public async Task PumpPushesPastItsIntakePressure()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var grid = await BuildRoom(pair, "GasPressurePump");

        await server.WaitPost(() =>
        {
            // The pump takes in from the north: the vent and a pipe feed it, and the pipe south of it leads nowhere.
            entMan.SpawnAttachedTo("GasPassiveVent", At(grid.Grid, Spot + new Vector2i(0, 2)));
            entMan.SpawnAttachedTo("GasPipeStraight", At(grid.Grid, Spot + new Vector2i(0, 1)));
            entMan.SpawnAttachedTo("GasPipeStraight", At(grid.Grid, Spot + new Vector2i(0, -1)));

            var pumps = server.System<GasPressurePumpSystem>();
            var pump = (grid.Device, entMan.GetComponent<GasPressurePumpComponent>(grid.Device));
            pumps.SetPumpPressure(pump, 500f, grid.Device);
            pumps.SetPumpStatus(pump, true, grid.Device);
        });

        await pair.RunSeconds(60);
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<NodeContainerSystem>().TryGetNode(grid.Device, "outlet", out PipeNode? outlet), Is.True);
            Assert.That(outlet!.Air.Pressure, Is.GreaterThan(450f), "The pump stopped at the pressure of the room it draws from.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A grid with nobody near runs about a quarter of the atmos cycles.</summary>
    [Test]
    public async Task UnattendedGridRunsSlower()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = await BuildRoom(pair, null);

        // Longer than the wait between checks of which grids have someone near.
        await pair.RunSeconds(6);
        var full = await Cycles(pair, grid.Grid);
        server.CfgMan.SetCVar(WGPerformanceCVars.UnattendedAtmosSlowdown, 4f);
        var slow = await Cycles(pair, grid.Grid);
        server.CfgMan.SetCVar(WGPerformanceCVars.UnattendedAtmosSlowdown, 1f);

        Assert.That(full, Is.GreaterThanOrEqualTo(20), "Atmos isn't running at full speed.");
        Assert.That(slow, Is.InRange(full / 5, full / 3), "Atmos isn't running at a quarter of full speed.");

        await pair.CleanReturnAsync();
    }

    private static async Task<int> Cycles(TestPair pair, EntityUid grid)
    {
#pragma warning disable RA0002
        var atmos = pair.Server.EntMan.GetComponent<GridAtmosphereComponent>(grid);
        var before = atmos.UpdateCounter;
        await pair.RunSeconds(20);
        return atmos.UpdateCounter - before;
#pragma warning restore RA0002
    }

    /// <summary>
    /// How much of 20 seconds the room has a tile awake. A device that wakes its tile every cycle gives about a third; one
    /// moving a trickle may wake it once in 16.
    /// </summary>
    private static async Task<float> ShareAwake(TestPair pair, EntityUid grid)
    {
        const int ticks = 600;
        var awake = 0;
        for (var i = 0; i < ticks; i++)
        {
            await pair.Server.WaitRunTicks(1);
#pragma warning disable RA0002
            if (pair.Server.EntMan.GetComponent<GridAtmosphereComponent>(grid).ActiveTiles.Count > 0)
                awake++;
#pragma warning restore RA0002
        }

        return (float) awake / ticks;
    }

    private static float Pressure(AtmosphereSystem atmos, EntityUid grid, Vector2i tile)
    {
        return atmos.GetTileMixture(grid, null, tile)!.Pressure;
    }

    /// <summary>A sealed 5 by 5 room at one atmosphere, with a powered device in the middle.</summary>
    internal static async Task<(EntityUid Grid, EntityUid Device)> BuildRoom(TestPair pair, string? device)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var uid = EntityUid.Invalid;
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
                if (index.X is 0 or Edge || index.Y is 0 or Edge)
                    entMan.SpawnAttachedTo("WallSolid", At(map.Grid, index));
            }

            entMan.EnsureComponent<GridAtmosphereComponent>(map.Grid);
        });

        await server.WaitRunTicks(30);
        await server.WaitPost(() =>
        {
            var atmos = server.System<AtmosphereSystem>();
            for (var x = 1; x < Edge; x++)
            {
                for (var y = 1; y < Edge; y++)
                {
                    var air = atmos.GetTileMixture(map.Grid.Owner, null, new Vector2i(x, y), true)!;
                    air.AdjustMoles(Gas.Nitrogen, Atmospherics.MolesCellStandard);
                    air.Temperature = Atmospherics.T20C;
                }
            }

            if (device == null)
                return;

            uid = entMan.SpawnAttachedTo(device, At(map.Grid, Spot));
            server.System<SharedPowerReceiverSystem>().SetNeedsPower(uid, false);
        });

        await server.WaitRunTicks(30);
        return (map.Grid, uid);
    }

    private static EntityCoordinates At(EntityUid grid, Vector2i tile) => new(grid, new Vector2(tile.X + 0.5f, tile.Y + 0.5f));
}
