using Content.Server.Atmos.Components;
using Content.Shared.Atmos;

namespace Content.Server.Atmos.EntitySystems;

public sealed partial class AtmosphereSystem
{
    /// <summary>A room of this many tiles or fewer with an exhaust in it is an exhaust chamber.</summary>
    private const int WGExhaustChamberTiles = 4;

    /// <summary>Adds the hole of every room on a grid that is venting into space now, but for gas dumped on purpose.</summary>
    public void WGVentingHoles(EntityUid grid, List<Vector2i> holes)
    {
        if (!_wgBreaches.TryGetValue(grid, out var breaches))
            return;

        foreach (var breach in breaches)
        {
            if (_gameTiming.CurTime - breach.Last <= WGBreachGap && !WGDumpsOnPurpose(grid, breach))
                holes.Add(breach.Hole);
        }
    }

    /// <summary>
    /// Whether a venting room only throws away what it is meant to: it has a passive vent or an injector, and is a chamber
    /// of a few tiles or half open to space or more, as plating outside a hull is. A larger room with an exhaust in it and
    /// a hole in its wall still counts as venting.
    /// </summary>
    private bool WGDumpsOnPurpose(EntityUid grid, WGBreach breach)
    {
        if (!WGIsExhaust(grid, breach))
            return false;

        var tiles = 0;
        var outer = 0;
        foreach (var tile in breach.Room)
        {
            if (tile.Space)
                continue;

            tiles++;
            if (WGBesideSpace(tile))
                outer++;
        }

        return tiles <= WGExhaustChamberTiles || outer * 2 >= tiles;
    }

    private static bool WGBesideSpace(TileAtmosphere tile)
    {
        for (var i = 0; i < Atmospherics.Directions; i++)
        {
            if (tile.AdjacentBits.IsFlagSet((AtmosDirection) (1 << i)) && tile.AdjacentTiles[i] is { Air: not null, Space: true })
                return true;
        }

        return false;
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
