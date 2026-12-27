using System.Numerics;
using Content.Shared.GameTicking;
using Robust.Server.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace Content.Server._WG.Performance;

/// <summary>Server cvars for working out how much light falls on a mob.</summary>
[CVarDefs]
public sealed class WGLightIndexCVars
{
    /// <summary>
    /// How old the filing of lit lights by square may be when light on a mob is worked out, in seconds. A light switched
    /// on or spawned counts at once. 0 looks up everything in range each time.
    /// </summary>
    public static readonly CVarDef<float> MaxAge =
        CVarDef.Create("wg.perf.light_index_seconds", 1f, CVar.SERVERONLY);

    /// <summary>Most milliseconds a tick spent filing the lights afresh; what is left over waits for the next tick.</summary>
    public static readonly CVarDef<float> Budget =
        CVarDef.Create("wg.perf.light_index_budget_ms", 0.3f, CVar.SERVERONLY);
}

/// <summary>
/// Files the switched-on lights by grid and square, so working out the light on a mob looks at lights only instead of
/// every wall, cable and pocketed item within ten metres.
/// </summary>
// Squares are in each grid's own frame, so a moving ship keeps its lamps filed.
public sealed partial class WGLightIndexSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private const float CellSize = 8f;

    /// <summary>How far past its range a search looks for lights carried off since they were filed, in metres.</summary>
    private const float MoveSlack = 5f;

    /// <summary>How far out of range a light's middle may be, as its body can reach into range.</summary>
    private const float BodyReach = 0.5f;

    /// <summary>Lights filed between two looks at the clock.</summary>
    private const int ClockEvery = 32;

    /// <summary>Every light switched on since it was last found dark by a filing, which drops it.</summary>
    private readonly List<Entity<PointLightComponent>> _lit = new();
    private readonly HashSet<Entity<PointLightComponent>> _listed = new();

    /// <summary>The filing searches read, and the one being made to take its place.</summary>
    private Dictionary<(EntityUid Root, Vector2i Cell), List<Entity<PointLightComponent>>> _cells = new();
    private Dictionary<(EntityUid Root, Vector2i Cell), List<Entity<PointLightComponent>>> _nextCells = new();

    /// <summary>
    /// Lights lit, spawned or given a new parent since each filing was begun, which every search looks at.
    /// </summary>
    private HashSet<Entity<PointLightComponent>> _new = new();
    private HashSet<Entity<PointLightComponent>> _nextNew = new();

    private readonly HashSet<Entity<PointLightComponent>> _scratch = new();
    private List<Entity<MapGridComponent>> _grids = new();
    private EntityQuery<TransformComponent> _xformQuery;
    private TimeSpan _age;
    private TimeSpan _budget;
    private TimeSpan _nextFiling;
    private bool _ready;
    private bool _filing;
    private int _index;

    public override void Initialize()
    {
        base.Initialize();
        _xformQuery = GetEntityQuery<TransformComponent>();
        SubscribeLocalEvent<PointLightComponent, PointLightToggleEvent>(OnToggle);
        SubscribeLocalEvent<PointLightComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<PointLightComponent, EntParentChangedMessage>(OnParentChanged);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Reset());
        Subs.CVar(_cfg, WGLightIndexCVars.MaxAge, value =>
        {
            var filed = _age > TimeSpan.Zero;
            _age = TimeSpan.FromSeconds(value);
            Reset();
            if (filed != _age > TimeSpan.Zero)
                ListLit();
        }, true);
        Subs.CVar(_cfg, WGLightIndexCVars.Budget, value => _budget = TimeSpan.FromMilliseconds(value), true);
    }

    private void Reset()
    {
        _nextFiling = TimeSpan.Zero;
        _ready = false;
        _filing = false;
        _cells.Clear();
        _nextCells.Clear();
        _new.Clear();
        _nextNew.Clear();
    }

    /// <summary>Lists the lights that are on, or none while nothing is filed and nobody would drop the deleted ones.</summary>
    private void ListLit()
    {
        _lit.Clear();
        _listed.Clear();
        if (_age <= TimeSpan.Zero)
            return;

        var query = AllEntityQuery<PointLightComponent>();
        while (query.MoveNext(out var uid, out var light))
        {
            if (light.Enabled)
                Note((uid, light));
        }
    }

    private void OnToggle(Entity<PointLightComponent> ent, ref PointLightToggleEvent args)
    {
        if (args.Enabled)
            Note(ent);
    }

    private void OnInit(Entity<PointLightComponent> ent, ref ComponentInit args)
    {
        if (ent.Comp.Enabled)
            Note(ent);
    }

    private void OnParentChanged(Entity<PointLightComponent> ent, ref EntParentChangedMessage args)
    {
        if (ent.Comp.Enabled)
            Note(ent);
    }

    private void Note(Entity<PointLightComponent> ent)
    {
        if (_age <= TimeSpan.Zero)
            return;

        if (_listed.Add(ent))
            _lit.Add(ent);

        _new.Add(ent);
        _nextNew.Add(ent);
    }

    /// <summary>Files the next slice of the lights, and puts the new filing in use once it is whole.</summary>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_age <= TimeSpan.Zero)
            return;

        if (!_filing)
        {
            var now = _timing.CurTime;
            if (now < _nextFiling)
                return;

            _nextFiling = now + _age;
            BeginFiling();
        }

        var started = Stopwatch.GetTimestamp();
        var filed = 0;
        while (_index < _lit.Count)
        {
            if (++filed % ClockEvery == 0 && Stopwatch.GetElapsedTime(started) >= _budget)
                return;

            var light = _lit[_index];
            if (light.Comp.Deleted || !light.Comp.Enabled)
            {
                // The last light takes its place and is looked at next.
                _listed.Remove(light);
                _lit[_index] = _lit[^1];
                _lit.RemoveAt(_lit.Count - 1);
                continue;
            }

            File(light);
            _index++;
        }

        _filing = false;
        _ready = true;
        (_cells, _nextCells) = (_nextCells, _cells);
        (_new, _nextNew) = (_nextNew, _new);
    }

    /// <summary>
    /// Adds the switched-on lights in the square of the range round a point, carried and shut-away ones included. Each is listed once.
    /// </summary>
    public void GetLights(MapCoordinates at, float range, List<Entity<PointLightComponent>> result)
    {
        if (_age <= TimeSpan.Zero || !_ready)
        {
            _scratch.Clear();
            _lookup.GetEntitiesInRange(at, range, _scratch, LookupFlags.All | LookupFlags.Approximate);
            foreach (var light in _scratch)
            {
                if (light.Comp.Enabled)
                    result.Add(light);
            }

            return;
        }

        if (!_map.TryGetMap(at.MapId, out var map))
            return;

        var reach = new Vector2(range + MoveSlack, range + MoveSlack);
        _grids.Clear();
        _map.FindGridsIntersecting(at.MapId, new Box2(at.Position - reach, at.Position + reach), ref _grids, approx: true,
            includeMap: false);
        foreach (var grid in _grids)
        {
            // A planet is its own map's grid and is searched below.
            if (grid.Owner != map.Value)
                Search(grid.Owner, at, range, result);
        }

        Search(map.Value, at, range, result);
        foreach (var light in _new)
        {
            if (InRange(light, at, range))
                result.Add(light);
        }
    }

    private void Search(EntityUid root, MapCoordinates at, float range, List<Entity<PointLightComponent>> result)
    {
        var centre = Vector2.Transform(at.Position, _transform.GetInvWorldMatrix(root));
        var extent = new Vector2(range + MoveSlack, range + MoveSlack);
        var min = Cell(centre - extent);
        var max = Cell(centre + extent);
        for (var x = min.X; x <= max.X; x++)
        for (var y = min.Y; y <= max.Y; y++)
        {
            if (!_cells.TryGetValue((root, new Vector2i(x, y)), out var lights))
                continue;

            foreach (var light in lights)
            {
                // One switched off and on again since is listed with the new ones.
                if (InRange(light, at, range) && !_new.Contains(light))
                    result.Add(light);
            }
        }
    }

    private bool InRange(Entity<PointLightComponent> light, MapCoordinates at, float range)
    {
        if (light.Comp.Deleted
            || !light.Comp.Enabled
            || !_xformQuery.TryGetComponent(light.Owner, out var xform)
            || xform.MapID != at.MapId)
            return false;

        var reach = range + BodyReach;
        var offset = _transform.GetWorldPosition(xform) - at.Position;
        var apart = offset.LengthSquared();
        if (apart <= reach * reach)
            return true;

        // An approximate lookup searches the square round the point in the frame of what the light stands on, and a wide
        // lamp in its corner shines on the point too.
        if (apart > 2f * reach * reach || (xform.GridUid ?? xform.MapUid) is not { } root)
            return false;

        var local = Vector2.Abs((-_transform.GetWorldRotation(root)).RotateVec(offset));
        return local.X <= reach && local.Y <= reach;
    }

    /// <summary>How many lights are listed for filing, for tests.</summary>
    internal int ListedCount => _lit.Count;

    private static Vector2i Cell(Vector2 local)
    {
        return new Vector2i((int) MathF.Floor(local.X / CellSize), (int) MathF.Floor(local.Y / CellSize));
    }

    private void BeginFiling()
    {
        _filing = true;
        _index = 0;
        _nextNew.Clear();
        foreach (var (key, lights) in _nextCells)
        {
            // Nothing shone here two filings ago, so let the square go.
            if (lights.Count == 0)
                _nextCells.Remove(key);
            else
                lights.Clear();
        }
    }

    /// <summary>Files one light where it is now.</summary>
    private void File(Entity<PointLightComponent> light)
    {
        if (!_xformQuery.TryGetComponent(light.Owner, out var xform) || (xform.GridUid ?? xform.MapUid) is not { } root)
            return;

        var local = xform.ParentUid == root
            ? xform.LocalPosition
            : Vector2.Transform(_transform.GetWorldPosition(xform), _transform.GetInvWorldMatrix(root));
        var key = (root, Cell(local));
        if (!_nextCells.TryGetValue(key, out var cell))
            _nextCells[key] = cell = new List<Entity<PointLightComponent>>();

        cell.Add(light);
    }
}
