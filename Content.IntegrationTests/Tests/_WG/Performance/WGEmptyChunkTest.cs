#nullable enable
using System.Linq;
using System.Numerics;
using Content.Server.Worldgen.Components;
using Content.Server.Worldgen.Components.Debris;
using Content.Server.Worldgen.Systems;
using Content.Server.Worldgen.Systems.Debris;
using Content.Shared._WG.Performance;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>World chunks with nothing in them load, answer and unload the same as data as they do as entities.</summary>
[TestFixture]
[TestOf(typeof(WorldControllerSystem))]
public sealed class WGEmptyChunkTest
{
    // The chunks carry what a biome would give them. A map with BiomeSelection is a sector map to the Lattice, which builds
    // its anchor stations there, and their consoles load chunks as well.
    [TestPrototypes]
    private const string Prototypes = @"
- type: noiseChannel
  id: WGEmptyChunkTestDensity
  noiseType: Perlin
  outputMultiplier: 0
  minimum: 60

- type: entity
  id: WGEmptyChunkTestRock
  components:
  - type: LocalityLoader
    loadingDistance: 64

- type: entity
  parent: WorldChunk
  id: WGEmptyChunkTestBarrenChunk
  components:
  - type: DebrisFeaturePlacerController
    densityNoiseChannel: WGEmptyChunkTestDensity
    randomCancelChance: 1
  - type: SimpleDebrisSelector
    debrisTable:
    - id: WGEmptyChunkTestRock

- type: entity
  parent: WorldChunk
  id: WGEmptyChunkTestRockyChunk
  components:
  - type: DebrisFeaturePlacerController
    densityNoiseChannel: WGEmptyChunkTestDensity
    randomCancelChance: 0
  - type: SimpleDebrisSelector
    debrisTable:
    - id: WGEmptyChunkTestRock

- type: entity
  id: WGEmptyChunkTestBarrenWorld
  components:
  - type: WorldController
    chunkProto: WGEmptyChunkTestBarrenChunk

- type: entity
  id: WGEmptyChunkTestRockyWorld
  components:
  - type: WorldController
    chunkProto: WGEmptyChunkTestRockyChunk
";

    private static readonly Vector2 Here = new(64f, 64f);
    private static readonly Vector2 FarAway = new(200000f, 64f);

    /// <summary>
    /// The same chunks load whether empty ones are data or not; they stay through the grace, unload after it and load
    /// again when somebody is back.
    /// </summary>
    [Test]
    public async Task EmptyChunksLoadAndUnloadTheSame([Values] bool asData)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var world = server.System<WorldControllerSystem>();
        var xforms = server.System<SharedTransformSystem>();
        var (map, loader) = await MakeWorld(pair, "WGEmptyChunkTestBarren", asData);

        try
        {
            // 128 m is two chunks out, once the controller has added its margin: a disc of 13.
            await WaitFor(pair, () => world.WGCountLoaded(map), Held(13), "The chunks round the loader, as entities and as data");
            await server.WaitAssertion(() =>
            {
                var controller = entMan.GetComponent<WorldControllerComponent>(map);
                Assert.That(controller.Chunks, Has.Count.EqualTo(asData ? 0 : 13));
                Assert.That(world.WGTryGetLoaders(map, Vector2i.Zero, controller, out var loaders), Is.True);
                Assert.That(loaders, Is.EquivalentTo(new[] { loader }), "The chunk doesn't say who loads it.");
                Assert.That(world.WGTryGetLoaders(map, new Vector2i(9, 9), controller, out _), Is.False, "A chunk nobody loads is loaded.");
                Assert.That(controller.Chunks, Has.Count.EqualTo(asData ? 0 : 13), "Asking for a chunk made one.");
                xforms.SetWorldPosition(loader, FarAway);
            });

            // The next sweep loads the chunks out there; those here are still in their grace.
            await WaitFor(pair, () => world.WGCountLoaded(map), Held(26), "The chunks at both places, those left behind being in their grace");
            await WaitFor(pair, () => world.WGCountLoaded(map), Held(13), "The chunks out there alone, once the grace is over");
            await server.WaitPost(() => xforms.SetWorldPosition(loader, Here));
            await WaitFor(pair, () => IsLoaded(entMan, world, map, Vector2i.Zero), true, "Coming back loads the chunk");
        }
        finally
        {
            await server.WaitPost(() => entMan.DeleteEntity(map));
        }

        await pair.CleanReturnAsync();
        return;

