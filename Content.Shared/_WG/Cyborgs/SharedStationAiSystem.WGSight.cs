using System.Numerics;
using Content.Shared.StationAi;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;

namespace Content.Shared.Silicons.StationAi;

public abstract partial class SharedStationAiSystem
{
    /// <summary>How far from a tile <see cref="StationAiVisionSystem.IsAccessible"/> looks for cameras unless told otherwise.</summary>
    private const float WGCameraSearch = 8.5f;

    /// <summary>What a hologram sees, kept while many tiles are asked about in one go. Null until one of them needs it.</summary>
    private HashSet<Vector2i>? _wgHologramView;
    private bool _wgManyTiles;

    /// <summary>
    /// Runs something that asks about many of one AI's tiles in the same tick, such as every console aboard. The far search
    /// round its hologram, a few milliseconds each time, is then made once at most.
    /// </summary>
    public void WGAskMany(Action ask)
    {
        _wgManyTiles = true;
        try
        {
            ask();
        }
        finally
        {
            _wgManyTiles = false;
            _wgHologramView = null;
        }
    }

    private bool WGInHologramView(EntityUid ai, Entity<BroadphaseComponent, MapGridComponent> grid, Vector2i tile, float reach)
    {
        if (_wgHologramView == null)
        {
            _wgHologramView = new HashSet<Vector2i>();
            if (TryGetCore(ai, out var core) && core.Comp?.RemoteEntity is { } eye)
            {
                var (place, rotation) = (_xforms.GetWorldPosition(eye), _xforms.GetWorldRotation(grid.Owner));
                var square = Box2.CenteredAround(place, new Vector2(reach * 2f + 1f, reach * 2f + 1f));
                _vision.GetView(grid, new Box2Rotated(square, rotation, place), _wgHologramView);
            }
        }

        return _wgHologramView.Contains(tile);
    }

    /// <summary>
    /// Whether an AI sees a tile, by its ship's cameras or by a hologram that sees farther than they do.
    /// <paramref name="fastPath"/> asks for range alone and not for walls.
    /// </summary>
    public bool WGSees(EntityUid ai, Entity<BroadphaseComponent, MapGridComponent> grid, Vector2i tile, bool fastPath = false)
    {
        // Also asked while open windows are checked on several threads, and the vision has one set of buffers.
        lock (_vision)
        {
            if (_vision.IsAccessible(grid, tile, fastPath: fastPath))
                return true;

            if (!WGHologramReaches(ai, grid, tile, out var search))
                return false;

            return _wgManyTiles && !fastPath
                ? WGInHologramView(ai, grid, tile, search)
                : _vision.IsAccessible(grid, tile, search, fastPath);
        }
    }

    /// <summary>
    /// Whether a tile is within the range of the AI's own eye but too far off for the usual search, and how far to search
    /// then. Only a hologram on a holopad sees that far.
    /// </summary>
    private bool WGHologramReaches(EntityUid ai, Entity<BroadphaseComponent, MapGridComponent> grid, Vector2i tile, out float search)
    {
        search = 0f;
        if (!TryGetCore(ai, out var core)
            || core.Comp?.RemoteEntity is not { } eye
            || !TryComp<StationAiVisionComponent>(eye, out var sight)
            || !sight.Enabled
            || sight.Range + 1f <= WGCameraSearch)
            return false;

        var xform = Transform(eye);
        if (xform.GridUid != grid.Owner)
            return false;

        search = sight.Range + 1f;
        var away = Maps.LocalToTile(grid.Owner, grid.Comp2, xform.Coordinates) - tile;
        return Math.Max(Math.Abs(away.X), Math.Abs(away.Y)) <= search;
    }
}
