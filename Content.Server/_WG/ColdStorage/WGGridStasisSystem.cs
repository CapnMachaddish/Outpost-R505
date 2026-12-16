using Content.Server._WG.Dormancy;
using Content.Shared.Mobs.Components;
using Content.Shared.Shuttles.Components;
using Prometheus;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server._WG.ColdStorage;

/// <summary>Pauses everything but walls and cables on grids in space nobody is aboard or near, and wakes it when someone comes; the grid itself stays awake.</summary>
public sealed partial class WGGridStasisSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private WGSiteStashSystem _stash = default!;
    [Dependency] private WGCatchUpSystem _catchUp = default!;

    /// <summary>Entities paused or woken between two looks at the clock.</summary>
    private const int Slice = 32;

    /// <summary>Metres the wake range keeps past PVS, and the stash range past the wake range.</summary>
    public const float Margin = 32f;

    private static readonly TimeSpan EvaluateEvery = TimeSpan.FromSeconds(0.25);
    private static readonly TimeSpan RegistryEvery = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan DocksEvery = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan DefaultHold = TimeSpan.FromSeconds(60);

    private static readonly Gauge GridsGauge = Metrics.CreateGauge(
        "wg_stasis_grids",
        "Grids in space by stasis state",
        new GaugeConfiguration { LabelNames = ["state"] });

    private static readonly Gauge EntitiesGauge = Metrics.CreateGauge(
        "wg_stasis_entities",
        "Entities paused by grid stasis");

    private static readonly Gauge WorstTickGauge = Metrics.CreateGauge(
        "wg_stasis_worst_tick_ms",
        "Worst tick grid stasis spent pausing and waking since the last sample");

    private static readonly Counter WakesCounter = Metrics.CreateCounter(
        "wg_stasis_wakes_total",
        "Grids woken from stasis, by what woke them",
        new CounterConfiguration { LabelNames = ["reason"] });

    private static readonly Counter PausesCounter = Metrics.CreateCounter(
        "wg_stasis_pauses_total",
        "Grids put into stasis");

    private static readonly Gauge MaxCyclesGauge = Metrics.CreateGauge(
        "wg_stasis_max_cycles",
        "Most times one grid has gone into stasis since stasis was turned on");

    /// <summary>Milliseconds a tick may give to waking a grid someone is about to see, or the budget if that is higher; the rest goes on next tick.</summary>
    public const double UrgentCeilingMs = 20;

    private readonly Dictionary<EntityUid, WGStasisGrid> _grids = new();
    private readonly Dictionary<EntityUid, HashSet<string>> _pins = new();
    private readonly Dictionary<EntityUid, TimeSpan> _holds = new();
    private readonly List<WGStasisGrid> _work = new();
    private readonly List<WGStasisGrid> _snapshot = new();

    /// <summary>Grids being paused or woken, so a tick with nothing to do walks none.</summary>
    private readonly HashSet<WGStasisGrid> _inFlight = new();

    private readonly List<EntityUid> _tree = new();
    private readonly List<EntityUid> _mobs = new();
    private readonly List<EntityUid> _gone = new();
    private readonly System.Diagnostics.Stopwatch _watch = new();
    private readonly int[] _stateCounts = new int[5];
    private TimeSpan _nextEvaluate;
    private TimeSpan _nextRegistry;
    private TimeSpan _nextDocks;
    private double _sampleWorst;

    private bool _enabled;
    private bool _playerShips;
    private bool _stations;
    private bool _npcShips;
    private float _idle;
    private float _range;
    private float _wakeRange;
    private float _budget;
    private float _sweep;
    private float _pvsRange;
    private float _drainBudget;

    /// <summary>Stasis was turned off and grids it paused are still being woken, a budget a tick.</summary>
    private bool _draining;

    private EntityQuery<TransformComponent> _xformQuery;
    private EntityQuery<MetaDataComponent> _metaQuery;
    private EntityQuery<MapGridComponent> _gridQuery;
    private EntityQuery<MobStateComponent> _mobQuery;
    private EntityQuery<FTLComponent> _ftlQuery;

    /// <summary>Metres within which a viewer wakes a grid in stasis.</summary>
    public float WakeRange => MathF.Max(_wakeRange, _pvsRange + Margin);

    /// <summary>Metres within which a viewer keeps an awake grid awake.</summary>
    public float StashRange => MathF.Max(_range, WakeRange + Margin);

    /// <summary>Metres within which a grid is woken whole in the tick it is seen, not over several.</summary>
    public float UrgentRange => _pvsRange + Margin;

    /// <summary>Every grid being watched, for tests and admins.</summary>
    public IReadOnlyDictionary<EntityUid, WGStasisGrid> Grids => _grids;

    /// <summary>The worst time one tick spent pausing and waking, since it was last reset.</summary>
    public double WorstTickMs;

    /// <summary>What the worst tick was doing.</summary>
    public string WorstTickWork = string.Empty;

    /// <summary>For tests: grids going into stasis or waking unhurried stay part-way; urgent wakes, <see cref="Wake"/> and <see cref="Pin"/> still happen.</summary>
    public bool HoldWork;

    private string _tickWork = string.Empty;

    /// <summary>Reads the settings, kept to values that can't stall a wake or a sweep, and subscribes to what attends or wakes a grid.</summary>
    public override void Initialize()
    {
        base.Initialize();

        _xformQuery = GetEntityQuery<TransformComponent>();
        _metaQuery = GetEntityQuery<MetaDataComponent>();
        _gridQuery = GetEntityQuery<MapGridComponent>();
        _mobQuery = GetEntityQuery<MobStateComponent>();
        _ftlQuery = GetEntityQuery<FTLComponent>();

        Subs.CVar(_cfg, WGStasisCVars.Enabled, OnEnabled, true);
        Subs.CVar(_cfg, WGStasisCVars.PlayerShips, value => _playerShips = value, true);
        Subs.CVar(_cfg, WGStasisCVars.Stations, value => _stations = value, true);
        Subs.CVar(_cfg, WGStasisCVars.NpcShips, value => _npcShips = value, true);
        Subs.CVar(_cfg, WGStasisCVars.Idle, value => _idle = value, true);
        Subs.CVar(_cfg, WGStasisCVars.Range, value => _range = value, true);
        Subs.CVar(_cfg, WGStasisCVars.WakeRange, value => _wakeRange = value, true);
        // A budget of nothing would leave every grid woken from afar waking for good.
        Subs.CVar(_cfg, WGStasisCVars.Budget, value => _budget = MathF.Max(value, 0.1f), true);
        // Kept to what a time span can hold.
        Subs.CVar(_cfg, WGStasisCVars.Sweep, value => _sweep = float.IsFinite(value) ? Math.Clamp(value, 1f, 86400f) : WGStasisCVars.Sweep.DefaultValue, true);
        Subs.CVar(_cfg, CVars.NetMaxUpdateRange, value => _pvsRange = value, true);
        Subs.CVar(_cfg, WGStasisCVars.DrainBudget, value => _drainBudget = MathF.Max(value, 0.1f), true);

        InitializeAttendance();
        InitializeWakes();
    }

    /// <summary>Whether a grid is in stasis or going into it.</summary>
    public bool IsInStasis(EntityUid grid)
    {
        return _grids.TryGetValue(grid, out var rec) && rec.State is WGGridStasisState.Pausing or WGGridStasisState.Paused;
    }

    /// <summary>Whether anything on a grid may still be paused: in stasis, going into it or part-way out of it.</summary>
    public bool IsAsleep(EntityUid grid)
    {
        return _grids.TryGetValue(grid, out var rec) && rec.State != WGGridStasisState.Awake;
    }

    /// <summary>Wakes everything on a grid this tick and keeps it awake for at least <paramref name="hold"/> (60 s by default); false if stasis is off.</summary>
    public bool Wake(EntityUid grid, TimeSpan? hold = null)
    {
        if (!_enabled)
        {
            // Still asleep while stasis drains after being turned off: whoever asks needs it now.
            if (_draining && _grids.TryGetValue(grid, out var draining))
                WakeWhole(draining, "call");

            return false;
        }

        Hold(grid, hold ?? DefaultHold);
        if (_grids.TryGetValue(grid, out var rec))
            WakeWhole(rec, "call");

        return true;
    }

    /// <summary>Keeps a grid from sleeping for at least this long from now.</summary>
    private void Hold(EntityUid grid, TimeSpan hold)
    {
        var until = _timing.CurTime + hold;
        if (!_holds.TryGetValue(grid, out var held) || held < until)
            _holds[grid] = until;
    }

    /// <summary>Marks a grid busy for a reason: it can't enter stasis while any pin is held, and wakes now if it is in it.</summary>
    public void Pin(EntityUid grid, string reason)
    {
        if (!_pins.TryGetValue(grid, out var reasons))
            _pins[grid] = reasons = new HashSet<string>();

        reasons.Add(reason);
        if (_grids.TryGetValue(grid, out var rec))
            WakeWhole(rec, "pin");
    }

    /// <summary>Lets go of a pin; the grid's idle time counts from now. False if that pin wasn't held.</summary>
    public bool Unpin(EntityUid grid, string reason)
    {
        if (!_pins.TryGetValue(grid, out var reasons) || !reasons.Remove(reason))
            return false;

        if (reasons.Count == 0)
            _pins.Remove(grid);

        if (_grids.TryGetValue(grid, out var rec))
            rec.IdleSince = null;

        return true;
    }

    /// <summary>Whether a grid holds any pin.</summary>
    public bool IsPinned(EntityUid grid) => _pins.ContainsKey(grid);

    /// <summary>Whether grid stasis is switched on.</summary>
    public bool Enabled => _enabled;

    /// <summary>Whether stasis was turned off and is still waking what it paused.</summary>
    public bool Draining => _draining;

    /// <summary>Wakes every grid in stasis or going into it now, in this tick; for admins. Gives how many woke.</summary>
    public int WakeAllNow()
    {
        // A copy: a listener told of the wake may forget a grid.
        var woken = 0;
        _snapshot.Clear();
        _snapshot.AddRange(_grids.Values);
        foreach (var rec in _snapshot)
        {
            if (rec.State == WGGridStasisState.Awake || !_grids.ContainsKey(rec.Grid))
                continue;

            // One already waking was counted as woken when it began.
            if (rec.State != WGGridStasisState.Waking)
                woken++;

            WakeWhole(rec, "admin");
        }

        _snapshot.Clear();

        if (_draining)
            FinishDrain();

        return woken;
    }

    /// <summary>Drops a grid's record, but not its pins and holds, without unpausing anything: for one about to change map, which resets every paused flag.</summary>
    public void Forget(EntityUid grid)
    {
        if (!_grids.Remove(grid, out var rec))
            return;

        _inFlight.Remove(rec);
        if (rec.State != WGGridStasisState.Awake)
            RaiseChanged(grid, false);
    }

    /// <summary>Looks at every grid on the next tick instead of waiting for the next scheduled look; for tests and admins.</summary>
    public void EvaluateNow()
    {
        _nextEvaluate = TimeSpan.Zero;
        _nextRegistry = TimeSpan.Zero;
        _nextDocks = TimeSpan.Zero;
    }

    /// <summary>Turned off, every grid in stasis starts waking, <c>wg.stasis.drain_ms</c> a tick, and none is watched; turned back on, what is still waking goes on as usual.</summary>
    private void OnEnabled(bool enabled)
    {
        _enabled = enabled;
        if (enabled)
        {
            _draining = false;
            EvaluateNow();
            return;
        }

        _snapshot.Clear();
        _snapshot.AddRange(_grids.Values);
        foreach (var rec in _snapshot)
        {
            if ((rec.State is WGGridStasisState.Pausing or WGGridStasisState.Paused) && _grids.ContainsKey(rec.Grid))
                BeginWaking(rec, false, "drain");
        }

        _snapshot.Clear();

        _draining = _grids.Count > 0;
        _arrivals.Clear();
        _viewers.Clear();
        SampleGauges();
    }

    /// <summary>With stasis off, wakes what it paused within the drain budget, then forgets every grid.</summary>
    private void Drain()
    {
        _watch.Restart();
        _work.Clear();
        foreach (var rec in _inFlight)
        {
            if (rec.State == WGGridStasisState.Waking)
                _work.Add(rec);
        }

        foreach (var rec in _work)
        {
            if (TerminatingOrDeleted(rec.Grid))
            {
                Drop(rec.Grid);
                continue;
            }

            if (!OnPausedMap(rec) && !WakeSlices(rec, _drainBudget))
            {
                NoteTick();
                return;
            }

            FinishWaking(rec);
        }

        _work.Clear();
        NoteTick();
        FinishDrain();
    }

    /// <summary>Ends the drain after stasis is turned off: everything is awake, so every record goes.</summary>
    private void FinishDrain()
    {
        _draining = false;
        _grids.Clear();
        _inFlight.Clear();
        SampleGauges();
        Log.Info("Grid stasis is off and every grid it paused is awake.");
    }

    /// <summary>Wakes a waking grid's paused entities from its cursor until a tick has spent <paramref name="limitMs"/>. True when all are awake.</summary>
    private bool WakeSlices(WGStasisGrid rec, double limitMs)
    {
        while (rec.Growing.Cycles > 0 || rec.Cursor < rec.Paused.Count)
        {
            if (_watch.Elapsed.TotalMilliseconds >= limitMs)
                return false;

            if (rec.Growing.Cycles > 0)
            {
                rec.Growing.Cycles = _catchUp.Grow(rec.Growing.Plant, rec.Growing.Cycles);
                continue;
            }

            var end = Math.Min(rec.Paused.Count, rec.Cursor + Slice);
            // Something woken may ask for the whole grid at once, which empties the list.
            while (rec.Growing.Cycles == 0 && rec.Cursor < Math.Min(end, rec.Paused.Count))
            {
                WakeNext(rec);
            }
        }

        return true;
    }

    /// <summary>Wakes the next entity a grid paused and applies the time it was paused for, up to when its map was resumed if that woke it, leaving a plant's growth to be done in parts.</summary>
    private void WakeNext(WGStasisGrid rec)
    {
        var index = rec.Cursor++;
        var uid = rec.Paused[index];
        var until = rec.ResumedAt ?? _timing.CurTime;
        // One moved to a paused map since stays paused and is the map's to wake.
        rec.Growing = _stash.WakeEntity(uid) ? (uid, _catchUp.CatchUp(uid, until - rec.PausedAt[index], until)) : default;
    }

    /// <summary>Records this tick's time against the worst tick.</summary>
    private void NoteTick()
    {
        Note(_watch.Elapsed.TotalMilliseconds, _tickWork);
    }

    /// <summary>Records some time spent waking or pausing, and what it went on, against the worst tick.</summary>
    private void Note(double ms, string work)
    {
        _sampleWorst = Math.Max(_sampleWorst, ms);
        if (ms > WorstTickMs)
        {
            WorstTickMs = ms;
            WorstTickWork = work;
        }
    }

    /// <summary>Looks at who attends each grid four times a second and pauses or wakes within the budget every tick; with stasis off, only drains.</summary>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!_enabled)
        {
            if (_draining)
                Drain();
            else
                PruneIdle();

            return;
        }

        _watch.Restart();
        _tickWork = string.Empty;
        var now = _timing.CurTime;
        var evaluated = now >= _nextEvaluate;
        if (evaluated)
        {
            _nextEvaluate = now + EvaluateEvery;
            if (now >= _nextRegistry)
            {
                _nextRegistry = now + RegistryEvery;
                RefreshRegistry();
            }

            if (now >= _nextDocks)
            {
                _nextDocks = now + DocksEvery;
                RebuildDocks();
                SampleGauges();
            }

            ComputeAttendance();
            Evaluate();
        }

        DoWork(evaluated);
        NoteTick();
    }

    /// <summary>Decides, from who attends each grid, which to wake and which have been left long enough to pause.</summary>
    private void Evaluate()
    {
        var now = _timing.CurTime;
        _gone.Clear();
        foreach (var rec in _grids.Values)
        {
            var grid = rec.Grid;
            if (!_xformQuery.TryComp(grid, out var xform) || TerminatingOrDeleted(grid))
            {
                _gone.Add(grid);
                continue;
            }

            // Changing map resets every descendant's paused flag to the new map's, so what was recorded no longer holds.
            if (rec.State != WGGridStasisState.Awake && xform.MapUid != rec.Map)
            {
                WakeWhole(rec, "map_change");
                continue;
            }

            // A paused map pauses everything on it already, and unpausing anything there would be wrong.
            if (xform.MapUid is not { } map || _metaQuery.GetComponent(map).EntityPaused)
                continue;

            // All of it is awake already; what is left is the record and the time away, which keep to the budget.
            if (rec.ResumedAt != null && (rec.State is WGGridStasisState.Pausing or WGGridStasisState.Paused))
            {
                BeginWaking(rec, false, "map_resumed");
                continue;
            }

            if (_holds.TryGetValue(grid, out var hold) && hold <= now)
            {
                _holds.Remove(grid);
                hold = TimeSpan.Zero;
            }

            var distance = _distances.GetValueOrDefault(grid, float.MaxValue);
            rec.Distance = distance;
            var busy = !Allowed(rec.Policy)
                       || hold > now
                       || _pins.ContainsKey(grid)
                       || _ftlQuery.HasComp(grid);

            switch (rec.State)
            {
                case WGGridStasisState.Awake:
                    if (busy || distance <= StashRange)
                    {
                        rec.IdleSince = null;
                    }
                    else if (rec.IdleSince is { } since && (now - since).TotalSeconds >= _idle)
                    {
                        // The policy is from the last registry refresh; a grid that has landed on a planet since
                        // must not go.
                        rec.Policy = PolicyOf(grid, xform);
                        if (!Allowed(rec.Policy))
                            rec.IdleSince = null;
                        else if (rec.Policy == WGStasisPolicy.PlayerShip && IsWorking(grid))
                            rec.IdleSince = now;
                        else
                            BeginPausing(rec);
                    }
                    else
                    {
                        rec.IdleSince ??= now;
                    }
                    break;
                case WGGridStasisState.Pausing:
                case WGGridStasisState.Paused:
                    if (busy || distance <= WakeRange)
                    {
                        var reason = !busy ? distance <= UrgentRange ? "viewer_near" : "viewer"
                            : _pins.ContainsKey(grid) ? "pin"
                            : hold > now ? "hold"
                            : _ftlQuery.HasComp(grid) ? "ftl"
                            : "policy";
                        BeginWaking(rec, busy || distance <= UrgentRange, reason);
                    }
                    break;
                case WGGridStasisState.Waking:
                    rec.Urgent |= busy || distance <= UrgentRange;
                    break;
            }
        }

        foreach (var grid in _gone)
        {
            Drop(grid);
        }
    }

    /// <summary>Whether grids of a policy may go into stasis as the switches stand.</summary>
    private bool Allowed(WGStasisPolicy policy)
    {
        return policy switch
        {
            WGStasisPolicy.Never => false,
            WGStasisPolicy.PlayerShip => _playerShips,
            WGStasisPolicy.Station => _stations,
            WGStasisPolicy.NpcShip => _npcShips,
            _ => true,
        };
    }

    /// <summary>Forgets a deleted grid: its record, pins and holds.</summary>
    private void Drop(EntityUid grid)
    {
        if (_grids.Remove(grid, out var gone))
            _inFlight.Remove(gone);

        _pins.Remove(grid);
        _holds.Remove(grid);
    }

    /// <summary>Marks a grid as going into stasis; the work is done over the next ticks.</summary>
    private void BeginPausing(WGStasisGrid rec)
    {
        rec.State = WGGridStasisState.Pausing;
        rec.Cycles++;
        PausesCounter.Inc();
        rec.Map = _xformQuery.TryComp(rec.Grid, out var xform) ? xform.MapUid : null;
        rec.Tops.Clear();
        rec.Paused.Clear();
        rec.PausedAt.Clear();
        rec.Cursor = 0;
        rec.Gathered = false;
        _inFlight.Add(rec);
        RaiseChanged(rec.Grid, true);
    }

    /// <summary>Queues a grid to wake over the next ticks, ahead of the budget if urgent; <paramref name="reason"/> labels the wake count.</summary>
    private void BeginWaking(WGStasisGrid rec, bool urgent, string reason)
    {
        WakesCounter.WithLabels(reason).Inc();
        rec.State = WGGridStasisState.Waking;
        rec.Cursor = 0;
        rec.Urgent = urgent;
        rec.Tops.Clear();
        _inFlight.Add(rec);
    }

    /// <summary>Wakes all a grid paused in this call, for a caller that needs it awake this tick; <paramref name="reason"/> labels the wake count.</summary>
    private void WakeWhole(WGStasisGrid rec, string reason)
    {
        if (rec.State == WGGridStasisState.Awake)
        {
            rec.IdleSince = null;
            return;
        }

        // One already waking was counted when it began, and goes on from where it is.
        if (rec.State != WGGridStasisState.Waking)
        {
            WakesCounter.WithLabels(reason).Inc();
            rec.Cursor = 0;
        }

        // Mostly called from outside this system's own update, where nothing else times it.
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        if (!OnPausedMap(rec))
            WakeSlices(rec, double.MaxValue);

        FinishWaking(rec);
        Note(System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds, $" wake {rec.Grid} whole ({reason});");
    }

    /// <summary>Marks a grid whose contents are all awake as awake, clears its record and tells whoever listens.</summary>
    private void FinishWaking(WGStasisGrid rec)
    {
        if (rec.State == WGGridStasisState.Awake)
            return;

        rec.State = WGGridStasisState.Awake;
        rec.Paused.Clear();
        rec.PausedAt.Clear();
        rec.Tops.Clear();
        rec.Cursor = 0;
        rec.Urgent = false;
        rec.ResumedAt = null;
        rec.Growing = default;
        rec.IdleSince = null;
        _inFlight.Remove(rec);

        // Told once it is awake, so a listener asking back gets the same answer.
        RaiseChanged(rec.Grid, false);
    }

    /// <summary>Whether the grid's map is paused, which pauses everything on it; nothing there may be unpaused.</summary>
    private bool OnPausedMap(WGStasisGrid rec)
    {
        return _xformQuery.TryComp(rec.Grid, out var xform) && xform.MapUid is { } map
               && _metaQuery.TryComp(map, out var mapMeta) && mapMeta.EntityPaused;
    }

    private void RaiseChanged(EntityUid grid, bool inStasis)
    {
        if (TerminatingOrDeleted(grid))
            return;

        var ev = new WGGridStasisChangedEvent(inStasis);
        RaiseLocalEvent(grid, ref ev);
    }

    /// <summary>Wakes grids, urgent and nearest first, then pauses and, if asked, sweeps, within the tick's budget; urgent wakes may take the higher of it and <see cref="UrgentCeilingMs"/>.</summary>
    private void DoWork(bool sweep)
    {
        _work.Clear();
        foreach (var rec in _inFlight)
        {
            if (rec.State == WGGridStasisState.Waking)
                _work.Add(rec);
        }

        _work.Sort(static (a, b) => a.Urgent != b.Urgent ? (a.Urgent ? -1 : 1) : a.Distance.CompareTo(b.Distance));
        foreach (var rec in _work)
        {
            _tickWork += $" wake {rec.Grid};";
            // Nothing on a paused map may wake; the rest of it waits for the map.
            if (HoldWork && !rec.Urgent || OnPausedMap(rec))
                continue;

            if (!WakeSlices(rec, rec.Urgent ? Math.Max(UrgentCeilingMs, _budget) : _budget))
                return;

            FinishWaking(rec);
        }

        _work.Clear();
        foreach (var rec in _inFlight)
        {
            if (rec.State == WGGridStasisState.Pausing)
                _work.Add(rec);
        }

        foreach (var rec in _work)
        {
            if (OverBudget() || HoldWork)
                return;

            _tickWork += $" pause {rec.Grid};";

            // Deleted since it was last looked at.
            if (TerminatingOrDeleted(rec.Grid))
            {
                Drop(rec.Grid);
                continue;
            }

            if (!rec.Gathered)
            {
                Gather(rec);
                rec.Gathered = true;
            }

            while (rec.Cursor < rec.Tops.Count)
            {
                if (OverBudget())
                    return;

                var end = Math.Min(rec.Tops.Count, rec.Cursor + Slice);
                for (; rec.Cursor < end; rec.Cursor++)
                {
                    PauseTree(rec, rec.Tops[rec.Cursor]);
                }
            }

            rec.State = WGGridStasisState.Paused;
            rec.Tops.Clear();
            rec.Cursor = 0;
            rec.NextSweep = _timing.CurTime + TimeSpan.FromSeconds(_sweep);
            _inFlight.Remove(rec);
        }

        if (!sweep)
            return;

        // Whatever has turned up on a grid in stasis since, such as a thrown item or a wandering mob, is paused with it.
        foreach (var rec in _grids.Values)
        {
            if (rec.State != WGGridStasisState.Paused || _timing.CurTime < rec.NextSweep)
                continue;

            if (OverBudget())
                return;

            rec.NextSweep = _timing.CurTime + TimeSpan.FromSeconds(_sweep);
            _tickWork += $" sweep {rec.Grid};";
            Sweep(rec);
        }
    }

    private bool OverBudget()
    {
        return _watch.Elapsed.TotalMilliseconds >= _budget;
    }

    /// <summary>Lists a grid's own children to pause, things first and mobs last, leaving walls, cables and other grids.</summary>
    private void Gather(WGStasisGrid rec)
    {
        rec.Tops.Clear();
        _mobs.Clear();
        var children = Transform(rec.Grid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (!_xformQuery.TryComp(child, out var xform) || _gridQuery.HasComp(child) || _stash.IsInert(child, xform)
                || ExemptionOf(child) != Exemption.None)
                continue;

            (_mobQuery.HasComp(child) ? _mobs : rec.Tops).Add(child);
        }

        rec.Tops.AddRange(_mobs);
    }

    /// <summary>Pauses the children of a grid in stasis that aren't paused yet.</summary>
    private void Sweep(WGStasisGrid rec)
    {
        var children = Transform(rec.Grid).ChildEnumerator;
        _mobs.Clear();
        while (children.MoveNext(out var child))
        {
            if (_metaQuery.TryComp(child, out var meta) && !meta.EntityPaused
                && _xformQuery.TryComp(child, out var xform) && !_gridQuery.HasComp(child) && !_stash.IsInert(child, xform)
                && ExemptionOf(child) == Exemption.None)
                _mobs.Add(child);
        }

        foreach (var child in _mobs)
        {
            PauseTree(rec, child);
        }

        _mobs.Clear();
    }

    /// <summary>Pauses an entity and all it holds, unless a player, a mind or a vehicle with a cabin in it keeps the whole of it awake.</summary>
    private void PauseTree(WGStasisGrid rec, EntityUid root)
    {
        // Gathered a tick or more ago: it may have gone or left the grid since.
        if (!_xformQuery.TryComp(root, out var rootXform) || rootXform.ParentUid != rec.Grid || TerminatingOrDeleted(root))
            return;

        _tree.Clear();
        _skipped.Clear();
        _tree.Add(root);
        for (var i = 0; i < _tree.Count; i++)
        {
            var uid = _tree[i];
            if (_stash.Blocks(uid))
                return;

            var exempt = ExemptionOf(uid);
            if (exempt != Exemption.None)
                _skipped.Add(uid);

            if (exempt == Exemption.Tree)
                continue;

            var children = Transform(uid).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                _tree.Add(child);
            }
        }

        foreach (var uid in _tree)
        {
            if (_skipped.Contains(uid) || uid != root && _stash.IsInert(uid, Transform(uid)) || !_stash.PauseEntity(uid))
                continue;

            rec.Paused.Add(uid);
            rec.PausedAt.Add(_timing.CurTime);
        }
    }

    /// <summary>Publishes the counts of grids and paused entities, and the worst tick since the last sample.</summary>
    private void SampleGauges()
    {
        Array.Clear(_stateCounts);
        var paused = 0;
        foreach (var rec in _grids.Values)
        {
            var index = rec.Policy == WGStasisPolicy.Never ? 4 : (int) rec.State;
            _stateCounts[index]++;
            paused += rec.Paused.Count;
        }

        GridsGauge.WithLabels("awake").Set(_stateCounts[(int) WGGridStasisState.Awake]);
        GridsGauge.WithLabels("pausing").Set(_stateCounts[(int) WGGridStasisState.Pausing]);
        GridsGauge.WithLabels("paused").Set(_stateCounts[(int) WGGridStasisState.Paused]);
        GridsGauge.WithLabels("waking").Set(_stateCounts[(int) WGGridStasisState.Waking]);
        GridsGauge.WithLabels("excluded").Set(_stateCounts[4]);
        EntitiesGauge.Set(paused);
        var cycles = 0;
        foreach (var rec in _grids.Values)
        {
            cycles = Math.Max(cycles, rec.Cycles);
        }

        MaxCyclesGauge.Set(cycles);
        WorstTickGauge.Set(_sampleWorst);
        _sampleWorst = 0;
    }
}
