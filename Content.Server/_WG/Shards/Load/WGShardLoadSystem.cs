using Content.Server._WG.Dormancy;
using Content.Shared._WG.Shards;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Shards.Load;

/// <summary>
/// Holds new zones back when the server is at its limit, before anybody notices. The panel can ask for more than this
/// server would by itself, for the sake of another one on the same computer, but never for less. Nobody is ever sent away
/// or kept from a zone there is.
/// </summary>
public sealed partial class WGShardLoadSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private WGTickWatchSystem _ticks = default!;

    /// <summary>How long what the panel asked for counts. It asks again well before that.</summary>
    public static readonly TimeSpan AskedLasts = TimeSpan.FromSeconds(60);

    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(1);

    /// <summary>The most a strain may take of each tick, and the longest it lasts.</summary>
    public const float MostStrainMs = 60;

    public static readonly TimeSpan LongestStrain = TimeSpan.FromMinutes(30);

    private const double Gigabyte = 1024 * 1024 * 1024;

    private readonly WGShardLoadLimit[] _limits = new WGShardLoadLimit[4];
    private TimeSpan _nextLook;
    private TimeSpan _askedUntil;
    private TimeSpan _strainUntil;
    private TimeSpan _calmSince;
    private GameTick _counted;
    private float _strainMs;

    /// <summary>What is held back now.</summary>
    public WGShardLoadStep Step { get; private set; }

    /// <summary>What this server would hold back by itself.</summary>
    public WGShardLoadStep Own { get; private set; }

    /// <summary>What the panel has asked for, as long as that counts.</summary>
    public WGShardLoadStep Asked { get; private set; }

    /// <summary>Milliseconds of work in a tick, on average over the last seconds.</summary>
    public float TickMs { get; private set; }

    /// <summary>Gigabytes of memory left on the computer when memory was last cleaned up, or null before that.</summary>
    public float? FreeGb { get; private set; }

    /// <summary>What a tick is made to take on top, to try all this out.</summary>
    public float StrainMs => _timing.CurTime < _strainUntil ? _strainMs : 0;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_cfg.GetCVar(WGShardCVars.Enabled))
        {
            // Switched on again, it starts afresh.
            Own = Asked = WGShardLoadStep.None;
            _askedUntil = _strainUntil = TimeSpan.Zero;
            TickMs = 0;
            Hold(WGShardLoadStep.None);
            return;
        }

        if (StrainMs is > 0 and var strain)
            Waste(strain);

        // By itself a single slow tick means nothing.
        var (tick, ms, _) = _ticks.Latest;
        if (tick != _counted)
        {
            _counted = tick;
            var share = MathF.Min(1, frameTime / MathF.Max(1, _cfg.GetCVar(WGShardCVars.LoadSeconds)));
            TickMs += ((float) ms - TickMs) * share;
        }

        if (_timing.CurTime < _nextLook)
            return;

        _nextLook = _timing.CurTime + LookEvery;
        Look();
    }

    /// <summary>
    /// What the panel wants held back at least, for the next <see cref="AskedLasts"/>. If it stops asking, this server
    /// goes by its own limits again. Nothing is held back on a server without zones.
    /// </summary>
    public void Ask(WGShardLoadStep step)
    {
        if (!_cfg.GetCVar(WGShardCVars.Enabled))
            return;

        Asked = step;
        _askedUntil = _timing.CurTime + AskedLasts;
        Look();
    }

    /// <summary>Makes every tick take longer for a while, to see what happens then. Gives what it is within the limits.</summary>
    public (float Ms, TimeSpan Lasts) Strain(float ms, TimeSpan lasts)
    {
        _strainMs = Math.Clamp(ms, 0, MostStrainMs);
        lasts = lasts < LongestStrain ? lasts : LongestStrain;
        _strainUntil = _timing.CurTime + lasts;
        return (_strainMs, lasts);
    }

    /// <summary>Whether a new zone of a kind may be made now.</summary>
    public bool MayMake(ProtoId<WGShardKindPrototype> kind)
    {
        return _proto.Index(kind).HeldBackFrom is not { } from || Step < from;
    }

    private void Look()
    {
        var memory = GC.GetGCMemoryInfo();
        FreeGb = memory.Index == 0 ? null : (float) ((memory.TotalAvailableMemoryBytes - memory.MemoryLoadBytes) / Gigabyte);
        if (_timing.CurTime >= _askedUntil)
            Asked = WGShardLoadStep.None;

        Own = Settle(WGShardLoadPlanner.Step(Limits(), Own, TickMs, FreeGb));
        Hold(Own > Asked ? Own : Asked);
    }

    private void Hold(WGShardLoadStep step)
    {
        if (step == Step)
            return;

        var old = Step;
        Step = step;
        Log.Info($"Holding back: {step}, after {old}. A tick takes {TickMs:0.0} ms, {FreeGb:0.0} GB of memory are left, and the panel asks for {Asked}.");
        var ev = new WGShardLoadChangedEvent(old, step);
        RaiseLocalEvent(ref ev);
    }

    /// <summary>Goes up at once, and down only after it has been better for a while, one step at a time.</summary>
    private WGShardLoadStep Settle(WGShardLoadStep wanted)
    {
        if (wanted >= Own)
        {
            _calmSince = _timing.CurTime;
            return wanted;
        }

        if (_timing.CurTime - _calmSince < TimeSpan.FromSeconds(_cfg.GetCVar(WGShardCVars.LoadCalmSeconds)))
            return Own;

        _calmSince = _timing.CurTime;
        return Own - 1;
    }

    /// <summary>From what on each step counts, by the settings as they are now.</summary>
    public IReadOnlyList<WGShardLoadLimit> Limits()
    {
        _limits[0] = new WGShardLoadLimit(_cfg.GetCVar(WGShardCVars.NoHomesMs), _cfg.GetCVar(WGShardCVars.NoHomesGb));
        _limits[1] = new WGShardLoadLimit(_cfg.GetCVar(WGShardCVars.NoWildMs), _cfg.GetCVar(WGShardCVars.NoWildGb));
        _limits[2] = new WGShardLoadLimit(_cfg.GetCVar(WGShardCVars.StoreSoonMs), _cfg.GetCVar(WGShardCVars.StoreSoonGb));
        _limits[3] = new WGShardLoadLimit(_cfg.GetCVar(WGShardCVars.QuietMs), _cfg.GetCVar(WGShardCVars.QuietGb));
        return _limits;
    }

    private static void Waste(float ms)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (watch.Elapsed.TotalMilliseconds < ms)
        {
        }
    }
}
