using Robust.Shared.Configuration;

namespace Content.Server._WG.ShipShields;

/// <summary>Server cvars for ship shields.</summary>
[CVarDefs]
public sealed class WGShipShieldCVars
{
    /// <summary>
    /// Metres of fat box around each shield edge in the broadphase tree. A shield following its hull is only
    /// reinserted once it leaves the box, rather than on every move. 0 keeps exact boxes, as upstream.
    /// </summary>
    public static readonly CVarDef<float> ProxyMargin =
        CVarDef.Create("wg.shields.proxy_margin", 2f, CVar.SERVERONLY);
}
