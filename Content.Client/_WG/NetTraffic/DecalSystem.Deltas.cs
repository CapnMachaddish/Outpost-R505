using Content.Shared._WG.NetTraffic;
using Content.Shared.Decals;
using Robust.Client.Replays.Playback;
using Robust.Shared.Timing;
using Robust.Shared.Utility;
using static Content.Shared.Decals.DecalGridComponent;

namespace Content.Client.Decals;

/// <summary>Applies decal changes to chunks this client has, and asks for a chunk whole when its copy is wrong.</summary>
public sealed partial class DecalSystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IReplayPlaybackManager _replay = default!;

    /// <summary>How long to wait for a chunk asked for before asking again.</summary>
    private static readonly TimeSpan WgResyncRetry = TimeSpan.FromSeconds(5);

    /// <summary>Chunks asked for and not received yet, with the time to ask again.</summary>
    private readonly Dictionary<(EntityUid Grid, Vector2i Chunk), TimeSpan> _wgAwaited = new();

    private void WgApplyDeltas(Dictionary<NetEntity, Dictionary<Vector2i, WGDecalChunkDelta>> deltas)
    {
        foreach (var (netGrid, chunks) in deltas)
        {
            if (!TryGetEntity(netGrid, out var grid) || !TryComp(grid, out DecalGridComponent? comp))
                continue;

            List<Vector2i>? wrong = null;
            foreach (var (indices, delta) in chunks)
            {
                if (!WgApplyDelta(grid.Value, comp, indices, delta) && WgShouldAsk(grid.Value, indices))
                {
                    wrong ??= new List<Vector2i>();
                    wrong.Add(indices);
                }
            }

            if (wrong != null)
                RaiseNetworkEvent(new WGDecalChunkResyncEvent { Grid = netGrid, Chunks = wrong });
        }
    }

    /// <summary>Returns whether the chunk now holds the decals the server's does.</summary>
    private bool WgApplyDelta(EntityUid grid, DecalGridComponent comp, Vector2i indices, WGDecalChunkDelta delta)
    {
        var chunk = comp.ChunkCollection.ChunkCollection.GetOrNew(indices);
        foreach (var id in delta.Removed)
        {
            if (!chunk.Decals.ContainsKey(id))
                continue;

            OnDecalRemoved(grid, id, comp, indices, chunk);
            comp.DecalIndex.Remove(id);
        }

        foreach (var (id, decal) in delta.Set)
        {
            chunk.Decals[id] = decal;
            comp.DecalIndex[id] = indices;
        }

        return chunk.Decals.Count == delta.Count && WGDecalChunkDelta.SumIds(chunk) == delta.IdSum;
    }

    private bool WgShouldAsk(EntityUid grid, Vector2i indices)
    {
        // A replay has no server to answer.
        if (_replay.Replay != null)
            return false;

        var now = _timing.RealTime;
        if (_wgAwaited.TryGetValue((grid, indices), out var next) && now < next)
            return false;

        _wgAwaited[(grid, indices)] = now + WgResyncRetry;
        return true;
    }

    /// <summary>
    /// Takes a chunk that arrived whole. In a replay it is copied, as changing the recorded message would show later
    /// decals after rewinding.
    /// </summary>
    private DecalChunk WgTakeWholeChunk(EntityUid grid, Vector2i indices, DecalChunk chunk)
    {
        _wgAwaited.Remove((grid, indices));
        return _replay.Replay == null ? chunk : new DecalChunk(chunk);
    }
}
