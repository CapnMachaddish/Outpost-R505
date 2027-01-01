using Content.Shared._Mono.CCVar;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Server._Mono.Cleanup;

public abstract partial class BaseCleanupSystem<TComp> : EntitySystem
    where TComp : IComponent
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    protected TimeSpan _cleanupInterval = TimeSpan.FromSeconds(300);
    protected TimeSpan _debugCleanupInterval = TimeSpan.FromSeconds(15);
    protected bool _doDebug;
    protected bool _doLog;

    private Queue<EntityUid> _checkQueue = new();

    private TimeSpan _nextCleanup = TimeSpan.Zero;
    private int _delCount = 0;
    // used to track when we should be cleaning up the next entry in our queue
    private TimeSpan _cleanupAccumulator = TimeSpan.Zero;
    private TimeSpan _cleanupDeferDuration;

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_cfg, MonoCVars.CleanupDebug, val => _doDebug = val, true);
        Subs.CVar(_cfg, MonoCVars.CleanupLog, val => _doLog = val, true);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // WOLFGATE(Cleanup) START: an interval cvar of zero or less turns this system's passes off
        if (WGSkipPasses())
            return;
        // WOLFGATE END

        // delete one queued entity per update
        if (_checkQueue.Count != 0 && !_wgWalking) // WOLFGATE(Cleanup): the queue is still being filled during a walk
        {
            _cleanupAccumulator += TimeSpan.FromSeconds(frameTime);
            while (_cleanupAccumulator > _cleanupDeferDuration)
            {
                _cleanupAccumulator -= _cleanupDeferDuration;

                if (_checkQueue.Count == 0)
                    return;
                var uid = _checkQueue.Dequeue();
                if (TerminatingOrDeleted(uid))
                    continue;

                if (!ShouldEntityCleanup(uid))
                    continue;

                CleanupEnt(uid);
            }
            return;
        }

        if (_delCount != 0)
        {
            Log.Info($"Deleted {_delCount} entities");
            _delCount = 0;
        }

        // we appear to be done with previous queue so try get another
        var curTime = _timing.CurTime;
        var interval = !_doDebug ? _cleanupInterval : _debugCleanupInterval;
        // WOLFGATE(Cleanup) START: a system can spread the walk that fills the queue over several ticks
        if (!_wgWalking)
        {
            if (curTime < _nextCleanup)
                return;
            _nextCleanup = curTime + interval;
            _wgPassStep = _cleanupInterval; // the time this pass stands for, whatever the cvar does meanwhile
            _checkQueue.Clear();
            _wgWalkTicks = 0;
            _wgWalkMs = 0;
            _wgWalking = true;
            WGBeginWalk();
        }

        var wgWalk = System.Diagnostics.Stopwatch.GetTimestamp();
        _wgWalking = !WGStepWalk(_checkQueue);
        _wgWalkTicks++;
        _wgWalkMs += System.Diagnostics.Stopwatch.GetElapsedTime(wgWalk).TotalMilliseconds;
        if (_wgWalking)
            return;
        // WOLFGATE END
        if (_checkQueue.Count != 0)
            _cleanupDeferDuration = interval * 0.9 / _checkQueue.Count;

        // WOLFGATE(Cleanup) START: at info and with the time the walk took
        // Log.Debug($"Ran cleanup queue, found: {_checkQueue.Count}, deleting over {_cleanupDeferDuration}");
        Log.Info($"Ran cleanup queue, found: {_checkQueue.Count} in {_wgWalkMs:0} ms over {_wgWalkTicks} ticks, deleting over {_cleanupDeferDuration}");
        // WOLFGATE END
    }

    protected void CleanupEnt(EntityUid uid)
    {
        var coord = Transform(uid).Coordinates;
        var world = _transform.ToMapCoordinates(coord);
        if (_doLog && WGLogsEach) // WOLFGATE(Cleanup): space cleanup deletes hundreds a pass, so it logs only their count
            Log.Info($"Cleanup deleting entity {ToPrettyString(uid)} at {coord} (world {world})");

        _delCount += 1;
        WGDelete(uid); // WOLFGATE(Cleanup): grid cleanup deletes a hull over several ticks; was QueueDel(uid)
    }

    protected abstract bool ShouldEntityCleanup(EntityUid uid);
}
