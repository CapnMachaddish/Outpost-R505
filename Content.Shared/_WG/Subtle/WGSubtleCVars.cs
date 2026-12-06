using Robust.Shared.Configuration;

namespace Content.Shared._WG.Subtle;

/// <summary>Subtle emote preferences.</summary>
[CVarDefs]
public sealed class WGSubtleCVars
{
    /// <summary>
    /// A ghost with this on isn't sent Subtle emotes. AGS emotes never reach ghosts anyway. Replicated, so the server
    /// reads each player's choice.
    /// </summary>
    public static readonly CVarDef<bool> GhostHideSubtle =
        CVarDef.Create("wg.chat.ghost_hide_subtle", false, CVar.CLIENT | CVar.ARCHIVE | CVar.REPLICATED);
}
