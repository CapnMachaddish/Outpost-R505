using Robust.Shared.Configuration;

namespace Content.Shared._WG.SafeZones;

/// <summary>Settings for stations that act on ships firing in their safe zone.</summary>
[CVarDefs]
public sealed class SafeZoneCVars
{
    /// <summary>Whether stations warn ships that fire in their safe zone and carry them out. Off lets go of any ship held.</summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("wg.safe_zone.enabled", true, CVar.SERVERONLY);

    /// <summary>
    /// Seconds a fight carried into a safe zone may pause: once either ship hasn't shot for this long, it is over. Also how
    /// recently each has to have hit the other outside for there to be a fight.
    /// </summary>
    public static readonly CVarDef<float> FightLapse =
        CVarDef.Create("wg.safe_zone.fight_lapse", 30f, CVar.SERVERONLY);
}
