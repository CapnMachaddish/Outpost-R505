using Content.Client._WG.ChatFilters;
using Content.Shared.Chat;

namespace Content.Client.UserInterface.Systems.Chat;

// The chat filters take the place of the highlight keywords; see Content.Client/_WG/ChatFilters.
public sealed partial class ChatUIController
{
    /// <summary>Colours the words the player's chat filters look for in a message from someone else, and marks the line.</summary>
    private void WgApplyFilters(ChatMessage msg)
    {
        UIManager.GetUIController<WGChatFiltersUIController>().Apply(msg);
    }
}
