using Robust.Shared.Configuration;

namespace Content.Shared._WG.CodaSites;

/// <summary>Coda site settings.</summary>
[CVarDefs]
public sealed class WGCodaSiteCVars
{
    /// <summary>Whether the Coda sites are placed by themselves on every map with a Lattice. Off, they are placed only by command.</summary>
    public static readonly CVarDef<bool> AutoPlace =
        CVarDef.Create("wg.coda_sites.auto_place", true, CVar.SERVERONLY);
}
