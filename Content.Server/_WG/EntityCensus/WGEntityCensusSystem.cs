using System.Linq;
using Content.Server._WG.AsteroidMining;
using Content.Server._WG.ColdStorage;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.NpcCrew.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared.GameTicking;
using Content.Shared.Station.Components;
using Prometheus;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server._WG.EntityCensus;

/// <summary>Server cvars for <see cref="WGEntityCensusSystem"/>.</summary>
[CVarDefs]
public sealed class WGEntityCensusCVars
{
    /// <summary>Seconds between censuses; 0 takes none.</summary>
    public static readonly CVarDef<float> Interval =
        CVarDef.Create("wg.census.interval", 300f, CVar.SERVERONLY);

    /// <summary>Milliseconds a tick may spend counting.</summary>
    public static readonly CVarDef<float> BudgetMs =
        CVarDef.Create("wg.census.budget_ms", 0.5f, CVar.SERVERONLY);

    /// <summary>Seconds between censuses while someone is looking at them. Each walks every entity there is.</summary>
    public static readonly CVarDef<float> WatchInterval =
        CVarDef.Create("wg.census.watch_interval", 120f, CVar.SERVERONLY);

    /// <summary>Metres from a player within which a grid is not idle.</summary>
    public static readonly CVarDef<float> IdleRange =
        CVarDef.Create("wg.census.idle_range", 128f, CVar.SERVERONLY);
}

/// <summary>What an entity stands on or in, for the census.</summary>
public enum WGCensusKind : byte
{
    Nullspace,
    Space,

    /// <summary>A world's own ground and all that stands on it: terrain, sites, roads. Not a grid standing on it.</summary>
    Planet,
    Station,
    PlayerShip,
    NpcShip,
    Asteroid,
    OtherGrid,

    /// <summary>A deeded ship standing on a planet's ground.</summary>
    PlayerShipOnPlanet,

    /// <summary>An encounter's or a crewed NPC ship standing on a planet's ground.</summary>
    NpcShipOnPlanet,

    /// <summary>Any other grid standing on a planet's ground: a camp, a wreck, debris.</summary>
    OtherGridOnPlanet,
    Count,
}

/// <summary>One count of every entity: by where it is, by prototype and by grid.</summary>
public sealed class WGCensus
{
    public TimeSpan Taken;
    public int Total;
    public int Contained;
    public readonly int[] Kinds = new int[(int) WGCensusKind.Count];
    public readonly int[] Paused = new int[(int) WGCensusKind.Count];

    /// <summary>Entities by prototype, taken from <see cref="WGPrototypeFlow.Counts"/> when the count finished.</summary>
    public readonly Dictionary<string, int> Prototypes = new();

    /// <summary>Deleted per prototype between the census before and this one.</summary>
    public Dictionary<string, int> Deleted = new();

    /// <summary>Spawned per prototype between the census before (or the round start) and this one.</summary>
    public readonly Dictionary<string, int> Spawned = new();

    /// <summary>Seconds the spawn and delete counts cover.</summary>
    public double Span;

    /// <summary>Grids in stasis, and the entities that sit on them.</summary>
    public int StasisGrids;
    public int StasisEntities;

    public readonly Dictionary<EntityUid, int> GridCounts = new();
    public readonly Dictionary<EntityUid, WGCensusKind> GridKinds = new();

    /// <summary>Entities on grids in space left alone, by <see cref="WGIdleGridSystem.Minutes"/> and kind.</summary>
    public readonly int[,] Idle = new int[WGIdleGridSystem.Minutes.Length, (int) WGCensusKind.Count];

    public readonly List<(string Name, WGCensusKind Kind, int Count)> Grids = new();

    public readonly Dictionary<MapId, int> MapCounts = new();
    public readonly Dictionary<MapId, int> MapPaused = new();
    public readonly List<(string Name, int Count, int Paused)> Maps = new();
}

