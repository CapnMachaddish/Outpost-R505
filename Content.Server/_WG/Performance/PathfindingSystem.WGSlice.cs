using Robust.Shared.Configuration;
using Robust.Shared.Map;

namespace Content.Server.NPC.Pathfinding;

/// <summary>Server cvars for building a large navmesh over several ticks.</summary>
[CVarDefs]
public sealed class WGPathfindingSliceCVars
{
    /// <summary>
    /// Navmesh chunks built a tick for grids that are off planets, such as a ship or station just loaded; 0 builds every
    /// changed chunk at once, as upstream does. A few changed chunks on a built grid never wait.
    /// </summary>
    public static readonly CVarDef<int> GridChunkBudget =
        CVarDef.Create("wg.pathfinding.grid_chunk_budget", 48, CVar.SERVERONLY);
}

/// <summary>
/// Builds a large navmesh off planets over several ticks, round those aboard first. Paths asked for on such a grid wait
/// until it is done.
/// </summary>
public sealed partial class PathfindingSystem
{
    /// <summary>Changed chunks on a built grid that are always rebuilt at once: doors, walls, an explosion.</summary>
    private const int WgAtOnce = 16;

    /// <summary>How long after its build began a grid still holds up the paths asked for on it.</summary>
    private static readonly TimeSpan WgSliceWait = TimeSpan.FromSeconds(5);

    /// <summary>Grids with chunks put off to a later tick, and until when the paths on them wait.</summary>
    private readonly Dictionary<EntityUid, TimeSpan> _wgSliced = new();

    private readonly List<PathRequest> _wgDeferred = new();
    private readonly List<EntityUid> _wgJoined = new();

    private int _wgGridBudget;
    private int _wgGridLeft;

    /// <summary>Starts a tick's budget and forgets the sliced grids that are gone or done.</summary>
    private void WgBeginSlices()
    {
        _wgGridLeft = _wgGridBudget;
        _wgBuiltAny = false;
        foreach (var grid in _wgSliced.Keys)
        {
            if (!TryComp<GridPathfindingComponent>(grid, out var comp) || comp.DirtyChunks.Count == 0)
                _wgSliced.Remove(grid);
        }
    }

    /// <summary>Fills <see cref="_wgBuild"/> with the dirty chunks of a grid off planets to build this tick.</summary>
    private void WgSliceGrid(EntityUid grid, GridPathfindingComponent comp)
    {
        var dirty = comp.DirtyChunks.Count;
        var left = WgChunksInTime(_wgGridLeft);
        var everyday = dirty <= WgAtOnce && comp.Chunks.Count > 0 && !_wgSliced.ContainsKey(grid);
        if (_wgGridBudget <= 0 || everyday || dirty <= left)
        {
            _wgGridLeft = Math.Max(0, _wgGridLeft - dirty);
            _wgBuild.AddRange(comp.DirtyChunks);
            _wgSliced.Remove(grid);
            return;
        }

        _wgSliced.TryAdd(grid, _timing.CurTime + WgSliceWait);
        // Due next tick. One left in the past would be put off by the whole cooldown at the next change to the grid.
        comp.NextUpdate = _timing.CurTime + _timing.TickPeriod;
        if (_wgGridLeft == 0)
            return;

        WgInterest(grid, aboard: true);
        _wgNear.Clear();
        _wgPicked.Clear();
        if (_wgInterest.Count > 0)
            WgNearDirty(comp);

        _wgNear.Sort(static (a, b) => a.Distance.CompareTo(b.Distance));
        for (var i = 0; i < _wgNear.Count && _wgBuild.Count < left; i++)
        {
            _wgBuild.Add(_wgNear[i].Origin);
        }

        foreach (var origin in comp.DirtyChunks)
        {
            if (_wgBuild.Count >= left)
                break;

            if (!_wgPicked.Contains(origin))
                _wgBuild.Add(origin);
        }

        _wgGridLeft = 0;
    }

    /// <summary>
    /// With more requests than a tick takes, moves those waiting for a grid still being built behind the others, so they
    /// don't use up the tick's places.
    /// </summary>
    private void WgDeferSliced()
    {
        if (_wgSliced.Count == 0 || _pathRequests.Count <= PathTickLimit)
            return;

        _wgDeferred.Clear();
        _pathRequests.RemoveAll(request =>
        {
            if (!WgWaitsForSlices(request))
                return false;

            _wgDeferred.Add(request);
            return true;
        });
        _pathRequests.AddRange(_wgDeferred);
        _wgDeferred.Clear();
    }

    /// <summary>
    /// Holds back the requests about to run that need a grid still being built. Called on the main thread, after
    /// <see cref="WgHoldForGround"/>.
    /// </summary>
    private void WgHoldForSlices(int amount)
    {
        if (_wgSliced.Count == 0)
            return;

        for (var i = 0; i < amount; i++)
        {
            if (WgWaitsForSlices(_pathRequests[i]))
                _wgHeld.Add(_pathRequests[i]);
        }
    }

    /// <summary>Whether a request starts or ends on a grid still being built, or may have to cross one.</summary>
    private bool WgWaitsForSlices(PathRequest request)
    {
        if (request.Started || request.Task.IsCompleted)
            return false;

        var start = _transform.GetGrid(request.Start);
        if (WgStillBuilding(start))
            return true;

        if (request is not AStarPathRequest astar)
            return false;

        var end = _transform.GetGrid(astar.End);
        return WgStillBuilding(end) || start is { } from && end is { } to && from != to && WgMayCrossSliced(from, to);
    }

    /// <summary>
    /// Whether two grids are joined by portals, the only way a path changes grids, and a grid joined to them that a path
    /// can pass through is still being built. One with a single portal is a dead end.
    /// </summary>
    private bool WgMayCrossSliced(EntityUid from, EntityUid to)
    {
        var building = false;
        _wgJoined.Clear();
        _wgJoined.Add(from);
        for (var i = 0; i < _wgJoined.Count; i++)
        {
            if (!TryComp<GridPathfindingComponent>(_wgJoined[i], out var comp))
                continue;

            building |= comp.PortalLookup.Count > 1 && WgStillBuilding(_wgJoined[i]);
            foreach (var portal in comp.PortalLookup.Keys)
            {
                WgJoin(portal.CoordinatesA);
                WgJoin(portal.CoordinatesB);
            }
        }

        return building && _wgJoined.Contains(to);
    }

    private void WgJoin(EntityCoordinates side)
    {
        if (_transform.GetGrid(side) is { } grid && !_wgJoined.Contains(grid))
            _wgJoined.Add(grid);
    }

    private bool WgStillBuilding(EntityUid? grid)
    {
        return grid is { } uid && _wgSliced.TryGetValue(uid, out var until) && _timing.CurTime < until;
    }
}
