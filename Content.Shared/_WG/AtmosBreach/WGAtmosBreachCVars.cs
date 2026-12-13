using Robust.Shared.Configuration;

namespace Content.Shared._WG.AtmosBreach;

/// <summary>Tuning for the AtmosBreach module.</summary>
[CVarDefs]
public sealed class WGAtmosBreachCVars
{
    /// <summary>
    /// Seconds a room may vent into space before it counts as refilling into a hole; a real breach drains well within
    /// it. 0 lets every breach vent on.
    /// </summary>
    public static readonly CVarDef<float> LoopSeconds =
        CVarDef.Create("wg.atmos.breach_seconds", 180f, CVar.SERVERONLY);

    /// <summary>Whether the vents and gas miners feeding such a room are shut off until it is sealed.</summary>
    public static readonly CVarDef<bool> Shutoff =
        CVarDef.Create("wg.atmos.breach_shutoff", true, CVar.SERVERONLY);
}
