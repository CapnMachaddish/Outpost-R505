using System.Numerics;
using Content.Shared.Physics;
using Content.Shared.Tools.Components;
using Robust.Shared.Map.Components;

namespace Content.Shared._CE.ZLevels.Core.EntitySystems;

/// <summary>
/// Caches what could block a grid on its z-level, for its bounds plus a margin, and rescans when the grid leaves that
/// region, something that could block is anchored or unanchored inside it, or the scan is
/// <see cref="WGWallRegionRefresh"/> old. A candidate is anything anchored with an impassable fixture, hard or not, and
/// whether it blocks is decided at contact time, so a barrier hardening after the scan counts at once. Rescanning the
/// swept area every tick cost a grid that jitters in place a full anchored-entity scan per tick: crash fragments pinned
/// against each other took a live server to 95-134 ms/s.
/// </summary>
public abstract partial class CESharedZLevelsSystem
{
    /// <summary>Tiles past a grid's bounds that its wall cache covers.</summary>
    public const float WGWallRegionMargin = 4f;

    /// <summary>How long a scan is trusted before it is redone anyway.</summary>
    public static readonly TimeSpan WGWallRegionRefresh = TimeSpan.FromSeconds(1);

    private readonly Dictionary<EntityUid, (EntityUid Map, Box2 Region, TimeSpan Scanned)> _wgWallRegions = new();

    private readonly List<EntityUid> _wgStaleRegions = new();

    /// <summary>The region the grid's cached candidates cover, grown by a tile, for the contact pass.</summary>
    private Box2 _wgWallKeep;

    /// <summary>The grid's world bounds plus a tile, computed once per contact pass.</summary>
    private Box2 _wgContactBounds;

    private void WGInitializeWallRegion()
    {
        SubscribeLocalEvent<AnchorStateChangedEvent>(WGOnAnchorChanged);
    }

    /// <summary>
    /// Fills <paramref name="walls"/> with every candidate in the grid's region, rescanning when the grid has left it or
    /// the scan has aged out. Contacts are tested against the grid's current tiles, so what it merely passed between
    /// ticks doesn't matter.
    /// </summary>
    private void WGCacheWallRegion(EntityUid grid, Entity<MapGridComponent> map, Box2Rotated current, HashSet<EntityUid> walls)
    {
        var bounds = current.CalcBoundingBox();
        var now = _timing.CurTime;
        if (_wgWallRegions.TryGetValue(grid, out var cached)
            && cached.Map == map.Owner
            && cached.Region.Encloses(bounds)
            && now - cached.Scanned < WGWallRegionRefresh)
        {
            _wgWallKeep = cached.Region.Enlarged(map.Comp.TileSize);
            return;
        }

        var region = bounds.Enlarged(WGWallRegionMargin * map.Comp.TileSize);
        walls.Clear();
        foreach (var ent in _map.GetAnchoredEntities(map.Owner, map.Comp, new Box2Rotated(region)))
        {
            if (WGMayBlock(ent))
                walls.Add(ent);
        }

        _wgWallRegions[grid] = (map.Owner, region, now);
        _wgWallKeep = region.Enlarged(map.Comp.TileSize);
    }

    /// <summary>
    /// Whether a candidate outside the grid's bounds can still be kept, because its cached region holds it. The region is
    /// grown by a tile, since an anchored entity's centre can sit half a tile past the region its tile intersects.
    /// </summary>
    private bool WGKeepWall(Vector2 wallPosition) => _wgWallKeep.Contains(wallPosition);

    private void WGForgetWallRegion(EntityUid grid) => _wgWallRegions.Remove(grid);

    /// <summary>
    /// Whether the entity has a fixture on the impassable layer, hard or not, or takes that layer when welded: a wall now
    /// or once it hardens. Welding an airlock moves it from AirlockLayer to WallLayer with no anchor change.
    /// </summary>
    private bool WGMayBlock(EntityUid uid)
    {
        if (!_wallFixturesQuery.TryComp(uid, out var fixtures))
            return false;

        foreach (var fixture in fixtures.Fixtures.Values)
        {
            if ((fixture.CollisionLayer & (int) CollisionGroup.Impassable) != 0)
                return true;
        }

        return TryComp<LayerChangeOnWeldComponent>(uid, out var weld)
            && (weld.WeldedLayer & CollisionGroup.Impassable) != 0;
    }

    /// <summary>
    /// A candidate anchored or unanchored drops the regions on its z-level that hold it, so the next pass rescans. Entries
    /// for grids that have left the z-level they were scanned on are pruned on the way.
    /// </summary>
    private void WGOnAnchorChanged(ref AnchorStateChangedEvent args)
    {
        if (_wgWallRegions.Count == 0
            || args.Transform.GridUid is not { } map
            || !WGMayBlock(args.Entity))
        {
            return;
        }

        var position = _transform.GetWorldPosition(args.Transform);
        _wgStaleRegions.Clear();
        foreach (var (grid, cached) in _wgWallRegions)
        {
            if (TerminatingOrDeleted(grid) || Transform(grid).MapUid != cached.Map)
                _wgStaleRegions.Add(grid);
            else if (cached.Map == map && cached.Region.Enlarged(1f).Contains(position))
                _wgStaleRegions.Add(grid);
        }

        foreach (var grid in _wgStaleRegions)
        {
            _wgWallRegions.Remove(grid);
        }
    }
}
