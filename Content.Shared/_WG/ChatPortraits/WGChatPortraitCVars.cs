using Robust.Shared.Configuration;

namespace Content.Shared._WG.ChatPortraits;

/// <summary>Whether a speaker's headshot shows beside what they say in chat.</summary>
[CVarDefs]
public sealed class WGChatPortraitCVars
{
    /// <summary>Shows headshots in chat. Replicated, so the server sends nothing extra to a player who has it off.</summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("wg.chat.portraits", false, CVar.CLIENT | CVar.REPLICATED | CVar.ARCHIVE);
}
