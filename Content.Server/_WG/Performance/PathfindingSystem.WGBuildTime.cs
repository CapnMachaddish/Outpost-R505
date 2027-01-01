using Robust.Shared.Configuration;

namespace Content.Server.NPC.Pathfinding;

/// <summary>Server cvars for the time a tick spends building navmesh.</summary>
[CVarDefs]
public sealed class WGPathfindingBuildTimeCVars
{
    /// <summary>
    /// Milliseconds a tick may spend building navmesh, all grids and planet layers together; what is left goes on the
    /// next tick, and paths asked for there wait for it. The chunk budgets still hold. 0 goes by those alone, as before.
    /// </summary>
    public static readonly CVarDef<float> BuildBudgetMs =
        CVarDef.Create("wg.pathfinding.build_budget_ms", 8f, CVar.SERVERONLY);
}

/// <summary>
/// Keeps the navmesh a tick builds within a time, not only a number of chunks: someone landing on fresh ground had 96
/// dense chunks built in one tick, for each layer.
/// </summary>
public sealed partial class PathfindingSystem
{
    /// <summary>Chunks a grid whose turn it is gets however little time is left.</summary>
    private const int WgLeastChunks = 4;

    private float _wgBuildMs;

    /// <summary>What one chunk has lately taken of the tick, in milliseconds, with every thread at work on its neighbours.</summary>
    private double _wgChunkMs = 0.5;

    /// <summary>Whether a grid was built this tick. One always is, however small the budget.</summary>
    private bool _wgBuiltAny;

    private void WgInitializeBuildTime()
    {
        Subs.CVar(_wgCfg, WGPathfindingBuildTimeCVars.BuildBudgetMs, value => _wgBuildMs = value, true);
    }

    /// <summary>Whether a grid due for a rebuild has to wait a tick, as this one's time is spent.</summary>
    private bool WgOutOfTime(EntityUid grid, GridPathfindingComponent comp)
    {
        if (_wgBuildMs <= 0f || !_wgBuiltAny || _stopwatch.Elapsed.TotalMilliseconds < _wgBuildMs)
            return false;

        // Paths on it wait until it is built; planets that build lazily see to their own.
        WgBindCVars();
        var planet = WgOnPlanet(grid);
        if (!_wgLazy || !planet)
        {
            _wgSliced.TryAdd(grid, _timing.CurTime + WgSliceWait);
            // A planet built whole is built before its paths stop waiting, however little time is left.
            if (planet && _timing.CurTime + _timing.TickPeriod >= _wgSliced[grid])
                return false;
        }

        // Due next tick. One left in the past would be put off by the whole cooldown at the next change to the grid.
        comp.NextUpdate = _timing.CurTime + _timing.TickPeriod;
        return true;
    }

    /// <summary>How many chunks of at most <paramref name="most"/> fit in what is left of the tick's time.</summary>
    private int WgChunksInTime(int most)
    {
        if (_wgBuildMs <= 0f)
            return most;

        var left = _wgBuildMs - _stopwatch.Elapsed.TotalMilliseconds;
        return Math.Min(most, Math.Max(WgLeastChunks, (int) (left / _wgChunkMs)));
    }

    /// <summary>Learns what a chunk costs from a build of several.</summary>
    private void WgNoteBuild(int chunks, TimeSpan started)
    {
        _wgBuiltAny = true;
        if (chunks < WgLeastChunks)
            return;

        // Bounded, so that one garbage collection doesn't pass for the price of a chunk.
        var each = Math.Clamp((_stopwatch.Elapsed - started).TotalMilliseconds / chunks, 0.05, 4);
        _wgChunkMs += (each - _wgChunkMs) * 0.2;
    }

    /// <summary>Starts the list of dirty grids at another one each tick, so the first don't always have the time.</summary>
    private void WgRotateDirty()
    {
        if (_wgBuildMs <= 0f || _wgDirtyNow.Count < 2)
            return;

        var first = (int) (_timing.CurTick.Value % (uint) _wgDirtyNow.Count);
        for (var i = 0; i < first; i++)
        {
            _wgDirtyNow.Add(_wgDirtyNow[i]);
        }

        _wgDirtyNow.RemoveRange(0, first);
    }
}