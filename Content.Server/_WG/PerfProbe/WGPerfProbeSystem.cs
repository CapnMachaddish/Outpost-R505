using System.Linq;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Threading;
using Content.Server._WG.Dormancy;
using Content.Server._WG.EntityCensus;
using Content.Server._WG.Performance;
using Content.Server.Atmos.EntitySystems;
using Content.Server.GameTicking;
using Content.Server.Power.EntitySystems;
using Content.Shared.NPC;
using Robust.Server.Player;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Log;
using Robust.Shared.Network;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace Content.Server._WG.PerfProbe;

/// <summary>Server cvars for <see cref="WGPerfProbeSystem"/>.</summary>
[CVarDefs]
public sealed class WGPerfProbeCVars
{
    /// <summary>Whether the server keeps second by second figures for the panel.</summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("wg.perf.enabled", true, CVar.SERVERONLY);

    /// <summary>Seconds kept, so a panel that asks seldom still gets every one.</summary>
    public static readonly CVarDef<int> RingSeconds =
        CVarDef.Create("wg.perf.ring_seconds", 120, CVar.SERVERONLY);

    /// <summary>Seconds between the heavier tables while someone is looking at them.</summary>
    public static readonly CVarDef<float> DetailInterval =
        CVarDef.Create("wg.perf.detail_interval", 5f, CVar.SERVERONLY);

    /// <summary>How many systems are named for each tick over budget; 0 names none.</summary>
    public static readonly CVarDef<int> SlowTickTop =
        CVarDef.Create("wg.perf.slow_tick_top", 3, CVar.SERVERONLY);

    /// <summary>Whether the status host's line for every request is left out of the log; the panel asks once a second.</summary>
    public static readonly CVarDef<bool> QuietStatusLog =
        CVarDef.Create("wg.perf.quiet_status_log", true, CVar.SERVERONLY);
}

/// <summary>
/// Keeps the last couple of minutes of the server second by second (tick times, entities, memory, network) and, while
/// someone is looking, tables of what the time and the entities go to. Everything is gathered on the main thread and
/// published whole, so the status host can answer during a stall.
/// </summary>
public sealed partial class WGPerfProbeSystem : EntitySystem
{
    /// <summary>How long after being asked for the tables are still kept up.</summary>
    private static readonly TimeSpan WatchedFor = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    /// <summary>Ticks over budget described in one second; the longest are kept.</summary>
    private const int SlowKept = 3;

    private const string StatusSawmill = "statushost.http";

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ILogManager _logs = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IEntitySystemManager _systems = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private PowerNetSystem _power = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private WGEntityCensusSystem _census = default!;
    [Dependency] private WGNetDispatchWatchSystem _dispatch = default!;
    [Dependency] private WGTickWatchSystem _tickWatch = default!;

    private readonly WGPerfClock _clock = new();
    private readonly Queue<WGPerfSecond> _ring = new();
    private readonly List<WGPerfSlowTick> _slow = new();
    private readonly Dictionary<string, double> _stages = new();

    private bool _enabled;
    private int _ringSeconds;
    private float _detailInterval;
    private int _slowTop;
    private bool _quiet;
    private LogLevel? _statusLevel;

    private long _seq;
    private int _ticks;
    private TimeSpan _secondFrom;
    private Counters _before;
    private bool _started;

    // Shared with the status host's thread.
    private WGPerfFast? _fast;
    private WGPerfDetail? _detail;
    private long _watchedAt;
    private long _lastTick;

    /// <summary>When this server's systems started, in Unix milliseconds: sequence numbers start over with it.</summary>
    public long Boot { get; private set; }

    /// <summary>What is running and on what; read once at startup.</summary>
    public WGPerfMeta Meta { get; private set; } = new();

    /// <summary>The last couple of minutes. Safe from any thread.</summary>
    public WGPerfFast? Fast => Volatile.Read(ref _fast);

    /// <summary>The tables, or null until someone has been looking for a few seconds. Safe from any thread.</summary>
    public WGPerfDetail? Detail => Volatile.Read(ref _detail);

    /// <summary>Whether the simulation is paused, as with nobody on. Safe from any thread.</summary>
    public bool SimulationPaused => _timing.Paused;

    /// <summary>How long ago the last tick ran, which grows through a stall. Safe from any thread.</summary>
    public TimeSpan SinceLastTick => Stopwatch.GetElapsedTime(Interlocked.Read(ref _lastTick));

