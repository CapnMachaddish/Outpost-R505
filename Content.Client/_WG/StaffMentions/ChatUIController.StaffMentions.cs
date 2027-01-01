using Content.Client._WG.StaffMentions;
using Content.Shared.Chat;

namespace Content.Client.UserInterface.Systems.Chat;

// Staff pings in the chat; see Content.Client/_WG/StaffMentions.
public sealed partial class ChatUIController
{
    /// <summary>Colours, tints and sounds a ping the server sent this player.</summary>
    private void WgApplyStaffMention(ChatMessage msg)
    {
        UIManager.GetUIController<WGStaffMentionUIController>().Apply(msg);
    }

    /// <summary>Whether a staff member's message opens with a ping, whose "@" isn't the emote prefix.</summary>
    private bool WgOpensWithPing(string text)
    {
        return UIManager.GetUIController<WGStaffMentionUIController>().OpensWithPing(text);
    }
}
