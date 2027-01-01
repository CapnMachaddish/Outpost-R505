#nullable enable
using System.Collections.Generic;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Liquids;
using Content.Server._WG.Planets;
using Content.Server.Parallax;
using Content.Shared._WG.Liquids;
using Content.Shared._WG.Planets;
using Content.Shared.Gravity;
using Content.Shared.Maps;
using Content.Shared.Parallax.Biomes;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Liquids;

/// <summary>The sea cools with depth to its deep temperature, a recipe can fix the surface, and off a world water stays 25 C.</summary>
[TestFixture]
[TestOf(typeof(WGSeaSpillSystem))]
public sealed class WaterTemperatureTest
{
    private static readonly ProtoId<WGPlanetSurfacePrototype> Neris = "WGSurfaceNeris";

    [Test]
    public void DepthRunsFromSurfaceToDeep()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGWaterTemperature.AtDepth(298.15f, 277.15f, 0f), Is.EqualTo(298.15f).Within(0.001f));
            Assert.That(WGWaterTemperature.AtDepth(298.15f, 277.15f, 4f), Is.EqualTo(287.65f).Within(0.001f));
            Assert.That(WGWaterTemperature.AtDepth(298.15f, 277.15f, 20f), Is.EqualTo(277.15f).Within(0.001f));
            Assert.That(WGWaterTemperature.AtDepth(275f, 277.15f, 8f), Is.EqualTo(275f).Within(0.001f),
                "Water below is never warmer than at the surface.");
            Assert.That(WGWaterTemperature.FromAir(180f), Is.EqualTo(WGWaterTemperature.Coldest));
            Assert.That(WGWaterTemperature.FromAir(330f), Is.EqualTo(WGWaterTemperature.Warmest));
        });
    }

    [TestCase("WGTrenchBed", 277.15f)]
    [TestCase("WGChannelBed", 285.18f)]
    [TestCase("WGSandBed", 289.6f)]
    public async Task DiversFeelTheDepthOfTheBed(string bed, float kelvin)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var scene = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var spills = server.System<WGSeaSpillSystem>();
        await server.WaitAssertion(() =>
        {
            var grid = scene.Grid;
            maps.SetTile(grid, Vector2i.Zero, new Tile(tiles[bed].TileId));
            em.EnsureComponent<WGSwimBelowComponent>(grid);
            var gravity = em.EnsureComponent<GravityComponent>(grid);
            gravity.Enabled = gravity.Inherent = true;
            em.Dirty(grid, gravity);
            var ocean = em.EnsureComponent<WGOceanLayerComponent>(scene.MapUid);
            ocean.Submerged = true;
            ocean.SeaTemperature = 290f;
            ocean.DeepTemperature = 277.15f;
            var diver = em.SpawnAttachedTo("MobHuman", maps.GridTileToLocal(grid, grid.Comp, Vector2i.Zero));
            Assert.That(spills.Immersion(diver, out var fraction), Is.EqualTo(kelvin).Within(0.05f));
            Assert.That(fraction, Is.EqualTo(1f));
            maps.SetTile(grid, Vector2i.Zero, new Tile(tiles["FloorSteel"].TileId));
            Assert.That(spills.FloodWater(grid, Vector2i.Zero), Is.EqualTo(277.15f).Within(0.05f),
                "A built floor with no known bed takes trench water.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WaterOffAWorldStaysAtTwentyFive()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var scene = await pair.CreateTestMap();
        var spills = server.System<WGSeaSpillSystem>();
        await server.WaitAssertion(() =>
        {
            Assert.That(spills.SurfaceWater(scene.MapUid), Is.EqualTo(WGWaterTemperature.Default));
            Assert.That(spills.SeaWater(scene.MapUid, 8f), Is.EqualTo(WGWaterTemperature.Default));
        });
        await pair.CleanReturnAsync();
    }
    /// <summary>On Neris itself: the bed under a sea, a floor built there and the season, whether or not the surface is streamed in.</summary>
    [Test]
    public async Task NerisCoolsWithDepthEvenUnderAStreamedOutSurface()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var biomes = server.System<BiomeSystem>();
        var spills = server.System<WGSeaSpillSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var turf = server.System<TurfSystem>();
        var layers = new List<EntityUid>();
        await PlanetFixture.EnableFeature(pair);
        try
        {
            await server.WaitAssertion(() =>
            {
                var proto = server.ResolveDependency<IPrototypeManager>().Index(Neris);
                var built = server.System<WGPlanetNetworkSystem>().BuildNetwork(proto, Vector2.Zero, "Neris", null)!.Value;
                var network = em.GetComponent<WGPlanetNetworkComponent>(built);
                layers.AddRange(network.Layers);
                var top = network.GroundMap;
                var bed = network.LowerLayers[0];
                var surface = em.GetComponent<MapGridComponent>(top);
                var grid = em.GetComponent<MapGridComponent>(bed);
                var recipe = em.GetComponent<BiomeComponent>(top);

                foreach (var (sea, depth, kelvin) in new[] { ("WGSea", 3f, 290.275f), ("WGSeaTrench", 8f, 277.15f) })
                {
                    var at = Find(sea);
                    Assert.That(maps.TryGetTile(surface, at, out var loaded) && !loaded.IsEmpty, Is.False,
                        "The surface over the test cell should not be streamed in.");
                    biomes.WgLoadStairsLanding((bed, em.GetComponent<BiomeComponent>(bed), grid), at);
                    maps.TryGetTile(grid, at, out var natural);
                    Assert.That(turf.GetContentTileDefinition(natural).WGBedDepth, Is.EqualTo(depth));
                    Assert.That(spills.FloodWater(bed, at), Is.EqualTo(kelvin).Within(0.05f), $"The bed under {sea}.");
                    maps.SetTile(bed, grid, at, new Tile(tiles["FloorSteel"].TileId));
                    Assert.That(spills.FloodWater(bed, at), Is.EqualTo(kelvin).Within(0.05f),
                        $"A floor built under {sea} with the surface streamed out.");

                    maps.SetTile(top, surface, at, new Tile(tiles["FloorSteel"].TileId));
                    Assert.That(spills.FloodWater(bed, at), Is.EqualTo(kelvin).Within(0.05f),
                        $"A deck on the surface over {sea} doesn't warm the bed.");
                    var hull = maps.CreateGridEntity(em.GetComponent<MapComponent>(bed).MapId);
                    maps.SetTile(hull, Vector2i.Zero, new Tile(tiles["FloorSteel"].TileId));
                    server.System<SharedTransformSystem>().SetWorldPosition(hull, maps.GridTileToWorldPos(bed, grid, at) - new Vector2(0.5f, 0.5f));
                    Assert.That(spills.FloodWater(hull, Vector2i.Zero), Is.EqualTo(kelvin).Within(0.05f), $"A flooded hull under {sea}.");
                    em.DeleteEntity(hull);
                }

                Assert.That(spills.SurfaceWater(top), Is.EqualTo(298.15f).Within(0.05f));
                em.GetComponent<WGPlanetWeatherComponent>(built).BaseTemperature = 283.15f;
                Assert.That(spills.SurfaceWater(top), Is.EqualTo(283.15f).Within(0.05f), "The sea follows its world's air.");
                Assert.That(spills.SeaWater(bed, 8f), Is.EqualTo(277.15f).Within(0.05f));

                Vector2i Find(string id)
                {
                    for (var x = 200; x < 1200; x += 7)
                    for (var y = 200; y < 1200; y += 7)
                    {
                        var at = new Vector2i(x, y);
                        if (biomes.TryGetBiomeTile(at, recipe.Layers, recipe.Seed, (Entity<MapGridComponent>?) null, out var tile) &&
                            turf.GetContentTileDefinition(tile.Value).ID == id)
                            return at;
                    }

                    Assert.Fail($"Neris has no {id}.");
                    return default;
                }
            });
        }
        finally
        {
            if (layers.Count > 0)
                await PlanetFixture.Teardown(pair, layers);
        }
        await pair.CleanReturnAsync();
    }
}
