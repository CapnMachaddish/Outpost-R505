using Robust.Shared.Configuration;

namespace Content.Shared._WG.PlayerPanel;

/// <summary>Settings of the Player Panel, kept on the staff member's own machine.</summary>
[CVarDefs]
public sealed class WGPlayerPanelCVars
{
    /// <summary>The tools pinned to the Quick Actions, separated by semicolons: "!" for one that asks first, then its key.</summary>
    public static readonly CVarDef<string> Favorites =
        CVarDef.Create("wg.player_panel.favorites", "", CVar.CLIENTONLY | CVar.ARCHIVE);
}
