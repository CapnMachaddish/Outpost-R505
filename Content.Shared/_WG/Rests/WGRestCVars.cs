using Robust.Shared.Configuration;

namespace Content.Shared._WG.Rests;

/// <summary>Rest settings.</summary>
[CVarDefs]
public sealed class WGRestCVars
{
    /// <summary>How many Rests each map with a Lattice is given by itself; 0 for none, so they are placed only by command.</summary>
    public static readonly CVarDef<int> Count =
        CVarDef.Create("wg.rests.count", 4, CVar.SERVERONLY);
}