/// <summary>
/// Counts every entity a few at a time by where it is (station, player ship, NPC ship, asteroid, planet, loose in
/// space). What there is of each prototype is kept as it changes, in <see cref="Flow"/>, and each count takes it from
/// there, with how many of each came and went since the last count. The answer goes to gauges, the log and
/// <c>wg_entcensus</c>.
/// </summary>
public sealed partial class WGEntityCensusSystem : EntitySystem
{
    /// <summary>Prototypes and grids kept in gauges and the log.</summary>
    private const int Top = 40;

    /// <summary>Maps named in the log, and how often.</summary>
    private const int LoggedMaps = 8;
    private static readonly TimeSpan MapLogEvery = TimeSpan.FromHours(1);

    private const string NoPrototype = "(none)";

    /// <summary>Components nearly every entity has, which say nothing about what a prototype-less one is.</summary>
    private static readonly HashSet<string> Plumbing = new()
    {
        "MetaData", "Transform", "Physics", "Fixtures", "Broadphase", "ContainerContainer", "Visibility",
    };

    /// <summary>Components that say what a prototype-less entity is by themselves, most telling first.</summary>
    private static readonly string[] Telling = { "MapGrid", "Map", "Mind", "StationData", "GameRule" };

    /// <summary>What each live entity without a prototype is counted under.</summary>
    private readonly Dictionary<EntityUid, string> _unnamed = new();
    private readonly List<string> _names = new();

    /// <summary>Entities made but not yet counted as made.</summary>
    private readonly HashSet<EntityUid> _uncounted = new();
    private readonly List<EntityUid> _counted = new();

    /// <summary>Live prototype-less entities not yet counted as made.</summary>
    private readonly HashSet<EntityUid> _pending = new();

    /// <summary>How many of those are named a tick, so that thousands don't wait for the tick a count begins in.</summary>
    private const int NamedATick = 20;

    private static readonly Gauge KindGauge = Metrics.CreateGauge(
        "wg_entities",
        "Entities by where they are and whether they are paused",
        new GaugeConfiguration { LabelNames = ["kind", "state"] });

    private static readonly Gauge PrototypeGauge = Metrics.CreateGauge(
        "wg_entities_prototype",
        "Entities of the most numerous prototypes",
        new GaugeConfiguration { LabelNames = ["prototype"] });

    private static readonly Gauge SpawnGauge = Metrics.CreateGauge(
        "wg_entities_spawned_per_minute",
        "Spawns a minute of the prototypes spawned most since the census before",
        new GaugeConfiguration { LabelNames = ["prototype"] });

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private WGIdleGridSystem _idle = default!;
    [Dependency] private WGGridStasisSystem _stasis = default!;
    [Dependency] private SharedMapSystem _maps = default!;

    private EntityQuery<MetaDataComponent> _metaQuery;
    private EntityQuery<TransformComponent> _xformQuery;

    private readonly System.Diagnostics.Stopwatch _watch = new();

    /// <summary>What the count in progress has of one grid.</summary>
    private sealed class GridTally
    {
        public WGCensusKind Kind;
        public int Count;
        public bool Asleep;
        public bool Slept;
    }

    private readonly Dictionary<EntityUid, GridTally> _grids = new();

    /// <summary>The grid and map of the entity counted before. What was spawned together is mostly walked together.</summary>
    private EntityUid _lastGrid;
    private GridTally? _lastTally;
    private MapId _lastMap;
    private int _onLastMap;
    private int _pausedOnLastMap;
    private TimeSpan _nextMapLog;
    private readonly HashSet<string> _prototypeLabels = new();
    private readonly HashSet<string> _spawnLabels = new();
    private Dictionary<string, int> _deleted = new();
    private Dictionary<string, int> _spawned = new();
    private TimeSpan _countedSince;
    /// <summary>The entities the count in progress walks; kept between counts so 800,000 of them aren't reallocated.</summary>
    private readonly List<EntityUid> _snapshot = new();
    private WGCensus? _building;
    private int _cursor;
    private TimeSpan _next;
    private float _interval;
    private float _watchInterval;
    private float _budget;
    private TimeSpan _watchedUntil;
    private TimeSpan _nextMark;

    /// <summary>Whether the count in progress is one of the regular ones, which are logged.</summary>
    private bool _regular;

