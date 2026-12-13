using Content.Shared.Parallax.Biomes;
using Robust.Shared.Map.Components;
using Robust.Shared.Map;

namespace Content.Server.Parallax;

/// <summary>Cavern access to BiomeComponent's chunk bookkeeping.</summary>
public sealed partial class BiomeSystem
{
    /// <summary>Whether an entity's view may generate terrain: anything but a ghost without the loading tag.</summary>
    public bool WgCanLoad(EntityUid uid)
    {
        return CanLoad(uid);
    }

    /// <summary>Half the side of the box around a loader whose chunks load, in tiles.</summary>
    public float WgLoadRange => _loadRange;

    /// <summary>Load the far landing before checking a vehicle footprint, without holding the chunks open.</summary>
    public void WgLoadStairsLanding(Entity<BiomeComponent, MapGridComponent> biome, Vector2i stairs)
    {
        var reach = new Vector2i(6, 6);
        var low = SharedMapSystem.GetChunkIndices(stairs - reach, ChunkSize);
        var high = SharedMapSystem.GetChunkIndices(stairs + reach, ChunkSize);
        for (var x = low.X; x <= high.X; x++)
        for (var y = low.Y; y <= high.Y; y++)
            WgLoadChunk(biome, new Vector2i(x, y) * ChunkSize, hold: false);
    }

    /// <summary>Whether the biome chunk holding this tile index is loaded.</summary>
    public bool WgIsChunkLoaded(Entity<BiomeComponent> biome, Vector2i index)
    {
        var chunkOrigin = SharedMapSystem.GetChunkIndices(index, ChunkSize) * ChunkSize;

        return biome.Comp.LoadedChunks.Contains(chunkOrigin);
    }

    /// <summary>
    /// Whether an entity is one the biome spawned on this tile: one it still tracks, or one an unload kept where it
    /// grew.
    /// </summary>
    public bool WgIsBiomeSpawned(Entity<BiomeComponent> biome, EntityUid uid, Vector2i index)
    {
        var chunkOrigin = SharedMapSystem.GetChunkIndices(index, ChunkSize) * ChunkSize;

        return biome.Comp.LoadedEntities.TryGetValue(chunkOrigin, out var loaded)
               && loaded.TryGetValue(uid, out var tile)
               && tile == index
               || TryComp<Content.Server._WG.Planets.WGBiomeGrownComponent>(uid, out var grown) && grown.Tile == index;
    }
}
