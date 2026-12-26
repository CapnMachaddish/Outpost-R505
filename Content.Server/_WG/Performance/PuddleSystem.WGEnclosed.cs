using Content.Server.Spreader;
using Content.Shared.Atmos;

namespace Content.Server.Fluids.EntitySystems;

/// <summary>Wakes the overflowing puddles that went to sleep with nowhere to go when a floor is laid beside them.</summary>
public sealed partial class PuddleSystem
{
    /// <summary>Puddles over their limit that had no free tile and no puddle beside them on their last turn.</summary>
    private readonly HashSet<EntityUid> _wgEnclosed = new();
    private readonly Dictionary<Vector2i, EntityUid> _wgEnclosedTiles = new();
    private readonly List<EntityUid> _wgGone = new();

    private void WGInitializeEnclosed()
    {
        SubscribeLocalEvent<TileChangedEvent>(OnWGTileChanged);
    }

    // Loading a grid or terrain changes tiles by the thousand, so this costs next to nothing where no puddle sleeps.
    private void OnWGTileChanged(ref TileChangedEvent ev)
    {
        if (_wgEnclosed.Count == 0)
            return;

        _wgEnclosedTiles.Clear();
        _wgGone.Clear();
        foreach (var uid in _wgEnclosed)
        {
            if (TerminatingOrDeleted(uid))
            {
                _wgGone.Add(uid);
                continue;
            }

            var xform = Transform(uid);
            if (xform.GridUid == ev.Entity.Owner)
                _wgEnclosedTiles[_map.TileIndicesFor(ev.Entity.Owner, ev.Entity.Comp, xform.Coordinates)] = uid;
        }

        foreach (var uid in _wgGone)
        {
            _wgEnclosed.Remove(uid);
        }

        if (_wgEnclosedTiles.Count == 0)
            return;

        foreach (var change in ev.Changes)
        {
            if (change.NewTile.IsEmpty)
                continue;

            for (var i = 0; i < Atmospherics.Directions; i++)
            {
                if (!_wgEnclosedTiles.Remove(change.GridIndices.Offset((AtmosDirection) (1 << i)), out var puddle))
                    continue;

                _wgEnclosed.Remove(puddle);
                EnsureComp<ActiveEdgeSpreaderComponent>(puddle);
            }
        }
    }
}
