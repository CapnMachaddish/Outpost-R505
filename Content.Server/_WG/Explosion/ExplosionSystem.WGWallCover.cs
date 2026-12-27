using System.Numerics;
using Content.Shared._WG.CCVar;
using Content.Shared.Atmos;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Doors.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server.Explosion.EntitySystems;

/// <summary>
/// Cover behind a wall that outlasts a blast. A blast goes no further than such a wall, but it does hit the wall's own
/// tile, and everything touching that tile with it, someone leaning on the wall's far side included. They take a share.
/// </summary>
public sealed partial class ExplosionSystem
{
    /// <summary>How far off the middle of a wall's tile, in tiles, a blast in it has to be to count as on that side.</summary>
    private const float WgBurstSide = 0.25f;

    private float _wgWallShare = 1f;

    /// <summary>What touches the tile being processed from another tile, held until the tile's walls are settled.</summary>
    private readonly List<(EntityUid Uid, TransformComponent Xform)> _wgTouching = new();

    /// <summary>What of it is left for the blast to hit on its own tile.</summary>
    private readonly List<EntityUid> _wgOwnTile = new();

    /// <summary>The tiles of a grid a blast hits: a full explosion's flood, or a bullet-sized blast's centre and sides.</summary>
    internal readonly record struct WGBlastReach(ExplosionGridTileFlood? Flood, Vector2i Center = default, int Hits = 0)
    {
        public bool Contains(Vector2i tile)
        {
            if (Flood != null)
                return Flood.WgHits(tile);

            for (var i = 0; i < WGMicroOffsets.Length; i++)
            {
                if ((Hits & (1 << i)) != 0 && Center + WGMicroOffsets[i] == tile)
                    return true;
            }

            return false;
        }

        /// <summary>Whether the blast is past a tile already, so what moved onto it since is left out there.</summary>
        public bool Passed(Vector2i tile)
        {
            return Flood != null && Flood.WgDone.Contains(tile);
        }
    }

    private void InitializeWallCover()
    {
        SubscribeLocalEvent<GodmodeComponent, ComponentStartup>(OnWgGodmodeStartup);
        SubscribeLocalEvent<GodmodeComponent, ComponentShutdown>(OnWgGodmodeShutdown);
        Subs.CVar(_cfg, ShipCombatCVars.ExplosionWallShare, value => _wgWallShare = float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : 1f, true);
    }

    private void OnWgGodmodeStartup(Entity<GodmodeComponent> ent, ref ComponentStartup args)
    {
        WgRefreshBlocker(ent);
    }

    private void OnWgGodmodeShutdown(Entity<GodmodeComponent> ent, ref ComponentShutdown args)
    {
        WgRefreshBlocker(ent);
    }

    /// <summary>Whether godmode keeps something from breaking; not while it is being taken off.</summary>
    private bool WgInGodmode(EntityUid uid)
    {
        return TryComp<GodmodeComponent>(uid, out var godmode) && godmode.LifeStage < ComponentLifeStage.Stopping;
    }

    /// <summary>Works out again what blast a wall or door withstands, once godmode is put on it or taken off.</summary>
    private void WgRefreshBlocker(EntityUid uid)
    {
        if (TerminatingOrDeleted(uid)
            || LifeStage(uid) < EntityLifeStage.Initialized
            || !_airtightQuery.TryGetComponent(uid, out var airtight)
            || !airtight.AirBlocked)
        {
            return;
        }

        var xform = Transform(uid);
        if (xform.Anchored && xform.GridUid is { } gridUid && TryComp<MapGridComponent>(gridUid, out var grid))
            UpdateAirtightMap(gridUid, grid, _map.CoordinatesToTile(gridUid, grid, xform.Coordinates));
    }

    /// <summary>Holds back an entity that only touches the tile being processed. False when its middle is on the tile.</summary>
    private bool WgHoldTouching(Entity<MapGridComponent> grid, Vector2i tile, EntityUid uid, TransformComponent xform)
    {
        if (_wgWallShare >= 1f || WgTileUnder(grid, xform) == tile)
            return false;

        _wgTouching.Add((uid, xform));
        return true;
    }

    /// <summary>
    /// Whether something airtight holds nothing but air: no body collides with it and no damage breaks it, as with a fan.
    /// It says nothing about how strong the door or wall sharing its tile is.
    /// </summary>
    private bool WgOnlyHoldsAir(EntityUid uid)
    {
        return !_damageableQuery.HasComp(uid) && !IsBlockingTurf(uid);
    }

