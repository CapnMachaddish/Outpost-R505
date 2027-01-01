using System.Globalization;
using System.Linq;
using System.Reflection;
using Content.Server._WG.Performance;
using Content.Server.GameTicking;
using Content.Shared._WG.Performance;
using Content.Shared.Storage.EntitySystems;
using Prometheus;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Server._WG.Dormancy;

/// <summary>Server cvars for <see cref="WGTickWatchSystem"/>.</summary>
[CVarDefs]
public sealed class WGTickWatchCVars
{
    /// <summary>A tick longer than this many milliseconds is logged with what it spent its time on; 0 turns it off.</summary>
    public static readonly CVarDef<float> SlowTickMs =
        CVarDef.Create("wg.slow_tick_ms", 100f, CVar.SERVERONLY);
}

/// <summary>
/// Measures the main-thread work in every tick and logs each one past <see cref="WGTickWatchCVars.SlowTickMs"/>, with
/// the time, the round, and the systems and engine stages that took the most of it, read from the engine's own timing.
/// Systems are only named while <c>metrics.enabled</c> is on; without it they count as one.
/// </summary>
public sealed partial class WGTickWatchSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEntitySystemManager _systems = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private WGNetDispatchWatchSystem _net = default!;
    [Dependency] private MagnetPickupSystem _magnets = default!;

    private const string SystemsStage = "EntitySystems";

    private static readonly Histogram TickSeconds = Metrics.CreateHistogram(
        "wg_tick_seconds",
        "Main-thread work in each tick; a tick has 0.033 s at 30 ticks a second",
        new HistogramConfiguration
        {
            Buckets = [0.005, 0.01, 0.015, 0.02, 0.025, 0.03, 0.0333, 0.04, 0.05, 0.0667, 0.1, 0.15, 0.25, 0.5, 1, 2, 5, 10, 30],
        });

    private static readonly Counter SlowTicks = Metrics.CreateCounter(
        "wg_slow_ticks_total",
        "Ticks longer than wg.slow_tick_ms");

    private static readonly Histogram? SystemUsage = typeof(EntitySystemManager)
        .GetField("_tickUsageHistogram", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) as Histogram;

    private static readonly Histogram? EngineUsage = typeof(Robust.Server.Physics.GridFixtureSystem).Assembly
        .GetType("Robust.Server.BaseServer")?.GetField("TickUsage", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) as Histogram;

    /// <summary>Ticks between looks for timers that have appeared since; a system is first timed when it first runs.</summary>
    private const int FindEvery = 30;

    /// <summary>Pickup magnets that took at least this many milliseconds of a slow tick are explained in its line.</summary>
    private const double MagnetsWorthNaming = 10;

    /// <summary>At most one slow tick a second is written out, so a server that is always behind doesn't fill its log.</summary>
    private static readonly TimeSpan LogEvery = TimeSpan.FromSeconds(1);

    private readonly List<Part> _parts = new();
    private readonly HashSet<string> _known = new();
    private float _threshold;
    private int _untilFind;
    private TimeSpan _nextLog;
    private TimeSpan _gcPause;
    private int _unwritten;

    /// <summary>The engine's timers, each with what it took of the last tick.</summary>
    public IReadOnlyList<Part> Parts => _parts;

    /// <summary>The last tick measured: the main-thread work in it, and how long garbage collection paused it.</summary>
    public (GameTick Tick, double Ms, double GcMs) Latest { get; private set; }

    /// <summary>One of the engine's running totals, and how much of the last tick it took.</summary>
    public sealed class Part(string name, Histogram.Child timer, bool counts, string? stage = null)
    {
        public readonly string Name = name;

        /// <summary>The engine stage this times, or null for an entity system.</summary>
        public readonly string? Stage = stage;

        public readonly Histogram.Child Timer = timer;

        /// <summary>Whether it adds to the tick; the stage that holds every system doesn't while they are timed apart.</summary>
        public readonly bool Counts = counts;

        public double Last = timer.Sum;
        public double Seconds;
    }

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(MagnetPickupSystem)); // so a scan is always in the tick it is measured with
        Subs.CVar(_cfg, WGTickWatchCVars.SlowTickMs, value => _threshold = value, true);
        _gcPause = GC.GetTotalPauseDuration();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (EngineUsage == null || SystemUsage == null)
            return;

        // One tick's worth: everything since this point in the tick before.
        var first = _parts.Count == 0;
        var total = 0.0;
        foreach (var part in _parts)
        {
            var sum = part.Timer.Sum;
            part.Seconds = sum - part.Last;
            part.Last = sum;
            if (part.Counts || !_systems.MetricsEnabled)
                total += part.Seconds;
        }

        var gcPause = GC.GetTotalPauseDuration();
        var paused = gcPause - _gcPause;
        _gcPause = gcPause;

        if (--_untilFind <= 0)
        {
            _untilFind = FindEvery;
            FindTimers();
        }

        if (first)
            return;

        TickSeconds.Observe(total);
        Latest = (_timing.CurTick, total * 1000, paused.TotalMilliseconds);
        if (_threshold <= 0f || total * 1000 < _threshold)
            return;

        SlowTicks.Inc();
        if (_timing.RealTime < _nextLog)
        {
            _unwritten++;
            return;
        }

        _nextLog = _timing.RealTime + LogEvery;
        var slowest = _net.Slowest.Tick == _timing.CurTick && _net.Slowest.Ms >= 1
            ? (_net.Slowest.Label, _net.Slowest.Ms)
            : ((string, double)?) null;
        Log.Warning(Report(_timing.CurTick.Value, DateTime.UtcNow, $"round {_ticker.RoundId} {_ticker.RunLevel}", total * 1000,
            _parts.Where(p => p.Counts || !_systems.MetricsEnabled).Select(p => (p.Name, p.Seconds * 1000)), slowest,
            paused.TotalMilliseconds, _players.PlayerCount, EntityManager.EntityCount, _unwritten, Magnets()));
        _unwritten = 0;
    }

    /// <summary>What the pickup magnets did in the tick just measured, or null if they weren't a part of it worth naming.</summary>
    private string? Magnets()
    {
        var cost = _magnets.WGLastCost;
        if (cost.Ms < MagnetsWorthNaming || cost.Tick != _timing.CurTick)
            return null;

        return MagnetReport(cost, $"{ToPrettyString(cost.Slowest)}");
    }

    /// <summary>The part of a slow tick's line that says what its pickup magnets did.</summary>
    public static string MagnetReport(WGMagnetCost cost, string slowest)
    {
        return $"magnets {cost.Ms:F0}: {cost.Magnets} looked, found {cost.Found} in {cost.LookupMs:F0}, took {cost.Taken} in {cost.InsertMs:F0}, " +
               $"slowest {cost.SlowestMs:F0} over {cost.SlowestFound} things at {slowest}";
    }

    /// <summary>Takes up timers that weren't there before, from what they say now, so nothing older is charged.</summary>
    private void FindTimers()
    {
        foreach (var labels in EngineUsage!.GetAllLabelValues())
        {
            if (_known.Add("engine " + labels[0]))
                _parts.Add(new Part("engine " + labels[0], EngineUsage.WithLabels(labels), labels[0] != SystemsStage, labels[0]));
        }

        foreach (var labels in SystemUsage!.GetAllLabelValues())
        {
            if (_known.Add(labels[0]))
                _parts.Add(new Part(labels[0], SystemUsage.WithLabels(labels), true));
        }
    }

    /// <summary>The line a slow tick is logged with: when, in which round, and the six parts that took the most.</summary>
    public static string Report(
        uint tick,
        DateTime utc,
        string round,
        double ms,
        IEnumerable<(string Name, double Ms)> parts,
        (string Label, double Ms)? slowestMessage,
        double gcPausedMs,
        int players,
        int entities,
        int unwritten,
        string? note = null)
    {
        var top = string.Join(", ", parts
            .Where(p => p.Ms >= 1)
            .OrderByDescending(p => p.Ms)
            .Take(6)
            .Select(p => $"{p.Name} {p.Ms:F0}"));
        var line = $"Slow tick {tick} at {utc.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture)}, {round}: {ms:F0} ms ({top})";
        if (slowestMessage is { } message)
            line += $"; slowest client message {message.Label} {message.Ms:F0}";
        if (gcPausedMs >= 1)
            line += $"; GC paused {gcPausedMs:F0}";
        if (note != null)
            line += $"; {note}";
        line += $"; {players} players, {entities} entities";
        if (unwritten > 0)
            line += $"; {unwritten} more since the last one written";
        return line + ".";
    }
}
