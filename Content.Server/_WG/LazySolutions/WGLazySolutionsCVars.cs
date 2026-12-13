using Robust.Shared.Configuration;

namespace Content.Server._WG.LazySolutions;

/// <summary>Server cvars for lazy solutions.</summary>
[CVarDefs]
public sealed class WGLazySolutionsCVars
{
    /// <summary>
    /// Whether what is in food, organs and limbs, and what items grind into, stays data on its owner until something
    /// asks for it, in place of an entity each. Applies to what enters play from then on; nothing made is unmade.
    /// </summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("wg.solutions.lazy", false, CVar.SERVERONLY);
}
