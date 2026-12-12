using System.Linq;
using System.Numerics;
using Content.Shared._WG.Lattice;
using Robust.Shared.Spawners;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Server._WG.Lattice;

/// <summary>The anchor's aimed fire: painted strikes and the Hymnbreaker.</summary>
public sealed partial class WGLatticeSystem
{
    #region Painted strikes

    /// <summary>Paints the strike's marks on the target, fixed in space where its hull is now.</summary>
    private void PaintStrike(EntityUid station, WGLatticeAnchorStationComponent comp, TransformComponent xform,
        WGLatticeArmoury armoury, EntityUid target, TimeSpan now)
    {
        if (!TryComp<MapGridComponent>(target, out var grid) || !InReach(target, xform, armoury.StrikeRange))
            return;

        var tiles = _maps.GetAllTiles(target, grid).Select(t => t.GridIndices).ToList();
        if (tiles.Count == 0)
            return;

        comp.NextStrike = now + TimeSpan.FromSeconds(armoury.StrikeEvery + armoury.StrikeCharge);
        comp.StrikeAt = now + TimeSpan.FromSeconds(armoury.StrikeCharge);
        comp.StrikeTarget = target;

        var centres = new List<Vector2i>();
        var aboard = Aboard(target).ToList();
        if (aboard.Count > 0)
            centres.Add(_maps.TileIndicesFor(target, grid, Transform(_random.Pick(aboard)).Coordinates));

        while (centres.Count < armoury.StrikePatches)
            centres.Add(_random.Pick(tiles));

        foreach (var centre in centres)
        {
            var at = _transform.ToMapCoordinates(_maps.GridTileToLocal(target, grid, centre));
            comp.Marks.Add(SpawnMark(comp, at, armoury.StrikeCharge, false));
        }

        WarnAboard(target, "wg-lattice-strike-painted");
        PlayAround(_transform.GetMapCoordinates(target), armoury.StrikeChargeSound, 350f, 6f);
    }

    /// <summary>Strikes each mark once charged, hitting whatever of the target still lies under it.</summary>
    private void UpdateStrikes(EntityUid station, WGLatticeAnchorStationComponent comp, TransformComponent xform,
        WGLatticeArmoury armoury, TimeSpan now)
    {
        if (comp.StrikeAt is not { } fireAt || now < fireAt)
            return;

        comp.StrikeAt = null;
        var from = _transform.GetMapCoordinates(Exists(comp.Core) ? comp.Core : station);
        var to = new List<Vector2>();
        foreach (var mark in comp.Marks)
        {
            if (TerminatingOrDeleted(mark))
                continue;

            var at = _transform.GetMapCoordinates(mark);
            QueueDel(mark);
            if (at.MapId != from.MapId)
                continue;

            to.Add(at.Position);
            // Only the target's hull under a mark is struck.
            if (comp.StrikeTarget is not { } target || !_maps.TryFindGridAt(at, out var hull, out _) || hull != target)
                continue;

            Smite(target, at, armoury.StrikeShieldDamage, armoury.StrikeFracture, "Default", armoury.StrikeIntensity,
                armoury.StrikeSlope, armoury.StrikeMaxTile, comp.Core);
        }

        comp.Marks.Clear();
        comp.StrikeTarget = null;
        if (to.Count == 0)
            return;

        RaiseNetworkEvent(new WGLatticeLanceEvent(from.MapId, from.Position, to, WGLatticeLance.Strike), Filter.BroadcastMap(from.MapId));
        PlayAround(new MapCoordinates(to[0], from.MapId), armoury.StrikeFire, 450f, 6f);
        PlayAround(from, armoury.StrikeFire, 300f, 2f);
    }

    /// <summary>Places a mark whose tethers run from the core; it burns out a moment after it fires.</summary>
    private EntityUid SpawnMark(WGLatticeAnchorStationComponent comp, MapCoordinates at, float charge, bool heavy)
    {
        var uid = Spawn(MarkProto, at);
        // Spawning over a hull parents to it; a painted strike's mark stays fixed in space so a ship can move off it.
        if (!heavy && _maps.TryGetMap(at.MapId, out var map))
            _transform.SetCoordinates(uid, new EntityCoordinates(map.Value, at.Position));

        var mark = EnsureComp<WGLatticeMarkComponent>(uid);
        mark.Source = Exists(comp.Core) ? comp.Core : null;
        mark.FireAt = _timing.CurTime + TimeSpan.FromSeconds(charge);
        mark.ChargeSeconds = charge;
        mark.Heavy = heavy;
        Dirty(uid, mark);
        EnsureComp<TimedDespawnComponent>(uid).Lifetime = charge + 2f;
        return uid;
    }