    /// <summary>The last finished census.</summary>
    public WGCensus? Last { get; private set; }

    /// <summary>Live entities by prototype, up to date every tick, and what came and went in the last minute.</summary>
    public WGPrototypeFlow Flow { get; } = new();

    public override void Initialize()
    {
        base.Initialize();

        _metaQuery = GetEntityQuery<MetaDataComponent>();
        _xformQuery = GetEntityQuery<TransformComponent>();

        Subs.CVar(_cfg, WGEntityCensusCVars.Interval, value => _interval = value, true);
        Subs.CVar(_cfg, WGEntityCensusCVars.WatchInterval, value => _watchInterval = value, true);
        Subs.CVar(_cfg, WGEntityCensusCVars.BudgetMs, value => _budget = value, true);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        EntityManager.EntityDeleted += OnEntityDeleted;
        EntityManager.EntityInitialized += OnEntityAdded;
        EntityManager.EntityAdded += OnEntityAllocated;
        EntityManager.AfterEntityFlush += OnFlushed;
        _countedSince = _timing.CurTime;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        EntityManager.EntityDeleted -= OnEntityDeleted;
        EntityManager.EntityInitialized -= OnEntityAdded;
        EntityManager.EntityAdded -= OnEntityAllocated;
        EntityManager.AfterEntityFlush -= OnFlushed;
    }

    /// <summary>Keeps counting often for the next half minute, as someone is looking.</summary>
    public void Watch()
    {
        _watchedUntil = _timing.CurTime + TimeSpan.FromSeconds(30);
    }

