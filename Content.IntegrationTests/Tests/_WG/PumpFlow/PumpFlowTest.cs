#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._WG.PumpFlow;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Atmos.Piping.Binary.Components;
using Content.Server.Atmos.Piping.Binary.EntitySystems;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Examine;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.PumpFlow;

/// <summary>
/// Report 2453's cooling loop: passive vents in one room, a pump, passive vents in the next. Set high the pump moves far more
/// gas than set to the room's own pressure, though its intake pipe then reads empty, and its examine text says which it is.
/// </summary>
[TestFixture]
[TestOf(typeof(WGPumpFlowSystem))]
public sealed class PumpFlowTest
{
    /// <summary>The column of the wall between the two rooms, and of the pump.</summary>
    private const int Divide = 8;
    private const int Right = Divide * 2;
    private const int Top = 6;

    /// <summary>The row the pipes run along; the vents stand in the row above.</summary>
    private const int Pipes = 3;

    private static readonly int[] Vents = { 2, 4, 6 };

    [Test]
    public async Task HighSettingMovesMoreThroughAnEmptyLookingPipe()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var flow = server.System<WGPumpFlowSystem>();
        var (grid, pump) = await BuildLoop(pair);

        await server.WaitAssertion(() => Assert.That(flow.TryGetFlow(pump, out _, out _), Is.False, "A pump that is off says what it moves."));

        var before = await FarRoom(pair, grid);
        await Run(pair, pump, Atmospherics.OneAtmosphere + 2f);
        var gentle = await FarRoom(pair, grid) - before;
        await server.WaitAssertion(() =>
        {
            Assert.That(flow.TryGetFlow(pump, out _, out var emptying), Is.True, "A running pump says nothing.");
            Assert.That(emptying, Is.False, "Set to the room's own pressure it emptied its intake pipe.");
        });

        before = await FarRoom(pair, grid);
        await Run(pair, pump, 500f);
        var strong = await FarRoom(pair, grid) - before;
        await server.WaitAssertion(() =>
        {
            Assert.That(strong, Is.GreaterThan(100f), $"Set to 500 kPa the pump moved {strong:F0} moles, and {gentle:F0} when set to the room's pressure.");
            Assert.That(strong, Is.GreaterThan(gentle * 3f), $"Set to 500 kPa the pump moved {strong:F0} moles, and {gentle:F0} when set to the room's pressure.");
            Assert.That(flow.TryGetFlow(pump, out var rate, out var emptying), Is.True);
            Assert.That(rate, Is.GreaterThan(1f), "It says it moves nothing.");
            Assert.That(emptying, Is.True, "It took all the gas its intake pipe got and doesn't say so.");
        });

        // Taking a wrench to it, as the reporter did, switches it off.
        await server.WaitAssertion(() =>
        {
            var viewer = entMan.SpawnAttachedTo("MobObserver", At(grid, new Vector2i(Divide - 1, Pipes)));
            var examine = server.System<ExamineSystemShared>();
            var off = FormattedMessage.RemoveMarkupPermissive(server.ResolveDependency<ILocalizationManager>().GetString("wg-pump-flow-off"));
            Assert.That(examine.GetExamineText(pump, viewer).ToString(), Does.Not.Contain(off), "A running pump says it is off.");

            var transform = server.System<SharedTransformSystem>();
            transform.Unanchor(pump, entMan.GetComponent<TransformComponent>(pump));
            Assert.That(transform.AnchorEntity(pump, entMan.GetComponent<TransformComponent>(pump)), Is.True);
            Assert.That(entMan.GetComponent<GasPressurePumpComponent>(pump).Enabled, Is.False);
            Assert.That(examine.GetExamineText(pump, viewer).ToString(), Does.Contain(off), "A pump that was anchored again doesn't say it is off.");
            Assert.That(flow.TryGetFlow(pump, out _, out _), Is.False, "It says it is off and also what it moves.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The reason a pump idles shows at its second idle cycle, and a volume pump that is off says nothing it moved.</summary>
    [Test]
    public async Task IdleReasonAndSwitchOffShowAtOnce()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var flow = server.System<WGPumpFlowSystem>();
            var pump = server.EntMan.SpawnAttachedTo("GasVolumePump", map.GridCoords);
            var volume = server.EntMan.GetComponent<GasVolumePumpComponent>(pump);
            volume.Enabled = true;
            flow.Moved(pump, 5f, 50f, 0.5f);
            Assert.That(flow.TryGetFlow(pump, out var rate, out _), Is.True);
            Assert.That(rate, Is.EqualTo(10f).Within(0.01f));

            // A pump near its target skips a cycle now and then.
            flow.Idled(pump, WGPumpIdle.AtPressure, 0.5f);
            flow.TryGetFlow(pump, out rate, out _);
            Assert.That(rate, Is.GreaterThan(1f), "One idle cycle already counts as standing still.");
            flow.Idled(pump, WGPumpIdle.AtPressure, 0.5f);
            flow.TryGetFlow(pump, out rate, out _);
            Assert.That(rate, Is.Zero, "An idle pump still says it moves gas.");

            flow.Moved(pump, 5f, 50f, 0.5f);
            volume.Enabled = false;
            Assert.That(flow.TryGetFlow(pump, out _, out _), Is.False, "A volume pump that was switched off says what it moves.");

            volume.Enabled = true;
            flow.Moved(pump, 5f, 50f, 0.5f);
            Assert.That(flow.TryGetFlow(pump, out _, out _), Is.True);
            var transform = server.System<SharedTransformSystem>();
            transform.Unanchor(pump);
            Assert.That(transform.AnchorEntity(pump), Is.True);
            Assert.That(volume.Enabled, Is.False, "Unanchoring a volume pump left it on.");
            Assert.That(flow.TryGetFlow(pump, out _, out _), Is.False, "A volume pump that was anchored again says what it moved before.");
        });
        await pair.CleanReturnAsync();
    }

