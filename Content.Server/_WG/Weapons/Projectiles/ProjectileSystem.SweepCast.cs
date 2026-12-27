using System.Numerics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Dynamics;

namespace Content.Server.Projectiles;

/// <summary>
/// Finds what the sweep's rays can meet. The grids over a square of a map are looked up once for every round in it, and
/// each ray then goes only through the trees of the grids it is meant for, where a map raycast looks the grids up again
/// for every ray.
/// </summary>
public sealed partial class ProjectileSystem
{
    /// <summary>The side of a square whose grids are looked up together, in metres.</summary>
    private const float WgSquareSize = 64f;

    /// <summary>How far past its square this tick's lookups reach: a round's travel, and that of the grids it may meet.</summary>
    private float _wgSquareReach;

    /// <summary>How far past a grid's tiles something on it may stick out, in metres.</summary>
    private const float WgHullOverhang = 2f;

    /// <summary>Slack round a ray's box, so rounding cannot lose what the ray only just touches.</summary>
    private const float WgRaySlack = 0.1f;

    [Dependency] private EntityQuery<BroadphaseComponent> _wgBroadphaseQuery = default!;

    private readonly Dictionary<(EntityUid Map, Vector2i Square), WgSquare> _wgSquares = new();
    private readonly Stack<WgSquare> _wgSpareSquares = new();
    private List<Entity<MapGridComponent>> _wgGridLookup = new();

    /// <summary>The grids the round being swept can meet this tick.</summary>
    private readonly List<WgSweepGrid> _wgSweepGrids = new();

    /// <summary>This tick's grids with a raised shield.</summary>
    private readonly HashSet<EntityUid> _wgShieldedGrids = new();

    /// <summary>What the ray being cast has hit so far.</summary>
    private readonly List<WgSweepHit> _wgCastHits = new();

    /// <summary>A grid with the world bounds of everything on it.</summary>
    private readonly record struct WgSweepGrid(EntityUid Uid, Box2 Hull);

    /// <summary>The grids over one square of a map and the ground round it.</summary>
    private sealed class WgSquare
    {
        public Box2 Bounds;
        public readonly List<WgSweepGrid> Grids = new();
    }

    /// <summary>A ray being cast: what it may hit, and how far and fast it goes.</summary>
    private struct WgCast(List<WgSweepHit> hits, EntityUid round, int mask, Vector2 direction, float speed, float length)
    {
        public readonly List<WgSweepHit> Hits = hits;
        public readonly EntityUid Round = round;
        public readonly int Mask = mask;
        public readonly Vector2 Direction = direction;
        public readonly float Speed = speed;
        public readonly float Length = length;

        /// <summary>The ray in the frame of the trees being searched.</summary>
        public Ray Local = default;

        /// <summary>The box round the ray in the world, from a starting point.</summary>
        public readonly Box2 Box(Vector2 from) => RayBox(from, Direction, Length);
    }

    private static Box2 RayBox(Vector2 from, Vector2 direction, float length)
    {
        var to = from + direction * length;
        return new Box2(Vector2.Min(from, to), Vector2.Max(from, to)).Enlarged(WgRaySlack);
    }

    /// <summary>Drops the grids looked up so far: they are good only while no grid has moved or broken up.</summary>
    private void WgForgetSquares()
    {
        foreach (var square in _wgSquares.Values)
        {
            square.Grids.Clear();
            _wgSpareSquares.Push(square);
        }

        _wgSquares.Clear();
    }

    /// <summary>The world bounds of a grid and of anything sticking out from it.</summary>
    private Box2 WgHullBounds(Entity<MapGridComponent> grid)
    {
        return _transformSystem.GetWorldMatrix(grid.Owner).TransformBox(grid.Comp.LocalAABB).Enlarged(WgHullOverhang);
    }

    /// <summary>Lists the grids over some bounds, the map's own first, for the round being swept.</summary>
    private void WgFindGrids(EntityUid map, MapCoordinates from, Box2 bounds)
    {
        _wgSweepGrids.Clear();
        var index = new Vector2i((int) MathF.Floor(from.X / WgSquareSize), (int) MathF.Floor(from.Y / WgSquareSize));
        if (!_wgSquares.TryGetValue((map, index), out var square))
        {
            square = _wgSpareSquares.TryPop(out var spare) ? spare : new WgSquare();
            var corner = new Vector2(index.X, index.Y) * WgSquareSize;
            square.Bounds = new Box2(corner, corner + new Vector2(WgSquareSize, WgSquareSize)).Enlarged(_wgSquareReach);
            WgLookUpGrids(map, square.Bounds, square.Grids);
            _wgSquares[(map, index)] = square;
        }

        // A round over the physics speed limit, or on a ship flying nearly at it, gets a lookup of its own.
        if (!square.Bounds.Encloses(bounds))
        {
            WgLookUpGrids(map, bounds, _wgSweepGrids);
            return;
        }

        foreach (var grid in square.Grids)
        {
            if (grid.Uid == map || grid.Hull.Intersects(bounds))
                _wgSweepGrids.Add(grid);
        }
    }

    // Approximate: the exact test runs the shape of every tile block near the box, and only decides which grids get a ray.
    private void WgLookUpGrids(EntityUid map, Box2 bounds, List<WgSweepGrid> found)
    {
        _wgGridLookup.Clear();
        _wgMap.FindGridsIntersecting(map, bounds, ref _wgGridLookup, approx: true);
        foreach (var grid in _wgGridLookup)
        {
            found.Add(new WgSweepGrid(grid.Owner, WgHullBounds(grid)));
        }

        _wgGridLookup.Clear();
    }

    /// <summary>Casts a ray through what is on one map or grid, as a map raycast does for each of them.</summary>
    private void WgCastTrees(EntityUid owner, MapCoordinates from, ref WgCast cast)
    {
        if (!_wgBroadphaseQuery.TryComp(owner, out var broadphase))
            return;

        var (_, rotation, _, inverse) = _transformSystem.GetWorldPositionRotationMatrixWithInv(owner);
        cast.Local = new Ray(Vector2.Transform(from.Position, inverse), new Angle(-rotation.Theta).RotateVec(cast.Direction));

        // The trees' own ray query runs on past the ray's end, to the far side of the map.
        var box = RayBox(cast.Local.Position, cast.Local.Direction, cast.Length);
        broadphase.StaticTree.QueryAabb(ref cast, WgOnCastProxy, box, true);
        broadphase.DynamicTree.QueryAabb(ref cast, WgOnCastProxy, box, true);
    }

    private static bool WgOnCastProxy(ref WgCast cast, in FixtureProxy proxy)
    {
        if (!cast.Local.Intersects(proxy.AABB, out var distance, out _)
            || distance > cast.Length
            || (proxy.Fixture.CollisionLayer & cast.Mask) == 0
            || !proxy.Fixture.Hard
            || proxy.Entity == cast.Round)
            return true;

        cast.Hits.Add(new WgSweepHit(proxy.Entity, distance, cast.Direction, distance / cast.Speed));
        return true;
    }

    /// <summary>Puts the ray's hits in order of distance. Those at the same distance keep the order they were found in.</summary>
    private void WgSortCast()
    {
        for (var i = 1; i < _wgCastHits.Count; i++)
        {
            var hit = _wgCastHits[i];
            var at = i;
            for (; at > 0 && _wgCastHits[at - 1].Distance > hit.Distance; at--)
            {
                _wgCastHits[at] = _wgCastHits[at - 1];
            }

            _wgCastHits[at] = hit;
        }
    }
}
