using System.Diagnostics;
using System.Threading.Tasks;
using Content.Shared._WG.CCVar;
using Content.Shared.GameTicking;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Utility;

namespace Content.Server._WG.Performance;

/// <summary>
/// Loads grid files over several ticks. The file is read and parsed on a worker, then the grid is built, started and
/// map-initialised on a paused map of its own, all loads together within
/// <see cref="PerformanceCVars.GridLoadBudgetMs"/> a tick. Whoever asked for it polls the load and, once it is done,
/// puts the grid where it belongs with <see cref="Place"/>.
/// </summary>
public sealed partial class WGGridLoadSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private MapLoaderSystem _loader = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private readonly List<WGGridLoad> _loads = new();

    /// <summary>
    /// Grids given up while they were being built. Half of one can't be deleted cleanly, since what has started refers
    /// to what hasn't, so each is built to the end first.
    /// </summary>
    private readonly List<StagedGridLoad> _leftovers = new();
    private float _budgetMs;

    /// <summary>Loads not finished yet and those given up but not gone yet, for tests.</summary>
    public int Pending => _loads.Count + _leftovers.Count;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, PerformanceCVars.GridLoadBudgetMs, value => _budgetMs = value, true);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
    }

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        foreach (var load in _loads.ToArray())
        {
            Abort(load);
        }

        // Everything goes in this tick.
        while (_leftovers.Count > 0)
        {
            StepLeftover(TimeSpan.MaxValue);
        }
    }

    /// <summary>
    /// Starts loading a grid file. <paramref name="components"/> are added to the grid before it is map-initialised. An
    /// urgent load, one a player waits for, goes ahead of the others. <paramref name="wholeMap"/> is for a file that
    /// holds a map with one grid on it, of which only the grid is loaded.
    /// </summary>
    public WGGridLoad Begin(ResPath path, ComponentRegistry? components = null, bool urgent = false, bool wholeMap = false)
    {
        return Begin(path.ToString(), WGGridFileReader.ReadAsync(_resources, path, wholeMap), components, urgent);
    }

    /// <summary>
    /// Starts loading a grid from data already being read. With <paramref name="mapInit"/> off the grid is built and
    /// started but not map-initialised, and can only be placed on a map that isn't initialised either.
    /// </summary>
    public WGGridLoad Begin(string source, Task<MappingDataNode?> reading, ComponentRegistry? components = null,
        bool urgent = false, bool mapInit = true)
    {
        var load = new WGGridLoad(source, reading, components, urgent, mapInit);
        _loads.Add(load);
        return load;
    }

    /// <summary>
    /// Does the rest of a load now, whatever it takes, for a caller that can't wait any longer. False if its file is
    /// still being read, or if there is no grid in the end.
    /// </summary>
    public bool Finish(WGGridLoad load)
    {
        if (load.State == WGGridLoadState.Reading && !load.Reading.IsCompleted)
            return false;

        while (!load.Finished)
        {
            Step(load, Stopwatch.GetTimestamp(), TimeSpan.MaxValue);
        }

        _loads.Remove(load);
        return load.State == WGGridLoadState.Done;
    }

    /// <summary>
    /// Moves a finished load's grid to where it belongs, unpausing it if the map there runs, and deletes the map it was
    /// built on. False if the load has no grid to move, or one that isn't map-initialised and the map there is.
    /// </summary>
    public bool Place(WGGridLoad load, EntityCoordinates coordinates, Angle? rotation = null)
    {
        if (load.State != WGGridLoadState.Done || load.Grid is not { } grid || TerminatingOrDeleted(grid)
            || !coordinates.IsValid(EntityManager))
        {
            return false;
        }

        if (!load.MapInit)
        {
            if (_map.IsInitialized(_transform.GetMap(coordinates)))
                return false;

            RestartPause(grid);
        }

        _transform.SetCoordinates(grid, Transform(grid), coordinates, rotation: rotation);
        RemoveMap(load);
        return true;
    }

    /// <summary>
    /// Counts a grid and everything on it as paused from now. The times map init sets are moved on by the whole pause
    /// once the map runs, which for a grid that waited minutes would hold back every timer aboard by as long.
    /// </summary>
    private void RestartPause(EntityUid grid)
    {
        var pending = new Stack<EntityUid>();
        pending.Push(grid);
        while (pending.TryPop(out var uid))
        {
            var children = Transform(uid).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                pending.Push(child);
            }

            var meta = MetaData(uid);
            _meta.SetEntityPaused(uid, false, meta);
            _meta.SetEntityPaused(uid, true, meta);
        }
    }

    /// <summary>
    /// Gives up a load and deletes whatever it made, which for a grid still being built comes some ticks later. A grid
    /// already placed stays.
    /// </summary>
    public void Abort(WGGridLoad load)
    {
        _loads.Remove(load);
        if (load.State is WGGridLoadState.Reading or WGGridLoadState.Building or WGGridLoadState.Starting)
            load.State = WGGridLoadState.Failed;

        if (load.Staged is { } staged)
        {
            _leftovers.Add(staged);
            load.Map = null;
        }

        load.Uninitialised.Clear();
        RemoveMap(load);
    }

    /// <summary>Builds the first grid given up a little further, and deletes it once it is whole.</summary>
    private void StepLeftover(TimeSpan budget)
    {
        var staged = _leftovers[0];
        if (!_loader.StepLoad(staged, budget))
            return;

        _leftovers.RemoveAt(0);
        if (!TerminatingOrDeleted(staged.Map))
            Del(staged.Map);
    }

    private void RemoveMap(WGGridLoad load)
    {
        if (load.Map is { } map && !TerminatingOrDeleted(map))
            Del(map);

        load.Map = null;
        load.Staged = null;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_loads.Count == 0 && _leftovers.Count == 0)
            return;

        var budget = _budgetMs > 0f ? TimeSpan.FromMilliseconds(_budgetMs) : TimeSpan.MaxValue;
        var start = Stopwatch.GetTimestamp();
        while (Next() is { } load)
        {
            Step(load, start, budget);
            if (load.State is WGGridLoadState.Done or WGGridLoadState.Failed)
                _loads.Remove(load);

            // Without a budget each tick takes one whole load, as a plain load would.
            if (_budgetMs <= 0f || Stopwatch.GetElapsedTime(start) >= budget)
                return;
        }

        if (_leftovers.Count > 0)
            StepLeftover(budget - Stopwatch.GetElapsedTime(start));
    }

    /// <summary>The first load ready to go on, urgent ones before the rest; null while every file is still being read.</summary>
    private WGGridLoad? Next()
    {
        WGGridLoad? first = null;
        foreach (var load in _loads)
        {
            if (load.State == WGGridLoadState.Reading && !load.Reading.IsCompleted)
                continue;

            if (load.Urgent)
                return load;

            first ??= load;
        }

        return first;
    }

    /// <summary>Advances a load until it is over or the tick's budget, counted from <paramref name="tickStart"/>, is spent.</summary>
    private void Step(WGGridLoad load, long tickStart, TimeSpan budget)
    {
        var start = Stopwatch.GetTimestamp();
        load.Ticks++;
        try
        {
            if (load.State == WGGridLoadState.Reading && !Build(load))
                return;

            if (load.State == WGGridLoadState.Building && !StepBuild(load, budget - Stopwatch.GetElapsedTime(tickStart)))
                return;

            if (load.State == WGGridLoadState.Starting)
                StepMapInit(load, tickStart, budget);
        }
        catch (Exception e)
        {
            Log.Error($"Loading {load.Source} failed: {e}");
            Abort(load);
        }
        finally
        {
            var spent = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            load.SpentMs += spent;
            load.WorstMs = Math.Max(load.WorstMs, spent);
        }
    }

    /// <summary>Starts building the grid from its parsed file. False if the file could not be read.</summary>
    private bool Build(WGGridLoad load)
    {
        // Completed by now, so reading it doesn't wait.
        if (!load.Reading.IsCompletedSuccessfully || load.Reading.GetAwaiter().GetResult() is not { } data)
        {
            Log.Error($"Could not read {load.Source}: {load.Reading.Exception?.InnerException}");
            load.State = WGGridLoadState.Failed;
            return false;
        }

        load.Staged = _loader.BeginLoadGrid(data, load.Source);
        load.Map = load.Staged.Map;
        load.State = WGGridLoadState.Building;
        return true;
    }

    /// <summary>Makes and starts the grid's entities. True once they all are and map-initialising them can begin.</summary>
    private bool StepBuild(WGGridLoad load, TimeSpan budget)
    {
        var staged = load.Staged!;
        if (!_loader.StepLoad(staged, budget))
            return false;

        if (staged.Grid is not { } grid)
        {
            // The loader said why and deleted what it made.
            Abort(load);
            return false;
        }

        load.Staged = null;
        load.Entities = staged.Entities;
        load.Grid = grid.Owner;
        if (load.Components is { } components)
            EntityManager.AddComponents(grid.Owner, components);

        if (!load.MapInit)
        {
            load.State = WGGridLoadState.Done;
            return true;
        }

        // The map first: what an entity spawns beside itself as it is initialised is then initialised with it.
        EntityManager.RunMapInit(staged.Map, MetaData(staged.Map));
        load.Uninitialised.Enqueue(grid.Owner);
        load.State = WGGridLoadState.Starting;
        return true;
    }

    /// <summary>
    /// Map-initialises the grid's entities, parents before children, at least one a call. The hull stays paused, as it is
    /// while the engine's own one-call load does this: half of it running with the other half not initialised would tick
    /// for up to a second. Only the entity being initialised is unpaused, and paused again after, so a time it sets is
    /// moved on by the wait since then and not by the whole load.
    /// </summary>
    private void StepMapInit(WGGridLoad load, long tickStart, TimeSpan budget)
    {
        while (load.Uninitialised.TryDequeue(out var uid))
        {
            if (TerminatingOrDeleted(uid))
                continue;

            var children = Transform(uid).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                load.Uninitialised.Enqueue(child);
            }

            var meta = MetaData(uid);
            if (meta.EntityLifeStage < EntityLifeStage.MapInitialized)
            {
                try
                {
                    _meta.SetEntityPaused(uid, false, meta);
                    EntityManager.RunMapInit(uid, meta);
                }
                catch (Exception e)
                {
                    Log.Error($"Map-initialising {ToPrettyString(uid)} of {load.Source} failed: {e}");
                }

                if (!TerminatingOrDeleted(uid))
                    _meta.SetEntityPaused(uid, true, meta);
            }

            if (Stopwatch.GetElapsedTime(tickStart) >= budget)
                return;
        }

        load.State = load.Grid is { } grid && !TerminatingOrDeleted(grid) ? WGGridLoadState.Done : WGGridLoadState.Failed;
        if (load.State == WGGridLoadState.Failed)
            Abort(load);
    }
}

