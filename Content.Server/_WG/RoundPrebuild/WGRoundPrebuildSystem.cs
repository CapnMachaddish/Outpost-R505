using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Server._NF.GameRule;
using Content.Server._NF.GameRule.Components;
using Content.Server._WG.Performance;
using Content.Server._WG.PlanetPois;
using Content.Server._WG.Planets;
using Content.Server._WG.PoiArrivals;
using Content.Server.GameTicking;
using Content.Server.Maps;
using Content.Shared._NF.CCVar;
using Content.Shared._WG.CCVar;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.Procedural;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RoundPrebuild;

/// <summary>
/// Builds the grids of the coming round's stations while the lobby is open, a little a tick, each on a paused map that
/// isn't initialised. The round start places them where it would have loaded them and does everything else as before: it
/// makes them stations, then initialises the sector with them in it. What isn't ready by then is loaded from its file.
/// The room atlases dungeons are made from, which the round start loads too, come last.
/// </summary>
public sealed partial class WGRoundPrebuildSystem : EntitySystem
{
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameMapManager _gameMaps = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private MapLoaderSystem _loader = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private WGGridDeleteSystem _deletes = default!;
    [Dependency] private WGGridLoadSystem _loads = default!;
    [Dependency] private WGPlanetPoiSystem _planetPois = default!;
    [Dependency] private WGPlanetRoundHoldSystem _hold = default!;
    [Dependency] private WGPoiArrivalSystem _arrivals = default!;

    /// <summary>Time between looks for something more to build, as when the preset changes.</summary>
    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(1);

    private readonly List<Built> _built = new();

    /// <summary>The game map being read, and every one read in this lobby.</summary>
    private (ResPath Path, Task<(MappingDataNode Map, MappingDataNode Grid)?> Files)? _gameMap;
    private readonly HashSet<ResPath> _gameMapsRead = new();

    /// <summary>The room atlas being loaded, and every one asked for in this lobby.</summary>
    private Task? _atlas;
    private readonly HashSet<ResPath> _atlases = new();

    private Plan? _plan;
    private TimeSpan _nextLook;
    private bool _inLobby;

    /// <summary>A grid built ahead, by the file it comes from.</summary>
    private sealed class Built(ResPath path, WGGridLoad load)
    {
        public readonly ResPath Path = path;
        public readonly WGGridLoad Load = load;

        /// <summary>For a game map: the map the grid stands on, with nothing on it.</summary>
        public MappingDataNode? Map;
    }

    /// <summary>What a preset's round start is going to place, with what it leaves to chance rolled ahead.</summary>
    private sealed class Plan(string preset)
    {
        public readonly string Preset = preset;

        /// <summary>Grid files to build, with repeats.</summary>
        public readonly List<ResPath> Grids = new();

        /// <summary>The order each group of points of interest is gone through, by group.</summary>
        public readonly Dictionary<string, List<string>> Orders = new();

        /// <summary>Spawn chances rolled ahead, by point of interest.</summary>
        public readonly Dictionary<string, float> Rolls = new();
    }

    /// <summary>Grids placed since the lobby opened, for tests.</summary>
    internal int Placed { get; private set; }

    /// <summary>Grids built and not placed yet, for tests.</summary>
    internal int Ready => _built.Count(built => built.Load.State == WGGridLoadState.Done);

