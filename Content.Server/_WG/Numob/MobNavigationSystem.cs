using System.Numerics;
using Content.Shared.GameTicking;
using Content.Server.Shuttles.Components;
using Content.Server._WG.Performance;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.Numob;

/// <summary>
/// Walks mobs between grids docked together: a goal on another grid is reached leg by leg through the docking ports,
/// each leg pathed on one grid, instead of a straight line into whatever stands between.
/// </summary>
public sealed partial class MobNavigationSystem : EntitySystem
{
    [Dependency] private WGDockIndexSystem _index = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private MobJobSystem _jobs = default!;
    [Dependency] private SharedMapSystem _maps = default!;

    /// <summary>The destination stays relative to its owner, even while steering walks to a port.</summary>
    internal readonly record struct DockRoute(EntityCoordinates Destination, EntityUid Port, EntityUid Mate, EntityCoordinates Waypoint);

    private readonly Dictionary<EntityUid, DockRoute> _crossings = new();
    private readonly List<EntityUid> _stale = new();
    private const int MaxReachGrids = 8;
    private readonly Queue<(EntityUid Grid, EntityUid First)> _queue = new();
    private readonly HashSet<EntityUid> _reached = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _crossings.Clear());
    }

    internal bool Connected(DockRoute route)
    {
        return route.Destination.IsValid(EntityManager) && !TerminatingOrDeleted(route.Mate)
            && CompOrNull<DockingComponent>(route.Port)?.DockedWith == route.Mate;
    }

    internal void Started(EntityUid mob, DockRoute route) => _crossings[mob] = route;

    internal void Ended(EntityUid mob, DockRoute route)
    {
        if (_crossings.TryGetValue(mob, out var current) && current == route)
            _crossings.Remove(mob);
    }

    /// <summary>Cancel a port approach or direct crossing when its connection is lost.</summary>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _stale.Clear();
        foreach (var (mob, route) in _crossings)
        {
            if (TerminatingOrDeleted(mob) || !Connected(route))
                _stale.Add(mob);
        }

        foreach (var mob in _stale)
        {
            if (_crossings.Remove(mob))
                _jobs.DropPlan(mob);
        }
    }

    /// <summary>Find the first crossing on a shortest chain of currently connected grids.</summary>
    public bool TryNextGrid(EntityUid start, EntityUid destination, out EntityUid first)
    {
        first = default;
        _queue.Clear();
        _reached.Clear();
        _queue.Enqueue((start, start));
        _reached.Add(start);
        for (var i = 0; i < MaxReachGrids && _queue.TryDequeue(out var leg); i++)
        {
            if (_index.DocksOn(leg.Grid) is not { } docks)
                continue;

            foreach (var dock in docks)
            {
                if (CompOrNull<DockingComponent>(dock)?.DockedWith is not { } mate || TerminatingOrDeleted(mate)
                    || Transform(mate).GridUid is not { } next || !_reached.Add(next))
                    continue;

                var hop = leg.Grid == start ? next : leg.First;
                if (next == destination)
                {
                    first = hop;
                    return true;
                }

                _queue.Enqueue((next, hop));
            }
        }

        return false;
    }

    /// <summary>
    /// The next place to walk to on the way to <paramref name="destination"/>: on another grid docked to the mob's, this
    /// grid's port, then a point <paramref name="reach"/> inside the other grid past its port. Anywhere else the
    /// destination itself.
    /// </summary>
    public EntityCoordinates Waypoint(EntityUid mob, EntityCoordinates destination, float reach)
    {
        if (_crossings.TryGetValue(mob, out var route) && route.Destination.Equals(destination) && Connected(route))
            return route.Waypoint;

        return PlanLeg(mob, destination, reach, out _);
    }

    internal EntityCoordinates PlanLeg(EntityUid mob, EntityCoordinates destination, float reach, out DockRoute? route)
    {
        route = null;
        if (Transform(mob).GridUid is not { } here || _transform.GetGrid(destination) is not { } there || here == there)
            return destination;

        if (!TryNextGrid(here, there, out var next))
            return destination;

        var position = _transform.GetWorldPosition(mob);
        EntityUid? ours = null;
        EntityUid? theirs = null;
        var best = float.MaxValue;
        if (_index.DocksOn(here) is not { } docks)
            return destination;

        foreach (var dock in docks)
        {
            if (CompOrNull<DockingComponent>(dock)?.DockedWith is not { } mate || TerminatingOrDeleted(mate) || Transform(mate).GridUid != next)
                continue;

            var distance = (_transform.GetWorldPosition(dock) - position).LengthSquared();
            if (distance >= best)
                continue;

            best = distance;
            ours = dock;
            theirs = mate;
        }

        if (ours is not { } port || theirs is not { } other)
            return destination;

        var waypoint = Crossing(port, other, next, best, reach);
        route = new DockRoute(destination, port, other, waypoint);
        return waypoint;
    }

    private EntityCoordinates Crossing(EntityUid port, EntityUid other, EntityUid next, float best, float reach)
    {
        // This side's port first.
        if (best > (reach + 0.5f) * (reach + 0.5f))
            return Transform(port).Coordinates;

        // Then across: far enough past the other port that arriving there means standing on the other grid.
        var from = _transform.GetWorldPosition(port);
        var to = _transform.GetWorldPosition(other);
        var axis = to - from;
        if (axis.LengthSquared() < 0.01f)
            return Transform(other).Coordinates;

        var inside = to + Vector2.Normalize(axis) * reach;
        return _transform.ToCoordinates(next, new MapCoordinates(inside, Transform(next).MapID));
    }

    private static readonly Vector2i[] Sides = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };

    /// <summary>
    /// The way in and out of a grid's hull from open space nearest a point: a free docking port (an airlock on the
    /// hull) and the open tile just outside it. False when the grid has none.
    /// </summary>
    public bool TryHullEntry(EntityUid grid, Vector2 nearWorld, out EntityCoordinates door, out EntityCoordinates outside)
    {
        door = default;
        outside = default;
        if (_index.DocksOn(grid) is not { } docks || !TryComp<MapGridComponent>(grid, out var map))
            return false;

        var best = float.MaxValue;
        foreach (var dock in docks)
        {
            if (TerminatingOrDeleted(dock) || CompOrNull<DockingComponent>(dock)?.DockedWith != null)
                continue;

            var xform = Transform(dock);
            if (xform.GridUid != grid)
                continue;

            var distance = (_transform.GetWorldPosition(xform) - nearWorld).LengthSquared();
            if (distance >= best)
                continue;

            var tile = _maps.TileIndicesFor(grid, map, xform.Coordinates);
            foreach (var side in Sides)
            {
                var beyond = tile + side;
                if (_maps.TryGetTileRef(grid, map, beyond, out var tileRef) && !tileRef.Tile.IsEmpty)
                    continue;

                best = distance;
                door = xform.Coordinates;
                outside = _maps.GridTileToLocal(grid, map, beyond);
                break;
            }
        }

        return best < float.MaxValue;
    }

    /// <summary>Coordinates on the map, off any grid, for a direct move to a point in open space beside a hull.</summary>
    public EntityCoordinates InOpenSpace(EntityCoordinates coordinates)
    {
        var world = _transform.ToMapCoordinates(coordinates);
        return _maps.TryGetMap(world.MapId, out var mapUid) ? new EntityCoordinates(mapUid.Value, world.Position) : coordinates;
    }

    /// <summary>Empty tiles searched round a hull's bounds for the way round it.</summary>
    private const int RoundMargin = 3;

    /// <summary>Most tiles searched for a way round a hull: a bigger hull is flown at directly.</summary>
    private const int RoundMaxCells = 40000;

    /// <summary>Half the width of the lane a flight needs clear of hull tiles.</summary>
    private const float ClearWidth = 0.3f;

    private static readonly Vector2i[] RoundSteps =
    {
        new(1, 0), new(-1, 0), new(0, 1), new(0, -1), new(1, 1), new(1, -1), new(-1, 1), new(-1, -1),
    };

    private readonly Dictionary<Vector2i, Vector2i> _roundFrom = new();
    private readonly Queue<Vector2i> _roundQueue = new();
    private readonly List<Vector2i> _roundPath = new();

    /// <summary>
    /// Where a mob in open space flies next on its way to a point beside a hull: straight at it when no hull tile is
    /// in the way, else the farthest point it can see on a way round the hull over empty tiles.
    /// </summary>
    public EntityCoordinates OpenSpaceStep(EntityUid mob, EntityUid grid, EntityCoordinates target)
    {
        var direct = InOpenSpace(target);
        if (!TryComp<MapGridComponent>(grid, out var map))
            return direct;

        var inverse = _transform.GetInvWorldMatrix(grid);
        var from = Vector2.Transform(_transform.GetWorldPosition(mob), inverse);
        var to = Vector2.Transform(_transform.ToMapCoordinates(target).Position, inverse);
        if (Clear(grid, map, from, to))
            return direct;

        var size = map.TileSize;
        var bounds = map.LocalAABB;
        var min = Cell(bounds.BottomLeft, size) - new Vector2i(RoundMargin, RoundMargin);
        var max = Cell(bounds.TopRight, size) + new Vector2i(RoundMargin, RoundMargin);
        if ((max.X - min.X + 1) * (max.Y - min.Y + 1) > RoundMaxCells)
            return direct;

        var start = Cell(Vector2.Clamp(from, new Vector2(min.X, min.Y) * size, new Vector2(max.X, max.Y) * size), size);
        var goal = Cell(to, size);
        _roundFrom.Clear();
        _roundQueue.Clear();
        _roundFrom[start] = start;
        _roundQueue.Enqueue(start);
        var found = false;
        while (_roundQueue.TryDequeue(out var cell))
        {
            if (cell == goal)
            {
                found = true;
                break;
            }

            foreach (var step in RoundSteps)
            {
                var next = cell + step;
                if (next.X < min.X || next.Y < min.Y || next.X > max.X || next.Y > max.Y || _roundFrom.ContainsKey(next)
                    || Filled(grid, map, next)
                    || step.X != 0 && step.Y != 0
                    && (Filled(grid, map, cell + new Vector2i(step.X, 0)) || Filled(grid, map, cell + new Vector2i(0, step.Y))))
                    continue;

                _roundFrom[next] = cell;
                _roundQueue.Enqueue(next);
            }
        }

        if (!found)
            return direct;

        _roundPath.Clear();
        for (var cell = goal; cell != start; cell = _roundFrom[cell])
        {
            _roundPath.Add(cell);
        }

        _roundPath.Add(start);
        _roundPath.Reverse();
        var pick = start;
        foreach (var cell in _roundPath)
        {
            if (!Clear(grid, map, from, Centre(cell, size)))
                break;

            pick = cell;
        }

        return InOpenSpace(new EntityCoordinates(grid, Centre(pick, size)));
    }

    /// <summary>Whether a flight between two points in the grid's own space passes over no hull tile.</summary>
    private bool Clear(EntityUid grid, MapGridComponent map, Vector2 from, Vector2 to)
    {
        var size = map.TileSize;
        var delta = to - from;
        var length = delta.Length();
        if (length < 0.01f)
            return !Filled(grid, map, Cell(from, size));

        var side = new Vector2(-delta.Y, delta.X) / length * ClearWidth;
        var steps = (int) MathF.Ceiling(length / (size * 0.25f));
        for (var i = 0; i <= steps; i++)
        {
            var at = from + delta * (i / (float) steps);
            if (Filled(grid, map, Cell(at, size)) || Filled(grid, map, Cell(at + side, size))
                || Filled(grid, map, Cell(at - side, size)))
                return false;
        }

        return true;
    }

    private bool Filled(EntityUid grid, MapGridComponent map, Vector2i cell)
    {
        return _maps.TryGetTileRef(grid, map, cell, out var tile) && !tile.Tile.IsEmpty;
    }

    private static Vector2i Cell(Vector2 local, float size)
    {
        return new Vector2i((int) MathF.Floor(local.X / size), (int) MathF.Floor(local.Y / size));
    }

    private static Vector2 Centre(Vector2i cell, float size)
    {
        return (new Vector2(cell.X, cell.Y) + new Vector2(0.5f)) * size;
    }
}
