using System.Diagnostics;
using System.Numerics;
using Content.Server.Shuttles.Systems;
using Content.Shared._WG.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.Performance;

/// <summary>
/// Deletes a grid and everything on it over several ticks. The engine deletes a grid's whole tree in one call, which
/// took 0.7 s for a big ship mid-round. A grid queued here moves to a paused, empty map at once, so nobody sees it
/// again, and its entities are then deleted under a per-tick budget (<see cref="PerformanceCVars.GridDeleteBudgetMs"/>)
/// before the grid itself goes.
/// </summary>
public sealed partial class WGGridDeleteSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private DockingSystem _docking = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>Children taken off a grid per budget check; keeps the timer check cheap.</summary>
    private const int ChildBatch = 32;

    /// <summary>Ticks in a row a grid may go without shrinking before it is deleted whole.</summary>
    private const int StallTicks = 30;

    private readonly Queue<EntityUid> _queue = new();
    private readonly HashSet<EntityUid> _queued = new();
    private readonly List<EntityUid> _children = new();
    private readonly List<(EntityUid Ghost, Vector2 Position)> _ghosts = new();
    private readonly Stopwatch _timer = new();
    private EntityUid? _graveyard;

    /// <summary>The grid being emptied, the fewest children it has had, and the ticks since that fell.</summary>
    private EntityUid? _head;
    private int _fewestChildren;
    private int _stalledTicks;
    private float _budgetMs;

    /// <summary>Grids still being emptied, for tests and admin tooling.</summary>
    public int Pending => _queue.Count;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, PerformanceCVars.GridDeleteBudgetMs, value => _budgetMs = value, true);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
    }

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        _queue.Clear();
        _queued.Clear();
        _graveyard = null;
        _head = null;
    }

    /// <summary>
    /// Queues a grid for deletion. It leaves its map this tick; its contents go over the ticks after. Anything that
    /// isn't a grid with children, or when the budget is 0, is queued for the engine's ordinary deletion instead.
    /// </summary>
    public void QueueDel(EntityUid grid)
    {
        if (TerminatingOrDeleted(grid) || _queued.Contains(grid))
            return;

        if (!TryQueueDel(grid))
            EntityManager.QueueDeleteEntity(grid);
    }

    /// <summary>
    /// Queues a grid for deletion over several ticks, as <see cref="QueueDel"/> does, and returns true. Returns false
    /// and leaves the entity alone when it isn't a grid with children or the budget is 0, so the caller deletes it
    /// its own way. A grid already queued or being deleted counts as queued.
    /// </summary>
    public bool TryQueueDel(EntityUid grid)
    {
        if (TerminatingOrDeleted(grid) || _queued.Contains(grid))
            return true;

        if (_budgetMs <= 0f
            || !HasComp<MapGridComponent>(grid)
            || !TryComp(grid, out TransformComponent? xform)
            || xform.ChildCount == 0
            || EnsureGraveyard() is not { } graveyard)
        {
            return false;
        }

        // A ship docked to it would keep an airlock open to space until the hull's own airlock was deleted.
        _docking.UndockDocks(grid);
        var map = xform.MapUid;
        CollectGhosts(grid);
        _transform.SetParent(grid, xform, graveyard);
        LeaveGhosts(map);
        _queued.Add(grid);
        _queue.Enqueue(grid);
        return true;
    }

    /// <summary>Whether a map is the one doomed grids wait on, where nothing may be spawned.</summary>
    public bool IsGraveyard(EntityUid map) => _graveyard == map;

    /// <summary>Notes every ghost over a grid and where it is.</summary>
    private void CollectGhosts(EntityUid grid)
    {
        _ghosts.Clear();
        var query = AllEntityQuery<GhostComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid == grid)
                _ghosts.Add((uid, _transform.GetWorldPosition(xform)));
        }
    }

    /// <summary>Puts the noted ghosts back where they were once the grid has left, so none is deleted with it.</summary>
    private void LeaveGhosts(EntityUid? map)
    {
        if (map is { } target && !TerminatingOrDeleted(target) && !IsGraveyard(target))
        {
            foreach (var (ghost, position) in _ghosts)
            {
                _transform.SetCoordinates(ghost, new EntityCoordinates(target, position));
            }
        }

        _ghosts.Clear();
    }

    /// <summary>The paused map doomed grids wait on; made on first use and again after a round restart deletes it.</summary>
    private EntityUid? EnsureGraveyard()
    {
        if (_graveyard is { } existing && Exists(existing) && !TerminatingOrDeleted(existing))
            return existing;

        var map = _map.CreateMap(out var mapId, runMapInit: false);
        _map.SetPaused(mapId, true);
        _meta.SetEntityName(map, "Grid graveyard");
        _graveyard = map;
        return map;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_queue.Count == 0)
            return;

        // Budget switched off with grids still queued: delete them now, as the engine would have.
        if (_budgetMs <= 0f)
        {
            while (_queue.TryDequeue(out var queued))
            {
                _queued.Remove(queued);
                if (!TerminatingOrDeleted(queued))
                    Del(queued);
            }

            return;
        }

        // At least one batch a tick, so a tiny budget or a coarse timer still makes progress.
        _timer.Restart();
        do
        {
            var grid = _queue.Peek();
            if (TerminatingOrDeleted(grid) || !TryComp(grid, out TransformComponent? xform))
            {
                Dequeue(grid);
                continue;
            }

            _children.Clear();
            var children = xform.ChildEnumerator;
            while (_children.Count < ChildBatch && children.MoveNext(out var child))
            {
                _children.Add(child);
            }

            if (_children.Count == 0)
            {
                Del(grid);
                Dequeue(grid);
                continue;
            }

            foreach (var child in _children)
            {
                Del(child);
            }
        }
        while (_queue.Count > 0 && _timer.Elapsed.TotalMilliseconds < _budgetMs);

        CheckStalled();
    }

    /// <summary>Deletes the grid being emptied whole once it stops shrinking, so it can't hold up those behind it.</summary>
    private void CheckStalled()
    {
        if (!_queue.TryPeek(out var grid) || !TryComp(grid, out TransformComponent? xform))
        {
            _head = null;
            return;
        }

        if (_head != grid || xform.ChildCount < _fewestChildren)
        {
            _head = grid;
            _fewestChildren = xform.ChildCount;
            _stalledTicks = 0;
            return;
        }

        if (++_stalledTicks < StallTicks)
            return;

        Log.Warning($"{ToPrettyString(grid)} stopped shrinking at {xform.ChildCount} children; deleting it whole.");
        Del(grid);
        Dequeue(grid);
    }

    private void Dequeue(EntityUid grid)
    {
        _queue.Dequeue();
        _queued.Remove(grid);
        _head = null;
    }
}
