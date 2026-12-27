using Robust.Shared.Configuration;

namespace Content.Shared._WG.PlanetWarrants;

/// <summary>Planetary warrant settings.</summary>
[CVarDefs]
public sealed class WGPlanetWarrantCVars
{
    /// <summary>Whether the worlds post warrants on their own once their ground is preloaded; warrants already up still pay.</summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("wg.planet_warrants", true, CVar.SERVERONLY);
}
