using Robust.Shared.Configuration;

namespace Content.Server._WG.ColdStorage;

/// <summary>Server cvars for <see cref="WGGridStasisSystem"/>.</summary>
[CVarDefs]
public sealed class WGStasisCVars
{
    /// <summary>
    /// Master switch for grid stasis in space. Turning it off wakes every grid in stasis over the next ticks,
    /// <see cref="DrainBudget"/> a tick; <c>wg_stasis wakeall</c> wakes them at once.
    /// </summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("wg.stasis.enabled", false, CVar.SERVERONLY);

    /// <summary>Milliseconds a tick may spend waking grids after stasis is turned off.</summary>
    public static readonly CVarDef<float> DrainBudget =
        CVarDef.Create("wg.stasis.drain_ms", 5f, CVar.SERVERONLY);

    /// <summary>Seconds a grid must go unattended before it is put in stasis.</summary>
    public static readonly CVarDef<float> Idle =
        CVarDef.Create("wg.stasis.idle", 300f, CVar.SERVERONLY);

    /// <summary>Metres from a grid's bounds within which a viewer keeps an awake grid awake; raised to past the wake range.</summary>
    public static readonly CVarDef<float> Range =
        CVarDef.Create("wg.stasis.range", 128f, CVar.SERVERONLY);

    /// <summary>Metres from a grid's bounds within which a viewer wakes a grid in stasis; raised to past what PVS shows.</summary>
    public static readonly CVarDef<float> WakeRange =
        CVarDef.Create("wg.stasis.wake_range", 96f, CVar.SERVERONLY);

    /// <summary>
    /// Milliseconds a tick may spend pausing and waking. A grid someone is about to see goes ahead of it, up to
    /// <see cref="WGGridStasisSystem.UrgentCeilingMs"/> a tick.
    /// </summary>
    public static readonly CVarDef<float> Budget =
        CVarDef.Create("wg.stasis.budget_ms", 2f, CVar.SERVERONLY);

    /// <summary>Whether deeded player ships may enter stasis; one with power running never does.</summary>
    public static readonly CVarDef<bool> PlayerShips =
        CVarDef.Create("wg.stasis.player_ships", false, CVar.SERVERONLY);

    /// <summary>
    /// Whether stations and points of interest may enter stasis while nobody is near or aboard. One with a player,
    /// a body with a mind or a docked attended ship stays awake as any grid does.
    /// </summary>
    public static readonly CVarDef<bool> Stations =
        CVarDef.Create("wg.stasis.stations", false, CVar.SERVERONLY);

    /// <summary>
    /// Whether encounter and crewed NPC ships may enter stasis while no player is near. Their crews stop where
    /// they are and the hull drifts on; encounter timers keep running.
    /// </summary>
    public static readonly CVarDef<bool> NpcShips =
        CVarDef.Create("wg.stasis.npc_ships", false, CVar.SERVERONLY);

    /// <summary>
    /// Whether the time a grid spent in stasis is applied when it wakes: rot, plant growth and self-recharging
    /// batteries move on by that long. Off, everything resumes exactly as it was left.
    /// </summary>
    public static readonly CVarDef<bool> CatchUp =
        CVarDef.Create("wg.stasis.catch_up", true, CVar.SERVERONLY);

    /// <summary>Seconds between sweeps of a grid in stasis for newcomers to pause.</summary>
    public static readonly CVarDef<float> Sweep =
        CVarDef.Create("wg.stasis.sweep", 60f, CVar.SERVERONLY);
}