/// <summary>How far a grid load has got.</summary>
public enum WGGridLoadState : byte
{
    /// <summary>Its file is being read and parsed on a worker.</summary>
    Reading,

    /// <summary>Its entities are being made and started.</summary>
    Building,

    /// <summary>Its entities are being map-initialised.</summary>
    Starting,

    /// <summary>The grid is whole and waits on a paused map to be placed.</summary>
    Done,

    /// <summary>There is no grid; whatever was made is deleted.</summary>
    Failed,
}

/// <summary>A grid file being loaded by <see cref="WGGridLoadSystem"/>.</summary>
public sealed class WGGridLoad
{
    public readonly string Source;
    public readonly bool Urgent;

    /// <summary>Whether the grid is map-initialised before it is done.</summary>
    public readonly bool MapInit;

    public WGGridLoadState State { get; internal set; }

    /// <summary>Whether the load is over, with a grid or without.</summary>
    public bool Finished => State is WGGridLoadState.Done or WGGridLoadState.Failed;

    /// <summary>The grid; only to be touched once <see cref="State"/> is <see cref="WGGridLoadState.Done"/>.</summary>
    public EntityUid? Grid { get; internal set; }

    /// <summary>For log lines: the file's entities, the ticks and main-thread time the load took, and its longest tick.</summary>
    public int Entities { get; internal set; }
    public int Ticks { get; internal set; }
    public double SpentMs { get; internal set; }
    public double WorstMs { get; internal set; }

    internal readonly Task<MappingDataNode?> Reading;
    internal readonly ComponentRegistry? Components;
    internal readonly Queue<EntityUid> Uninitialised = new();
    internal StagedGridLoad? Staged;
    internal EntityUid? Map;

    internal WGGridLoad(string source, Task<MappingDataNode?> reading, ComponentRegistry? components, bool urgent, bool mapInit)
    {
        MapInit = mapInit;
        Source = source;
        Reading = reading;
        Components = components;
        Urgent = urgent;
    }
}
