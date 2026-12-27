using Robust.Shared.Configuration;

namespace Content.Server._WG.LazyActions;

/// <summary>Server cvars for lazy actions.</summary>
[CVarDefs]
public sealed class WGLazyActionsCVars
{
    /// <summary>
    /// Whether bodies without a player, and lights nobody has picked up, go without their action entities until a
    /// player could use them. Applies to what enters play from then on; nothing made is unmade.
    /// </summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("wg.actions.lazy", false, CVar.SERVERONLY);
}
