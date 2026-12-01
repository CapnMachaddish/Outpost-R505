using Robust.Shared.Configuration;

namespace Content.Shared._WG.ChatInput;

/// <summary>Chat input preferences.</summary>
[CVarDefs]
public sealed class WGChatInputCVars
{
    /// <summary>Whether Escape also clears what was typed. Off keeps the draft for when the chat is focused again.</summary>
    public static readonly CVarDef<bool> EscapeClears =
        CVarDef.Create("wg.chat.escape_clears", false, CVar.CLIENTONLY | CVar.ARCHIVE);
}