    private static async Task Run(TestPair pair, EntityUid pump, float pressure)
    {
        await pair.Server.WaitPost(() =>
        {
            var pumps = pair.Server.System<GasPressurePumpSystem>();
            var ent = (pump, pair.Server.EntMan.GetComponent<GasPressurePumpComponent>(pump));
            pumps.SetPumpPressure(ent, pressure, pump);
            pumps.SetPumpStatus(ent, true, pump);
        });
        await pair.RunSeconds(15f);
    }

    /// <summary>The gas in the room the pump fills, in moles.</summary>
    private static async Task<float> FarRoom(TestPair pair, EntityUid grid)
    {
        var moles = 0f;
        await pair.Server.WaitPost(() =>
        {
            var atmos = pair.Server.System<AtmosphereSystem>();
            for (var x = Divide + 1; x < Right; x++)
            for (var y = 1; y < Top; y++)
                moles += atmos.GetTileMixture(grid, null, new Vector2i(x, y))!.TotalMoles;
        });
        return moles;
    }

    /// <summary>Two sealed rooms at one atmosphere, joined by a pipe with a pump in the wall between them.</summary>
    private static async Task<(EntityUid Grid, EntityUid Pump)> BuildLoop(TestPair pair)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        var pump = EntityUid.Invalid;

        await server.WaitPost(() =>
        {
            var tiles = new List<(Vector2i, Tile)>();
            for (var x = 0; x <= Right; x++)
            for (var y = 0; y <= Top; y++)
                tiles.Add((new Vector2i(x, y), map.Tile.Tile));

            server.System<SharedMapSystem>().SetTiles(map.Grid, map.Grid.Comp, tiles);
            foreach (var (index, _) in tiles)
            {
                if (index.X is 0 or Divide or Right || index.Y is 0 or Top)
                    entMan.SpawnAttachedTo("WallSolid", At(grid, index));
            }

            entMan.EnsureComponent<GridAtmosphereComponent>(grid);
        });
        await server.WaitRunTicks(30);

        await server.WaitPost(() =>
        {
            var atmos = server.System<AtmosphereSystem>();
            for (var x = 1; x < Right; x++)
            for (var y = 1; y < Top; y++)
            {
                if (x == Divide)
                    continue;

                var air = atmos.GetTileMixture(grid, null, new Vector2i(x, y), true)!;
                air.AdjustMoles(Gas.Nitrogen, Atmospherics.MolesCellStandard);
                air.Temperature = Atmospherics.T20C;
            }

            // It takes in from the north, so a quarter turn makes that the west: the first room.
            pump = entMan.SpawnAttachedTo("GasPressurePump", At(grid, new Vector2i(Divide, Pipes)), rotation: Angle.FromDegrees(90));
            server.System<SharedPowerReceiverSystem>().SetNeedsPower(pump, false);
            for (var x = Vents[0]; x <= Right - Vents[0]; x++)
            {
                if (x != Divide)
                    entMan.SpawnAttachedTo("GasPipeFourway", At(grid, new Vector2i(x, Pipes)));
            }

            foreach (var x in Vents)
            {
                entMan.SpawnAttachedTo("GasPassiveVent", At(grid, new Vector2i(x, Pipes + 1)));
                entMan.SpawnAttachedTo("GasPassiveVent", At(grid, new Vector2i(Right - x, Pipes + 1)));
            }
        });
        await server.WaitRunTicks(30);
        return (grid, pump);
    }

    private static EntityCoordinates At(EntityUid grid, Vector2i tile) => new(grid, new Vector2(tile.X + 0.5f, tile.Y + 0.5f));
}