    /// <summary>Whether everything the round start is known to need is built, for tests.</summary>
    internal bool Settled => _plan != null && _built.All(built => built.Load.Finished) && NextGrid() == null;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevelChanged);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRestart);
    }

    private void OnRestart(RoundRestartCleanupEvent args)
    {
        foreach (var built in _built)
        {
            _loads.Abort(built.Load);
        }

        _built.Clear();
        _plan = null;
        _gameMap = null;
        _gameMapsRead.Clear();
        _atlas = null;
        _atlases.Clear();
        Placed = 0;
    }

    private void OnRunLevelChanged(GameRunLevelChangedEvent args)
    {
        _inLobby = args.New == GameRunLevel.PreRoundLobby;
        _nextLook = _timing.CurTime + LookEvery;
        if (args.New != GameRunLevel.InRound)
            return;

        _plan = null;
        if (_built.Count == 0)
            return;

        Log.Info($"The round didn't need {_built.Count} of the grids built in the lobby.");
        foreach (var built in _built)
        {
            Discard(built.Load);
        }

        _built.Clear();
    }

    /// <summary>Deletes a grid that was built and isn't needed, over several ticks if it is whole.</summary>
    private void Discard(WGGridLoad load)
    {
        if (load.State == WGGridLoadState.Done && load.Grid is { } grid)
            _deletes.TryQueueDel(grid);

        _loads.Abort(load);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // One at a time: a parsed file takes far more memory than the grid it becomes.
        if (!_inLobby || _built.Count > 0 && !_built[^1].Load.Finished || _atlas is { IsCompleted: false } || _timing.CurTime < _nextLook)
            return;

        if (_atlas is { IsFaulted: true } failed)
            Log.Error($"A room atlas failed to load in the lobby: {failed.Exception}");

        _atlas = null;

        // The worlds come first, since the round waits for them.
        if (_ticker.DummyTicker || !_cfg.GetCVar(PerformanceCVars.RoundPrebuild) || _hold.WorldsForming())
        {
            _nextLook = _timing.CurTime + LookEvery;
            return;
        }

        MakePlan();
        if (NextGrid() is { } grid)
        {
            _built.Add(new Built(grid, _loads.Begin(grid.ToString(), WGGridFileReader.ReadAsync(_resources, grid), mapInit: false)));
            return;
        }

        if (_gameMap is { } read)
        {
            if (!read.Files.IsCompleted)
                return;

            _gameMap = null;
            // A map that holds more than one grid is left for the round start to load whole.
            if (_ticker.CanUpdateMap() && read.Files.IsCompletedSuccessfully && read.Files.GetAwaiter().GetResult() is { } files)
            {
                var load = _loads.Begin(read.Path.ToString(), Task.FromResult<MappingDataNode?>(files.Grid), mapInit: false);
                _built.Add(new Built(read.Path, load) { Map = files.Map });
                return;
            }
        }

        if (GameMapGrid() is { } gameMap)
        {
            _gameMapsRead.Add(gameMap);
            _gameMap = (gameMap, WGGridFileReader.ReadMapAsync(_resources, gameMap));
            return;
        }

        if (_cfg.GetCVar(CCVars.ProcgenPreload) && NextAtlas() is { } atlas)
        {
            _atlases.Add(atlas);
            _atlas = _planetPois.WarmAtlasAsync(atlas);
            return;
        }

        _nextLook = _timing.CurTime + LookEvery;
    }

    /// <summary>A room atlas neither loaded nor tried in this lobby, if there is one.</summary>
    private ResPath? NextAtlas()
    {
        foreach (var room in _proto.EnumeratePrototypes<DungeonRoomPrototype>())
        {
            if (!_atlases.Contains(room.AtlasPath) && !_planetPois.AtlasLoaded(room.AtlasPath))
                return room.AtlasPath;
        }

        return null;
    }

    /// <summary>The first grid of the plan not built, being built or failed yet.</summary>
    private ResPath? NextGrid()
    {
        if (_plan is not { } plan)
            return null;

        foreach (var group in plan.Grids.GroupBy(path => path))
        {
            if (_built.Count(built => built.Path == group.Key) < group.Count())
                return group.Key;
        }

        return null;
    }

    /// <summary>The file of the round's map, once there is only one it can be, if it wasn't read yet.</summary>
    private ResPath? GameMapGrid()
    {
        // Loaded already, shortly before the start.
        if (!_ticker.CanUpdateMap())
            return null;

        var map = _gameMaps.GetSelectedMap();
        if (map == null)
        {
            var eligible = _gameMaps.CurrentlyEligibleMaps().Take(2).ToList();
            if (eligible.Count != 1)
                return null;

            map = eligible[0];
        }

        return map.IsGrid || _gameMapsRead.Contains(map.MapPath) ? null : map.MapPath;
    }

    /// <summary>Works out what the round start will place under the preset as it stands now.</summary>
    private void MakePlan()
    {
        if ((_ticker.CurrentPreset ?? _ticker.Preset) is not { } preset || _plan?.Preset == preset.ID)
            return;

        var plan = _plan = new Plan(preset.ID);
        if (!preset.Rules.Any(id => _proto.TryIndex<EntityPrototype>(id, out var rule) && rule.HasComp<NFAdventureRuleComponent>(_factory)))
            return;

        var groups = _proto.EnumeratePrototypes<PointOfInterestPrototype>()
            .Where(poi => (poi.SpawnGamePreset.Length == 0 || poi.SpawnGamePreset.Contains(preset.ID)) && _arrivals.ArrivalOf(poi.ID) == null)
            .GroupBy(poi => poi.SpawnGroup);
        foreach (var group in groups)
        {
            var pois = group.ToList();
            switch (group.Key)
            {
                case "Required":
                    plan.Grids.AddRange(pois.Select(poi => poi.GridPath));
                    break;
                case "CargoDepot":
                    // Which kind repeats is rolled as they spawn, so an equal share of each.
                    var each = (int) MathF.Ceiling(_cfg.GetCVar(NFCCVars.CargoDepots) / (float) pois.Count);
                    foreach (var poi in pois)
                    {
                        plan.Grids.AddRange(Enumerable.Repeat(poi.GridPath, each));
                    }

                    break;
                case "MarketStation":
                    Order(plan, group.Key, pois);
                    plan.Grids.AddRange(pois.Take(_cfg.GetCVar(NFCCVars.MarketStations)).Select(poi => poi.GridPath));
                    break;
                case "Optional":
                    // Any number above none spawns them all.
                    if (_cfg.GetCVar(NFCCVars.OptionalStations) > 0)
                        plan.Grids.AddRange(pois.Select(poi => poi.GridPath));
                    break;
                default:
                    Order(plan, group.Key, pois);
                    foreach (var poi in pois)
                    {
                        var roll = plan.Rolls[poi.ID] = _random.NextFloat(0, 1);
                        if (roll > poi.SpawnChance)
                            continue;

                        plan.Grids.Add(poi.GridPath);
                        break;
                    }

                    break;
            }
        }
    }

    private void Order(Plan plan, string group, List<PointOfInterestPrototype> pois)
    {
        _random.Shuffle(pois);
        plan.Orders[group] = pois.Select(poi => poi.ID).ToList();
    }

    /// <summary>
    /// Puts a group of points of interest in a random order: the one rolled in the lobby, so that what was built for it
    /// is what gets placed, or a new one if the lobby planned for something else.
    /// </summary>
    public void Shuffle(string preset, List<PointOfInterestPrototype> pois)
    {
        if (_plan is { } plan && plan.Preset != preset)
            _plan = null;

        if (pois.Count > 0 && _plan != null && _plan.Orders.Remove(pois[0].SpawnGroup, out var order)
            && pois.All(poi => order.Contains(poi.ID)))
        {
            pois.Sort((a, b) => order.IndexOf(a.ID).CompareTo(order.IndexOf(b.ID)));
            return;
        }

        _random.Shuffle(pois);
    }

    /// <summary>A point of interest's roll against its spawn chance, from 0 to 1: the lobby's if it made one.</summary>
    public float Roll(PointOfInterestPrototype poi)
    {
        return _plan != null && _plan.Rolls.Remove(poi.ID, out var roll) ? roll : _random.NextFloat(0, 1);
    }

    /// <summary>
    /// Puts a grid built from a file on a map that isn't initialised yet, moved and turned as a load of that file would
    /// be. False if none is ready, or the map runs already.
    /// </summary>
    public bool TryTake(MapId map, ResPath path, Vector2 offset, Angle rotation, out EntityUid grid)
    {
        // The start is under way: nothing more is built, even if it fails and the lobby goes on.
        _inLobby = false;
        return Take(map, path, offset, rotation, out grid);
    }

    private bool Take(MapId map, ResPath path, Vector2 offset, Angle rotation, out EntityUid grid)
    {
        grid = default;
        if (!_map.TryGetMap(map, out var target) || _map.IsInitialized(target))
            return false;

        for (var i = 0; i < _built.Count; i++)
        {
            var load = _built[i].Load;
            if (_built[i].Path != path || load.State != WGGridLoadState.Done || load.Grid is not { } uid || TerminatingOrDeleted(uid))
                continue;

            _built.RemoveAt(i);
            var xform = Transform(uid);
            var position = rotation.RotateVec(xform.LocalPosition) + offset;
            if (!_loads.Place(load, new EntityCoordinates(target.Value, position), xform.LocalRotation + rotation))
            {
                Discard(load);
                return false;
            }

            Log.Debug($"Placed {path}: {load.Entities} entities, {load.SpentMs:F0} ms over {load.Ticks} ticks, at most {load.WorstMs:F0}.");
            Placed++;
            grid = uid;
            return true;
        }

        return false;
    }

    /// <summary>Makes a game map out of its file's map and the grid built for it. False if there is none ready.</summary>
    public bool TryTakeMap(PreGameMapLoad args, [NotNullWhen(true)] out Entity<MapComponent>? map,
        [NotNullWhen(true)] out HashSet<Entity<MapGridComponent>>? grids)
    {
        map = null;
        grids = null;
        var path = args.GameMap.MapPath;
        if (args.Options != DeserializationOptions.Default
            || _built.Find(entry => entry.Path == path && entry.Map != null) is not { Map: { } emptyMap } built
            || built.Load.State != WGGridLoadState.Done)
        {
            return false;
        }

        // The loader uses up the data it is given.
        built.Map = null;

        var options = new MapLoadOptions { ExpectedCategory = FileCategory.Map };
        if (!_loader.TryLoadGeneric(emptyMap, path.ToString(), out var result, options) || result.Maps.Count != 1)
            return false;

        var made = result.Maps.Single();
        if (!Take(made.Comp.MapId, path, args.Offset, args.Rotation, out var grid))
        {
            Del(made.Owner);
            return false;
        }

        map = made;
        grids = new HashSet<Entity<MapGridComponent>> { (grid, Comp<MapGridComponent>(grid)) };
        return true;
    }
}