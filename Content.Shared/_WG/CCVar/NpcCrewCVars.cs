using Robust.Shared.Configuration;

namespace Content.Shared._WG.CCVar;

/// <summary>Settings for NPC crew.</summary>
[CVarDefs]
public sealed class NpcCrewCVars
{
    /// <summary>Logs crew, verb and ghost menu request delivery while reproducing missing menu contents.</summary>
    public static readonly CVarDef<bool> UiDiagnostics =
        CVarDef.Create("wg.crew.ui_diagnostics", false, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// Whether a crew pilot that runs out of docking attempts jumps its ship straight onto the port instead of holding
    /// off it.
    /// </summary>
    public static readonly CVarDef<bool> DockFtlFallback =
        CVarDef.Create("wg.crew.dock_ftl_fallback", false, CVar.SERVERONLY);

    /// <summary>
    /// Whether crew with nothing to do (at their station, no alert, no work, safe air) sleep while no player is near.
    /// Off keeps every crewman thinking all the time.
    /// </summary>
    public static readonly CVarDef<bool> SleepIdle =
        CVarDef.Create("wg.crew.sleep_idle", true, CVar.SERVERONLY);

    /// <summary>
    /// Whether a crew's deckhands and engineers repair their own ship as soon as it is damaged, with no order queued.
    /// Off leaves repair to orders.
    /// </summary>
    public static readonly CVarDef<bool> StandingRepair =
        CVarDef.Create("wg.crew.standing_repair", true, CVar.SERVERONLY);

    /// <summary>Seconds between two looks for fires on crewed ships. Zero or less turns crew fire fighting off.</summary>
    public static readonly CVarDef<float> FireSweep =
        CVarDef.Create("wg.crew.fire_sweep", 1f, CVar.SERVERONLY);

    /// <summary>Burning ships looked at per fire sweep, so a fleet's fire scans are spread over several sweeps.</summary>
    public static readonly CVarDef<int> FireShipsPerSweep =
        CVarDef.Create("wg.crew.fire_ships_per_sweep", 2, CVar.SERVERONLY);
}
