using Content.Server._WG.GhostHide;
using Content.Shared.Chat;
using Robust.Shared.Network;

namespace Content.Server.Chat.Managers;

// Keeps a hidden player's words from the ghosts of those who hid them; see Content.Server/_WG/GhostHide.
internal sealed partial class ChatManager
{
    /// <summary>Everybody who hid a message's author or source and is a ghost now, or null for nobody.</summary>
    private HashSet<NetUserId>? WgHiders(ChatChannel channel, EntityUid source, NetUserId? author)
    {
        return _entityManager.EntitySysManager.TryGetEntitySystem(out WGGhostHideSystem? hides) ? hides.HidersOf(channel, source, author) : null;
    }

    /// <summary>The clients without those hiders.</summary>
    private static List<INetChannel> WgWithout(List<INetChannel> clients, HashSet<NetUserId>? hiders)
    {
        return hiders == null ? clients : clients.FindAll(client => !hiders.Contains(client.UserId));
    }
}
