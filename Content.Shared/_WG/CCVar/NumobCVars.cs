using Robust.Shared.Configuration;

namespace Content.Shared._WG.CCVar;

/// <summary>Settings for numob.</summary>
[CVarDefs]
public sealed class NumobCVars
{
    /// <summary>
    /// Whether mobs that spawn run numob. Read as each mob spawns, so switching it changes only later spawns. Families
    /// with <c>always</c> run numob either way.
    /// </summary>
    public static readonly CVarDef<bool> NumobEnabled =
        CVarDef.Create("wg.npc.numob", true, CVar.SERVERONLY);

    /// <summary>Kill switch for converting mobs of a family marked convert as they spawn.</summary>
    public static readonly CVarDef<bool> NumobConvert =
        CVarDef.Create("wg.npc.numob_convert", true, CVar.SERVERONLY);

    /// <summary>
    /// Distant idle mobs sleep by default. Chores run slowly and emergencies at full rate.
    /// Lowpower keeps idle patrols running too. Fullpower disables both sleep and throttling.
    /// </summary>
    public static readonly CVarDef<string> NumobIdleMode =
        CVarDef.Create("wg.npc.numob_idle_mode", "sleep", CVar.SERVERONLY);

    /// <summary>How many numobs in low energy may think in one tick. The rest think on a later tick.</summary>
    public static readonly CVarDef<int> NumobLowPowerBudget =
        CVarDef.Create("wg.npc.numob_low_power_budget", 40, CVar.SERVERONLY);

    /// <summary>Path cost added per recent death in a tile's 3 by 3 block. 0 turns it off.</summary>
    public static readonly CVarDef<float> NumobPathDeathCost =
        CVarDef.Create("wg.npc.numob_path_death_cost", 2f, CVar.SERVERONLY);

    /// <summary>The most path cost deaths add to a tile.</summary>
    public static readonly CVarDef<float> NumobPathDeathCap =
        CVarDef.Create("wg.npc.numob_path_death_cap", 6f, CVar.SERVERONLY);

    /// <summary>Seconds a death keeps adding path cost, fading to none.</summary>
    public static readonly CVarDef<float> NumobPathDeathMemory =
        CVarDef.Create("wg.npc.numob_path_death_memory", 60f, CVar.SERVERONLY);

    /// <summary>Path cost added per mob past the first whose path crosses a tile soon. 0 turns it off.</summary>
    public static readonly CVarDef<float> NumobPathCrowdCost =
        CVarDef.Create("wg.npc.numob_path_crowd_cost", 0.75f, CVar.SERVERONLY);

    /// <summary>The most path cost other mobs add to a tile.</summary>
    public static readonly CVarDef<float> NumobPathCrowdCap =
        CVarDef.Create("wg.npc.numob_path_crowd_cap", 3f, CVar.SERVERONLY);

    /// <summary>How many of a mob's next path nodes count as ground it is about to walk.</summary>
    public static readonly CVarDef<int> NumobPathCrowdNodes =
        CVarDef.Create("wg.npc.numob_path_crowd_nodes", 6, CVar.SERVERONLY);

    /// <summary>Difficulty of mobs with no MobDifficulty on them, their grid or their map. 1 is normal.</summary>
    public static readonly CVarDef<float> NumobDifficulty =
        CVarDef.Create("wg.npc.numob_difficulty", 1f, CVar.SERVERONLY);

    /// <summary>
    /// Whether a mob's planner stops as soon as it lands on the branch of the plan the mob is running, or on one below it.
    /// </summary>
    public static readonly CVarDef<bool> NumobPlanEarlyExit =
        CVarDef.Create("wg.npc.numob_plan_early_exit", true, CVar.SERVERONLY);

    /// <summary>
    /// The longest side, in tiles, of a ship whose whole hull a mob aboard searches: for fallen allies, smart objects
    /// and items, past its own search range and leash. Grids larger than this, and grids that are not ships, keep the
    /// ranges.
    /// </summary>
    public static readonly CVarDef<float> NumobShipSearch =
        CVarDef.Create("wg.npc.numob_ship_search", 160f, CVar.SERVERONLY);

    /// <summary>Whether an admin sees each nearby mob's family, state and latest decisions above its head.</summary>
    public static readonly CVarDef<bool> NumobOverlay =
        CVarDef.Create("wg.npc.numob_overlay", false, CVar.CLIENTONLY);

    /// <summary>
    /// Whether the server log gets a line each time a mob decides, or its plan, senses or state change.
    /// </summary>
    public static readonly CVarDef<bool> NumobTrace =
        CVarDef.Create("wg.npc.numob_trace", false, CVar.SERVERONLY);

    /// <summary>
    /// Whether each mob keeps a record of its recent decisions and their counts, which the <c>numob</c> command and
    /// the overlay show.
    /// </summary>
    public static readonly CVarDef<bool> NumobDecisionLog =
        CVarDef.Create("wg.npc.numob_decision_log", false, CVar.SERVERONLY);
}
