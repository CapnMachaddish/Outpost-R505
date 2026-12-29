using Content.Shared.NPC;
using Robust.Shared.Configuration;
using Robust.Shared.Map;

namespace Content.Server.NPC.Pathfinding;

/// <summary>Server cvars for grids whose navmesh nobody is using.</summary>
[CVarDefs]
public sealed class WGPathfindingIdleCVars
{
    /// <summary>
    /// Seconds without another change before the navmesh of a grid with no awake NPC aboard is rebuilt. An NPC coming
    /// aboard or a path asked for to, from or across the grid has it rebuilt at once. 0 rebuilds every grid half a
    /// second after a change, as upstream does.
    /// </summary>
    public static readonly CVarDef<float> IdleBuildSeconds =
        CVarDef.Create("wg.pathfinding.idle_build_seconds", 5f, CVar.SERVERONLY);
}

/// <summary>
/// Looks only at the grids with something to rebuild, and puts off those nobody walks on: every door on every player
/// ship rebuilt the chunk round it twice, with no NPC aboard to read it.
/// </summary>
public sealed partial class PathfindingSystem
{
    /// <summary>How long a grid a path was asked for on counts as in use.</summary>
    private static readonly TimeSpan WgAskedFor = TimeSpan.FromSeconds(10);

    /// <summary>How often the grids with awake NPCs aboard are listed.</summary>
    private static readonly TimeSpan WgCrewedEvery = TimeSpan.FromSeconds(0.5);

    /// <summary>Grids with dirty chunks. One that has none left is dropped as it is next looked at.</summary>
    private readonly HashSet<EntityUid> _wgDirtyGrids = new();
    private readonly List<EntityUid> _wgDirtyNow = new();

    /// <summary>Grids with an awake NPC aboard, as last listed.</summary>
    private readonly HashSet<EntityUid> _wgCrewed = new();
    private TimeSpan _wgNextCrewed;

    /// <summary>Grids a path was asked for on, and until when that counts.</summary>
    private readonly Dictionary<EntityUid, TimeSpan> _wgAsked = new();

    /// <summary>Grids whose joined grids were asked for, until when that holds and the portals made by then.</summary>
    private readonly Dictionary<EntityUid, (TimeSpan Until, int Portals)> _wgWalked = new();

    private TimeSpan _wgIdleBuild;

    private void WgInitializeIdleGrids()
    {
        Subs.CVar(_wgCfg, WGPathfindingIdleCVars.IdleBuildSeconds, value => _wgIdleBuild = TimeSpan.FromSeconds(value), true);
    }

    /// <summary>Lists the grids in use, and has those put off until now built this update. Called before the build.</summary>
    private void WgFindGridsInUse()
    {
        if (_wgIdleBuild <= TimeSpan.Zero)
            return;

        var now = _timing.CurTime;
        if (now >= _wgNextCrewed)
        {
            _wgNextCrewed = now + WgCrewedEvery;
            _wgCrewed.Clear();
            var npcs = EntityQueryEnumerator<ActiveNPCComponent, TransformComponent>();
            while (npcs.MoveNext(out _, out _, out var xform))
            {
                if (xform.GridUid is { } grid)
                    _wgCrewed.Add(grid);
            }

            foreach (var (grid, until) in _wgAsked)
            {
                if (now >= until)
                    _wgAsked.Remove(grid);
            }

            foreach (var (grid, walked) in _wgWalked)
            {
                if (now >= walked.Until)
                    _wgWalked.Remove(grid);
            }
        }

        foreach (var request in _pathRequests)
        {
            if (request.Started || request.Task.IsCompleted)
                continue;

            var from = _transform.GetGrid(request.Start);
            WgAsk(from, now);
            if (request is AStarPathRequest astar)
                WgAsk(_transform.GetGrid(astar.End), now);

            if (from is not { } start)
                continue;

            if (request is BFSPathRequest bfs)
                WgAskWithin(start, _transform.ToMapCoordinates(request.Start, logError: false), bfs.ExpansionLimit + 1, now);
            else
                WgAskOnTheWay(start, now);
        }
    }

    /// <summary>
    /// Asks for the joined grids a path from a grid can pass through, even one that ends where it began. A grid with a
    /// single portal is a dead end, so a ship docked at one airlock is left alone. Worked out once in half the time an
    /// asked grid counts, or again when anything docks.
    /// </summary>
    private void WgAskOnTheWay(EntityUid start, TimeSpan now)
    {
        if (_wgWalked.TryGetValue(start, out var walked) && now < walked.Until && walked.Portals == _portalIndex)
            return;

        _wgWalked[start] = (now + WgAskedFor / 2, _portalIndex);
        _wgJoined.Clear();
        _wgJoined.Add(start);
        for (var i = 0; i < _wgJoined.Count; i++)
        {
            if (!TryComp<GridPathfindingComponent>(_wgJoined[i], out var comp))
                continue;

            if (comp.PortalLookup.Count > 1)
                WgAsk(_wgJoined[i], now);

            foreach (var portal in comp.PortalLookup.Keys)
            {
                WgJoin(portal.CoordinatesA);
                WgJoin(portal.CoordinatesB);
            }
        }
    }

    /// <summary>
    /// Asks for the joined grids a random walk can come to: it takes any way it finds, dead ends too, but no more steps
    /// than <paramref name="range"/>, each a tile at most.
    /// </summary>
    private void WgAskWithin(EntityUid start, MapCoordinates at, float range, TimeSpan now)
    {
        _wgJoined.Clear();
        _wgJoined.Add(start);
        for (var i = 0; i < _wgJoined.Count; i++)
        {
            WgAsk(_wgJoined[i], now);
            if (!TryComp<GridPathfindingComponent>(_wgJoined[i], out var comp))
                continue;

            foreach (var portal in comp.PortalLookup.Keys)
            {
                var side = _transform.ToMapCoordinates(portal.CoordinatesA, logError: false);
                if (side.MapId != at.MapId || (side.Position - at.Position).LengthSquared() > range * range)
                    continue;

                WgJoin(portal.CoordinatesA);
                WgJoin(portal.CoordinatesB);
            }
        }
    }

    private void WgAsk(EntityUid? grid, TimeSpan now)
    {
        if (grid is not { } uid)
            return;

        // The first to ask for a grid that was put off gets it built before its path is looked for.
        if (!WgInUse(uid)
            && !WgOnPlanet(uid)
            && TryComp<GridPathfindingComponent>(uid, out var comp)
            && comp.DirtyChunks.Count > 0)
            comp.NextUpdate = now;

        _wgAsked[uid] = now + WgAskedFor;
    }

    private bool WgInUse(EntityUid grid)
    {
        return _wgCrewed.Contains(grid) || _wgAsked.ContainsKey(grid);
    }

    /// <summary>Whether a grid due for a rebuild waits, as nobody uses its navmesh. Planets see to their own.</summary>
    private bool WgPutsOff(EntityUid grid, GridPathfindingComponent comp, TimeSpan now)
    {
        return _wgIdleBuild > TimeSpan.Zero
            && now < comp.NextUpdate + _wgIdleBuild
            && !WgInUse(grid)
            && !_wgSliced.ContainsKey(grid)
            && !WgOnPlanet(grid);
    }

    /// <summary>The grids with dirty chunks, listed afresh as a build can dirty more.</summary>
    private List<EntityUid> WgDirtyGrids()
    {
        _wgDirtyNow.Clear();
        _wgDirtyNow.AddRange(_wgDirtyGrids);
        WgRotateDirty();
        return _wgDirtyNow;
    }
}
