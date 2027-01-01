using Robust.Shared.Configuration;

namespace Content.Shared._WG.ChatTabs;

/// <summary>What the player has hidden from every chat tab.</summary>
[CVarDefs]
public sealed class WGChatTabsCVars
{
    /// <summary>The automated radio speakers the player has muted, one name to a line.</summary>
    public static readonly CVarDef<string> MutedSpeakers =
        CVarDef.Create("wg.chat.muted_speakers", "", CVar.CLIENTONLY | CVar.ARCHIVE);
}
