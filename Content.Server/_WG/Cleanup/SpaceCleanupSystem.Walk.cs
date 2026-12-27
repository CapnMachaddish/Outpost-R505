using System.Diagnostics;
using Content.Shared._WG.Cleanup;
using Robust.Shared.Map.Components;

namespace Content.Server._Mono.Cleanup;

/// <summary>
/// Space cleanup's walk. Only what lies straight on a map, or loose straight on a grid, can ever be cleaned up, so it
/// walks the children of each map and grid, a little a tick, and not every physical thing in the world at once.
/// </summary>
public sealed partial class SpaceCleanupSystem
{
    /// <summary>Children looked at between looks at the clock.</summary>
    private const int WGWalkBatch = 64;

    private readonly HashSet<EntityUid> _wgRootSet = new();
    private readonly Stack<EntityUid> _wgRoots = new();

    /// <summary>The children of the map or grid being walked, how far the walk has got in them, and whether it is a map.</summary>
    private readonly List<EntityUid> _wgChildren = new();
    private int _wgNextChild;
    private bool _wgOnMap;
    private float _wgWalkBudget;

    protected override void WGBeginWalk()
    {
        _wgRootSet.Clear();
        _wgRoots.Clear();
        _wgChildren.Clear();
        _wgNextChild = 0;

        var maps = EntityQueryEnumerator<MapComponent>();
        while (maps.MoveNext(out var uid, out _))
        {
            if (_wgRootSet.Add(uid))
                _wgRoots.Push(uid);
        }

        var grids = EntityQueryEnumerator<MapGridComponent>();
        while (grids.MoveNext(out var uid, out _))
        {
            if (_wgRootSet.Add(uid))
                _wgRoots.Push(uid);
        }

        _wgRootSet.Clear();
    }

    protected override bool WGStepWalk(Queue<EntityUid> queue)
    {
        var start = Stopwatch.GetTimestamp();
        var budget = _wgWalkBudget > 0f ? TimeSpan.FromMilliseconds(_wgWalkBudget) : TimeSpan.MaxValue;
        while (true)
        {
            if (_wgNextChild >= _wgChildren.Count && !WGNextRoot())
                return true;

            var end = Math.Min(_wgNextChild + WGWalkBatch, _wgChildren.Count);
            for (; _wgNextChild < end; _wgNextChild++)
            {
                var uid = _wgChildren[_wgNextChild];
                // The entities are as they were when their map or grid came up; one gone or moved since is checked again later.
                if (!_physQuery.HasComp(uid) || _gridQuery.HasComp(uid) || TerminatingOrDeleted(uid) || Paused(uid))
                    continue;

                if (_wgOnMap || !Transform(uid).Anchored)
                    queue.Enqueue(uid);
            }

            if (Stopwatch.GetElapsedTime(start) >= budget)
                return false;
        }
    }

    /// <summary>Takes the children of the next map or grid that still stands. False once there is none.</summary>
    private bool WGNextRoot()
    {
        _wgChildren.Clear();
        _wgNextChild = 0;
        while (_wgRoots.TryPop(out var root))
        {
            if (TerminatingOrDeleted(root) || Paused(root))
                continue;

            _wgOnMap = HasComp<MapComponent>(root);
            var children = Transform(root).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                _wgChildren.Add(child);
            }

            return true;
        }

        return false;
    }

    private void WGSubscribeWalk()
    {
        Subs.CVar(_cfg, WGCleanupCVars.WalkBudgetMs, value => _wgWalkBudget = value, true);
    }
}
