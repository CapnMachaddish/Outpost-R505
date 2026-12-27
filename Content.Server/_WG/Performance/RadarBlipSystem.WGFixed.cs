using Content.Shared._Mono.Radar;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server._Mono.Radar;

/// <summary>
/// The blips bolted to each grid, kept in one list per grid. Where a grid is gets read when a radar looks, so a ship
/// that jumps or changes map takes its blips along at once, with nothing to sort again.
/// </summary>
public sealed partial class RadarBlipSystem
{
    /// <summary>How far past its grid's tiles a bolted blip may sit, in metres.</summary>
    private const float WGBoltedOverhang = 2f;

    /// <summary>The blips bolted to one grid, and the furthest away any of them is seen from.</summary>
    private sealed class WGBoltedGrid(TransformComponent xform, MapGridComponent grid)
    {
        public readonly TransformComponent Xform = xform;
        public readonly MapGridComponent Grid = grid;
        public float MaxRange;
        public readonly List<WGEntry> Blips = new();
    }

    private readonly Dictionary<EntityUid, WGBoltedGrid> _wgBoltedGrids = new();

    /// <summary>Where each filed blip is filed, so one that is bolted down or comes loose is found without a search.</summary>
    private readonly Dictionary<EntityUid, WGEntry> _wgEntries = new();

    private GameTick _wgTidied = GameTick.Zero;

    /// <summary>Whether an entry no longer stands for a blip.</summary>
    private static bool WGGone(WGEntry entry)
    {
        return entry.Dropped || entry.Blip.LifeStage >= ComponentLifeStage.Stopping || entry.Physics.Deleted;
    }

    private void WGForgetEntry(WGEntry entry)
    {
        if (_wgEntries.TryGetValue(entry.Uid, out var filed) && filed == entry)
            _wgEntries.Remove(entry.Uid);
    }

    /// <summary>
    /// A blip bolted down or come loose is filed anew before the next answer. Every player holding blips of its grid gets
    /// the bolted ones looked at in that answer, or the client would draw the blip where it was as well as where it is.
    /// </summary>
    private void WGOnBlipAnchored(Entity<RadarBlipComponent> ent, ref AnchorStateChangedEvent args)
    {
        if (!_wgEntries.Remove(ent.Owner, out var entry))
            return;

        entry.Dropped = true;
        WGQueue(ent);
        if ((entry.Bolted ? entry.BoltedTo : args.Transform.GridUid) is not { } grid)
            return;

        foreach (var (session, sent) in _wgSentGrids)
        {
            if (sent.ContainsKey(grid))
                _wgLastBolted.Remove(session);
        }
    }

    /// <summary>Files a blip under the grid it is bolted to; false if it isn't bolted to one.</summary>
    private bool WGFileBolted(WGEntry entry)
    {
        if (!WGIsBolted(entry.Xform) || entry.Xform.GridUid is not { } grid)
            return false;

        if (!_wgBoltedGrids.TryGetValue(grid, out var bolted))
        {
            if (!TryComp<MapGridComponent>(grid, out var comp))
                return false;

            _wgBoltedGrids[grid] = bolted = new WGBoltedGrid(Transform(grid), comp);
        }

        bolted.MaxRange = MathF.Max(bolted.MaxRange, entry.Blip.MaxDistance);
        bolted.Blips.Add(entry);
        return true;
    }

    /// <summary>
    /// Drops the bolted blips that are gone, files anew any that left their grid unnoticed, and works out again how far
    /// off each grid's are seen from.
    /// </summary>
    private void WGTidyBolted()
    {
        _wgTidied = _wgTiming.CurTick;
        _wgMoved.Clear();
        foreach (var (grid, bolted) in _wgBoltedGrids)
        {
            var blips = bolted.Blips;
            var maxRange = 0f;
            for (var i = blips.Count - 1; i >= 0; i--)
            {
                var entry = blips[i];
                var gone = WGGone(entry);
                if (!gone && WGIsBolted(entry.Xform) && entry.Xform.GridUid == grid)
                {
                    maxRange = MathF.Max(maxRange, entry.Blip.MaxDistance);
                    continue;
                }

                blips[i] = blips[^1];
                blips.RemoveAt(blips.Count - 1);
                if (gone)
                    WGForgetEntry(entry);
                else
                    _wgMoved.Add(entry);
            }

            bolted.MaxRange = maxRange;
            if (blips.Count == 0)
                _wgBoltedGrids.Remove(grid);
        }

        foreach (var entry in _wgMoved)
        {
            WGFile(entry);
        }

        _wgMoved.Clear();
    }

    private void WGAddBoltedOnMap(MapId map)
    {
        foreach (var bolted in _wgBoltedGrids.Values)
        {
            if (bolted.Grid.Deleted || bolted.Xform.MapID != map)
                continue;

            for (var i = 0; i < bolted.Blips.Count; i++)
            {
                if (WGTryLive(bolted.Blips, i, map, out var blip) && !Paused(blip.Uid))
                    _wgOnMap.Add(blip);
            }
        }
    }

    private void WGAddBoltedInReach(MapId map)
    {
        foreach (var bolted in _wgBoltedGrids.Values)
        {
            if (bolted.Grid.Deleted || bolted.Xform.MapID != map)
                continue;

            var bounds = _xform.GetWorldMatrix(bolted.Xform).TransformBox(bolted.Grid.LocalAABB).Enlarged(WGBoltedOverhang);
            if (!WGBoxInReach(bounds, bolted.MaxRange))
                continue;

            for (var i = 0; i < bolted.Blips.Count; i++)
            {
                if (WGTryLive(bolted.Blips, i, map, out var blip)
                    && WGNearAnySource(blip.Position, blip.Blip.MaxDistance)
                    && !Paused(blip.Uid))
                    _wgInReach.Add(blip);
            }
        }
    }
}