    /// <summary>Whether a wall or a closed door stood on the tile before the blast and still does.</summary>
    private bool WgOutlasted(EntityUid uid, HashSet<EntityUid> processed)
    {
        return _wgTouching.Count > 0 && processed.Contains(uid) && (IsBlockingTurf(uid) || WgClosedDoor(uid));
    }

    /// <summary>Whether something is a closed door that seals its whole tile, as an airlock is and a windoor isn't.</summary>
    private bool WgClosedDoor(EntityUid uid)
    {
        return HasComp<DoorComponent>(uid)
               && !EntityManager.IsQueuedForDeletion(uid)
               && _airtightQuery.TryGetComponent(uid, out var airtight)
               && airtight.AirBlocked
               && airtight.AirBlockedDirection == AtmosDirection.All
               && _physicsQuery.TryGetComponent(uid, out var body)
               && body.CanCollide
               && body.Hard;
    }

    /// <summary>
    /// Processes what was held back. With no wall left standing it takes the tile's full effect. Behind one that stands,
    /// it is left to its own tile if the blast has yet to hit that, and takes the full effect if it stepped there after the
    /// blast did. Otherwise it takes the share: of the damage and the fire, and of the throw as much as that share of the
    /// blast would throw it.
    /// </summary>
    private void WgSettleTouching(Entity<MapGridComponent> grid,
        Vector2i tile,
        bool standing,
        WGBlastReach reach,
        float throwForce,
        DamageSpecifier damage,
        MapCoordinates epicenter,
        string id,
        float? fireStacks,
        EntityUid? cause)
    {
        if (_wgTouching.Count == 0)
            return;

        var burst = standing ? WgBurstOffset(grid, tile, epicenter) : Vector2.Zero;
        DamageSpecifier? covered = null;
        foreach (var (uid, xform) in _wgTouching)
        {
            if (TerminatingOrDeleted(uid))
                continue;

            var full = !standing;
            if (standing)
            {
                var own = WgTileUnder(grid, xform);
                var reached = reach.Contains(own);
                if (reached && !reach.Passed(own))
                {
                    _wgOwnTile.Add(uid);
                    continue;
                }

                // Off the grid's edge nothing says whether the blast went round, so it stays as it was. A blast inside
                // the wall's own tile, as a shell bursting on its face is, has nothing between it and that side.
                full = reached
                       || !_map.TryGetTileRef(grid, grid.Comp, own, out var tileRef)
                       || tileRef.Tile.IsEmpty
                       || Vector2.Dot(burst, Vector2.Normalize((Vector2) (own - tile))) > WgBurstSide;
            }

            if (full)
            {
                ProcessEntity(uid, epicenter, damage, throwForce, id, xform, fireStacks, cause);
                continue;
            }

            if (_wgWallShare <= 0f)
                continue;

            covered ??= damage * _wgWallShare;
            ProcessEntity(uid, epicenter, covered, throwForce * MathF.Sqrt(_wgWallShare), id, xform, fireStacks * _wgWallShare, cause);
        }

        _wgTouching.Clear();
    }

    /// <summary>Lets the blast's other tiles hit what was left to them.</summary>
    private void WgReleaseToOwnTile(HashSet<EntityUid> processed)
    {
        foreach (var uid in _wgOwnTile)
            processed.Remove(uid);

        _wgOwnTile.Clear();
    }

    /// <summary>Where in a tile the blast went off, from the tile's middle in tiles; zero when it was elsewhere.</summary>
    private Vector2 WgBurstOffset(Entity<MapGridComponent> grid, Vector2i tile, MapCoordinates epicenter)
    {
        var local = Vector2.Transform(epicenter.Position, _transformSystem.GetInvWorldMatrix(grid.Owner)) / grid.Comp.TileSize;
        return local.Floored() == tile ? local - tile - new Vector2(0.5f, 0.5f) : Vector2.Zero;
    }

    /// <summary>The grid tile under an entity's middle.</summary>
    private Vector2i WgTileUnder(Entity<MapGridComponent> grid, TransformComponent xform)
    {
        var local = xform.ParentUid == grid.Owner
            ? xform.LocalPosition
            : Vector2.Transform(_transformSystem.GetWorldPosition(xform), _transformSystem.GetInvWorldMatrix(grid.Owner));
        return (local / grid.Comp.TileSize).Floored();
    }
}
