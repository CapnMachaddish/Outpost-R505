#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Content.Server.Parallax;
using Content.Shared.Chemistry.Components;
using Content.Shared.Fluids.Components;
using Content.Shared.Parallax.Biomes;
using Content.Shared.StepTrigger.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Liquids;

/// <summary>Counts even short-lived spawns while a biome loads and restores its chunks.</summary>
[TestFixture]
[TestOf(typeof(BiomeSystem))]
public sealed class LiquidTerrainTest
{
    [TestPrototypes]
    private const string Biomes = @"
- type: biomeTemplate
  id: WGLiquidBareTest
  layers:
  - !type:BiomeTileLayer
    tile: FloorPlanetDirt
    threshold: -1

- type: biomeTemplate
  id: WGLiquidSeaTest
  layers:
  - !type:BiomeTileLayer
    tile: FloorWater
    threshold: -1
  - !type:BiomeTileLayer
    tile: FloorPlanetDirt
    threshold: 0.7
    noise: { seed: 71, noiseType: OpenSimplex2, frequency: 0.012 }
";

    /// <summary>Every sample loads the same circle of eight-tile biome chunks on an empty map.</summary>
    [TestCase("WGLiquidBareTest")]
    [TestCase("WGBiomeAsclepiu")]
    [TestCase("WGLiquidSeaTest")]
    [TestCase("WGArchipelago")]
    [TestCase("WGBenthic")]
    public async Task TerrainCost(string template)
    {
        var radius = Environment.GetEnvironmentVariable("WG_LIQUID_RADIUS") switch
        {
            "256" => 256,
            "384" => 384,
            _ => 48,
        };
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var biomes = server.System<BiomeSystem>();
        var map = await pair.CreateTestMap();
        var id = map.MapUid;
        var chunks = new List<Vector2i>();
        for (var x = -radius; x < radius; x += 8)
        for (var y = -radius; y < radius; y += 8)
        {
            if ((x + 4) * (x + 4) + (y + 4) * (y + 4) <= radius * radius)
                chunks.Add(new Vector2i(x, y));
        }

        await server.WaitAssertion(() =>
        {
            var proto = server.ResolveDependency<IPrototypeManager>().Index<BiomeTemplatePrototype>(
                template == "WGBenthic" ? "WGArchipelago" : template);
            biomes.EnsurePlanet(id, proto, 20260913);
            if (template is "WGArchipelago" or "WGBenthic")
            {
                var surface = server.ResolveDependency<IPrototypeManager>()
                    .Index<Content.Shared._WG.Planets.WGPlanetSurfacePrototype>("WGSurfaceNeris");
                biomes.WgLandingIsland(id, System.Numerics.Vector2.Zero, surface.LandingIsland, false, surface.IslandOffsets);
            }
            if (template == "WGBenthic")
            {
                var biome = em.GetComponent<BiomeComponent>(id);
                biomes.WgDeriveSeabed((id, biome), biome);
            }
            var ground = new Entity<BiomeComponent, MapGridComponent>(id,
                em.GetComponent<BiomeComponent>(id), em.GetComponent<MapGridComponent>(id));
            var created = new Dictionary<string, int>();
            var removed = new Dictionary<string, int>();
            var peak = 0;
            var live = 0;
            var solutions = 0;
            var triggers = 0;
            var puddles = 0;

            void Spawned(Entity<MetaDataComponent> ent)
            {
                var name = ent.Comp.EntityPrototype?.ID ?? "anonymous";
                created[name] = created.GetValueOrDefault(name) + 1;
                peak = Math.Max(peak, ++live);
                if (em.HasComponent<SolutionComponent>(ent))
                    solutions++;
                if (em.HasComponent<StepTriggerComponent>(ent))
                    triggers++;
                if (em.HasComponent<PuddleComponent>(ent))
                    puddles++;
            }

            void Deleted(Entity<MetaDataComponent> ent)
            {
                var name = ent.Comp.EntityPrototype?.ID ?? "anonymous";
                removed[name] = removed.GetValueOrDefault(name) + 1;
                live--;
            }

            em.EntityInitialized += Spawned;
            em.EntityDeleted += Deleted;
            try
            {
                var allocated = GC.GetAllocatedBytesForCurrentThread();
                var watch = Stopwatch.StartNew();
                foreach (var chunk in chunks)
                    biomes.WgLoadChunk(ground, chunk, hold: false);
                watch.Stop();
                allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
                var loaded = live;
                foreach (var chunk in chunks)
                    biomes.WgStashIfIdle(ground, chunk);
                var idle = live;
                foreach (var chunk in chunks.Where(c => Math.Abs(c.X) <= 16 && Math.Abs(c.Y) <= 16))
                    biomes.WgLoadChunk(ground, chunk, hold: false);

                TestContext.Out.WriteLine($"terrain={template} r={radius} tiles={chunks.Count * 64} " +
                    $"ms={watch.Elapsed.TotalMilliseconds:F1} alloc={allocated} workingSet={Environment.WorkingSet} " +
                    $"peak={peak} loaded={loaded} stashed={idle} restored={live} " +
                    $"solutions={solutions} triggers={triggers} puddles={puddles} " +
                    $"created={string.Join(",", created.OrderBy(p => p.Key))} deleted={string.Join(",", removed.OrderBy(p => p.Key))}");
                Assert.That(chunks.Count, Is.Positive);
                Assert.That(created.ContainsKey("MonoFloorWaterEntity"), Is.False);
                Assert.That(solutions, Is.Zero);
                Assert.That(triggers, Is.Zero);
                Assert.That(puddles, Is.Zero);
                if (template != "WGBiomeAsclepiu")
                    Assert.That(created, Is.Empty, "Terrain alone spawned entities during generation or restore.");
            }
            finally
            {
                em.EntityInitialized -= Spawned;
                em.EntityDeleted -= Deleted;
            }
        });
        await pair.CleanReturnAsync();
    }
}
