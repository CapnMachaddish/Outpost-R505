using System.Linq;
using Content.Shared._WG.GroundCover;
using Content.Shared._WG.Liquids;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Liquids;

/// <summary>Publishes changed liquid chunks to nearby sessions, without walking static water.</summary>
public sealed partial class WGLiquidNetworkSystem : EntitySystem
{
    [Dependency] private Robust.Shared.Network.INetManager _net = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    [Dependency] private WGBasinSystem _pools = default!;
    [Dependency] private WGFloodSystem _flood = default!;
    [Dependency] private WGLiquidSystem _water = default!;
    [Dependency] private WGSeaSpillSystem _sea = default!;
    [Dependency] private WGCoatingSystem _coats = default!;

    private sealed class Chunk
    {
        public readonly Dictionary<byte, WGLiquidColumn> Cells = new();
        public ulong Version;
        public WGLiquidChunkMessage? Snapshot;
    }

    private readonly Dictionary<EntityUid, Dictionary<Vector2i, Chunk>> _grids = new();
    private readonly Dictionary<ICommonSession, Dictionary<(EntityUid Grid, Vector2i Index), ulong>> _sent = new();
    private readonly List<(EntityUid Grid, Vector2i Index)> _stale = new();
    private readonly HashSet<(EntityUid Grid, Vector2i Index)> _near = new();
    private List<Entity<MapGridComponent>> _nearbyGrids = new();
    private readonly Dictionary<WGLiquidColumn, byte> _palette = new();
    private ulong _version;
    private TimeSpan _next;

