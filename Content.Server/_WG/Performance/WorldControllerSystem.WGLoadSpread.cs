using System.Numerics;
using Content.Server.Worldgen.Components;

namespace Content.Server.Worldgen.Systems;

public sealed partial class WorldControllerSystem
{
    /// <summary>Ticks a sweep's new chunks are loaded over, however many there are.</summary>
    public const int WGLoadTicks = 8;

    /// <summary>Fewest chunks loaded in a tick while any are waiting.</summary>
    private const int WGMinLoads = 4;

    private readonly List<WGPendingLoad> _wgLoads = new();
    private readonly Dictionary<EntityUid, Vector2> _wgLoaderChunks = new();
    private int _wgNextLoad;
    private int _wgLoadsPerTick;

    private readonly record struct WGPendingLoad(EntityUid Map, Vector2i Chunk, List<EntityUid> Loaders, float Distance);

    private void WGClearLoads()
    {
        _wgLoads.Clear();
        _wgLoaderChunks.Clear();
        _wgNextLoad = 0;
    }

    /// <summary>Queues a wanted chunk for loading. False if it is loaded already.</summary>
    private bool WGQueueLoad(EntityUid map, WorldControllerComponent controller, Vector2i chunk, List<EntityUid> loaders)
    {
        if (controller.Chunks.TryGetValue(chunk, out var existing) && HasComp<LoadedChunkComponent>(existing))
            return false;

        var centre = chunk + new Vector2(0.5f, 0.5f);
        var distance = float.MaxValue;
        foreach (var loader in loaders)
        {
            if (!_wgLoaderChunks.TryGetValue(loader, out var at))
            {
                // It may have been deleted since the sweep found it.
                if (TerminatingOrDeleted(loader))
                    continue;

                at = WorldGen.WorldToChunkCoords(_xformSys.GetWorldPosition(loader));
                _wgLoaderChunks[loader] = at;
            }

            distance = MathF.Min(distance, Vector2.DistanceSquared(at, centre));
        }

        _wgLoads.Add(new WGPendingLoad(map, chunk, loaders, distance));
        return true;
    }

    /// <summary>Sorts the queue so chunks close to somebody come first, and loads the first of them.</summary>
    private void WGStartLoads()
    {
        if (_wgLoads.Count == 0)
            return;

        _wgLoads.Sort(static (a, b) => a.Distance.CompareTo(b.Distance));
        _wgLoadsPerTick = Math.Max(WGMinLoads, (_wgLoads.Count + WGLoadTicks - 1) / WGLoadTicks);
        WGLoadPending();
    }

    private void WGLoadPending()
    {
        if (_wgNextLoad >= _wgLoads.Count)
            return;

        var startTime = _gameTiming.RealTime;
        var end = Math.Min(_wgNextLoad + _wgLoadsPerTick, _wgLoads.Count);
        var count = end - _wgNextLoad;
        while (_wgNextLoad < end)
        {
            var load = _wgLoads[_wgNextLoad++];
            if (TerminatingOrDeleted(load.Map) || !TryComp<WorldControllerComponent>(load.Map, out var controller))
                continue;

            if (GetOrCreateChunk(load.Chunk, load.Map, controller) is { } chunk && !TerminatingOrDeleted(chunk))
            {
                EnsureComp<LoadedChunkComponent>(chunk).Loaders = load.Loaders;
                WGFoldEmpty(load.Map, load.Chunk, chunk, load.Loaders);
            }
        }

        _sawmill.Debug($"Loaded {count} chunks in {(_gameTiming.RealTime - startTime).TotalMilliseconds:N2}ms.");
        if (_wgNextLoad >= _wgLoads.Count)
            WGClearLoads();
    }
}
