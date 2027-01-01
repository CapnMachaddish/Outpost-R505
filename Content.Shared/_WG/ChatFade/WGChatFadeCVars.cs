using Robust.Shared.Configuration;

namespace Content.Shared._WG.ChatFade;

/// <summary>Whether the floating chat window of the default HUD layout fades while the cursor is away from it.</summary>
[CVarDefs]
public sealed class WGChatFadeCVars
{
    /// <summary>Fades the chat window's background out while the cursor isn't over it; the text stays.</summary>
    public static readonly CVarDef<bool> FadeBackground =
        CVarDef.Create("wg.chat.fade_background", false, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Fades the whole chat window while the cursor isn't over it: the background, the tabs, the input line and every
    /// line of the log but the ones that matched a chat filter.
    /// </summary>
    public static readonly CVarDef<bool> FadeAll =
        CVarDef.Create("wg.chat.fade_all", false, CVar.CLIENTONLY | CVar.ARCHIVE);
}
