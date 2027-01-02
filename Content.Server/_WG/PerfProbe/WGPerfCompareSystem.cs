using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Server._WG.Dormancy;
using Content.Shared.GameTicking;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Timing;
using static System.FormattableString;

namespace Content.Server._WG.PerfProbe;

/// <summary>What the ticks of one window took with the setting on or off, and the average load meanwhile.</summary>
public sealed record WGPerfWindow(bool On, WGPerfTicks Ticks, double Alive, double Entities, double Npcs);

/// <summary>
/// What turning the setting on does to the average tick and its p95, in milliseconds: the mean over the pairs of
/// neighbouring windows compared, the average's change in each of them, how many pairs were left out, and whether all of
/// them turned the setting the same way, which leaves growth of the world in the figures.
/// </summary>
public sealed record WGPerfVerdict(double Avg, double P95, double[] Pairs, int LeftOut, bool OneWay);

/// <summary>
/// Measures what a server setting does to the tick of a running server: turns it on and off by turns and compares each
/// window with the next. The setting goes back to what it was at the end.
/// </summary>
public sealed partial class WGPerfCompareSystem : EntitySystem
{
    /// <summary>Windows that differ by more people alive than this aren't compared.</summary>
    private const double PeopleApart = 5;

    /// <summary>Nor are windows whose entities differ by more than this share.</summary>
    private const double EntitiesApart = 0.03;

    /// <summary>In minutes.</summary>
    private const float LongestWindow = 120f;

    /// <summary>The ticks right after a change don't count.</summary>
    private static readonly TimeSpan Settle = TimeSpan.FromSeconds(5);

    /// <summary>How often the load is looked at.</summary>
    private static readonly TimeSpan SampleEvery = TimeSpan.FromSeconds(5);

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private WGTickWatchSystem _tickWatch = default!;

    private readonly List<WGPerfWindow> _windows = new();
    private readonly List<string> _lines = new();
    private Run? _run;

    public bool Running => _run != null;

    /// <summary>The finished windows of the running comparison, or of the last one.</summary>
    public IReadOnlyList<WGPerfWindow> Windows => _windows;

    /// <summary>What the running comparison, or the last one, has written to the log.</summary>
    public IReadOnlyList<string> Lines => _lines;

    private sealed class Run(string setting, TimeSpan length, int windows, bool was)
    {
        public readonly string Setting = setting;
        public readonly TimeSpan Length = length;
        public readonly int Windows = windows;

        /// <summary>What the setting goes back to.</summary>
        public readonly bool Was = was;

