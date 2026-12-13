using System.Numerics;
using Content.Shared._WG.Lattice;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;

namespace Content.Server._WG.Lattice;

/// <summary>Live beams: a standing beam burns foes and Monolith carriers on it.</summary>
public sealed partial class WGLatticeSystem
{
    private readonly Dictionary<EntityUid, TimeSpan> _nextBurn = new();
    private readonly HashSet<EntityUid> _burnable = new();

    /// <summary>Burns each foe or Scion ship on a standing beam whose next burn is due.</summary>
    private void UpdateBeams(TimeSpan now)
    {
        _burnable.Clear();
        _burnable.UnionWith(_foes);
        _burnable.UnionWith(_scionShips);

        foreach (var ship in _burnable)
        {
            if (TerminatingOrDeleted(ship) || _nextBurn.TryGetValue(ship, out var next) && now < next
                || !TryComp<MapGridComponent>(ship, out var grid) || Transform(ship).MapUid is not { } map
                || Disarmed(map) || !TryGetMapProfile(map, out var profile) || !LoadHex(map))
                continue;

            var armoury = profile.Armoury;
            var bounds = _transform.GetWorldMatrix(ship).TransformBox(grid.LocalAABB);
            if (NearestBeam(bounds, armoury.BeamWidth) is not { } from)
                continue;

            if (NearestTile((ship, grid), from) is not { } tile)
                continue;

            _nextBurn[ship] = now + TimeSpan.FromSeconds(armoury.BeamEvery);
            var mapId = Transform(ship).MapID;
            var hit = new MapCoordinates(tile, mapId);
            Smite(ship, hit, armoury.BeamShieldDamage, armoury.BeamFracture, "Default", armoury.BeamIntensity,
                armoury.BeamSlope, armoury.BeamMaxTile, null);
            RaiseNetworkEvent(new WGLatticeLanceEvent(mapId, from, new List<Vector2> { hit.Position }, WGLatticeLance.Lash), Filter.BroadcastMap(mapId));
            PlayAround(hit, armoury.Lash, 250f, 4f);
        }

        if (_nextBurn.Count > 64)
        {
            foreach (var ship in new List<EntityUid>(_nextBurn.Keys))
            {
                if (!_burnable.Contains(ship))
                    _nextBurn.Remove(ship);
            }
        }
    }

    /// <summary>How far from the anchors at its ends a beam starts to burn, in metres.</summary>
    private const float BeamEndClear = 150f;

    /// <summary>The point on the nearest standing beam within a distance of a box; the hex must be loaded.</summary>
    private Vector2? NearestBeam(Box2 bounds, float width)
    {
        Vector2? best = null;
        var nearest = width;
        for (var i = 0; i < _hexCorners.Count; i++)
        {
            if (!_hexUp[i])
                continue;

            var a = _hexCorners[i];
            var b = _hexCorners[(i + 1) % _hexCorners.Count];
            var length = Vector2.Distance(a, b);
            if (length <= BeamEndClear * 2f)
                continue;

            // Only the stretch clear of both anchors burns, so a hull reaching into it is measured from there.
            var clear = (b - a) / length * BeamEndClear;
            var distance = SegmentToBox(a + clear, b - clear, bounds, out var on);
            if (distance <= nearest)
            {
                nearest = distance;
                best = on;
            }
        }

        return best;
    }

    /// <summary>The world centre of a grid's standing tile nearest a world point, if it has any.</summary>
    private Vector2? NearestTile(Entity<MapGridComponent> grid, Vector2 world)
    {
        var local = Vector2.Transform(world, _transform.GetInvWorldMatrix(grid));
        Vector2? best = null;
        var nearest = float.MaxValue;
        foreach (var tile in _maps.GetAllTiles(grid, grid.Comp))
        {
            var centre = new Vector2(tile.GridIndices.X + 0.5f, tile.GridIndices.Y + 0.5f) * grid.Comp.TileSize;
            var distance = Vector2.DistanceSquared(centre, local);
            if (distance < nearest)
            {
                nearest = distance;
                best = centre;
            }
        }

        return best is { } found ? Vector2.Transform(found, _transform.GetWorldMatrix(grid)) : null;
    }

    /// <summary>The gap between a segment and a box, and the segment's point nearest it; 0 where they cross.</summary>
    private static float SegmentToBox(Vector2 a, Vector2 b, Box2 box, out Vector2 on)
    {
        // Clipped against the box: a segment that enters it is touching.
        var t0 = 0f;
        var t1 = 1f;
        var d = b - a;
        if (Clip(-d.X, a.X - box.Left, ref t0, ref t1) && Clip(d.X, box.Right - a.X, ref t0, ref t1)
            && Clip(-d.Y, a.Y - box.Bottom, ref t0, ref t1) && Clip(d.Y, box.Top - a.Y, ref t0, ref t1) && t0 <= t1)
        {
            on = a + d * t0;
            return 0f;
        }

        // Apart, the gap is from an end of the segment to the box or from a corner of the box to the segment.
        on = a;
        var best = Vector2.Distance(box.ClosestPoint(a), a);
        var end = Vector2.Distance(box.ClosestPoint(b), b);
        if (end < best)
        {
            best = end;
            on = b;
        }

        foreach (var corner in new[] { box.BottomLeft, box.BottomRight, box.TopLeft, box.TopRight })
        {
            var point = ClosestOnSegment(a, b, corner);
            var gap = Vector2.Distance(point, corner);
            if (gap < best)
            {
                best = gap;
                on = point;
            }
        }

        return best;
    }

    private static bool Clip(float p, float q, ref float t0, ref float t1)
    {
        if (p == 0f)
            return q >= 0f;

        var r = q / p;
        if (p < 0f)
            t0 = MathF.Max(t0, r);
        else
            t1 = MathF.Min(t1, r);

        return t0 <= t1;
    }

    private static Vector2 ClosestOnSegment(Vector2 a, Vector2 b, Vector2 point)
    {
        var line = b - a;
        var length = line.LengthSquared();
        if (length <= 0.0001f)
            return a;

        var t = Math.Clamp(Vector2.Dot(point - a, line) / length, 0f, 1f);
        return a + line * t;
    }

    private bool TryGetMapProfile(EntityUid map, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out WGLatticeProfilePrototype? profile)
    {
        profile = null;
        return TryComp<WGLatticeFieldComponent>(map, out var field) && _proto.TryIndex(field.Profile, out profile);
    }
}
