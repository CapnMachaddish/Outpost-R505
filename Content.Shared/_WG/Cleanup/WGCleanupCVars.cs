using Robust.Shared.Configuration;

namespace Content.Shared._WG.Cleanup;

/// <summary>How often each of Mono's cleanup systems starts a pass; the rest of their tuning is in mono.cleanup.*.</summary>
[CVarDefs]
public sealed class WGCleanupCVars
{
    /// <summary>
    /// Seconds between grid cleanup passes, and the time each pass adds to a grid's mono.grid_cleanup_duration timer.
    /// Zero or less turns the passes off.
    /// </summary>
    public static readonly CVarDef<float> GridInterval =
        CVarDef.Create("wg.cleanup.grid_interval", 300f, CVar.SERVERONLY);

    /// <summary>Seconds between mob cleanup passes. Zero or less turns the passes off.</summary>
    public static readonly CVarDef<float> MobInterval =
        CVarDef.Create("wg.cleanup.mob_interval", 300f, CVar.SERVERONLY);

    /// <summary>
    /// Seconds between space cleanup passes, each of which walks every entity with physics. Zero or less turns the
    /// passes off and leaves impact sweeps on.
    /// </summary>
    public static readonly CVarDef<float> SpaceInterval =
        CVarDef.Create("wg.cleanup.space_interval", 600f, CVar.SERVERONLY);
}
