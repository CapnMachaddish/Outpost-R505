using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Server._WG.Performance;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared._WG.CCVar;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RoundSetup;

/// <summary>
/// A crew's hull file is read and parsed off the main thread as soon as its leader picks the ship. If the choice stands,
/// the hull is then built a little a tick on a paused map of its own, so the launch only has to put it in place. A launch
/// before that is done does the rest there and then.
/// </summary>
public sealed partial class WGShipScenarioSystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private WGGridDeleteSystem _gridDeletes = default!;
    [Dependency] private WGGridLoadSystem _gridLoads = default!;

    /// <summary>Most hulls kept ready ahead of a launch; crews past that load theirs as they launch.</summary>
    private const int MaxPrepared = 12;

    /// <summary>How long a choice has to stand before its hull is built, so leafing through the catalogue builds nothing.</summary>
    private static readonly TimeSpan BuildAfter = TimeSpan.FromSeconds(3);

    /// <summary>How long a hull waits for a crew that doesn't launch before it is given up.</summary>
    private static readonly TimeSpan KeepFor = TimeSpan.FromMinutes(10);

    /// <summary>Hulls read, being built or built ahead of a launch, by path. Each is used once.</summary>
    private readonly Dictionary<ResPath, PreparedHull> _prepared = new();

    /// <summary>Hulls that waited too long for a crew that still has them picked.</summary>
    private readonly HashSet<ResPath> _givenUp = new();

    private sealed class PreparedHull(Task<MappingDataNode?> reading, TimeSpan since)
    {
        public readonly Task<MappingDataNode?> Reading = reading;
        public readonly TimeSpan Since = since;

        /// <summary>When a leader last picked the ship.</summary>
        public TimeSpan PickedAt = since;

        /// <summary>The build, once the choice has stood for long enough.</summary>
        public WGGridLoad? Load;
    }

    /// <summary>Hulls built ahead and not launched yet, for tests.</summary>
    internal int HullsReady => ReadyHulls.Count();

    /// <summary>The grids of those hulls, for tests.</summary>
    internal IEnumerable<EntityUid> ReadyHulls => _prepared.Values
        .Where(hull => hull.Load?.State == WGGridLoadState.Done)
        .Select(hull => hull.Load!.Grid!.Value);

    /// <summary>A leader picked a ship: its hull file is parsed for the launch to come, and the wait to build it starts over.</summary>
    public void PrepareHull(string? vesselId)
    {
        if (vesselId == null || !_prototypes.TryIndex<VesselPrototype>(vesselId, out var vessel))
            return;

        if (_prepared.TryGetValue(vessel.ShuttlePath, out var hull))
            hull.PickedAt = _timing.CurTime;
        else
            ReadHull(vessel.ShuttlePath);
    }

    private void ReadHull(ResPath path)
    {
        if (!_prepared.ContainsKey(path) && _prepared.Count < MaxPrepared)
            _prepared[path] = new PreparedHull(WGGridFileReader.ReadAsync(_resources, path), _timing.CurTime);
    }

    /// <summary>
    /// Builds the prepared hulls that crews still want, and gives up the rest. <paramref name="wanted"/> is the ship each
    /// crew that has yet to launch has picked.
    /// </summary>
    public void UpdatePrepared(IEnumerable<string> wanted)
    {
        var paths = new HashSet<ResPath>();
        foreach (var id in wanted)
        {
            // Also a ship that came with a saved setup or a company licence, or that another crew just launched.
            if (_prototypes.TryIndex<VesselPrototype>(id, out var vessel) && paths.Add(vessel.ShuttlePath) && !_givenUp.Contains(vessel.ShuttlePath))
                ReadHull(vessel.ShuttlePath);
        }

        _givenUp.IntersectWith(paths);
        var build = _cfg.GetCVar(PerformanceCVars.CrewHullPrebuild);
        foreach (var (path, hull) in _prepared.ToArray())
        {
            var age = _timing.CurTime - hull.Since;
            if (!paths.Contains(path) || age > KeepFor)
            {
                _prepared.Remove(path);
                Discard(hull);
                if (paths.Contains(path))
                    _givenUp.Add(path);
            }
            else if (build && hull.Load == null && _timing.CurTime - hull.PickedAt >= BuildAfter)
            {
                hull.Load = _gridLoads.Begin(path.ToString(), hull.Reading);
            }
        }
    }

    /// <summary>Deletes what was built of a hull, over several ticks if it is whole.</summary>
    private void Discard(PreparedHull hull)
    {
        if (hull.Load is not { } load)
            return;

        if (load.State == WGGridLoadState.Done && load.Grid is { } grid)
            _gridDeletes.TryQueueDel(grid);

        _gridLoads.Abort(load);
    }

    /// <summary>Puts a hull built ahead in place, or loads it from its parse if that is done, otherwise from its file.</summary>
    private bool LoadHull(MapId map, ResPath path, Vector2 offset, [NotNullWhen(true)] out Entity<MapGridComponent>? grid)
    {
        // The loader uses up the data it is given, so a parse is used for one launch only.
        if (_prepared.Remove(path, out var hull))
        {
            if (hull.Load is { } load)
            {
                if (_map.TryGetMap(map, out var target) && _gridLoads.Finish(load) && load.Grid is { } built
                    && _gridLoads.Place(load, new EntityCoordinates(target.Value, Transform(built).LocalPosition + offset)))
                {
                    grid = (built, Comp<MapGridComponent>(built));
                    return true;
                }

                Discard(hull);
            }
            else if (hull.Reading.IsCompletedSuccessfully && hull.Reading.GetAwaiter().GetResult() is { } data)
            {
                return WGGridFileReader.TryLoad(_loader, data, path, map, out grid, offset);
            }
        }

        return _loader.TryLoadGrid(map, path, out grid, offset: offset);
    }
}