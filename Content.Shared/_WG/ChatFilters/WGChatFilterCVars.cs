using Robust.Shared.Configuration;

namespace Content.Shared._WG.ChatFilters;

/// <summary>The player's chat filters: what a message has to mention to be highlighted.</summary>
[CVarDefs]
public sealed class WGChatFilterCVars
{
    /// <summary>The quick filters switched on, as <see cref="WGChatQuickFilter"/> names joined by commas.</summary>
    public static readonly CVarDef<string> Quick =
        CVarDef.Create("wg.chat.filter_quick", "", CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>The player's own words and phrases, one to a line. They apply to every character.</summary>
    public static readonly CVarDef<string> Terms =
        CVarDef.Create("wg.chat.filter_terms", "", CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Whether the keywords saved by the old highlight box (<c>chat.words_highlights</c>) were brought over.</summary>
    public static readonly CVarDef<bool> Migrated =
        CVarDef.Create("wg.chat.filter_migrated", false, CVar.CLIENTONLY | CVar.ARCHIVE);
}