    /// <summary>Every entity is gone, the ones deleted after the round restart was announced included.</summary>
    private void OnFlushed()
    {
        _unnamed.Clear();
        _pending.Clear();
        _uncounted.Clear();
        Flow.Clear();
    }

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        _building = null;
        _snapshot.Clear();
        _grids.Clear();
        _deleted.Clear();
        _spawned.Clear();
        _unnamed.Clear();
        _pending.Clear();
        _uncounted.Clear();
        _countedSince = _timing.CurTime;
        _nextMapLog = TimeSpan.Zero;
        Last = null;
    }

    /// <summary>
    /// Notes every entity as it is made. Most go on to raise <see cref="OnEntityAdded"/> when they are initialised;
    /// a grid is initialised by hand and never does, and is counted from here when the count finishes.
    /// </summary>
    private void OnEntityAllocated(Entity<MetaDataComponent> ent)
    {
        _uncounted.Add(ent.Owner);
    }

    private void OnEntityAdded(Entity<MetaDataComponent> ent)
    {
        _uncounted.Remove(ent.Owner);
        if (ent.Comp.EntityPrototype is { } prototype)
        {
            CountMade(prototype.ID);
            return;
        }

        // One made without a prototype gets what makes it what it is after this: a grid is not yet a grid. It is
        // named for now by what it has, in case it is deleted first, and again when it is counted.
        NameOf(ent.Owner, ent.Comp);
        _pending.Add(ent.Owner);
    }

    private void CountMade(string id)
    {
        _spawned[id] = _spawned.GetValueOrDefault(id) + 1;
        Flow.Made(id);
    }

    /// <summary>
    /// Names up to this many of the prototype-less entities not named yet by what they turned out to be, and counts
    /// them as made.
    /// </summary>
    private void ResolvePending(int most = int.MaxValue)
    {
        _counted.Clear();
        foreach (var uid in _pending)
        {
            if (_counted.Count >= most)
                break;

            _counted.Add(uid);
            var id = NoPrototype;
            if (_metaQuery.TryComp(uid, out var meta))
            {
                _unnamed.Remove(uid);
                id = NameOf(uid, meta);
            }

            CountMade(id);
        }

        foreach (var uid in _counted)
        {
            _pending.Remove(uid);
        }

        // An emptied set is still walked through every slot it ever filled, and a round starts with tens of thousands.
        if (_pending.Count == 0)
            _pending.TrimExcess();
    }

    /// <summary>Counts the prototype-less entities made since the last count under what they turned out to be.</summary>
    private void NamePending()
    {
        // What was made without raising its initialisation, such as a grid, is counted now that it is whole.
        _counted.Clear();
        foreach (var uid in _uncounted)
        {
            if (!_metaQuery.TryComp(uid, out var made) || made.EntityLifeStage < EntityLifeStage.Initialized)
                continue;

            _counted.Add(uid);
            CountMade(NameOf(uid, made));
        }

        foreach (var uid in _counted)
        {
            _uncounted.Remove(uid);
        }

        ResolvePending();
    }

    private void OnEntityDeleted(Entity<MetaDataComponent> ent)
    {
        // Its components are gone by now, so one with no prototype is named by what it was when it was made.
        var id = ent.Comp.EntityPrototype?.ID
                 ?? (_unnamed.Remove(ent.Owner, out var known) ? known : NoPrototype);
        _deleted[id] = _deleted.GetValueOrDefault(id) + 1;

        // Made and deleted without ever being counted as made: it counts both ways, under the same name.
        if (_uncounted.Remove(ent.Owner) | _pending.Remove(ent.Owner))
            CountMade(id);

        Flow.Gone(id);
    }

    /// <summary>
    /// What to count an entity under: its prototype, or for one made without a prototype the components that say
    /// what it is, such as "(none: MapGrid)" for a grid or "(none: Mind)" for a mind.
    /// </summary>
    private string NameOf(EntityUid uid, MetaDataComponent meta)
    {
        if (meta.EntityPrototype is { } prototype)
            return prototype.ID;

        if (_unnamed.TryGetValue(uid, out var known))
            return known;

        _names.Clear();
        foreach (var component in AllComps(uid))
        {
            var name = _factory.GetComponentName(component.GetType());
            if (!Plumbing.Contains(name))
                _names.Add(name);
        }

        // A component that says outright what the entity is names it alone; a grid also carries a dozen trees and
        // containers that come and go.
        string? telling = null;
        foreach (var name in Telling)
        {
            if (_names.Contains(name))
            {
                telling = name;
                break;
            }
        }

        _names.Sort(StringComparer.Ordinal);
        var described = telling != null
            ? $"(none: {telling})"
            : _names.Count switch
            {
                0 => NoPrototype,
                1 => $"(none: {_names[0]})",
                _ => $"(none: {_names[0]}+{_names[1]})",
            };

        _unnamed[uid] = described;
        return described;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_timing.CurTime >= _nextMark)
        {
            _nextMark = _timing.CurTime + TimeSpan.FromMinutes(1);
            Flow.Mark();
        }

        ResolvePending(NamedATick);
        if (_building == null)
        {
            if (_interval <= 0f)
                return;

            var regular = _timing.CurTime >= _next;
            if (!regular && !DueForWatcher())
                return;

            Begin(regular);
        }

        // A grid may have gone to sleep, or away, since the last tick.
        _lastTally = null;
        _watch.Restart();
        while (_cursor < _snapshot.Count)
        {
            var end = Math.Min(_snapshot.Count, _cursor + 256);
            for (; _cursor < end; _cursor++)
            {
                Count(_building!, _snapshot[_cursor]);
            }

            if (_watch.Elapsed.TotalMilliseconds >= _budget)
                return;
        }

        Finish();
    }

    private bool DueForWatcher()
    {
        return _timing.CurTime < _watchedUntil
               && Last is { } last
               && _timing.CurTime >= last.Taken + TimeSpan.FromSeconds(_watchInterval);
    }

    /// <summary>Counts everything this tick, however long it takes.</summary>
    public WGCensus TakeNow()
    {
        Begin(true);
        foreach (var uid in _snapshot)
        {
            Count(_building!, uid);
        }

        return Finish();
    }

    private void Begin(bool regular)
    {
        _regular = regular;
        ResolvePending();
        _snapshot.Clear();
        _snapshot.AddRange(EntityManager.GetEntities());
        _cursor = 0;
        _grids.Clear();
        _lastTally = null;
        _onLastMap = 0;
        _pausedOnLastMap = 0;
        _building = new WGCensus { Taken = _timing.CurTime };
    }

    private void Count(WGCensus census, EntityUid uid)
    {
        if (!_metaQuery.TryComp(uid, out var meta)
            || meta.EntityLifeStage >= EntityLifeStage.Terminating
            || !_xformQuery.TryComp(uid, out var xform))
            return;

        WGCensusKind kind;
        if (xform.GridUid is { } grid)
        {
            var tally = _lastTally;
            if (tally == null || _lastGrid != grid)
            {
                tally = TallyOf(census, grid);
                _lastTally = tally;
                _lastGrid = grid;
            }

            tally.Count++;
            kind = tally.Kind;
            if (tally.Asleep && grid != uid)
                census.StasisEntities++;
        }
        else
        {
            kind = xform.MapID == MapId.Nullspace ? WGCensusKind.Nullspace : WGCensusKind.Space;
        }

        if (xform.MapID != _lastMap)
        {
            CloseMap(census);
            _lastMap = xform.MapID;
        }

        _onLastMap++;
        census.Total++;
        census.Kinds[(int) kind]++;
        if (meta.EntityPaused)
        {
            census.Paused[(int) kind]++;
            _pausedOnLastMap++;
        }

        if ((meta.Flags & MetaDataFlags.InContainer) != 0)
            census.Contained++;
    }

    /// <summary>Files the entities counted in a row on one map.</summary>
    private void CloseMap(WGCensus census)
    {
        if (_onLastMap > 0)
            census.MapCounts[_lastMap] = census.MapCounts.GetValueOrDefault(_lastMap) + _onLastMap;

        if (_pausedOnLastMap > 0)
            census.MapPaused[_lastMap] = census.MapPaused.GetValueOrDefault(_lastMap) + _pausedOnLastMap;

        _onLastMap = 0;
        _pausedOnLastMap = 0;
    }

    /// <summary>A grid's tally, with whether it is in stasis now, as a count spans ticks; each sleeping grid is counted once.</summary>
    private GridTally TallyOf(WGCensus census, EntityUid grid)
    {
        if (!_grids.TryGetValue(grid, out var tally))
            _grids[grid] = tally = new GridTally { Kind = KindOf(grid) };

        tally.Asleep = _stasis.IsInStasis(grid);
        if (tally.Asleep && !tally.Slept)
        {
            tally.Slept = true;
            census.StasisGrids++;
        }

        return tally;
    }

    private WGCensusKind KindOf(EntityUid grid)
    {
        if (HasComp<MapComponent>(grid))
            return WGCensusKind.Planet;

        // A grid parented to another stands on a planet's ground.
        if (HasComp<MapGridComponent>(Transform(grid).ParentUid))
        {
            return KindInSpace(grid) switch
            {
                WGCensusKind.PlayerShip => WGCensusKind.PlayerShipOnPlanet,
                WGCensusKind.NpcShip => WGCensusKind.NpcShipOnPlanet,
                _ => WGCensusKind.OtherGridOnPlanet,
            };
        }

        return KindInSpace(grid);
    }

    /// <summary>What a grid is, wherever it is.</summary>
    private WGCensusKind KindInSpace(EntityUid grid)
    {
        // A bought ship is its own station for late joins, so its deed is asked before its station membership.
        if (HasComp<WGEncounterGridComponent>(grid) || HasComp<WGCrewShipProfileComponent>(grid))
            return WGCensusKind.NpcShip;
        if (HasComp<ShuttleDeedComponent>(grid))
            return WGCensusKind.PlayerShip;
        if (HasComp<StationMemberComponent>(grid))
            return WGCensusKind.Station;

        return HasComp<WGAsteroidGridComponent>(grid) ? WGCensusKind.Asteroid : WGCensusKind.OtherGrid;
    }

    private WGCensus Finish()
    {
        var census = _building!;
        _building = null;
        NamePending();
        _snapshot.Clear();
        if (_regular)
            _next = _timing.CurTime + TimeSpan.FromSeconds(_interval);

        CloseMap(census);
        foreach (var (grid, tally) in _grids)
        {
            census.GridCounts[grid] = tally.Count;
            census.GridKinds[grid] = tally.Kind;
        }

        _grids.Clear();
        _lastTally = null;

        // Every prototype is counted as its entities come and go, so the walk needn't look at them.
        foreach (var (id, count) in Flow.Counts)
        {
            if (count > 0)
                census.Prototypes[id] = count;
        }

        foreach (var (map, count) in census.MapCounts.OrderByDescending(pair => pair.Value).Take(Top / 2))
        {
            var name = _maps.TryGetMap(map, out var uid) && _metaQuery.TryComp(uid, out var mapMeta)
                ? mapMeta.EntityName
                : string.Empty;
            census.Maps.Add(($"{map} {name}".Trim(), count, census.MapPaused.GetValueOrDefault(map)));
        }

        foreach (var (grid, count) in census.GridCounts.OrderByDescending(pair => pair.Value).Take(Top))
        {
            if (_metaQuery.TryComp(grid, out var meta))
                census.Grids.Add((meta.EntityName, census.GridKinds.GetValueOrDefault(grid), count));
        }

        // Spawns and deletions are counted as they happen, over the same span, so a prototype whose entities came
        // and went between two counts still shows, and the walk's own timing doesn't skew them.
        census.Deleted = _deleted;
        _deleted = new Dictionary<string, int>();
        foreach (var (id, count) in _spawned)
        {
            census.Spawned[id] = count;
        }

        _spawned.Clear();
        census.Span = (_timing.CurTime - _countedSince).TotalSeconds;
        _countedSince = _timing.CurTime;

        Last = census;
        Publish(census, _regular);
        _idle.Report(census, _regular);
        return census;
    }

    private void Publish(WGCensus census, bool log)
    {
        for (var i = 0; i < (int) WGCensusKind.Count; i++)
        {
            var name = ((WGCensusKind) i).ToString();
            KindGauge.WithLabels(name, "paused").Set(census.Paused[i]);
            KindGauge.WithLabels(name, "active").Set(census.Kinds[i] - census.Paused[i]);
        }

        SetTop(PrototypeGauge, _prototypeLabels, census.Prototypes, 1.0);
        SetTop(SpawnGauge, _spawnLabels, census.Spawned, census.Span > 0 ? 60.0 / census.Span : 0.0);

        if (!log)
            return;

        var kinds = string.Join(", ", Enumerable.Range(0, (int) WGCensusKind.Count)
            .Select(i => $"{(WGCensusKind) i} {census.Kinds[i]} ({census.Paused[i]} paused)"));
        Log.Info($"Entity census: {census.Total} entities, {census.Contained} in containers. {kinds}. Stasis: {census.StasisGrids} grids, {census.StasisEntities} entities.");
        if (census.Spawned.Count > 0)
        {
            var spawned = string.Join(", ", census.Spawned.OrderByDescending(pair => pair.Value).Take(15)
                .Select(pair => $"{pair.Key} +{pair.Value} -{census.Deleted.GetValueOrDefault(pair.Key)}"));
            Log.Info($"Entity census, spawned and deleted over {census.Span:F0} s: {spawned}.");
        }

        if (_timing.CurTime < _nextMapLog)
            return;

        _nextMapLog = _timing.CurTime + MapLogEvery;
        var maps = string.Join("; ", census.Maps.Take(LoggedMaps)
            .Select(map => $"{map.Name} {map.Count} ({map.Paused} paused)"));
        Log.Info($"Entity census, largest maps: {maps}.");
    }

    /// <summary>Sets a gauge for the largest values and drops the labels that fell out of the top.</summary>
    private static void SetTop(Gauge gauge, HashSet<string> labels, Dictionary<string, int> values, double scale)
    {
        var top = values.OrderByDescending(pair => pair.Value).Take(Top).ToList();
        foreach (var label in labels)
        {
            if (top.All(pair => pair.Key != label))
                gauge.RemoveLabelled(label);
        }

        labels.Clear();
        foreach (var (id, count) in top)
        {
            gauge.WithLabels(id).Set(count * scale);
            labels.Add(id);
        }
    }
}