        public readonly WGPerfClock Clock = new();
        public bool On;
        public TimeSpan From;
        public TimeSpan NextSample;
        public int Samples;
        public double Alive;
        public double Entities;
        public double Npcs;
    }

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(WGTickWatchSystem));
        SubscribeLocalEvent<RoundEndedEvent>(_ => Stop("wg-perf-compare-why-round"));
        // A round can also restart without having ended.
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Stop("wg-perf-compare-why-round"));
    }

    /// <summary>Whether this is an on/off setting that clients don't have.</summary>
    public bool CanCompare(string setting)
    {
        return _cfg.IsCVarRegistered(setting)
               && _cfg.GetCVarType(setting) == typeof(bool)
               && (_cfg.GetCVarFlags(setting) & CVar.SERVERONLY) != 0;
    }

    /// <summary>Starts a comparison of so many windows, each of this many minutes, beginning with the setting as it is.</summary>
    public bool TryStart(string setting, float minutes, int windows, [NotNullWhen(false)] out string? problem)
    {
        problem = null;
        if (_run != null)
            problem = Loc.GetString("wg-perf-compare-running", ("setting", _run.Setting));
        else if (!CanCompare(setting))
            problem = Loc.GetString("wg-perf-compare-setting", ("setting", setting));
        else if (minutes is not (> 0f and <= LongestWindow) || windows < 2)
            problem = Loc.GetString("wg-perf-compare-length", ("longest", LongestWindow));

        if (problem != null)
            return false;

        _windows.Clear();
        _lines.Clear();
        var was = _cfg.GetCVar<bool>(setting);
        _run = new Run(setting, TimeSpan.FromMinutes(minutes), windows, was);
        Report("wg-perf-compare-log-start",
            ("setting", setting),
            ("windows", windows),
            ("minutes", Invariant($"{minutes}")),
            ("state", Word(was)));
        Begin(_run, was);
        return true;
    }

    /// <summary>
    /// Ends the comparison, puts the setting back and reports what was measured. A setting that someone else has changed
    /// stays as it is. False when none was running.
    /// </summary>
    public bool Stop(LocId why)
    {
        if (_run is not { } run)
            return false;

        _run = null;
        var changed = _cfg.GetCVar<bool>(run.Setting) != run.On;
        if (!changed)
            _cfg.SetCVar(run.Setting, run.Was);

        Report(changed ? "wg-perf-compare-log-changed" : "wg-perf-compare-log-over",
            ("setting", run.Setting),
            ("why", Loc.GetString(why)),
            ("state", Word(_cfg.GetCVar<bool>(run.Setting))));
        ReportVerdict(run);
        return true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_run is not { } run)
            return;

        if (_cfg.GetCVar<bool>(run.Setting) != run.On)
        {
            Stop("wg-perf-compare-why-changed");
            return;
        }

        var now = _timing.CurTime;
        if (now < run.From)
            return;

        var latest = _tickWatch.Latest;
        if (latest.Tick == _timing.CurTick)
            run.Clock.Tick(latest.Ms, _timing.TickPeriod.TotalMilliseconds);

        if (now >= run.NextSample)
            Sample(run, now);

        if (now >= run.From + run.Length)
            Finish(run);
    }

    private void Begin(Run run, bool on)
    {
        run.On = on;
        run.From = _timing.CurTime + Settle;
        run.NextSample = run.From;
        run.Samples = 0;
        run.Alive = run.Entities = run.Npcs = 0;
        _cfg.SetCVar(run.Setting, on);
    }

    private void Sample(Run run, TimeSpan now)
    {
        run.NextSample = now + SampleEvery;
        run.Samples++;
        run.Alive += CountAlive();
        run.Entities += EntityManager.EntityCount;
        run.Npcs += Count<ActiveNPCComponent>();
    }

    /// <summary>People in a body that isn't dead. Those in the queue, the lobby or a ghost cost the tick next to nothing.</summary>
    private int CountAlive()
    {
        var alive = 0;
        foreach (var session in _players.Sessions)
        {
            if (session.Status == SessionStatus.InGame
                && session.AttachedEntity is { } body
                && TryComp<MobStateComponent>(body, out var mob)
                && !_mobState.IsDead(body, mob))
                alive++;
        }

        return alive;
    }

    private void Finish(Run run)
    {
        if (run.Clock.Close() is not { } ticks)
        {
            Stop("wg-perf-compare-why-untimed");
            return;
        }

        var window = new WGPerfWindow(run.On, ticks, run.Alive / run.Samples, run.Entities / run.Samples, run.Npcs / run.Samples);
        _windows.Add(window);
        Report("wg-perf-compare-log-window",
            ("number", _windows.Count),
            ("windows", run.Windows),
            ("setting", run.Setting),
            ("state", Word(window.On)),
            ("avg", Invariant($"{ticks.Avg:F2}")),
            ("p95", Invariant($"{ticks.P95:F2}")),
            ("over", Invariant($"{100.0 * ticks.Over / ticks.Measured:F1}")),
            ("ticks", ticks.Measured),
            ("alive", Invariant($"{window.Alive:F0}")),
            ("entities", Invariant($"{window.Entities:F0}")),
            ("npcs", Invariant($"{window.Npcs:F0}")));

        if (_windows.Count < run.Windows)
            Begin(run, !run.On);
        else
            Stop("wg-perf-compare-why-done");
    }

    private void ReportVerdict(Run run)
    {
        if (_windows.Count < 2)
            return;

        var verdict = Judge(_windows);
        if (verdict.Pairs.Length == 0)
        {
            Report("wg-perf-compare-log-unequal");
            return;
        }

        Report("wg-perf-compare-log-verdict",
            ("setting", run.Setting),
            ("avg", Change(verdict.Avg)),
            ("p95", Change(verdict.P95)),
            ("pairs", string.Join(", ", verdict.Pairs.Select(Change))),
            ("left", verdict.LeftOut));
        if (verdict.OneWay)
            Report("wg-perf-compare-log-one-way");
    }

    /// <summary>
    /// Compares each window with the next. Growth of the world adds to the change where the later window has the setting on
    /// and takes from it where it is off. Pairs of either kind are averaged on their own first, so steady growth cancels
    /// out even when there are more of one kind.
    /// </summary>
    public static WGPerfVerdict Judge(IReadOnlyList<WGPerfWindow> windows)
    {
        var pairs = new List<(bool TurnedOn, double Avg, double P95)>();
        var leftOut = 0;
        for (var i = 1; i < windows.Count; i++)
        {
            var turnedOn = windows[i].On;
            var (on, off) = turnedOn ? (windows[i], windows[i - 1]) : (windows[i - 1], windows[i]);
            if (Math.Abs(on.Alive - off.Alive) > PeopleApart
                || Math.Abs(on.Entities - off.Entities) > EntitiesApart * Math.Max(on.Entities, off.Entities))
            {
                leftOut++;
                continue;
            }

            pairs.Add((turnedOn, on.Ticks.Avg - off.Ticks.Avg, on.Ticks.P95 - off.Ticks.P95));
        }

        var kinds = pairs.GroupBy(pair => pair.TurnedOn).ToArray();
        return new WGPerfVerdict(
            kinds.Length > 0 ? kinds.Average(kind => kind.Average(pair => pair.Avg)) : 0,
            kinds.Length > 0 ? kinds.Average(kind => kind.Average(pair => pair.P95)) : 0,
            pairs.Select(pair => pair.Avg).ToArray(),
            leftOut,
            kinds.Length == 1);
    }

    private string Word(bool on) => Loc.GetString(on ? "wg-perf-compare-on" : "wg-perf-compare-off");

    private static string Change(double ms) => Invariant($"{ms:+0.00;-0.00}");

    private void Report(LocId text, params (string, object)[] args)
    {
        var line = Loc.GetString(text, args);
        _lines.Add(line);
        Log.Info(line);
    }
}
