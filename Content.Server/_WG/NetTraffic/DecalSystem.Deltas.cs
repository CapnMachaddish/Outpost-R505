using System.Threading;
using Content.Shared._WG.NetTraffic;
using Content.Shared.Decals;
using Robust.Shared.Player;
using Robust.Shared.Utility;
using static Content.Shared.Decals.DecalGridComponent;

namespace Content.Server.Decals;

/// <summary>Sends a chunk's changed decals to players who already have the chunk, instead of all of its decals.</summary>
public sealed partial class DecalSystem
{
    private int _wgFullChunksSent;
    private int _wgDeltaChunksSent;
    private int _wgDecalsSent;

    /// <summary>Chunks sent whole, counted once per player.</summary>
    public int WgFullChunksSent => _wgFullChunksSent;

    /// <summary>Chunks sent as changes only, counted once per player.</summary>
    public int WgDeltaChunksSent => _wgDeltaChunksSent;

    /// <summary>Decals sent either way, counted once per player.</summary>
    public int WgDecalsSent => _wgDecalsSent;

    /// <summary>Requests from clients whose copy of a chunk was wrong.</summary>
    public int WgResyncs { get; private set; }

    /// <summary>What changed in each chunk since the last send.</summary>
    private readonly Dictionary<NetEntity, Dictionary<Vector2i, WgChunkChanges>> _wgChanges = new();

    /// <summary>This send's changes. The parallel player updates only read it.</summary>
    private readonly Dictionary<NetEntity, Dictionary<Vector2i, WGDecalChunkDelta>> _wgFlushDeltas = new();

    /// <summary>Chunks each player asked to have again within the current second.</summary>
    private readonly Dictionary<ICommonSession, (TimeSpan Reset, int Chunks)> _wgResyncBudget = new();

    protected override void OnDecalRemoved(EntityUid gridId, uint decalId, DecalGridComponent component, Vector2i indices, DecalChunk chunk)
    {
        base.OnDecalRemoved(gridId, decalId, component, indices, chunk);
        WgMarkChange(gridId, indices).Add(decalId);
    }

    /// <summary>
    /// Call once for each <see cref="DirtyChunk"/> and add the decals that changed to the result. A chunk dirtied more
    /// often than this was called is sent whole.
    /// </summary>
    private HashSet<uint> WgMarkChange(EntityUid grid, Vector2i chunk)
    {
        var changes = WgGetChanges(GetNetEntity(grid), chunk);
        changes.Marked++;
        return changes.Ids;
    }

    private WgChunkChanges WgGetChanges(NetEntity grid, Vector2i chunk)
    {
        return _wgChanges.GetOrNew(grid).GetOrNew(chunk);
    }

    /// <summary>Works out the changes to send for this tick's dirty chunks; one without an entry is sent whole.</summary>
    private void WgBuildDeltas()
    {
        foreach (var (netGrid, dirty) in _dirtyChunks)
        {
            if (!_wgChanges.TryGetValue(netGrid, out var gridChanges)
                || !TryGetEntity(netGrid, out var grid)
                || !_decalGridQuery.TryComp(grid, out var comp))
                continue;

            var deltas = new Dictionary<Vector2i, WGDecalChunkDelta>();
            foreach (var index in dirty)
            {
                if (!gridChanges.TryGetValue(index, out var changes)
                    || changes.Dirtied != changes.Marked
                    || !comp.ChunkCollection.ChunkCollection.TryGetValue(index, out var chunk)
                    || changes.Ids.Count * 2 > chunk.Decals.Count)
                    continue;

                var delta = new WGDecalChunkDelta
                {
                    Count = chunk.Decals.Count,
                    IdSum = WGDecalChunkDelta.SumIds(chunk),
                };
                foreach (var id in changes.Ids)
                {
                    if (chunk.Decals.TryGetValue(id, out var decal))
                        delta.Set[id] = decal;
                    else
                        delta.Removed.Add(id);
                }

                deltas[index] = delta;
            }

            if (deltas.Count > 0)
                _wgFlushDeltas[netGrid] = deltas;
        }
    }

    /// <summary>Forgets the changes that were just sent, or all of them while component states carry the decals.</summary>
    private void WgClearDeltas()
    {
        _wgFlushDeltas.Clear();
        if (!PvsEnabled || _wgDecalFlush)
            _wgChanges.Clear();
    }

    /// <summary>Adds a chunk's changes to what a player is sent. False if the chunk has to go whole.</summary>
    private bool WgTryAddDelta(NetEntity grid, Vector2i chunk,
        ref Dictionary<NetEntity, Dictionary<Vector2i, WGDecalChunkDelta>>? deltas)
    {
        if (!_wgFlushDeltas.TryGetValue(grid, out var gridDeltas) || !gridDeltas.TryGetValue(chunk, out var delta))
            return false;

        deltas ??= new();
        deltas.GetOrNew(grid)[chunk] = delta;
        Interlocked.Increment(ref _wgDeltaChunksSent);
        Interlocked.Add(ref _wgDecalsSent, delta.Set.Count);
        return true;
    }

    private void WgCountFullChunk(DecalChunk chunk)
    {
        Interlocked.Increment(ref _wgFullChunksSent);
        Interlocked.Add(ref _wgDecalsSent, chunk.Decals.Count);
    }

    /// <summary>Forgets that the player has these chunks, so the next send carries them whole.</summary>
    private void OnWgResync(WGDecalChunkResyncEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (ev.Chunks is not { } chunks
            || !_previousSentChunks.TryGetValue(session, out var grids)
            || !grids.TryGetValue(ev.Grid, out var sent))
            return;

        var now = _timing.CurTime;
        if (!_wgResyncBudget.TryGetValue(session, out var budget) || now >= budget.Reset)
            budget = (now + TimeSpan.FromSeconds(1), 0);

        WgResyncs++;
        foreach (var chunk in chunks)
        {
            if (budget.Chunks >= WGDecalChunkResyncEvent.MaxChunksPerSecond)
                break;

            budget.Chunks++;
            sent.Remove(chunk);
        }

        _wgResyncBudget[session] = budget;
    }

    /// <summary>The changes to one chunk since the last send.</summary>
    private sealed class WgChunkChanges
    {
        /// <summary>Times the chunk was dirtied.</summary>
        public int Dirtied;

        /// <summary>Times the decals behind a dirtying were named.</summary>
        public int Marked;

        public readonly HashSet<uint> Ids = new();
    }
}
