using Robust.Shared.Configuration;

namespace Content.Shared._WG.Performance;

/// <summary>Tuning for the Performance module.</summary>
[CVarDefs]
public sealed class WGPerformanceCVars
{
    /// <summary>
    /// Seconds a space worldgen chunk stays loaded after nothing needs it. Stops ships moving about a station from
    /// unloading and respawning the debris around it every time they cross a chunk edge.
    /// </summary>
    public static readonly CVarDef<float> ChunkUnloadGrace =
        CVarDef.Create("wg.worldgen.unload_grace", 60f, CVar.SERVERONLY);

    /// <summary>
    /// Whether mining rock grids only reach players near them, with distant rocks drawn from their chunk's field list.
    /// Off sends every rock grid to every player, as the engine does for grids.
    /// </summary>
    public static readonly CVarDef<bool> AsteroidCulling =
        CVarDef.Create("wg.asteroids.cull", true, CVar.SERVERONLY);

    /// <summary>How close a player's view has to be for a rock grid to be sent to them, in metres.</summary>
    public static readonly CVarDef<float> AsteroidSendRange =
        CVarDef.Create("wg.asteroids.send_range", 128f, CVar.SERVERONLY);

    /// <summary>
    /// Whether a sleeping mover with no input, player or relay leaves MoverController's update list until something
    /// wakes it. Off walks every mover each physics step and skips the idle ones there.
    /// </summary>
    public static readonly CVarDef<bool> ParkIdleMovers =
        CVarDef.Create("wg.movers.park", true, CVar.SERVERONLY);

    /// <summary>
    /// Whether a piloted hull whose pilots all give no input may sleep. Off keeps every piloted hull awake, as upstream
    /// does, along with whatever is docked to it or touching it.
    /// </summary>
    public static readonly CVarDef<bool> IdleHelmSleep =
        CVarDef.Create("wg.movers.idle_helm_sleep", true, CVar.SERVERONLY);

    /// <summary>
    /// Whether space wind skips its search for entities on a tile whose pressure difference is too weak to throw
    /// anything. Off searches every high-pressure tile.
    /// </summary>
    public static readonly CVarDef<bool> WindSkipWeakTiles =
        CVarDef.Create("wg.atmos.wind_skip_weak", true, CVar.SERVERONLY);

    /// <summary>
    /// How many times slower atmos runs on a grid with no living player aboard, within 64 m or viewing it. 1 runs every
    /// grid at full speed.
    /// </summary>
    public static readonly CVarDef<float> UnattendedAtmosSlowdown =
        CVarDef.Create("wg.atmos.unattended_slowdown", 4f, CVar.SERVERONLY);

    /// <summary>
    /// Whether a vent or scrubber leaves its tile asleep in a cycle it moves no gas. Off wakes it every cycle, as
    /// upstream does.
    /// </summary>
    public static readonly CVarDef<bool> IdleAtmosDevicesRest =
        CVarDef.Create("wg.atmos.idle_devices_rest", true, CVar.SERVERONLY);

    /// <summary>
    /// Whether the air leaves a body that sleeps for want of a player near (its breath, blood and own heat stand still
    /// then) at the temperature it has. Off lets the air go on cooling, heating and hurting it.
    /// </summary>
    public static readonly CVarDef<bool> SleepingBodiesKeepHeat =
        CVarDef.Create("wg.atmos.sleeping_bodies_keep_heat", true, CVar.SERVERONLY);
}