    /// <summary>Only counted on an explicit inspection request.</summary>
    public int ActiveChunks => _grids.Values.Sum(chunks => chunks.Count);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGLiquidSurfaceComponent, WGColumnChangedEvent>(OnChange);
        SubscribeLocalEvent<WGLiquidSurfaceComponent, ComponentShutdown>(OnShutdown);
        SubscribeNetworkEvent<WGLiquidResyncMessage>(OnResync);
        _players.PlayerStatusChanged += OnStatus;
    }

    public override void Shutdown()
    {
        _players.PlayerStatusChanged -= OnStatus;
        base.Shutdown();
    }

    private void OnStatus(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus != SessionStatus.InGame)
            _sent.Remove(args.Session);
    }

    private void OnResync(WGLiquidResyncMessage message, EntitySessionEventArgs args)
    {
        if (!_sent.TryGetValue(args.SenderSession, out var sent) || !TryGetEntity(message.Grid, out var grid))
            return;
        _stale.Clear();
        foreach (var key in sent.Keys)
        {
            if (key.Grid == grid)
                _stale.Add(key);
        }
        foreach (var key in _stale)
            sent.Remove(key);
    }

    private void OnShutdown(Entity<WGLiquidSurfaceComponent> ent, ref ComponentShutdown args)
    {
        _grids.Remove(ent);
    }

    private void OnChange(Entity<WGLiquidSurfaceComponent> ent, ref WGColumnChangedEvent args)
    {
        if (!_grids.TryGetValue(ent, out var chunks))
            _grids[ent] = chunks = new Dictionary<Vector2i, Chunk>();
        var index = WGSnowCover.ChunkOf(args.Cell);
        if (!chunks.TryGetValue(index, out var chunk))
            chunks[index] = chunk = new Chunk();
        var key = (byte) WGSnowCover.IndexIn(args.Cell);
        if (args.Column.Stored)
            chunk.Cells[key] = args.Column;
        else
            chunk.Cells.Remove(key);
        chunk.Snapshot = null;
        chunk.Version = ++_version;
        if (chunk.Cells.Count == 0)
            chunks.Remove(index);
        if (chunks.Count == 0)
            _grids.Remove(ent);
    }

    /// <summary>Build one self-contained replacement per chunk version, shared by every nearby viewer.</summary>
    private WGLiquidChunkMessage Snapshot(EntityUid grid, Vector2i index, Chunk chunk)
    {
        _palette.Clear();
        var cells = new byte[chunk.Cells.Count * 2];
        var i = 0;
        foreach (var (position, column) in chunk.Cells)
        {
            if (!_palette.TryGetValue(column, out var slot))
            {
                slot = (byte) _palette.Count;
                _palette.Add(column, slot);
            }
            cells[i++] = position;
            cells[i++] = slot;
        }

        var palette = new WGLiquidColumn[_palette.Count];
        foreach (var (column, slot) in _palette)
            palette[slot] = column;
        return new WGLiquidChunkMessage { Grid = GetNetEntity(grid), Chunk = index, Cells = cells, Palette = palette };
    }

    private readonly double[] _intervals = new double[300];
    private int _sample = -1;
    private long _startBytes;
    private long _startAllocations;
    private int _snapshots;
    private long _previous;
    private long _lookups;
    private long _settled;
    private long _scanned;
    private long _skipped;

    /// <summary>Measure a short live window only on admin request. Traffic includes unrelated traffic on this server.</summary>
    public void StartSample()
    {
        _sample = 0;
        _lookups = _water.OccupantQueries;
        _settled = _pools.SettledCells;
        _scanned = _flood.ScannedCells;
        _skipped = _sea.SkippedEffects;
        _startAllocations = GC.GetTotalAllocatedBytes();
        _snapshots = 0;
        _previous = System.Diagnostics.Stopwatch.GetTimestamp();
        _startBytes = _net.Statistics.SentBytes;
    }

    private void Sample()
    {
        var now = System.Diagnostics.Stopwatch.GetTimestamp();
        _intervals[_sample++] = System.Diagnostics.Stopwatch.GetElapsedTime(_previous, now).TotalMilliseconds;
        _previous = now;
        if (_sample != _intervals.Length)
            return;
        _sample = -1;
        Array.Sort(_intervals);
        Log.Info($"Liquid sample, 300 tick intervals, p95={_intervals[284]:F2}ms p99={_intervals[296]:F2}ms " +
                 $"sent={_net.Statistics.SentBytes - _startBytes}B sessions={_players.Sessions.Count()} chunks={ActiveChunks} " +
                 $"allocated={GC.GetTotalAllocatedBytes() - _startAllocations}B snapshots={_snapshots} " +
                 $"occupantQueries={_water.OccupantQueries - _lookups} basinCells={_pools.SettledCells - _settled} " +
                 $"hullScanCells={_flood.ScannedCells - _scanned} activeCoatings={_coats.ActiveCount} " +
                 $"dryFixtures={_coats.DryCount} seaPatches={_sea.Active} oldestDrift={_sea.DriftWait:F2}s skippedPlumes={_sea.SkippedEffects - _skipped}");
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_sample >= 0)
            Sample();
        if (_timing.CurTime < _next || _grids.Count == 0 && _sent.Count == 0)
            return;
        _next = _timing.CurTime + TimeSpan.FromSeconds(0.25);

        foreach (var session in _players.Sessions)
        {
            if (session.Status != SessionStatus.InGame || session.AttachedEntity is not { } viewer ||
                !TryComp(viewer, out TransformComponent? xform))
                continue;
            _sent.TryGetValue(session, out var sent);
            _near.Clear();
            var position = _transform.GetWorldPosition(xform);
            // Cover the corners of the seven-chunk square on rotated grids.
            _nearbyGrids.Clear();
            var bounds = Box2.CenteredAround(position, new System.Numerics.Vector2(12f * WGSnowCover.ChunkSize));
            _map.FindGridsIntersecting(xform.MapID, bounds, ref _nearbyGrids, approx: true, includeMap: true);
            foreach (var nearby in _nearbyGrids)
            {
                var grid = nearby.Owner;
                if (!_grids.TryGetValue(grid, out var chunks))
                    continue;
                var local = System.Numerics.Vector2.Transform(position, _transform.GetInvWorldMatrix(grid));
                var centre = WGSnowCover.ChunkOf(local.Floored());
                for (var x = -3; x <= 3; x++)
                for (var y = -3; y <= 3; y++)
                {
                    var index = centre + new Vector2i(x, y);
                    if (!chunks.TryGetValue(index, out var chunk))
                        continue;
                    var key = (grid, index);
                    _near.Add(key);
                    if (sent == null)
                        _sent[session] = sent = new Dictionary<(EntityUid, Vector2i), ulong>();
                    if (sent.GetValueOrDefault(key) == chunk.Version)
                        continue;
                    chunk.Snapshot ??= Snapshot(grid, index, chunk);
                    RaiseNetworkEvent(chunk.Snapshot, session);
                    if (_sample >= 0)
                        _snapshots++;
                    sent[key] = chunk.Version;
                }
            }

            if (sent == null)
                continue;
            _stale.Clear();
            foreach (var key in sent.Keys)
            {
                if (!_near.Contains(key))
                    _stale.Add(key);
            }
            foreach (var key in _stale)
            {
                sent.Remove(key);
                if (!TerminatingOrDeleted(key.Grid))
                {
                    RaiseNetworkEvent(new WGLiquidChunkMessage { Grid = GetNetEntity(key.Grid), Chunk = key.Index }, session);
                    if (_sample >= 0)
                        _snapshots++;
                }
            }
            if (sent.Count == 0)
                _sent.Remove(session);
        }
    }
}
