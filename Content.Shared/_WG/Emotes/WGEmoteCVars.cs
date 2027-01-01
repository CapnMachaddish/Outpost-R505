using Robust.Shared.Configuration;

namespace Content.Shared._WG.Emotes;

/// <summary>Player settings for emotes.</summary>
[CVarDefs]
public sealed class WGEmoteCVars
{
    /// <summary>Whether Scream is put on this player's action bar each time they spawn.</summary>
    public static readonly CVarDef<bool> ScreamOnBar =
        CVarDef.Create("wg.emotes.scream_on_bar", false, CVar.CLIENTONLY | CVar.ARCHIVE);
}
