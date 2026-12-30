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

    /// <summary>
    /// Seconds a deeded ship is left once no owner is in the round, in place of mono.grid_cleanup_duration and by the
    /// clock, whatever mono.cleanup.debug does. Zero or less gives it the wait every grid has.
    /// </summary>
    public static readonly CVarDef<float> OwnedShipDuration =
        CVarDef.Create("wg.cleanup.owned_ship_duration", 1800f, CVar.SERVERONLY);

    /// <summary>Seconds between mob cleanup passes. Zero or less turns the passes off.</summary>
    public static readonly CVarDef<float> MobInterval =
        CVarDef.Create("wg.cleanup.mob_interval", 300f, CVar.SERVERONLY);

    /// <summary>
    /// Seconds between space cleanup passes, each of which walks every entity with physics. Zero or less turns the
    /// passes off and leaves impact sweeps on.
    /// </summary>
    public static readonly CVarDef<float> SpaceInterval =
        CVarDef.Create("wg.cleanup.space_interval", 600f, CVar.SERVERONLY);

    /// <summary>
    /// Whether space cleanup logs a line for each entity it deletes, on top of the count at the end of a pass. Needs
    /// mono.cleanup.log as well. Off, since a pass deletes hundreds and a slow console holds the game up for each line.
    /// </summary>
    public static readonly CVarDef<bool> SpaceLog =
        CVarDef.Create("wg.cleanup.space_log", false, CVar.SERVERONLY);

    /// <summary>
    /// Whether grid cleanup leaves alone the asteroids and wrecks a world chunk owns. Their chunk deletes them when it
    /// unloads; cleanup deleting them first only makes the chunk lay out a whole new field the next time it loads.
    /// </summary>
    public static readonly CVarDef<bool> KeepFieldDebris =
        CVarDef.Create("wg.cleanup.keep_field_debris", true, CVar.SERVERONLY);
}