    /// <summary>Whether a grid is on the station's map and within a range of it.</summary>
    private bool InReach(EntityUid grid, TransformComponent xform, float range)
    {
        var gridXform = Transform(grid);
        return gridXform.MapID == xform.MapID
               && Vector2.Distance(_transform.GetWorldPosition(gridXform), _transform.GetWorldPosition(xform)) <= range;
    }

    #endregion

    #region Hymnbreaker

    /// <summary>Marks the Hymnbreaker's next target, and fires once the mark has charged.</summary>
    private void UpdateHymn(EntityUid station, WGLatticeAnchorStationComponent comp, TransformComponent xform,
        WGLatticeProfilePrototype profile, TimeSpan now)
    {
        var armoury = profile.Armoury;
        if (comp.HymnAt is { } fireAt)
        {
            if (now >= fireAt)
                FireHymn(station, comp, xform, armoury);

            return;
        }

        if (now < comp.NextHymn || HymnTarget(comp, xform, armoury) is not { } target)
            return;

        var grid = Comp<MapGridComponent>(target);
        comp.NextHymn = now + TimeSpan.FromSeconds(armoury.HymnEvery + armoury.HymnCharge);
        comp.HymnAt = now + TimeSpan.FromSeconds(armoury.HymnCharge);
        comp.HymnTarget = target;
        // It follows the hull: only a shield stops it.
        var mark = SpawnMark(comp, _transform.GetMapCoordinates(target), armoury.HymnCharge, true);
        _transform.SetCoordinates(mark, HullPoint((target, grid)));
        comp.HymnMark = mark;
        WarnAboard(target, "wg-lattice-hymn-marked");
        PlayAround(_transform.GetMapCoordinates(target), armoury.HymnChargeSound, 500f, 8f);
    }

    /// <summary>The Hymnbreaker's target: the nearest Monolith carrier, else the largest worthwhile foe.</summary>
    private EntityUid? HymnTarget(WGLatticeAnchorStationComponent comp, TransformComponent xform, WGLatticeArmoury armoury)
    {
        EntityUid? best = null;
        var nearest = float.MaxValue;
        foreach (var ship in _scionShips)
        {
            if (!InReach(ship, xform, armoury.HymnRange))
                continue;

            var distance = Vector2.Distance(_transform.GetWorldPosition(ship), _transform.GetWorldPosition(xform));
            if (distance < nearest)
            {
                nearest = distance;
                best = ship;
            }
        }

        if (best != null)
            return best;

        var largest = armoury.HymnMinTiles - 1;
        foreach (var ship in _foes)
        {
            if (TerminatingOrDeleted(ship) || !TryComp<MapGridComponent>(ship, out var grid) || !InReach(ship, xform, armoury.HymnRange))
                continue;

            var tiles = _maps.GetAllTiles(ship, grid).Count();
            if (tiles > largest && Crewed(ship))
            {
                largest = tiles;
                best = ship;
            }
        }

        return best;
    }

    /// <summary>Fires the Hymnbreaker into its mark: the shield pays first, and a Ward is cracked hard.</summary>
    private void FireHymn(EntityUid station, WGLatticeAnchorStationComponent comp, TransformComponent xform, WGLatticeArmoury armoury)
    {
        comp.HymnAt = null;
        var mark = comp.HymnMark;
        var target = comp.HymnTarget;
        comp.HymnMark = null;
        comp.HymnTarget = null;
        if (mark is not { } spot || TerminatingOrDeleted(spot))
            return;

        var at = _transform.GetMapCoordinates(spot);
        QueueDel(spot);
        var from = _transform.GetMapCoordinates(Exists(comp.Core) ? comp.Core : station);
        if (target is not { } ship || TerminatingOrDeleted(ship) || at.MapId != from.MapId || !InReach(ship, xform, armoury.HymnRange))
            return;

        Smite(ship, at, armoury.HymnShieldDamage, armoury.HymnFracture, "Default", armoury.HymnIntensity, armoury.HymnSlope,
            armoury.HymnMaxTile, comp.Core);
        RaiseNetworkEvent(new WGLatticeLanceEvent(from.MapId, from.Position, new List<Vector2> { at.Position }, WGLatticeLance.Hymn),
            Filter.BroadcastMap(from.MapId));
        PlayAround(at, armoury.HymnFire, 900f, 9f);
        PlayAround(from, armoury.HymnFire, 400f, 6f);
    }

    #endregion
}
