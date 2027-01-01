#nullable enable
using Content.Server._WG.EngineCompat;
using Content.Server._WG.Performance;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Shared.Atmos;
using System.Collections.Generic;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>An atmos fix marker leaves a grid in play, and <c>fixgridatmos</c> still gives its tile the marked mix.</summary>
[TestFixture]
[TestOf(typeof(WGAtmosFixMarkerSystem))]
public sealed class WGAtmosFixMarkerTest
{
    [Test]
    public async Task MarkersGoAndTheirTilesAreRemembered()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var atmos = server.System<AtmosphereSystem>();
        var testMap = await pair.CreateTestMap();

        var grid = EntityUid.Invalid;
        var marker = EntityUid.Invalid;
        await server.WaitPost(() =>
        {
            var gridEnt = maps.CreateGridEntity(testMap.MapId);
            grid = gridEnt.Owner;
            server.System<SharedTransformSystem>().SetWorldPosition(grid, new System.Numerics.Vector2(300f, 300f));
            for (var x = 0; x < 3; x++)
            {
                for (var y = 0; y < 3; y++)
                {
                    maps.SetTile(grid, gridEnt.Comp, new Vector2i(x, y), testMap.Tile.Tile);
                }
            }

            entMan.EnsureComponent<GridAtmosphereComponent>(grid);
            marker = entMan.SpawnAttachedTo("AtmosFixBlockerMarker", maps.GridTileToLocal(grid, gridEnt.Comp, new Vector2i(1, 1)));
        });

        await server.WaitRunTicks(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityExists(marker), Is.False, "the marker should go once the grid is in play");
            Assert.That(entMan.GetComponent<WGAtmosFixTilesComponent>(grid).Modes,
                Is.EquivalentTo(new Dictionary<Vector2i, int> { [new Vector2i(1, 1)] = 1 }));

            atmos.WgFixGridAtmos(grid);
            Assert.Multiple(() =>
            {
                Assert.That(atmos.GetTileMixture(grid, null, new Vector2i(1, 1))?.TotalMoles, Is.EqualTo(0f).Within(0.01f),
                    "the marked tile should be left a vacuum");
                Assert.That(atmos.GetTileMixture(grid, null, new Vector2i(0, 0))?.GetMoles(Gas.Oxygen),
                    Is.EqualTo(Atmospherics.OxygenMolesStandard).Within(0.01f), "an unmarked tile should get air");
            });

            entMan.DeleteEntity(grid);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A piece broken off takes its own tiles' modes, though it numbers them anew, and leaves the hull its own.</summary>
    [Test]
    public async Task ABrokenOffPieceTakesItsOwnModes()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var testMap = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(CVars.GridSplitting, true);
            var gridEnt = maps.CreateGridEntity(testMap.MapId);
            var grid = gridEnt.Owner;
            server.System<SharedTransformSystem>().SetWorldPosition(grid, new System.Numerics.Vector2(300f, 300f));
            for (var x = 0; x < 7; x++)
            {
                maps.SetTile(grid, gridEnt.Comp, new Vector2i(x, 0), testMap.Tile.Tile);
            }

            var modes = entMan.EnsureComponent<WGAtmosFixTilesComponent>(grid).Modes;
            for (var x = 0; x < 7; x++)
            {
                modes[new Vector2i(x, 0)] = x + 1;
            }

            maps.SetTile(grid, gridEnt.Comp, new Vector2i(3, 0), Tile.Empty);

            var piece = EntityUid.Invalid;
            var offset = Vector2i.Zero;
            var query = entMan.EntityQueryEnumerator<WGGridSplitOriginComponent>();
            while (query.MoveNext(out var uid, out var origin))
            {
                if (origin.Source == grid)
                    (piece, offset) = (uid, origin.Offset);
            }

            Assert.That(piece, Is.Not.EqualTo(EntityUid.Invalid), "cutting the middle tile should split the grid");
            Assert.That(offset, Is.Not.EqualTo(Vector2i.Zero), "the piece kept the old numbering, so this test shows nothing");
            var taken = entMan.GetComponent<WGAtmosFixTilesComponent>(piece).Modes;
            Assert.That(taken, Has.Count.EqualTo(3));
            foreach (var (tile, mode) in taken)
            {
                Assert.That(mode, Is.EqualTo((tile + offset).X + 1), $"tile {tile} of the piece has another tile's mode");
                Assert.That(modes, Does.Not.ContainKey(tile + offset), "the hull should not keep a mode for a tile it lost");
            }

            server.System<WGAtmosFixMarkerSystem>().Carry(entMan.GetComponent<WGAtmosFixTilesComponent>(piece), grid, offset);
            foreach (var (tile, mode) in taken)
            {
                Assert.That(modes[tile + offset], Is.EqualTo(mode), "a section put back should bring its modes");
            }

            entMan.DeleteEntity(piece);
            entMan.DeleteEntity(grid);
        });

        await pair.CleanReturnAsync();
    }
}
