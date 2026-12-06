using Content.Server._WG.ChatInput;
using Robust.Shared.Player;

namespace Content.Server.Chat.Managers;

internal sealed partial class ChatManager
{
    /// <summary>Tells the player's client that its message was refused; see <see cref="WGChatRefusalSystem"/>.</summary>
    public void WgRefuse(ICommonSession? player)
    {
        if (_entityManager.EntitySysManager.TryGetEntitySystem<WGChatRefusalSystem>(out var refusal))
            refusal.Refuse(player);
    }
}
