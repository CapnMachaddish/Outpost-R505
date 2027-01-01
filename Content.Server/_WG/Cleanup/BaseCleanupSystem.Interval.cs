using Robust.Shared.Configuration;

namespace Content.Server._Mono.Cleanup;

/// <summary>The pass interval as a cvar, and the time a pass stands for.</summary>
public abstract partial class BaseCleanupSystem<TComp>
{
    /// <summary>Shortest and longest pass interval a cvar can set, in seconds.</summary>
    public const float WGMinInterval = 1f;
    public const float WGMaxInterval = 86400f;

    private bool _wgPassesOff;
    private TimeSpan? _wgPassStep;

    /// <summary>Whether the interval cvar has turned this system's passes off.</summary>
    internal bool WGPassesOff => _wgPassesOff;

    /// <summary>
    /// The time one pass stands for: the interval outside debug mode as it was when the pass in progress started.
    /// Debug mode starts passes more often and still counts each as this long.
    /// </summary>
    internal TimeSpan WGPassStep => _wgPassStep ?? _cleanupInterval;

    /// <summary>Starts the next pass on the next update, for tests.</summary>
    internal void WGRestartPass()
    {
        WGDropPass();
        _nextCleanup = TimeSpan.Zero;
    }

    /// <summary>Takes the pass interval from a cvar. Zero, negative or not a number turns passes off.</summary>
    protected void WGSubscribeInterval(CVarDef<float> cvar)
    {
        Subs.CVar(_cfg, cvar, WGSetInterval, true);
    }

    private void WGSetInterval(float seconds)
    {
        _wgPassesOff = !(seconds > 0f);
        if (_wgPassesOff)
            return;

        _cleanupInterval = TimeSpan.FromSeconds(Math.Clamp(seconds, WGMinInterval, WGMaxInterval));

        // a shorter interval doesn't wait out the old one
        var soonest = _timing.CurTime + _cleanupInterval;
        if (_nextCleanup > soonest)
            _nextCleanup = soonest;
    }

    /// <summary>Whether passes are off, dropping what is left of the one in progress.</summary>
    private bool WGSkipPasses()
    {
        if (!_wgPassesOff)
            return false;

        WGDropPass();
        return true;
    }

    /// <summary>Drops what is left of the pass in progress, and the time saved up to spend on it.</summary>
    private void WGDropPass()
    {
        _checkQueue.Clear();
        _wgWalking = false;
        _cleanupAccumulator = TimeSpan.Zero;
    }
}
