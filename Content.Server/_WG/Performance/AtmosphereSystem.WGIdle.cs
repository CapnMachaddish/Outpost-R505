using Content.Server.Atmos.Components;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;

namespace Content.Server.Atmos.EntitySystems;

public sealed partial class AtmosphereSystem
{
    /// <summary>Gas below this never moves on to the next tile by itself, so a device moving less needn't wake its tile.</summary>
    private const float WGWakeMoles = Atmospherics.MinimumMolesDeltaToMove / 2f;

    /// <summary>A device moving less than <see cref="WGWakeMoles"/> a cycle still wakes its tile once in this many cycles.</summary>
    private const int WGTrickleCycles = 16;

    /// <summary>Whether vents and scrubbers leave their tile asleep in a cycle they move no gas.</summary>
    public bool WGIdleDevicesRest { get; private set; }

    private float _wgUnattendedSlowdown = 1f;

    /// <summary>The grids that run at full speed, or null until they are first worked out.</summary>
    private HashSet<EntityUid>? _wgFullSpeed;

    /// <summary>Sets which grids run atmos at full speed; every other grid runs it slower.</summary>
    public void WGSetFullSpeed(HashSet<EntityUid> grids)
    {
        _wgFullSpeed ??= new HashSet<EntityUid>();
        _wgFullSpeed.Clear();
        _wgFullSpeed.UnionWith(grids);
    }

    /// <summary>Seconds between a grid's atmos steps.</summary>
    private float WGAtmosStep(EntityUid grid)
    {
        return _wgUnattendedSlowdown <= 1f || _wgFullSpeed == null || _wgFullSpeed.Contains(grid)
            ? AtmosTime
            : AtmosTime * _wgUnattendedSlowdown;
    }

    /// <summary>Wakes a device's tile if the gas it just moved there is worth spreading.</summary>
    public void WGWakeTile(
        EntityUid device,
        Entity<GridAtmosphereComponent?, GasTileOverlayComponent?>? grid,
        Entity<MapAtmosphereComponent?>? map,
        float moles)
    {
        if (!WGIdleDevicesRest || moles <= 0f)
            return;

        // Trickles add up, so they wake it now and then too. The entity id keeps devices from doing so together.
        var cycle = grid?.Comp1?.UpdateCounter ?? 0;
        if (moles >= WGWakeMoles || (device.Id + cycle) % WGTrickleCycles == 0)
            GetContainingMixture(device, grid, map, true, true);
    }
}