        (int Entities, int Data) Held(int count)
        {
            return asData ? (0, count) : (count, 0);
        }
    }

    /// <summary>A chunk that lays out rocks is an entity either way, and owns them.</summary>
    [Test]
    public async Task ChunksWithRocksStayEntities([Values] bool asData)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var world = server.System<WorldControllerSystem>();
        var (map, _) = await MakeWorld(pair, "WGEmptyChunkTestRocky", asData);

        try
        {
            await WaitFor(pair, () => world.WGCountLoaded(map), (13, 0), "The chunks with rocks, as entities and as data");
            await server.WaitAssertion(() =>
            {
                foreach (var chunk in entMan.GetComponent<WorldControllerComponent>(map).Chunks.Values)
                {
                    var rocks = entMan.GetComponent<DebrisFeaturePlacerControllerComponent>(chunk).OwnedDebris.Values;
                    Assert.That(rocks, Is.Not.Empty, "A chunk of the rocky biome laid out no rock.");
                    Assert.That(rocks.All(rock => entMan.EntityExists(rock)), Is.True);
                }
            });
        }
        finally
        {
            await server.WaitPost(() => entMan.DeleteEntity(map));
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A rock set down in an empty chunk belongs to it, as when a claimed rock is let go: the chunk is an entity again,
    /// still loaded, lays out nothing more, and unloads with the rock.
    /// </summary>
    [Test]
    public async Task ARockCanBeGivenToAnEmptyChunk([Values] bool asData)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var world = server.System<WorldControllerSystem>();
        var debris = server.System<DebrisFeaturePlacerSystem>();
        var xforms = server.System<SharedTransformSystem>();
        var (map, loader) = await MakeWorld(pair, "WGEmptyChunkTestBarren", asData);
        EntityUid chunk = default, rock = default;

        try
        {
            await WaitFor(pair, () => IsLoaded(entMan, world, map, Vector2i.Zero), true, "The loader's own chunk is loaded");
            await server.WaitAssertion(() =>
            {
                rock = entMan.SpawnAttachedTo(null, new EntityCoordinates(map, Here));
                debris.ReturnDebris(rock);
                Assert.That(debris.GetDebrisOwner(rock), Is.Not.Null, "The chunk didn't take the rock.");
                chunk = debris.GetDebrisOwner(rock)!.Value;
                Assert.That(entMan.GetComponent<WorldControllerComponent>(map).Chunks[Vector2i.Zero], Is.EqualTo(chunk));
                Assert.That(entMan.HasComponent<LoadedChunkComponent>(chunk), Is.True, "The chunk forgot that it is loaded.");
                Assert.That(entMan.GetComponent<LoadedChunkComponent>(chunk).Loaders, Is.EquivalentTo(new[] { loader }));
                Assert.That(entMan.GetComponent<DebrisFeaturePlacerControllerComponent>(chunk).OwnedDebris, Has.Count.EqualTo(1));
                xforms.SetWorldPosition(loader, FarAway);
            });

            await WaitFor(pair, () => entMan.HasComponent<LoadedChunkComponent>(chunk), false, "The chunk is loaded");
            await WaitFor(pair, () => entMan.EntityExists(rock), false, "The rock outlives the chunk it was given to");
        }
        finally
        {
            await server.WaitPost(() => entMan.DeleteEntity(map));
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>What waits for somebody to come near is told so in an empty chunk, and makes no chunks round itself.</summary>
    [Test]
    public async Task WhatWaitsForAVisitorIsTold([Values] bool asData)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var world = server.System<WorldControllerSystem>();
        var (map, _) = await MakeWorld(pair, "WGEmptyChunkTestBarren", asData);
        EntityUid near = default, far = default;

        try
        {
            await WaitFor(pair, () => IsLoaded(entMan, world, map, Vector2i.Zero), true, "The loader's own chunk is loaded");
            await server.WaitPost(() =>
            {
                near = entMan.SpawnAttachedTo("WGEmptyChunkTestRock", new EntityCoordinates(map, Here + new Vector2(20f, 0f)));
                far = entMan.SpawnAttachedTo("WGEmptyChunkTestRock", new EntityCoordinates(map, new Vector2(-50000f, 0f)));
            });

            await WaitFor(pair, () => entMan.HasComponent<LocalityLoaderComponent>(near), false, "The rock near the loader still waits to be told");
            await pair.RunSeconds(1f); // Each rock looks twice a second.
            await server.WaitAssertion(() =>
            {
                Assert.That(entMan.HasComponent<LocalityLoaderComponent>(far), Is.True, "A rock nobody is near was told somebody is.");
                Assert.That(entMan.GetComponent<WorldControllerComponent>(map).Chunks.Keys.Where(at => at.X < -100), Is.Empty,
                    "A rock nobody is near made the chunks round itself.");
            });
        }
        finally
        {
            await server.WaitPost(() => entMan.DeleteEntity(map));
        }

        await pair.CleanReturnAsync();
    }

    private static bool IsLoaded(IEntityManager entMan, WorldControllerSystem world, EntityUid map, Vector2i at)
    {
        return world.WGTryGetLoaders(map, at, entMan.GetComponent<WorldControllerComponent>(map), out _);
    }

    /// <summary>A world map of one kind of chunk with a loader on it. The pair puts the cvars back when it is returned.</summary>
    private static async Task<(EntityUid Map, EntityUid Loader)> MakeWorld(Pair.TestPair pair, string kind, bool asData)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        EntityUid map = default, loader = default;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(WGEmptyChunkCVars.EmptyChunksAsData, asData);
            server.CfgMan.SetCVar(WGPerformanceCVars.ChunkUnloadGrace, 5f);
            map = server.System<SharedMapSystem>().CreateMap(out var mapId);
            var world = server.ProtoMan.Index<EntityPrototype>(kind + "World");
            entMan.AddComponents(map, world.Components);
            loader = entMan.Spawn(null, new MapCoordinates(Here, mapId));
            entMan.EnsureComponent<WorldLoaderComponent>(loader);
        });
        return (map, loader);
    }

    /// <summary>
    /// Runs until what is found is what is expected, for up to 20 seconds, and fails with both if it never is. The
    /// controller sweeps once a second.
    /// </summary>
    private static async Task WaitFor<T>(Pair.TestPair pair, Func<T> find, T expected, string what) where T : struct, IEquatable<T>
    {
        T found = default;
        var met = false;
        for (var i = 0; i < 600 && !met; i++)
        {
            await pair.RunTicksSync(1);
            await pair.Server.WaitPost(() => found = find());
            met = found.Equals(expected);
        }

        Assert.That(met, Is.True, $"{what}: expected {expected}, found {found} after 600 ticks.");
    }
}
