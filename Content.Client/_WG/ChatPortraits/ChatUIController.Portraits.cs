using Content.Client._WG.ChatPortraits;
using Content.Shared._WG.ChatPortraits;
using Content.Shared.Chat;

namespace Content.Client.UserInterface.Systems.Chat;

// Headshots beside spoken lines; see Content.Server/_WG/ChatPortraits.
public sealed partial class ChatUIController
{
    /// <summary>Asks for the headshot a new line came with, or takes it off the line where it can't show.</summary>
    private void WgTakePortrait(ChatMessage msg)
    {
        if (msg.WgPortrait is not { } hash)
            return;

        // A replay has no server to send the image.
        if (msg.HideChat
            || !_net.IsConnected
            || !_config.GetCVar(WGChatPortraitCVars.Enabled)
            || !_ent.EntitySysManager.TryGetEntitySystem<WGChatPortraitSystem>(out var portraits))
        {
            msg.WgPortrait = null;
            return;
        }

        portraits.Prepare(hash);
    }

    /// <summary>Takes one headshot, or every one for null, off the lines in the history, and draws the chat again if any had it.</summary>
    public void WgDropPortraits(string? hash, bool redraw = true)
    {
        var changed = false;
        foreach (var (_, msg) in History)
        {
            if (msg.WgPortrait == null || hash != null && msg.WgPortrait != hash)
                continue;

            msg.WgPortrait = null;
            changed = true;
        }

        if (changed && redraw)
            Repopulate();
    }
}
