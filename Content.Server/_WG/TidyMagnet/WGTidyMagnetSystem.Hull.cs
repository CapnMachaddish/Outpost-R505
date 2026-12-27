using System.Numerics;
using Content.Server.Atmos.Components;
using Content.Shared._WG.TidyMagnet;
using Content.Shared.Atmos;
using Content.Shared.Doors.Components;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Content.Shared.Tag;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.TidyMagnet;

/// <summary>The ship version: which tiles are the outside of the hull, and when the ship stands still enough to work.</summary>
public sealed partial class WGTidyMagnetSystem
{
    private static readonly ProtoId<TagPrototype> DiagonalTag = "Diagonal";

    private static readonly Vector2i[] Sides = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };

    private readonly Queue<Vector2i> _flood = new();
    private readonly HashSet<Vector2i> _open = new();
    private readonly HashSet<Vector2i> _walls = new();
    private readonly HashSet<Vector2i> _barriers = new();
    private List<Entity<MapGridComponent>> _grids = new();

    private void OnHullMapInit(Entity<WGHullTidyMagnetComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.LastMoved = _timing.CurTime;
    }

    /// <summary>Notes the last time the ship moved, spun or was jumping.</summary>
    private void WatchSpeed(WGHullTidyMagnetComponent hull, EntityUid grid, TimeSpan now)
    {
        var moving = TryComp<PhysicsComponent>(grid, out var body) &&
                     (body.LinearVelocity.LengthSquared() > hull.MaxSpeed * hull.MaxSpeed ||
                      MathF.Abs(body.AngularVelocity) > hull.MaxSpin);
        var jumping = TryComp<FTLComponent>(grid, out var ftl) && ftl.State is not (FTLState.Available or FTLState.Cooldown);
        if (moving || jumping)
            hull.LastMoved = now;
    }

    /// <summary>Why the ship's magnet has to wait, or null. A pass by hand skips the wait after moving, not the moving.</summary>
    private WGTidyMagnetStatus? HullStop(WGTidyMagnetComponent magnet, WGHullTidyMagnetComponent hull,
        TransformComponent xform, TimeSpan now)
    {
        if (hull.PassEnd is { } end && now >= end)
        {
            hull.PassEnd = null;
            if (!magnet.Settings.Enabled)
                return WGTidyMagnetStatus.Ready;
        }

        // On a planet the ground outside is no junkyard to clear, and the map itself is a grid.
        if (xform.MapUid is not { } map || HasComp<MapGridComponent>(map))
            return WGTidyMagnetStatus.NotInSpace;

        var wait = hull.PassEnd != null ? TimeSpan.Zero : TimeSpan.FromSeconds(magnet.Settings.StillSeconds);
        return now - hull.LastMoved < wait || hull.LastMoved == now ? WGTidyMagnetStatus.ShipMoving : null;
    }

    /// <summary>
    /// Draws the outside of the hull within reach: every tile that can be walked to from space without passing a wall,
    /// window or door, open or shut, and the walls beside them. A tile that was ever enclosed stays inside, so a breach
    /// doesn't lay a room open.
    /// </summary>
    private void MapOutside(Entity<WGTidyMagnetComponent, TransformComponent> ent, WGHullTidyMagnetComponent hull,
        Entity<MapGridComponent> grid, TimeSpan now)
    {
        hull.NextOutside = now + hull.OutsideAge;
        if (hull.MappedGrid != grid.Owner)
        {
            hull.MappedGrid = grid.Owner;
            hull.Inside.Clear();
        }

        hull.Outside.Clear();
        _flood.Clear();
        _open.Clear();
        _walls.Clear();
        _barriers.Clear();

        var bounds = grid.Comp.LocalAABB;
        var centre = _map.LocalToTile(grid, grid.Comp, ent.Comp2.Coordinates);
        var reach = (int) MathF.Ceiling(ent.Comp1.Settings.Reach) + 2;
        var left = Math.Max((int) MathF.Floor(bounds.Left) - 1, centre.X - reach);
        var bottom = Math.Max((int) MathF.Floor(bounds.Bottom) - 1, centre.Y - reach);
        var right = Math.Min((int) MathF.Ceiling(bounds.Right), centre.X + reach);
        var top = Math.Min((int) MathF.Ceiling(bounds.Top), centre.Y + reach);

        for (var x = left; x <= right; x++)
        {
            for (var y = bottom; y <= top; y++)
            {
                var tile = new Vector2i(x, y);
                NoteBarrier(grid, tile);
                if ((x == left || x == right || y == bottom || y == top) && IsEmptyTile(grid, tile) && _open.Add(tile))
                    _flood.Enqueue(tile);
            }
        }

        while (_flood.TryDequeue(out var tile))
        {
            foreach (var side in Sides)
            {
                var next = tile + side;
                if (next.X < left || next.X > right || next.Y < bottom || next.Y > top)
                    continue;

                if (_walls.Contains(next))
                    hull.Outside.Add(next);
                else if (!_barriers.Contains(next) && _open.Add(next))
                    _flood.Enqueue(next);
            }
        }

        for (var x = left; x <= right; x++)
        {
            for (var y = bottom; y <= top; y++)
            {
                var tile = new Vector2i(x, y);
                if (IsEmptyTile(grid, tile) || _walls.Contains(tile))
                    continue;

                if (!_open.Contains(tile))
                    hull.Inside.Add(tile);
                else if (!hull.Inside.Contains(tile))
                    hull.Outside.Add(tile);
            }
        }
    }

    private bool IsEmptyTile(Entity<MapGridComponent> grid, Vector2i tile)
    {
        return !_map.TryGetTileRef(grid, grid.Comp, tile, out var tileRef) || tileRef.Tile.IsEmpty;
    }

    /// <summary>Notes a tile that keeps space out: as a wall if items can be stuck on it from outside, else as a barrier.</summary>
    private void NoteBarrier(Entity<MapGridComponent> grid, Vector2i tile)
    {
        var anchored = _map.GetAnchoredEntities(grid, grid.Comp, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (!TryComp<AirtightComponent>(uid, out var airtight))
                continue;

            if (!HasComp<DoorComponent>(uid) &&
                (airtight.AirBlockedDirection == AtmosDirection.All || _tag.HasTag(uid.Value, DiagonalTag)))
                _walls.Add(tile);
            else
                _barriers.Add(tile);
        }

        // A door set into a wall's tile is still a way in.
        if (_barriers.Contains(tile))
            _walls.Remove(tile);
    }

    /// <summary>Whether an item is outside the ship: on the hull, or adrift close to it and to nothing else.</summary>
    private bool IsOutside(WGHullTidyMagnetComponent hull, Entity<MapGridComponent> grid, EntityUid item, bool onGrid,
        Vector2i tile, Vector2 position)
    {
        if (onGrid)
            return hull.Outside.Contains(tile) && OnBareFloor(grid, tile);

        // Over a hole in the floor of a room.
        if (hull.Inside.Contains(tile) || !NearHull(hull, tile, position))
            return false;

        // Beside a docked ship, a station, a wreck or a rock, it may be theirs or somebody may be working there.
        var place = _transform.GetMapCoordinates(item);
        _grids.Clear();
        _map.FindGridsIntersecting(place.MapId,
            Box2.CenteredAround(place.Position, new Vector2(hull.OtherGridRange * 2f)), ref _grids);
        foreach (var other in _grids)
        {
            if (other.Owner != grid.Owner)
                return false;
        }

        return true;
    }

    /// <summary>Whether a tile of the hull's outside is within the margin of a place.</summary>
    private static bool NearHull(WGHullTidyMagnetComponent hull, Vector2i tile, Vector2 position)
    {
        var steps = (int) MathF.Ceiling(hull.HullMargin);
        for (var x = tile.X - steps; x <= tile.X + steps; x++)
        {
            for (var y = tile.Y - steps; y <= tile.Y + steps; y++)
            {
                if (hull.Outside.Contains(new Vector2i(x, y)) &&
                    Vector2.DistanceSquared(position, Vector2.Clamp(position, new Vector2(x, y), new Vector2(x + 1, y + 1))) <=
                    hull.HullMargin * hull.HullMargin)
                    return true;
            }
        }

        return false;
    }

    /// <summary>Whether somebody is inside the ship, where the magnet working outside doesn't concern them.</summary>
    private bool IsAboard(WGHullTidyMagnetComponent? hull, Entity<MapGridComponent> grid, EntityUid person)
    {
        if (hull == null || Transform(person).GridUid != grid.Owner)
            return false;

        var tile = _map.WorldToLocal(grid, grid.Comp, _transform.GetWorldPosition(person)).Floored();
        return !hull.Outside.Contains(tile);
    }
}
