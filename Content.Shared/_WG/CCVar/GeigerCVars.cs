using Robust.Shared.Configuration;

namespace Content.Shared._WG.CCVar;

/// <summary>Settings for how loud Geiger counters click on this client.</summary>
[CVarDefs]
public sealed class GeigerCVars
{
    /// <summary>Gain multiplier applied to every Geiger counter's clicks.</summary>
    public static readonly CVarDef<float> Volume =
        CVarDef.Create("wg.geiger.volume", 1f, CVar.CLIENTONLY | CVar.ARCHIVE);
}
