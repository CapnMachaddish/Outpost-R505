using System.Linq;
using System.Numerics;
using Content.Shared.Maps;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Parallax.Biomes.Layers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server.Parallax;

public sealed partial class BiomeSystem
{
    private readonly List<(Vector2i, Tile)> _wgLakeBeds = new();

    /// <summary>Load only the seabed chunk receiving a loose object, without pinning it.</summary>
    public void WgLoadSeabedTile(Entity<BiomeComponent, MapGridComponent> biome, Vector2i index)
    {
        WgLoadChunk(biome, SharedMapSystem.GetChunkIndices(index, ChunkSize) * ChunkSize, hold: false);
    }

    /// <summary>Copy only the terrain recipe. Surface entities, decals and markers stay above water.</summary>
    public void WgDeriveSeabed(Entity<BiomeComponent> below, BiomeComponent surface)
    {
        SetSeed(below, below.Comp, surface.Seed, false);
        var layers = new List<IBiomeLayer>();
        foreach (var layer in surface.Layers.OfType<BiomeTileLayer>())
            layers.Add(layer.WGAsSeabed(ProtoManager.Index(layer.Tile).WGSeabedTile ?? "WGIslandBase"));
        below.Comp.Layers = layers;
        Dirty(below.Owner, below.Comp);
    }

    /// <summary>Add concentric terrain bands to this map's recipe before radar takes its copy.</summary>
    public void WgLandingIsland(EntityUid uid, Vector2 centre, float radius, bool below, Vector2[] islands)
    {
        if (radius <= 0 || !TryComp<BiomeComponent>(uid, out var biome))
            return;
        biome.Layers = new(biome.Layers);
        Band(17f, below ? "WGReefBed" : "WGSeaReef");
        Band(12f, below ? "WGSandBed" : "WGSeaShallows");
        Band(8f, below ? "WGIslandBase" : "WGBeachSand");
        Band(3f, below ? "WGIslandBase" : "FloorGrass");
        Dirty(uid, biome);

        void Band(float extra, string id)
        {
            // Lay all reefs before any sand so overlapping islands share a continuous beach.
            Add(centre, radius + extra, id);
            foreach (var offset in islands)
                Add(centre + offset, 10f + extra, id);
        }

        void Add(Vector2 at, float size, string id)
        {
            biome.Layers.Add(new BiomeTileLayer
            {
                Tile = id,
                WGIslandCentre = at,
                WGIslandRadius = size,
            });
        }
    }

    /// <summary>Resolve the original layer order before substituting the lake for the underlying bed.</summary>
    private Tile WgLakeTile(BiomeComponent biome, Vector2i at, Tile bed)
    {
        if (((ContentTileDefinition) TileDefManager[bed.TypeId]).WGLiquidDepth > 0 ||
            !WgWaterCandidate(biome.Layers, biome.Seed, at) ||
            !TryGetEntity(at, biome.Layers, bed, biome.Seed, (Entity<MapGridComponent>?) null, out var feature))
            return bed;

        var tile = WgLakeType(feature);
        return tile == null ? bed : new Tile(TileDefManager[tile].TileId);
    }

    private static string? WgLakeType(string feature)
    {
        return feature switch
        {
            "MonoFloorWaterEntity" => "WGLake",
            "WGThrasciasLakeWater" => "WGPolarLake",
            "WGBloodOcean" => "WGBloodLakeWater",
            "WGBloodRiver" => "WGBloodRiverWater",
            _ => null,
        };
    }

    /// <summary>Seasonal ice over natural terrain belongs to the biome when a chunk is unloaded.</summary>
    private bool WgNaturalTile(BiomeComponent biome, Vector2i at, Tile original, Tile current)
    {
        if (original == current)
            return true;

        var def = (ContentTileDefinition) TileDefManager[current.TypeId];
        if (def.WGLiquidDepth <= 0 && def.WGPhaseTile == null)
            return false;

        var natural = WgLakeTile(biome, at, original);
        return natural == current || def.WGLiquidDepth == 0 && def.WGPhaseTile is { } water &&
            ProtoManager.Index(water).TileId == natural.TypeId;
    }
}
