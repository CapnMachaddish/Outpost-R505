using Content.Shared.Doors.Components;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>
/// The rooms and doors of a grid, for mobs that think in them (<see cref="MobRoomSenseComponent"/>). A grid is read
/// only when a mob asks about it, a few hundred tiles a tick, and read again when the answer has gone stale and is
/// asked for again. Server only, nothing is networked.
/// </summary>
public sealed partial class MobRoomsSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobEvaSystem _eva = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private TurfSystem _turf = default!;

    /// <summary>Tiles read per tick across every grid being read.</summary>
    private const int TilesPerTick = 400;

    /// <summary>A grid with more tiles is not read: its mobs go by straight distance.</summary>
    private const int MaxTiles = 120000;

    private const int MaxGrids = 64;
    private static readonly TimeSpan Age = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan AirAge = TimeSpan.FromSeconds(5);
    private static readonly Vector2i[] Sides = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };

    private readonly Dictionary<EntityUid, GridRooms> _grids = new();
    private readonly List<EntityUid> _reading = new();
    private readonly Queue<Vector2i> _flood = new();
    private readonly Queue<int> _walk = new();

    /// <summary>
    /// What the walls add to the straight distance between two places for this mob, in tiles: a cost per door on the
    /// way, more with no known way. Zero unless both are on its home grid and it thinks in rooms.
    /// </summary>
    public float Detour(EntityUid mob, MapCoordinates from, MapCoordinates to)
    {
        if (!TryComp<MobRoomSenseComponent>(mob, out var sense)
            || !TryComp<MobLeashComponent>(mob, out var leash) || leash.HomeGrid is not { } home
            || from.MapId != to.MapId || !TryComp<MapGridComponent>(home, out var grid)
            || Transform(home).MapID != from.MapId)
            return 0f;

        var a = _maps.TileIndicesFor(home, grid, from);
        var b = _maps.TileIndicesFor(home, grid, to);
        return DoorsBetween(home, a, b) switch
        {
            null => 0f,
            int.MaxValue => sense.NoWayCost,
            { } doors => doors * sense.DoorCost,
        };
    }

    /// <summary>
    /// Whether the mob knows there is no way on foot between two places on its home grid, such as from a dock shut
    /// behind blast doors. False when it doesn't think in rooms or doesn't know.
    /// </summary>
    public bool NoWay(EntityUid mob, MapCoordinates from, MapCoordinates to)
    {
        return HasComp<MobRoomSenseComponent>(mob)
               && TryComp<MobLeashComponent>(mob, out var leash) && leash.HomeGrid is { } home
               && from.MapId == to.MapId && TryComp<MapGridComponent>(home, out var grid)
               && Transform(home).MapID == from.MapId
               && DoorsBetween(home, _maps.TileIndicesFor(home, grid, from), _maps.TileIndicesFor(home, grid, to))
                   == int.MaxValue;
    }

    /// <summary>
    /// Whether the only way between two places goes through this door, such as a tool shut in behind the very door it
    /// would open. Read on the door's grid when it is the mob's home or the grid it stands on, else false.
    /// </summary>
    public bool NoWayPast(EntityUid mob, MapCoordinates from, MapCoordinates to, EntityUid door)
    {
        var doorXform = Transform(door);
        if (!HasComp<MobRoomSenseComponent>(mob) || doorXform.GridUid is not { } grid
            || from.MapId != to.MapId || from.MapId != doorXform.MapID || !TryComp<MapGridComponent>(grid, out var comp)
            || grid != Transform(mob).GridUid && grid != CompOrNull<MobLeashComponent>(mob)?.HomeGrid
            || Ask(grid) is not { } rooms
            || !rooms.Room.TryGetValue(_maps.TileIndicesFor(grid, comp, doorXform.Coordinates), out var shut)
            || !rooms.Room.TryGetValue(_maps.TileIndicesFor(grid, comp, from), out var start)
            || !rooms.Room.TryGetValue(_maps.TileIndicesFor(grid, comp, to), out var end)
            || start == end)
            return false;

        // Uncached: asked only for fetches that clear an obstacle.
        var seen = new HashSet<int> { start, shut };
        _walk.Clear();
        _walk.Enqueue(start);
        while (_walk.TryDequeue(out var at))
        {
            foreach (var next in rooms.Links[at])
            {
                if (next == end)
                {
                    _walk.Clear();
                    return false;
                }

                if (seen.Add(next))
                    _walk.Enqueue(next);
            }
        }

        return true;
    }

    /// <summary>
    /// Doors on the shortest way between two tiles of a grid. Null while the grid is unread or a tile is no floor a
    /// mob stands on, <see cref="int.MaxValue"/> with no way between them.
    /// </summary>
    public int? DoorsBetween(EntityUid grid, Vector2i from, Vector2i to)
    {
        if (Ask(grid) is not { } rooms || !rooms.Room.TryGetValue(from, out var start)
            || !rooms.Room.TryGetValue(to, out var end))
            return null;

        if (start == end)
            return 0;

        if (!rooms.Steps.TryGetValue(start, out var steps))
            rooms.Steps[start] = steps = StepsFrom(rooms, start);

        // A door is a node of its own, so a way through one door is two steps.
        return steps[end] < 0 ? int.MaxValue : (steps[end] + 1) / 2;
    }

    /// <summary>One floor tile of each room of the grid, doors left out. False while the grid is unread.</summary>
    public bool TryGetRooms(EntityUid grid, List<Vector2i> tiles)
    {
        if (Ask(grid) is not { } rooms)
            return false;

        for (var room = 0; room < rooms.Sample.Count; room++)
        {
            if (!rooms.Doors.Contains(room))
                tiles.Add(rooms.Sample[room]);
        }

        return true;
    }

    /// <summary>Whether the air in the tile's room is breathable, sampled and kept a few seconds. Null if unknown.</summary>
    public bool? Breathable(EntityUid grid, Vector2i tile)
    {
        if (Ask(grid) is not { } rooms || !rooms.Room.TryGetValue(tile, out var room))
            return null;

        var now = _timing.CurTime;
        if (rooms.Air.TryGetValue(room, out var air) && now < air.Until)
            return air.Good;

        var good = _eva.BreathableAt(grid, rooms.Sample[room], 0.1f);
        rooms.Air[room] = (good, now + AirAge);
        return good;
    }

    /// <summary>The grid's rooms if read, starting or renewing the read as needed.</summary>
    private GridRooms? Ask(EntityUid grid)
    {
        var now = _timing.CurTime;
        if (TerminatingOrDeleted(grid))
        {
            _grids.Remove(grid);
            return null;
        }

        if (!_grids.TryGetValue(grid, out var rooms))
        {
            // Grids that are gone are dropped here, as the list nears its cap.
            if (_grids.Count >= MaxGrids)
                _grids.Clear();
            _grids[grid] = rooms = new GridRooms();
        }

        if (rooms.Pending == null && now >= rooms.Until && !rooms.TooBig)
            Begin(grid, rooms);

        return rooms.Built ? rooms : null;
    }

    private void Begin(EntityUid grid, GridRooms rooms)
    {
        if (!TryComp<MapGridComponent>(grid, out var comp))
            return;

        var pending = new Reading();
        var tiles = _maps.GetAllTiles(grid, comp);
        while (tiles.MoveNext(out var tile))
        {
            pending.Tiles.Add(tile.Value.GridIndices);
            if (pending.Tiles.Count <= MaxTiles)
                continue;

            rooms.TooBig = true;
            return;
        }

        rooms.Pending = pending;
        if (!_reading.Contains(grid))
            _reading.Add(grid);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var budget = TilesPerTick;
        for (var i = _reading.Count - 1; i >= 0 && budget > 0; i--)
        {
            var grid = _reading[i];
            if (!_grids.TryGetValue(grid, out var rooms) || rooms.Pending is not { } pending
                || !TryComp<MapGridComponent>(grid, out var comp))
            {
                _reading.RemoveAt(i);
                continue;
            }

            for (; pending.Next < pending.Tiles.Count && budget > 0; pending.Next++, budget--)
            {
                var tile = pending.Tiles[pending.Next];
                var kind = Kind(grid, comp, tile);
                if (kind != TileKind.Wall)
                    pending.Kinds[tile] = kind;
            }

            if (pending.Next < pending.Tiles.Count)
                continue;

            Finish(rooms, pending);
            _reading.RemoveAt(i);
        }
    }

    /// <summary>A door a mob can get through, floor it can stand on, or neither.</summary>
    private TileKind Kind(EntityUid grid, MapGridComponent comp, Vector2i tile)
    {
        var anchored = _maps.GetAnchoredEntitiesEnumerator(grid, comp, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (!TryComp<DoorComponent>(uid, out var door))
                continue;

            // One that can't be bumped, clicked or pried open, such as a blast door, is a wall to a mob.
            return door.BumpOpen || door.ClickOpen || door.CanPry ? TileKind.Door : TileKind.Wall;
        }

        return _turf.IsTileBlocked(grid, tile, CollisionGroup.MobMask, comp) ? TileKind.Wall : TileKind.Floor;
    }

    /// <summary>Groups the floor into rooms and makes each door a node that joins the rooms beside it.</summary>
    private void Finish(GridRooms rooms, Reading pending)
    {
        rooms.Room.Clear();
        rooms.Links.Clear();
        rooms.Sample.Clear();
        rooms.Steps.Clear();
        rooms.Air.Clear();
        rooms.Doors.Clear();
        foreach (var (tile, kind) in pending.Kinds)
        {
            if (rooms.Room.ContainsKey(tile))
                continue;

            var id = rooms.Links.Count;
            rooms.Links.Add(new HashSet<int>());
            rooms.Sample.Add(tile);
            rooms.Room[tile] = id;
            if (kind == TileKind.Door)
            {
                rooms.Doors.Add(id);
                continue;
            }

            _flood.Enqueue(tile);
            while (_flood.TryDequeue(out var at))
            {
                foreach (var side in Sides)
                {
                    var next = at + side;
                    if (rooms.Room.ContainsKey(next) || !pending.Kinds.TryGetValue(next, out var beside)
                        || beside != TileKind.Floor)
                        continue;

                    rooms.Room[next] = id;
                    _flood.Enqueue(next);
                }
            }
        }

        foreach (var (tile, kind) in pending.Kinds)
        {
            if (kind != TileKind.Door)
                continue;

            var door = rooms.Room[tile];
            foreach (var side in Sides)
            {
                if (!rooms.Room.TryGetValue(tile + side, out var beside) || beside == door)
                    continue;

                rooms.Links[door].Add(beside);
                rooms.Links[beside].Add(door);
            }
        }

        rooms.Pending = null;
        rooms.Built = true;
        rooms.Until = _timing.CurTime + Age;
    }

    /// <summary>Steps to every room from one, -1 for a room with no way to it.</summary>
    private int[] StepsFrom(GridRooms rooms, int start)
    {
        var steps = new int[rooms.Links.Count];
        Array.Fill(steps, -1);
        steps[start] = 0;
        _walk.Enqueue(start);
        while (_walk.TryDequeue(out var at))
        {
            foreach (var next in rooms.Links[at])
            {
                if (steps[next] >= 0)
                    continue;

                steps[next] = steps[at] + 1;
                _walk.Enqueue(next);
            }
        }

        return steps;
    }

    private enum TileKind : byte
    {
        Wall,
        Floor,
        Door,
    }

    private sealed class Reading
    {
        public readonly List<Vector2i> Tiles = new();
        public readonly Dictionary<Vector2i, TileKind> Kinds = new();
        public int Next;
    }

    private sealed class GridRooms
    {
        /// <summary>The room, or door node, each standable tile is in.</summary>
        public readonly Dictionary<Vector2i, int> Room = new();
        public readonly List<HashSet<int>> Links = new();
        public readonly List<Vector2i> Sample = new();
        public readonly HashSet<int> Doors = new();
        public readonly Dictionary<int, int[]> Steps = new();
        public readonly Dictionary<int, (bool Good, TimeSpan Until)> Air = new();
        public Reading? Pending;
        public bool Built;
        public bool TooBig;
        public TimeSpan Until;
    }
}
