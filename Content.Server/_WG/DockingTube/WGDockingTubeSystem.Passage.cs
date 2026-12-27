using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Content.Shared._Crescent.ShipShields;
using Content.Shared._WG.DockingTube;
using Content.Shared._WG.AsteroidMining;
using Content.Shared._WG.Shuttles;
using Content.Shared.Fluids.Components;
using Content.Shared.Ghost;
using Content.Shared.IdentityManagement;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Projectiles;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.DockingTube;

// The tiles and pieces of a passage: what is in their way, what is in them, and putting them down and taking them up.
public sealed partial class WGDockingTubeSystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>Room left between the passage and another hull, in tiles, so extending never pushes a ship.</summary>
    private const float HullClearance = 0.1f;

    /// <summary>Width of a tile in which a thing counts as being on it.</summary>
    private const float TileReach = 0.9f;

    private readonly HashSet<EntityUid> _found = new();
    private List<Entity<MapGridComponent>> _near = new();

    /// <summary>Where a housing stands and which way its passage goes, on its grid.</summary>
    private readonly record struct Mount(EntityUid Grid, MapGridComponent GridComp, Vector2i Base, Vector2i Outward, Angle Rotation)
    {
        /// <summary>The passage's nth tile, counted from 1. 0 is the housing's own.</summary>
        public Vector2i Tile(int index) => Base + Outward * index;
    }

    private bool TryGetMount(EntityUid tube, out Mount mount)
    {
        mount = default;
        var xform = Transform(tube);
        if (!xform.Anchored || xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var comp))
            return false;

        mount = new Mount(grid, comp, _maps.TileIndicesFor(grid, comp, xform.Coordinates),
            xform.LocalRotation.GetCardinalDir().ToIntVec(), xform.LocalRotation);
        return true;
    }

    /// <summary>What ends the passage short of a tile: a hull, or something fixed in space. Null when there is nothing.</summary>
    private string? FindBlocker(Mount mount, Vector2i tile)
    {
        if (HasFloor(mount.GridComp, tile))
            return Loc.GetString("wg-docking-tube-what-own-hull");

        var mapId = Transform(mount.Grid).MapID;
        var center = _maps.GridTileToWorld(mount.Grid, mount.GridComp, tile).Position;
        var rotation = _transform.GetWorldRotation(mount.Grid);

        _near.Clear();
        _maps.FindGridsIntersecting(mapId, Area(1f + HullClearance * 2f), ref _near, approx: false, includeMap: false);
        foreach (var grid in _near)
        {
            if (grid.Owner != mount.Grid)
                return Loc.GetString(HasComp<WGAsteroidGridVisualsComponent>(grid) ? "wg-docking-tube-what-asteroid" : "wg-docking-tube-what-other-hull");
        }

        foreach (var uid in _lookup.GetEntitiesIntersecting(mapId, Area(TileReach), LookupFlags.Static | LookupFlags.Sundries))
        {
            if (Transform(uid).ParentUid != mount.Grid && IsFixed(uid))
                return Describe(uid);
        }

        return null;

        Box2Rotated Area(float size) => new(Box2.CenteredAround(center, new Vector2(size, size)), rotation, center);
    }

    /// <summary>The people and things adrift on a tile the passage is about to take.</summary>
    private List<EntityUid> FindLoose(Mount mount, Vector2i tile)
    {
        var loose = new List<EntityUid>();
        var xform = Transform(mount.Grid);
        var center = _maps.GridTileToWorld(mount.Grid, mount.GridComp, tile).Position;
        var area = new Box2Rotated(Box2.CenteredAround(center, new Vector2(TileReach, TileReach)), _transform.GetWorldRotation(mount.Grid), center);
        foreach (var uid in _lookup.GetEntitiesIntersecting(xform.MapID, area, LookupFlags.Dynamic | LookupFlags.Sundries))
        {
            // What stands on the ship itself only leans over the edge, and what someone sits in or carries goes with it.
            if (Transform(uid).ParentUid == xform.MapUid && IsLoose(uid))
                loose.Add(uid);
        }

        return loose;
    }

    /// <summary>The first person or thing inside a run of the passage's tiles, or null.</summary>
    private string? FirstInside(Mount mount, int from, int to)
    {
        foreach (var uid in Inside(mount, from, to))
        {
            if (Transform(uid).Anchored ? !HasComp<PuddleComponent>(uid) : IsLoose(uid))
                return Describe(uid);
        }

        return null;
    }

    /// <summary>Everything that stands or lies on a run of the passage's tiles, other than the passage.</summary>
    private List<EntityUid> Inside(Mount mount, int from, int to)
    {
        var inside = new List<EntityUid>();
        for (var i = from; i <= to; i++)
        {
            var tile = mount.Tile(i);
            _found.Clear();
            _lookup.GetLocalEntitiesIntersecting(mount.Grid, tile, _found, 0f, LookupFlags.Uncontained, mount.GridComp);
            foreach (var uid in _found)
            {
                var xform = Transform(uid);
                if (xform.ParentUid == mount.Grid
                    && !HasComp<WGDockingTubePartComponent>(uid)
                    && _maps.TileIndicesFor(mount.Grid, mount.GridComp, xform.Coordinates) == tile)
                    inside.Add(uid);
            }
        }

        return inside;
    }

    /// <summary>Whether someone stands on the ship itself, not outside it or in its passage.</summary>
    private bool IsAboard(EntityUid user, Entity<WGDockingTubeComponent> ent)
    {
        if (!TryGetMount(ent, out var mount) || Transform(user).GridUid != mount.Grid)
            return false;

        var tile = _maps.TileIndicesFor(mount.Grid, mount.GridComp, _transform.GetMoverCoordinates(user));
        for (var i = 1; i <= ent.Comp.Sections.Count; i++)
        {
            if (mount.Tile(i) == tile)
                return false;
        }

        return true;
    }

    /// <summary>Whether something solid stands fixed in space with no hull under it.</summary>
    private bool IsFixed(EntityUid uid)
    {
        return !HasComp<GhostComponent>(uid) && !HasComp<ShipShieldComponent>(uid) && !HasComp<MapGridComponent>(uid)
               && TryComp<PhysicsComponent>(uid, out var body) && body is { CanCollide: true, Hard: true, BodyType: BodyType.Static };
    }

    /// <summary>Whether something unanchored counts as a person or a thing, rather than a ghost, a shot or an effect.</summary>
    private bool IsLoose(EntityUid uid)
    {
        if (HasComp<GhostComponent>(uid) || HasComp<ProjectileComponent>(uid) || HasComp<ShipShieldComponent>(uid) || HasComp<MapGridComponent>(uid))
            return false;

        return HasComp<MobStateComponent>(uid)
               || HasComp<ItemComponent>(uid)
               || TryComp<PhysicsComponent>(uid, out var body) && body.CanCollide && body.BodyType != BodyType.Static;
    }

    /// <summary>What to call something in the way. Things go by their kind, as a card's own name tells whose it is.</summary>
    private string Describe(EntityUid uid)
    {
        return HasComp<MobStateComponent>(uid) ? Identity.Name(uid, EntityManager) : Prototype(uid)?.Name ?? Name(uid);
    }

    private bool HasFloor(MapGridComponent grid, Vector2i tile)
    {
        return _maps.TryGetTile(grid, tile, out var there) && !there.IsEmpty;
    }

    /// <summary>Whether hull stands beside or ahead of the passage where there was none when it was laid.</summary>
    private bool IsBuiltOnto(WGDockingTubeComponent comp, Mount mount)
    {
        for (var i = 1; i <= comp.Sections.Count; i++)
        {
            if (FindHullBeside(mount, i).Exists(tile => !comp.HullBeside.Contains(tile)))
                return true;
        }

        return false;
    }

    /// <summary>Hull tiles on both sides of one of the passage's tiles and ahead of it. Another tube's passage is none.</summary>
    private List<Vector2i> FindHullBeside(Mount mount, int index)
    {
        var tile = mount.Tile(index);
        var side = new Vector2i(-mount.Outward.Y, mount.Outward.X);
        var hull = new List<Vector2i> { tile + side, tile - side, tile + mount.Outward };
        hull.RemoveAll(at => !_maps.TryGetTile(mount.GridComp, at, out var there) || there.IsEmpty || _styles.IsFloor(there));
        return hull;
    }

    /// <summary>Lays one more tile, with the port on it.</summary>
    private void AddSection(Entity<WGDockingTubeComponent> ent, Mount mount, int index)
    {
        _maps.SetTile(mount.Grid, mount.GridComp, mount.Tile(index), new Tile(_styles.GetFloor(_styles.GetStyle(ent))));
        if (ent.Comp.Sections.Count > 0)
            _styles.SetPiece(ent.Comp.Sections[^1], WGDockingTubePiece.Section);

        ent.Comp.HullBeside.UnionWith(FindHullBeside(mount, index));
        ent.Comp.Sections.Add(SpawnPart(ent, mount, index, ent.Comp.Section, WGDockingTubePiece.End));
        _out.Add(ent);
        if (ent.Comp.FittedPort == null)
            ent.Comp.FittedPort = SpawnPart(ent, mount, index, ent.Comp.Port, WGDockingTubePiece.Port);
        else
            MovePort(ent, mount, index);

        _portsChanged = true;
    }

    /// <summary>Moves the port on to a tile just laid. It is never docked then.</summary>
    private void MovePort(Entity<WGDockingTubeComponent> ent, Mount mount, int index)
    {
        if (ent.Comp.FittedPort is not { } port || TerminatingOrDeleted(port))
            return;

        var xform = Transform(port);
        _transform.Unanchor(port, xform, false);
        _transform.SetCoordinates(port, xform, _maps.GridTileToLocal(mount.Grid, mount.GridComp, mount.Tile(index)), mount.Rotation);
        _transform.AnchorEntity(port, xform);
        _portsChanged = true;
    }

    private EntityUid SpawnPart(EntityUid tube, Mount mount, int index, EntProtoId proto, WGDockingTubePiece piece)
    {
        var part = SpawnAttachedTo(proto, _maps.GridTileToLocal(mount.Grid, mount.GridComp, mount.Tile(index)), rotation: mount.Rotation);
        EnsureComp<WGDockingTubePartComponent>(part).Tube = tube;
        _styles.Fit(part, tube, piece);
        return part;
    }

    /// <summary>Takes up the last tile. The port is then on the one before it, if there is one.</summary>
    private void RemoveLastSection(Entity<WGDockingTubeComponent> ent, Mount mount)
    {
        var index = ent.Comp.Sections.Count;

        // A new port rather than the old one moved: a client can hear that the floor under it is gone before it hears of a
        // move, and an anchored entity can't be brought back from that.
        if (ent.Comp.FittedPort is { } port)
        {
            ent.Comp.FittedPort = null;
            Del(port);
        }

        if (index > 1)
        {
            ent.Comp.FittedPort = SpawnPart(ent, mount, index - 1, ent.Comp.Port, WGDockingTubePiece.Port);
            _styles.SetPiece(ent.Comp.Sections[index - 2], WGDockingTubePiece.End);
        }

        var section = ent.Comp.Sections[index - 1];
        ent.Comp.Sections.RemoveAt(index - 1);
        if (!TerminatingOrDeleted(section))
            Del(section);

        if (ent.Comp.Sections.Count == 0)
            _out.Remove(ent);

        LiftFloor(mount.Grid, mount.GridComp, new List<Vector2i> { mount.Tile(index) });
    }

    /// <summary>
    /// Takes up those of the given tiles that are passage floor. The engine casts off whoever and whatever is on them.
    /// </summary>
    private void LiftFloor(EntityUid grid, MapGridComponent gridComp, List<Vector2i> tiles)
    {
        var lift = new List<(Vector2i, Tile)>(tiles.Count);
        foreach (var tile in tiles)
        {
            if (_maps.TryGetTile(gridComp, tile, out var there) && _styles.IsFloor(there))
                lift.Add((tile, Tile.Empty));
        }

        if (lift.Count == 0)
            return;

        _maps.SetTiles(grid, gridComp, lift);
        if (TerminatingOrDeleted(grid))
            return;

        // The helm's hull readout remembers every tile it has seen, and would count these as damage.
        foreach (var (tile, _) in lift)
        {
            var ev = new WGHullTileDeconstructedEvent(tile);
            RaiseLocalEvent(grid, ref ev);
        }
    }

    /// <summary>Takes up all the passage floor on a grid that no standing tube has a claim to.</summary>
    private void SweepFloor(EntityUid grid)
    {
        if (TerminatingOrDeleted(grid) || !TryComp<MapGridComponent>(grid, out var gridComp))
            return;

        var claimed = new HashSet<Vector2i>();
        foreach (var uid in _out)
        {
            if (!TryComp<WGDockingTubeComponent>(uid, out var comp) || !TryGetMount(uid, out var mount) || mount.Grid != grid)
                continue;

            for (var i = 1; i <= comp.Sections.Count; i++)
            {
                claimed.Add(mount.Tile(i));
            }
        }

        var orphans = new List<Vector2i>();
        foreach (var tile in _maps.GetAllTiles(grid, gridComp))
        {
            if (_styles.IsFloor(tile.Tile) && !claimed.Contains(tile.GridIndices))
                orphans.Add(tile.GridIndices);
        }

        LiftFloor(grid, gridComp, orphans);
    }
}
