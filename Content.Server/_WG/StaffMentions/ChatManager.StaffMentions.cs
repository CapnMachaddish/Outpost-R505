using Content.Server._WG.StaffMentions;
using Content.Shared.Chat;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server.Chat.Managers;

// Staff pings at the point a chat message goes out; see Content.Server/_WG/StaffMentions.
internal sealed partial class ChatManager
{
    private WGStaffMentionSystem? WgMentions =>
        _entityManager.EntitySysManager.TryGetEntitySystem(out WGStaffMentionSystem? mentions) ? mentions : null;

    /// <summary>Opens the pings of an OOC, admin or event chat message, which keeps them in its text.</summary>
    private WGStaffMentionScope WgBeginMentions(ICommonSession player, string message)
    {
        return WgMentions?.Begin(player, message, false, out _) ?? default;
    }

    /// <summary>The copy of a message for one client: their own when they were pinged.</summary>
    private ChatMessage WgForRecipient(ChatMessage msg, INetChannel client)
    {
        return WgMentions is { } mentions ? mentions.ForRecipient(msg, client.UserId) : msg;
    }

    /// <summary>Sends the pinged clients their own copies, and returns the clients left to send the message to.</summary>
    private List<INetChannel> WgSendMentioned(ChatMessage msg, List<INetChannel> clients)
    {
        if (WgMentions is not { } mentions || !mentions.Active(msg.Channel))
            return clients;

        var rest = new List<INetChannel>(clients.Count);
        foreach (var client in clients)
        {
            var own = mentions.ForRecipient(msg, client.UserId);
            if (ReferenceEquals(own, msg))
                rest.Add(client);
            else
                _netManager.ServerSendMessage(new MsgChatMessage { Message = own }, client);
        }

        return rest;
    }

    /// <summary>Sends a message to every client but the ghosts that hid its author, the pinged ones their own copies.</summary>
    private void WgSendToAll(ChatMessage msg, HashSet<NetUserId>? hiders)
    {
        var mentions = WgMentions is { } system && system.Active(msg.Channel) ? system : null;
        if (mentions == null && hiders == null)
        {
            _netManager.ServerSendToAll(new MsgChatMessage { Message = msg });
            return;
        }

        foreach (var client in _netManager.Channels)
        {
            // As ServerSendToAll does: a client still joining drops its connection at a chat message.
            if (!client.IsHandshakeComplete || hiders?.Contains(client.UserId) == true)
                continue;

            _netManager.ServerSendMessage(new MsgChatMessage { Message = mentions?.ForRecipient(msg, client.UserId) ?? msg }, client);
        }
    }
}
