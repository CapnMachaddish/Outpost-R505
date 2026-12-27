#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Planets;
using Content.Server.Parallax;
using Content.Shared._WG.CCVar;
using Content.Shared.Parallax.Biomes;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using static Content.IntegrationTests.Tests._WG.Caverns.CavernFixture;

namespace Content.IntegrationTests.Tests._WG.Caverns;

/// <summary>
/// Someone walking through a cavern with the load reach and budget a server ships with, where the other tests load the
/// whole area at once.
/// </summary>
[TestFixture]
[TestOf(typeof(BiomeSystem))]
public sealed class CavernWalkTest
{
    private const string Surface = "WGSurfaceMerak";
    private const string Marker = "WGCavernFaunaMerak";

    /// <summary>Where the walk starts; it goes east from there.</summary>
    private static readonly Vector2i Home = new(200, 40);

    /// <summary>How many tiles the walk is long.</summary>
    private const int Steps = 40;

    /// <summary>Tiles each way that a client sees, near enough.</summary>
    private const int View = 12;

    /// <summary>Tiles ahead of the walker of the ground looked at for animals: in the last chunk of the whole load area.</summary>
    private const int Ahead = 33;

    /// <summary>The ground in view is there at every step, and an animal can appear at the far end of what is loaded ahead.</summary>
    [Test]
    public async Task TheGroundKeepsUpAndAnimalsAppearAhead()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var biomes = server.System<BiomeSystem>();
        var maps = server.System<SharedMapSystem>();
        var ecology = server.System<WGPlanetFaunaSystem>();

        await EnableCaverns(pair);
        await DisableClaims(pair);
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(PlanetCVars.TerrainLoadReach, PlanetCVars.TerrainLoadReach.DefaultValue);
            server.CfgMan.SetCVar(PlanetCVars.TerrainLoadBudget, PlanetCVars.TerrainLoadBudget.DefaultValue);
        });
        var world = await BuildWorld(pair, Surface);

        try
        {
            var viewer = await PlanetFixture.AttachViewer(pair, world.Cavern, TileCentre(Home));
            await pair.RunTicksSync(pair.SecondsToTicks(5f));

            // A tile every seven ticks, which is about a walk.
            for (var step = 0; step <= Steps; step++)
            {
                var at = Home + new Vector2i(step, 0);
                await server.WaitPost(() => server.System<SharedTransformSystem>()
                    .SetCoordinates(viewer, new EntityCoordinates(world.Cavern, TileCentre(at))));
                await pair.RunTicksSync(7);

                await server.WaitAssertion(() =>
                {
                    var biome = (world.Cavern, entMan.GetComponent<BiomeComponent>(world.Cavern));
                    var missing = ChunkOrigins(at - new Vector2i(View, View), at + new Vector2i(View, View))
                        .Where(chunk => !biomes.WgIsChunkLoaded(biome, chunk))
                        .ToList();
                    Assert.That(missing, Is.Empty, $"{step} tiles on, ground in view is not loaded: {string.Join(", ", missing)}.");
                });
            }

            await pair.RunTicksSync(pair.SecondsToTicks(3f));
            await server.WaitAssertion(() =>
            {
                var biome = (world.Cavern, entMan.GetComponent<BiomeComponent>(world.Cavern));
                var grid = entMan.GetComponent<MapGridComponent>(world.Cavern);
                var end = Home + new Vector2i(Steps, 0);

                // Open floor with a den on it, in four rows, as which halls lie ahead is down to the seed.
                foreach (var y in new[] { -12, -4, 4, 12 })
                {
                    var spot = end + new Vector2i(Ahead, y);
                    Assert.That(biomes.WgIsChunkLoaded(biome, spot), Is.True, $"The ground at {spot} ahead is not loaded, so nothing can appear on it.");

                    foreach (var uid in maps.GetAnchoredEntities(world.Cavern, grid, spot).ToList())
                        entMan.DeleteEntity(uid);

                    entMan.SpawnAttachedTo(Marker, new EntityCoordinates(world.Cavern, TileCentre(spot)));
                }

                // Animals come at random round the walker and keep others off near them. Each round uses up the spots it
                // took, so clearing them away leaves those ahead sooner or later.
                var viewers = new[] { new EntityCoordinates(world.Cavern, TileCentre(end)) };
                var appeared = false;
                for (var round = 0; round < 60 && !appeared; round++)
                {
                    ecology.RefreshPopulation(viewers);
                    var animals = Animals(entMan, world.Cavern);
                    appeared = animals.Any(animal => animal.X >= end.X + Ahead - 1);
                    if (appeared)
                        continue;

                    foreach (var (uid, _) in animals)
                        entMan.DeleteEntity(uid);
                }

                Assert.That(appeared, Is.True, "No animal appeared ahead of the walker.");
            });
        }
        finally
        {
            await Teardown(pair, world);
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>A cavern's wild animals and how far east each stands.</summary>
    private static List<(EntityUid Uid, float X)> Animals(IEntityManager entMan, EntityUid cavern)
    {
        var found = new List<(EntityUid, float)>();
        var query = entMan.EntityQueryEnumerator<WGPlanetWildlifeComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var wildlife, out var xform))
        {
            if (wildlife.Ground == cavern)
                found.Add((uid, xform.LocalPosition.X));
        }

        return found;
    }
}