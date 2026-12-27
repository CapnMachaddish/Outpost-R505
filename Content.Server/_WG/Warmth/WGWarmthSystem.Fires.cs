using System.Numerics;
using Content.Server._Mono.Temperature.Components;
using Content.Server._Mono.Temperature.Systems;

namespace Content.Server._WG.Warmth;

/// <summary>
/// Finds the fires near a body from a list of every radiant heater, filed once a second by where it stands on its grid,
/// so asking costs no search of everything round the body.
/// </summary>
public sealed partial class WGWarmthSystem
{
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>Side of a cell, in metres: the widest heater's reach and 3 m more for one that moved since it was filed.</summary>
    private const float FireCell = EntityRadiusHeaterSystem.MaxRadius + 3f;

    /// <summary>The grids with a heater on each map, and the map itself for heaters on no grid.</summary>
    private readonly Dictionary<EntityUid, HashSet<EntityUid>> _fireGrids = new();
    private readonly Dictionary<(EntityUid Grid, Vector2i Cell), List<Entity<EntityRadiusHeaterComponent>>> _fireCells = new();
    private readonly Stack<List<Entity<EntityRadiusHeaterComponent>>> _spareCells = new();

    /// <summary>Heaters made since the last look, not filed yet as they may not be in place.</summary>
    private readonly List<Entity<EntityRadiusHeaterComponent>> _newFires = new();
    private TimeSpan _nextFireScan;

    private void OnHeaterStartup(Entity<EntityRadiusHeaterComponent> ent, ref ComponentStartup args)
    {
        // With no list of this second yet, the next look files them all.
        if (_timing.CurTime < _nextFireScan)
            _newFires.Add(ent);
    }

    /// <summary>Whether a lit fire, or another active radiant heater, reaches the body.</summary>
    public bool NearFire(TransformComponent xform)
    {
        FileFires();
        if (xform.MapUid is not { } map || !_fireGrids.TryGetValue(map, out var grids))
            return false;

        var position = _transform.GetWorldPosition(xform);
        foreach (var grid in grids)
        {
            if (TerminatingOrDeleted(grid))
                continue;

            var cell = CellOf(Vector2.Transform(position, _transform.GetInvWorldMatrix(grid)));
            for (var x = -1; x <= 1; x++)
            for (var y = -1; y <= 1; y++)
            {
                if (_fireCells.TryGetValue((grid, cell + new Vector2i(x, y)), out var fires) && AnyReaches(fires, xform))
                    return true;
            }
        }

        return false;
    }

    private bool AnyReaches(List<Entity<EntityRadiusHeaterComponent>> fires, TransformComponent xform)
    {
        foreach (var (uid, heater) in fires)
        {
            if (!TerminatingOrDeleted(uid) &&
                xform.Coordinates.TryDistance(EntityManager, Transform(uid).Coordinates, out var distance) &&
                distance < heater.Radius && _heaters.IsActive(uid, heater))
                return true;
        }

        return false;
    }

    /// <summary>Files every heater again if a second has passed, or else only the new ones.</summary>
    private void FileFires()
    {
        if (_timing.CurTime < _nextFireScan)
        {
            foreach (var fire in _newFires)
            {
                if (!TerminatingOrDeleted(fire.Owner))
                    FileFire(fire, Transform(fire.Owner));
            }

            _newFires.Clear();
            return;
        }

        _nextFireScan = _timing.CurTime + TickInterval;
        _newFires.Clear();
        _fireGrids.Clear();
        foreach (var fires in _fireCells.Values)
        {
            fires.Clear();
            _spareCells.Push(fires);
        }

        _fireCells.Clear();
        var query = EntityQueryEnumerator<EntityRadiusHeaterComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var heater, out var xform))
        {
            FileFire((uid, heater), xform);
        }
    }

    private void FileFire(Entity<EntityRadiusHeaterComponent> fire, TransformComponent xform)
    {
        if (xform.MapUid is not { } map)
            return;

        var grid = xform.GridUid ?? map;
        if (!_fireGrids.TryGetValue(map, out var grids))
            _fireGrids[map] = grids = new HashSet<EntityUid>();

        grids.Add(grid);
        var key = (grid, CellOf(_transform.GetRelativePosition(xform, grid)));
        if (!_fireCells.TryGetValue(key, out var fires))
        {
            if (!_spareCells.TryPop(out fires))
                fires = new List<Entity<EntityRadiusHeaterComponent>>();

            _fireCells[key] = fires;
        }

        fires.Add(fire);
    }

    private static Vector2i CellOf(Vector2 position)
    {
        return new Vector2i((int) MathF.Floor(position.X / FireCell), (int) MathF.Floor(position.Y / FireCell));
    }
}
