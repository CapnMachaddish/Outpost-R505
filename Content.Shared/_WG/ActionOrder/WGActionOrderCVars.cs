using Robust.Shared.Configuration;

namespace Content.Shared._WG.ActionOrder;

/// <summary>Player settings for the remembered action bar layout.</summary>
[CVarDefs]
public sealed class WGActionOrderCVars
{
    /// <summary>Whether the action bar keeps the player's layout between bodies, rounds and connections.</summary>
    public static readonly CVarDef<bool> Remember =
        CVarDef.Create("wg.actions.remember_layout", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>The layout, as the client's <c>WGActionLayout</c> writes it. Empty means the default bar.</summary>
    public static readonly CVarDef<string> Layout =
        CVarDef.Create("wg.actions.layout", string.Empty, CVar.CLIENTONLY | CVar.ARCHIVE);
}
