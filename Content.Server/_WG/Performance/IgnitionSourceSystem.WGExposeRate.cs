using Content.Server.Atmos.EntitySystems;

namespace Content.Server.IgnitionSource;

/// <summary>
/// Exposes lit sources' tiles at the atmos tick rate instead of every server tick.
/// </summary>
/// <remarks>
/// Atmos advances a grid one stage per <see cref="AtmosphereSystem.AtmosTime"/> and processes hotspots in one of at least
/// six stages. An ignition source's exposure only raises the tile's hotspot to its own temperature and volume, which
/// nothing but hotspot processing or an extinguish lowers again, so the exposures between two atmos steps repeat each
/// other. One per step still lands before every hotspot pass.
/// </remarks>
public sealed partial class IgnitionSourceSystem
{
    private float _wgExposeTimer;

    /// <summary>Whether this tick's pass should expose tiles; true once per atmos step.</summary>
    private bool WGExposeDue(float frameTime)
    {
        var interval = _atmosphere.AtmosTime;

        // Atmos ticking as often as the server, or not at all: keep the upstream every-tick pass.
        if (!float.IsFinite(interval) || interval <= frameTime)
            return true;

        _wgExposeTimer += frameTime;

        if (_wgExposeTimer < interval)
            return false;

        // Carry the remainder like atmos's own timer, but never owe a second pass.
        _wgExposeTimer -= interval;
        if (_wgExposeTimer >= interval)
            _wgExposeTimer = 0f;

        return true;
    }
}
