using Robust.Shared.Configuration;

namespace Content.Shared._WG.CCVar;

/// <summary>
/// Settings for the ShipCombat module, and for the cover walls give from explosions (Explosion module).
/// </summary>
[CVarDefs]
public sealed class ShipCombatCVars
{
    /// <summary>
    /// Share of a ship collision's energy that gets past a wall still standing, 0 to 1. 1 turns the shielding off.
    /// </summary>
    public static readonly CVarDef<float> ImpactWallShare =
        CVarDef.Create("wg.impact_wall_share", 0.1f, CVar.SERVERONLY);

    /// <summary>
    /// Share of an explosion that reaches someone leaning on the far side of a wall it doesn't break, 0 to 1. 1 turns
    /// the cover off. The blast goes no further than such a wall either way.
    /// </summary>
    public static readonly CVarDef<float> ExplosionWallShare =
        CVarDef.Create("wg.explosion_wall_share", 0.1f, CVar.SERVERONLY);
}
