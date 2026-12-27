using Content.Server.Atmos.Components;

namespace Content.Server.Atmos.EntitySystems;

public sealed partial class AtmosphereSystem
{
    /// <summary>Adds the hole of every room on a grid that is venting into space now.</summary>
    public void WGVentingHoles(EntityUid grid, List<Vector2i> holes)
    {
        if (!_wgBreaches.TryGetValue(grid, out var breaches))
            return;

        foreach (var breach in breaches)
        {
            if (_gameTiming.CurTime - breach.Last <= WGBreachGap)
                holes.Add(breach.Hole);
        }
    }

    /// <summary>Adds up to <paramref name="max"/> of a grid's tiles with burning gas.</summary>
    public void WGBurningTiles(EntityUid grid, List<Vector2i> tiles, int max)
    {
        if (!TryComp<GridAtmosphereComponent>(grid, out var atmosphere))
            return;

        foreach (var tile in atmosphere.HotspotTiles)
        {
            if (tiles.Count >= max)
                return;

            tiles.Add(tile.GridIndices);
        }
    }
}
