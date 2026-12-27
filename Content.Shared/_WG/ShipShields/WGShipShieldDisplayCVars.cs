using Robust.Shared.Configuration;

namespace Content.Shared._WG.ShipShields;

/// <summary>How a player sees ship shields.</summary>
[CVarDefs]
public sealed class WGShipShieldDisplayCVars
{
    /// <summary>
    /// How strongly a shield's fill and hex pattern are drawn, 0 to 1. Below 1 its edge is outlined, so it can still be
    /// seen at 0.
    /// </summary>
    public static readonly CVarDef<float> Brightness =
        CVarDef.Create("wg.ship_shield_brightness", 1f, CVar.CLIENTONLY | CVar.ARCHIVE);
}
