using Robust.Shared.Configuration;

namespace Content.Shared._WG.CustomItems;

/// <summary>Server settings for the names and descriptions players give their loadout items.</summary>
[CVarDefs]
public sealed class WGCustomItemCVars
{
    /// <summary>
    /// Comma-separated words or phrases that keep a custom name or description off an item. Matched as whole words, the
    /// way custom job titles are, so "Adm1n" and "A D M I N" count as "admin". Empty blocks nothing.
    /// </summary>
    public static readonly CVarDef<string> BlockedWords =
        CVarDef.Create("wg.custom_items.blocked_words", string.Empty, CVar.SERVERONLY | CVar.CONFIDENTIAL);
}
