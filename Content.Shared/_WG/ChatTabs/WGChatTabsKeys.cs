using Robust.Shared.Input;

namespace Content.Shared._WG.ChatTabs;

/// <summary>Key functions of the chat window's tab bar. Unbound by default.</summary>
[KeyFunctions]
public static class WGChatTabsKeys
{
    /// <summary>Hides the floating chat window's log, leaving its tabs and input line, or shows it again.</summary>
    public static readonly BoundKeyFunction WGToggleChatCollapse = "WGToggleChatCollapse";
}
