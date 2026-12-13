#nullable enable
using Content.Server._Mono.Cleanup;
using Content.Server._Mono.GridClaimer;
using Content.Server.Shuttles.Systems;
using Content.Server.Worldgen.Components.Debris;
using Content.Server.Worldgen.Systems.Debris;
using Content.Shared._Mono.CCVar;
using Content.Shared._WG.Cleanup;
using Content.Shared.Shuttles.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._WG.Cleanup;

/// <summary>Grid cleanup leaves a world chunk's asteroids and wrecks to their chunk, unless the cvar says otherwise.</summary>
[TestFixture]
[TestOf(typeof(GridCleanupSystem))]
public sealed class GridCleanupFieldTest
{
    [Test]
    public async Task ChunkDebrisIsLeftToItsChunk()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(WGCleanupCVars.GridInterval, 0f);

            var loose = CreateHull(entMan, map);
            Assert.That(GetsCleaned(server, loose), Is.True, "A loose hull should go, or this test shows nothing.");

            var controller = entMan.SpawnEntity(null, map.MapCoords);
            entMan.AddComponent<DebrisFeaturePlacerControllerComponent>(controller);
            var rock = CreateHull(entMan, map);
            entMan.System<DebrisFeaturePlacerSystem>().AdoptDebris(controller, rock);
            Assert.That(GetsCleaned(server, rock), Is.False, "Cleanup took debris a world chunk owns.");

            server.CfgMan.SetCVar(WGCleanupCVars.KeepFieldDebris, false);
            Assert.That(GetsCleaned(server, rock), Is.True, "With the cvar off, chunk debris goes like any grid.");

            entMan.DeleteEntity(rock);
            entMan.DeleteEntity(loose);
            entMan.DeleteEntity(controller);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A rock a banner claims belongs to no chunk, and cleanup still leaves it alone until the banner lets it go.</summary>
    [Test]
    public async Task ClaimedGridIsKept()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var claims = server.System<GridClaimerSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(WGCleanupCVars.GridInterval, 0f);

            var rock = CreateHull(entMan, map);
            entMan.EnsureComponent<ClaimableGridComponent>(rock);
            var banner = entMan.SpawnEntity("BannerNanotrasen", new EntityCoordinates(rock, 1.5f, 1.5f));
            claims.ClaimGrid(rock, (banner, entMan.GetComponent<GridClaimerComponent>(banner)));
            Assert.That(GetsCleaned(server, rock), Is.False, "Cleanup took a claimed grid.");

            claims.UnclaimGrid((banner, entMan.GetComponent<GridClaimerComponent>(banner)));
            Assert.That(GetsCleaned(server, rock), Is.True, "An unclaimed grid should go like any other.");
            entMan.DeleteEntity(rock);
        });

        await pair.CleanReturnAsync();
    }

    private static EntityUid CreateHull(IEntityManager entMan, TestMapData map)
    {
        var maps = entMan.System<SharedMapSystem>();
        var grid = maps.CreateGridEntity(map.MapId);
        for (var x = 0; x < 4; x++)
        {
            for (var y = 0; y < 4; y++)
            {
                maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), map.Tile.Tile);
            }
        }

        entMan.EnsureComponent<IFFComponent>(grid.Owner);
        entMan.System<ShuttleSystem>().AddIFFFlag(grid.Owner, IFFFlags.HideLabel);
        return grid.Owner;
    }

    /// <summary>Whether cleanup takes the grid within the wait and two checks more.</summary>
    private static bool GetsCleaned(Robust.UnitTesting.RobustIntegrationTest.ServerIntegrationInstance server, EntityUid grid)
    {
        var cleanup = server.EntMan.System<GridCleanupSystem>();
        var checks = (int) (server.CfgMan.GetCVar(MonoCVars.GridCleanupDuration) / 300f) + 2;
        for (var i = 0; i < checks; i++)
        {
            if (cleanup.WGShouldEntityCleanup(grid))
                return true;
        }

        return false;
    }
}
