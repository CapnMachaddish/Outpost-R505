using System.Numerics;
using Content.Shared._WG.AiSight;

namespace Content.Server._WG.AiSight;

/// <summary>
/// What the eyes of one ship see, tile by tile, kept until an eye, a wall or a door changes. An eye is worked out again
/// only when something in its own reach changed, and only so many a tick (<see cref="Work"/>).
/// </summary>
public sealed class WGSightMap
{
    private const int ChunkSize = WGAiSightUnits.ChunkSize;

    /// <summary>What working out a camera costs, in units of a door's or a console's eye.</summary>
    private const int CameraCost = 4;

    private sealed class Eye
    {
        public Vector2i Tile;
        public float Range;
        public Vector2i Front;
        public bool Full;
        public bool Occluded;

        /// <summary>The tiles it is counted on now.</summary>
        public readonly List<Vector2i> Seen = new();

        /// <summary>Whether <see cref="Seen"/> is counted as a camera's. It can differ from <see cref="Full"/> until the next work.</summary>
        public bool CountedFull;
    }

    private sealed class Cell
    {
        public readonly ushort[] Full = new ushort[ChunkSize * ChunkSize];
        public readonly ushort[] Shape = new ushort[ChunkSize * ChunkSize];
        public ulong ShapeBits;
    }

    private readonly Func<Vector2i, ulong> _look;
    private readonly Func<Vector2i, bool> _opaqueAt;
    private readonly WGSightCaster _caster = new();
    private readonly Dictionary<EntityUid, Eye> _eyes = new();
    private readonly Dictionary<Vector2i, Cell> _cells = new();
    private readonly Dictionary<Vector2i, ulong> _opaque = new();
    private readonly List<Vector2i> _opaqueOrder = new();
    private readonly Queue<EntityUid> _waiting = new();

    /// <summary>Cameras that wait. They go first, as they say who is hidden.</summary>
    private readonly Queue<EntityUid> _camerasWaiting = new();
    private readonly HashSet<EntityUid> _queued = new();
    private readonly HashSet<Vector2i> _quiet = new();
    private readonly HashSet<Vector2i> _changed = new();
    private int _nextRecheck;

    /// <param name="look">Finds the tiles of a chunk that something opaque stands on, one bit a tile.</param>
    public WGSightMap(Func<Vector2i, ulong> look)
    {
        _look = look;
        _opaqueAt = IsOpaque;
    }

    /// <summary>Whether every eye is worked out.</summary>
    public bool Settled => _waiting.Count == 0 && _camerasWaiting.Count == 0;

    public IReadOnlyCollection<EntityUid> Eyes => _eyes.Keys;

    /// <summary>Opens an eye, or moves it. Nothing happens if it is as it was.</summary>
    public void SetEye(EntityUid uid, Vector2i tile, float range, Vector2i front, bool full, bool occluded = true)
    {
        if (_eyes.TryGetValue(uid, out var eye))
        {
            if (eye.Tile == tile && eye.Range.Equals(range) && eye.Front == front && eye.Full == full && eye.Occluded == occluded)
                return;
        }
        else
        {
            _eyes[uid] = eye = new Eye();
        }

        eye.Tile = tile;
        eye.Range = range;
        eye.Front = front;
        eye.Full = full;
        eye.Occluded = occluded;
        Queue(uid);
    }

    /// <summary>Shuts an eye at once.</summary>
    public void RemoveEye(EntityUid uid)
    {
        if (!_eyes.Remove(uid, out var eye))
            return;

        Count(eye, -1);
        _queued.Remove(uid);
    }

    /// <summary>Whether an eye is open.</summary>
    public bool HasEye(EntityUid uid) => _eyes.ContainsKey(uid);

    /// <summary>Works out waiting eyes until the budget is used up. Returns what is left of it.</summary>
    public int Work(int budget)
    {
        while (budget > 0 && (_camerasWaiting.TryDequeue(out var uid) || _waiting.TryDequeue(out uid)))
        {
            if (!_queued.Remove(uid) || !_eyes.TryGetValue(uid, out var eye))
                continue;

            Count(eye, -1);
            eye.CountedFull = eye.Full;

            // Nothing in a quiet room looks out of it either.
            if (eye.Full || !_quiet.Contains(eye.Tile))
                _caster.Cast(eye.Tile, eye.Range, eye.Front, eye.Occluded, _opaqueAt, eye.Seen);

            Count(eye, 1);
            budget -= eye.Full ? CameraCost : 1;
        }

        return budget;
    }

    /// <summary>Looks at a chunk's walls and doors again. Eyes that reach a change in it have to be worked out again.</summary>
    public void Recheck(Vector2i chunk)
    {
        // A chunk no eye has asked about is looked at when one does.
        if (!_opaque.TryGetValue(chunk, out var before))
            return;

        var now = _look(chunk);
        if (now == before)
            return;

        _opaque[chunk] = now;
        var low = chunk * ChunkSize;
        var high = low + new Vector2i(ChunkSize - 1, ChunkSize - 1);
        foreach (var (uid, eye) in _eyes)
        {
            if (!eye.Occluded)
                continue;

            var reach = (int) MathF.Ceiling(eye.Range);
            if (eye.Tile.X + reach >= low.X && eye.Tile.X - reach <= high.X && eye.Tile.Y + reach >= low.Y && eye.Tile.Y - reach <= high.Y)
                Queue(uid);
        }
    }

    /// <summary>Looks again at every chunk a box on the ship touches.</summary>
    public void Recheck(Box2 box)
    {
        foreach (var chunk in _opaqueOrder)
        {
            if (box.Intersects(Box2.FromDimensions(chunk * ChunkSize, new Vector2(ChunkSize, ChunkSize))))
                Recheck(chunk);
        }
    }

