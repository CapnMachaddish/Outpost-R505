using Robust.Shared.Configuration;

namespace Content.Shared._WG.CCVar;

/// <summary>
/// Settings for the Performance module's per-tick budgets.
/// </summary>
[CVarDefs]
public sealed class PerformanceCVars
{
    /// <summary>
    /// Milliseconds a tick may spend deleting the contents of grids queued through <c>WGGridDeleteSystem</c>. A grid
    /// and everything on it used to go in one tick (0.7 s for a big ship); now the grid leaves its map at once and its
    /// entities go over the ticks after, this much per tick. 0 deletes everything at once, as before.
    /// </summary>
    public static readonly CVarDef<float> GridDeleteBudgetMs =
        CVarDef.Create("wg.grid_delete_budget_ms", 2f, CVar.SERVERONLY);

    /// <summary>
    /// Milliseconds a tick may spend building the grids loaded through <c>WGGridLoadSystem</c>, all of them together: bought
    /// ships, encounter ships and event grids. 0 builds one whole grid in a tick, as before.
    /// </summary>
    public static readonly CVarDef<float> GridLoadBudgetMs =
        CVarDef.Create("wg.perf.grid_load_budget_ms", 4f, CVar.SERVERONLY);

    /// <summary>
    /// Milliseconds a tick may spend on pickup magnets. Those left wait for the next look, 3 ticks later. 0 is no limit.
    /// </summary>
    public static readonly CVarDef<float> MagnetBudgetMs =
        CVarDef.Create("wg.perf.magnet_budget_ms", 4f, CVar.SERVERONLY);
}
