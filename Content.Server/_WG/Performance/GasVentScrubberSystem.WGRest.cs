using Content.Server.Atmos.Components;
using Content.Server.Atmos.Piping.Unary.Components;
using Content.Server.NodeContainer.Nodes;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Atmos.Piping.Unary.Components;

namespace Content.Server.Atmos.Piping.Unary.EntitySystems;

public sealed partial class GasVentScrubberSystem
{
    /// <summary>
    /// Scrubs as upstream does, but skips air with nothing to take out and wakes the tile only when gas moved. False when
    /// resting is off, for upstream's own pass to run.
    /// </summary>
    private bool WGScrubResting(
        Entity<GasVentScrubberComponent> ent,
        Entity<GridAtmosphereComponent?, GasTileOverlayComponent?> grid,
        Entity<MapAtmosphereComponent?>? map,
        Vector2i position,
        float timeDelta,
        PipeNode outlet)
    {
        if (!_atmosphereSystem.WGIdleDevicesRest)
            return false;

        var moved = WGScrubTile(ent.Comp, _atmosphereSystem.GetTileMixture(grid, map, position), timeDelta, outlet);
        if (ent.Comp.WideNet)
        {
            var enumerator = _atmosphereSystem.GetAdjacentTileMixtures((grid.Owner, grid.Comp1), position);
            while (enumerator.MoveNext(out var adjacent))
            {
                moved += WGScrubTile(ent.Comp, adjacent, timeDelta, outlet);
            }
        }

        _atmosphereSystem.WGWakeTile(ent.Owner, grid, map, moved);
        return true;
    }

    /// <summary>Scrubs one tile's air; returns roughly how many moles left it.</summary>
    private float WGScrubTile(GasVentScrubberComponent scrubber, GasMixture? air, float timeDelta, PipeNode outlet)
    {
        if (air == null)
            return 0f;

        var available = 0f;
        if (scrubber.PumpDirection == ScrubberPumpDirection.Scrubbing)
        {
            foreach (var gas in scrubber.FilterGases)
            {
                available += air.GetMoles(gas);
            }
        }
        else
        {
            available = air.TotalMoles;
        }

        if (available <= Atmospherics.GasMinMoles)
            return 0f;

        // Refused when the pipe it fills is at its limit.
        var rate = scrubber.TransferRate * _atmosphereSystem.PumpSpeedup();
        if (!Scrub(timeDelta, rate, scrubber.PumpDirection, scrubber.FilterGases, air, outlet.Air))
            return 0f;

        return available * MathF.Min(1f, timeDelta * rate / air.Volume);
    }
}