    /// <summary>Looks again at the chunk whose turn it is, for a wall that changed without a word.</summary>
    public void RecheckNext()
    {
        if (_opaqueOrder.Count == 0)
            return;

        _nextRecheck = (_nextRecheck + 1) % _opaqueOrder.Count;
        Recheck(_opaqueOrder[_nextRecheck]);
    }

    /// <summary>Sets the tiles in quiet rooms. Machines neither see them nor see from them; cameras aren't affected.</summary>
    public void SetQuiet(HashSet<Vector2i> quiet)
    {
        if (_quiet.SetEquals(quiet))
            return;

        foreach (var tile in _quiet)
        {
            if (!quiet.Contains(tile))
                _changed.Add(Chunk(tile));
        }

        foreach (var tile in quiet)
        {
            if (!_quiet.Contains(tile))
                _changed.Add(Chunk(tile));
        }

        _quiet.Clear();
        _quiet.UnionWith(quiet);
        foreach (var (uid, eye) in _eyes)
        {
            if (!eye.Full)
                Queue(uid);
        }
    }

    public bool IsQuiet(Vector2i tile) => _quiet.Contains(tile);

    /// <summary>Whether a camera, or something as good, sees a tile.</summary>
    public bool IsFull(Vector2i tile)
    {
        return _cells.TryGetValue(Chunk(tile), out var cell) && cell.Full[Index(tile)] > 0;
    }

    /// <summary>Whether a machine sees a tile. Never true in a quiet room.</summary>
    public bool IsShape(Vector2i tile)
    {
        return !_quiet.Contains(tile) && _cells.TryGetValue(Chunk(tile), out var cell) && cell.Shape[Index(tile)] > 0;
    }

    /// <summary>Moves the chunks a client has to be told of again into a list.</summary>
    public void TakeChanged(List<WGAiSightChunk> into)
    {
        foreach (var chunk in _changed)
        {
            into.Add(Describe(chunk));
        }

        _changed.Clear();
    }

    /// <summary>The chunks a client that knows nothing has to be told of.</summary>
    public HashSet<Vector2i> Known()
    {
        var chunks = new HashSet<Vector2i>();
        foreach (var (chunk, cell) in _cells)
        {
            if (cell.ShapeBits != 0)
                chunks.Add(chunk);
        }

        foreach (var tile in _quiet)
        {
            chunks.Add(Chunk(tile));
        }

        return chunks;
    }

    /// <summary>The open eye nearest to a place, no farther than <paramref name="reach"/> tiles and not in a quiet room.</summary>
    public EntityUid? Nearest(Vector2 place, float reach, EntityUid? keep = null)
    {
        EntityUid? best = null;
        var least = reach * reach;
        foreach (var (uid, eye) in _eyes)
        {
            if (!eye.Full && _quiet.Contains(eye.Tile))
                continue;

            var distance = (eye.Tile + new Vector2(0.5f, 0.5f) - place).LengthSquared();

            // The one that glows keeps glowing until another is clearly nearer.
            if (uid == keep)
                distance = MathF.Max(0f, distance - 1f);

            if (distance > least)
                continue;

            least = distance;
            best = uid;
        }

        return best;
    }

    /// <summary>A chunk as a client is told of it.</summary>
    public WGAiSightChunk Describe(Vector2i chunk)
    {
        var quiet = 0UL;
        if (_quiet.Count > 0)
        {
            for (var x = 0; x < ChunkSize; x++)
            {
                for (var y = 0; y < ChunkSize; y++)
                {
                    var relative = new Vector2i(x, y);
                    if (_quiet.Contains(chunk * ChunkSize + relative))
                        quiet |= WGAiSightUnits.Bit(relative);
                }
            }
        }

        var shape = _cells.TryGetValue(chunk, out var cell) ? cell.ShapeBits & ~quiet : 0UL;
        return new WGAiSightChunk((short) chunk.X, (short) chunk.Y, shape, quiet);
    }

    private void Queue(EntityUid uid)
    {
        if (_queued.Add(uid))
            (_eyes[uid].Full ? _camerasWaiting : _waiting).Enqueue(uid);
    }

    /// <summary>Counts an eye's tiles in or out. Out also forgets them.</summary>
    private void Count(Eye eye, int by)
    {
        foreach (var tile in eye.Seen)
        {
            var chunk = Chunk(tile);
            if (!_cells.TryGetValue(chunk, out var cell))
                _cells[chunk] = cell = new Cell();

            var index = Index(tile);
            if (eye.CountedFull)
            {
                cell.Full[index] = (ushort) (cell.Full[index] + by);
                continue;
            }

            var before = cell.Shape[index];
            var after = (ushort) (before + by);
            cell.Shape[index] = after;
            if (before > 0 == after > 0)
                continue;

            cell.ShapeBits ^= 1UL << index;
            _changed.Add(chunk);
        }

        if (by < 0)
            eye.Seen.Clear();
    }

    private bool IsOpaque(Vector2i tile)
    {
        var chunk = Chunk(tile);
        if (!_opaque.TryGetValue(chunk, out var bits))
        {
            _opaque[chunk] = bits = _look(chunk);
            _opaqueOrder.Add(chunk);
        }

        return (bits & 1UL << Index(tile)) != 0;
    }

    public static Vector2i Chunk(Vector2i tile) => SharedMapSystem.GetChunkIndices(tile, ChunkSize);

    /// <summary>A tile's place in its chunk, the same as its bit in <see cref="WGAiSightUnits.Bit"/>.</summary>
    private static int Index(Vector2i tile)
    {
        var relative = SharedMapSystem.GetChunkRelative(tile, ChunkSize);
        return relative.X * ChunkSize + relative.Y;
    }
}
