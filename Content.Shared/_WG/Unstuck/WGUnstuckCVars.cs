using Robust.Shared.Configuration;

namespace Content.Shared._WG.Unstuck;

/// <summary>Tuning for the Unstuck module.</summary>
[CVarDefs]
public sealed class WGUnstuckCVars
{
    /// <summary>Seconds a player's middle is inside something solid before they are freed without asking; 0 never does.</summary>
    public static readonly CVarDef<float> AutoSeconds =
        CVarDef.Create("wg.unstuck.auto_seconds", 5f, CVar.SERVERONLY);
}