    private bool Watched
    {
        get
        {
            var at = Interlocked.Read(ref _watchedAt);
            return at != 0 && Stopwatch.GetElapsedTime(at) < WatchedFor;
        }
    }

    /// <summary>Running totals as of a moment; a second is the difference between two.</summary>
    private record struct Counters(
        TimeSpan Cpu,
        long Allocated,
        int Gen0,
        int Gen1,
        int Gen2,
        TimeSpan GcPause,
        long Contentions,
        NetworkStats Net,
        long Spawned,
        long Deleted);

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(WGTickWatchSystem));

        Boot = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        Interlocked.Exchange(ref _lastTick, Stopwatch.GetTimestamp());
        Meta = new WGPerfMeta
        {
            Runtime = RuntimeInformation.FrameworkDescription,
            ServerGc = GCSettings.IsServerGC,
            ConcurrentGc = GCSettings.LatencyMode != GCLatencyMode.Batch,
            Cpus = Environment.ProcessorCount,
            Engine = _cfg.GetCVar(CVars.BuildEngineVersion),
            Build = _cfg.GetCVar(CVars.BuildVersion),
        };

        Subs.CVar(_cfg, WGPerfProbeCVars.Enabled, SetEnabled, true);
        Subs.CVar(_cfg, WGPerfProbeCVars.RingSeconds, value => _ringSeconds = Math.Clamp(value, 10, 600), true);
        Subs.CVar(_cfg, WGPerfProbeCVars.DetailInterval, value => _detailInterval = value, true);
        Subs.CVar(_cfg, WGPerfProbeCVars.SlowTickTop, value => _slowTop = value, true);
        Subs.CVar(_cfg, WGPerfProbeCVars.QuietStatusLog, SetQuiet, true);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        SetQuiet(false);
    }

    /// <summary>Notes that someone is looking at the tables, which keeps them coming. Safe from any thread.</summary>
    public void Watch()
    {
        Interlocked.Exchange(ref _watchedAt, Stopwatch.GetTimestamp());
    }

    private void SetEnabled(bool enabled)
    {
        _enabled = enabled;
        if (enabled)
            return;

        _started = false;
        _ring.Clear();
        _slow.Clear();
        _clock.Close();
        DropDetail();
        Volatile.Write(ref _fast, null);
    }

    private void SetQuiet(bool quiet)
    {
        if (quiet == _quiet)
            return;

        _quiet = quiet;
        var sawmill = _logs.GetSawmill(StatusSawmill);
        if (quiet)
        {
            _statusLevel = sawmill.Level;
            sawmill.Level = LogLevel.Warning;
        }
        else
        {
            sawmill.Level = _statusLevel;
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        Interlocked.Exchange(ref _lastTick, Stopwatch.GetTimestamp());
        if (!_enabled)
            return;

        var now = _timing.RealTime;
        if (!_started)
        {
            _started = true;
            _ticks = 0;
            _secondFrom = now;
            _before = ReadCounters();
            ReadStages();
            return;
        }

        _ticks++;
        var budgetMs = _timing.TickPeriod.TotalMilliseconds;
        var last = _tickWatch.Latest;
        if (last.Tick == _timing.CurTick)
        {
            _clock.Tick(last.Ms, budgetMs);
            if (last.Ms > budgetMs)
                NoteSlow(last.Ms, last.GcMs);
        }

        MarkComponents();
        if (now - _secondFrom >= Second)
            CloseSecond(now, budgetMs);

        UpdateDetail(now);
    }

    /// <summary>Keeps a tick over budget with what took the most of it, if it is among the second's longest.</summary>
    private void NoteSlow(double ms, double gcMs)
    {
        if (_slowTop <= 0)
            return;

        if (_slow.Count >= SlowKept)
        {
            var shortest = 0;
            for (var i = 1; i < _slow.Count; i++)
            {
                if (_slow[i].Ms < _slow[shortest].Ms)
                    shortest = i;
            }

            if (_slow[shortest].Ms >= ms)
                return;
            _slow.RemoveAt(shortest);
        }

        var timed = _systems.MetricsEnabled;
        _slow.Add(new WGPerfSlowTick
        {
            Tick = _timing.CurTick.Value,
            At = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            Ms = Round(ms),
            GcMs = Round(gcMs),
            Top = _tickWatch.Parts
                .Where(p => p.Counts || !timed)
                .OrderByDescending(p => p.Seconds)
                .Take(_slowTop)
                .Select(p => new WGPerfShare { Name = p.Name, Ms = Round(p.Seconds * 1000) })
                .ToArray(),
        });
    }

    private void CloseSecond(TimeSpan now, double budgetMs)
    {
        var counters = ReadCounters();
        var was = _before;
        var ticks = _clock.Close();
        _ring.Enqueue(new WGPerfSecond
        {
            Seq = ++_seq,
            At = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            SpanMs = Round((now - _secondFrom).TotalMilliseconds),
            Ticks = _ticks,
            TickMin = Round(ticks?.Min),
            TickAvg = Round(ticks?.Avg),
            TickP95 = Round(ticks?.P95),
            TickMax = Round(ticks?.Max),
            Over = ticks?.Over ?? 0,
            Bins = ticks?.Bins ?? [],
            Areas = ReadStages(),
            Slow = _slow.OrderBy(s => s.Tick).ToArray(),
            Entities = EntityManager.EntityCount,
            Players = _players.PlayerCount,
            RoundId = _ticker.RoundId,
            RunLevel = (int) _ticker.RunLevel,
            WorkingSet = Environment.WorkingSet,
            Heap = LiveHeap(),
            Threads = ThreadPool.ThreadCount,
            Queue = ThreadPool.PendingWorkItemCount,
            AwakeBodies = _physics.AwakeBodies.Count,
            Npcs = Count<ActiveNPCComponent>(),
            Spawned = counters.Spawned - was.Spawned,
            Deleted = counters.Deleted - was.Deleted,
            CpuMs = Round((counters.Cpu - was.Cpu).TotalMilliseconds),
            Allocated = counters.Allocated - was.Allocated,
            Collections = [counters.Gen0 - was.Gen0, counters.Gen1 - was.Gen1, counters.Gen2 - was.Gen2],
            GcPauseMs = Round((counters.GcPause - was.GcPause).TotalMilliseconds),
            Contentions = counters.Contentions - was.Contentions,
            SentBytes = counters.Net.SentBytes - was.Net.SentBytes,
            ReceivedBytes = counters.Net.ReceivedBytes - was.Net.ReceivedBytes,
            SentPackets = counters.Net.SentPackets - was.Net.SentPackets,
            ReceivedPackets = counters.Net.ReceivedPackets - was.Net.ReceivedPackets,
        });

        while (_ring.Count > _ringSeconds)
        {
            _ring.Dequeue();
        }

        _before = counters;
        _secondFrom = now;
        _ticks = 0;
        _slow.Clear();
        Volatile.Write(ref _fast, new WGPerfFast(_ring.ToArray(), _timing.TickRate, Round(budgetMs), _systems.MetricsEnabled));
    }

    /// <summary>
    /// Managed memory in use as of the last collection. <c>GC.GetTotalMemory</c> counts it afresh and held a live tick
    /// up for 173 ms; this only reads what the collector noted.
    /// </summary>
    private static long LiveHeap()
    {
        var info = GC.GetGCMemoryInfo(GCKind.Any);
        return info.HeapSizeBytes - info.FragmentedBytes;
    }

    private Counters ReadCounters()
    {
        return new Counters(
            Environment.CpuUsage.TotalTime,
            GC.GetTotalAllocatedBytes(),
            GC.CollectionCount(0),
            GC.CollectionCount(1),
            GC.CollectionCount(2),
            GC.GetTotalPauseDuration(),
            Monitor.LockContentionCount,
            _net.Statistics,
            _census.Flow.Spawned,
            _census.Flow.Deleted);
    }

    /// <summary>What each of the engine's stages took since the last call, longest first.</summary>
    private WGPerfShare[] ReadStages()
    {
        var result = new List<WGPerfShare>();
        foreach (var part in _tickWatch.Parts)
        {
            if (part.Stage is not { } stage)
                continue;

            var sum = part.Timer.Sum;
            if (_stages.TryGetValue(stage, out var before) && sum > before)
                result.Add(new WGPerfShare { Name = stage, Ms = Round((sum - before) * 1000) });
            _stages[stage] = sum;
        }

        return result.OrderByDescending(a => a.Ms).ToArray();
    }

    private static double Round(double value) => Math.Round(value, 2);

    private static double? Round(double? value) => value is { } known ? Math.Round(known, 2) : null;
}
