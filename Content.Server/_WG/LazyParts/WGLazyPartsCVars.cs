using Robust.Shared.Configuration;

namespace Content.Server._WG.LazyParts;

/// <summary>Server cvars for lazy parts. Each applies to what enters play from then on; nothing made is unmade.</summary>
[CVarDefs]
public sealed class WGLazyPartsCVars
{
    /// <summary>
    /// Whether a machine's board and stock parts stay data until something asks for them, in place of an entity each.
    /// </summary>
    public static readonly CVarDef<bool> Machines =
        CVarDef.Create("wg.parts.lazy", false, CVar.SERVERONLY);

    /// <summary>
    /// Whether door and wall fixture electronics and computer boards stay data until something asks for them.
    /// </summary>
    public static readonly CVarDef<bool> Boards =
        CVarDef.Create("wg.parts.lazy_boards", false, CVar.SERVERONLY);
}
