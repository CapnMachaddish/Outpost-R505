using Robust.Shared.Configuration;

namespace Content.Shared._WG.Guidebook.Editing;

/// <summary>Settings for suggested guidebook page edits.</summary>
[CVarDefs]
public sealed class WGGuideEditCVars
{
    /// <summary>Whether players may suggest edits to guide pages. Replicated so the Edit button can hide.</summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("wg.guidebook.edit_enabled", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Overall playtime, in minutes, a player needs before they may suggest an edit.</summary>
    public static readonly CVarDef<int> MinPlaytimeMinutes =
        CVarDef.Create("wg.guidebook.edit_min_playtime_minutes", 600, CVar.SERVERONLY);

    /// <summary>How many edits one player may suggest in any 24 hours.</summary>
    public static readonly CVarDef<int> DailyLimit =
        CVarDef.Create("wg.guidebook.edit_daily_limit", 5, CVar.SERVERONLY);
}
