using System.Numerics;
using Content.Shared.Fluids.Components;
using Robust.Shared.Map.Components;

namespace Content.Server.Fluids.EntitySystems;

/// <summary>Keeps which parts of which grids hold a puddle, so a dry drain with none about searches nothing.</summary>
public sealed partial class DrainSystem
{
    [Dependency] private SharedMapSystem _wgMaps = default!;
    [Dependency] private SharedTransformSystem _wgTransform = default!;

    private List<Entity<MapGridComponent>> _wgGridsNear = new();

    /// <summary>Side of a part, in metres.</summary>
    private const float WGPuddleCell = 8f;

    private readonly HashSet<(EntityUid Grid, Vector2i Cell)> _wgPuddleCells = new();
    private TimeSpan _wgNextPuddleMap;

    /// <summary>A puddle lies on no grid, where the parts can't tell, so drains search.</summary>
    private bool _wgLoosePuddle;

    /// <summary>
    /// Whether a puddle may be within range of a drain, on its own grid or any other that reaches there, as of the last
    /// second. True for a drain that isn't on a grid, which then searches.
    /// </summary>
    private bool WGPuddleNear(EntityUid drain, float range)
    {
        var xform = Transform(drain);
        if (xform.GridUid is not { } grid || xform.ParentUid != grid || xform.MapUid is not { } map)
            return true;

        WGMapPuddles();
        if (_wgLoosePuddle)
            return true;

        // A metre more, as a puddle fills its tile.
        var reach = range + 1f;
        if (WGHoldsPuddle(grid, xform.LocalPosition, reach))
            return true;

        var position = _wgTransform.GetWorldPosition(xform);
        _wgGridsNear.Clear();
        _wgMaps.FindGridsIntersecting(map, Box2.CenteredAround(position, new Vector2(reach * 2f)), ref _wgGridsNear, approx: true);
        foreach (var other in _wgGridsNear)
        {
            if (other.Owner != grid &&
                WGHoldsPuddle(other.Owner, Vector2.Transform(position, _wgTransform.GetInvWorldMatrix(other.Owner)), reach))
                return true;
        }

        return false;
    }

    private bool WGHoldsPuddle(EntityUid grid, Vector2 position, float reach)
    {
        var min = WGPuddleCellOf(position - new Vector2(reach));
        var max = WGPuddleCellOf(position + new Vector2(reach));
        for (var x = min.X; x <= max.X; x++)
        for (var y = min.Y; y <= max.Y; y++)
        {
            if (_wgPuddleCells.Contains((grid, new Vector2i(x, y))))
                return true;
        }

        return false;
    }

    private void WGMapPuddles()
    {
        if (_wgTiming.CurTime < _wgNextPuddleMap)
            return;

        _wgNextPuddleMap = _wgTiming.CurTime + TimeSpan.FromSeconds(1);
        _wgPuddleCells.Clear();
        _wgLoosePuddle = false;
        var query = EntityQueryEnumerator<PuddleComponent, TransformComponent>();
        while (query.MoveNext(out _, out var xform))
        {
            if (xform.GridUid is { } grid)
                _wgPuddleCells.Add((grid, WGPuddleCellOf(xform.LocalPosition)));
            else
                _wgLoosePuddle = true;
        }
    }

    private static Vector2i WGPuddleCellOf(Vector2 position)
    {
        return new Vector2i((int) MathF.Floor(position.X / WGPuddleCell), (int) MathF.Floor(position.Y / WGPuddleCell));
    }
}
