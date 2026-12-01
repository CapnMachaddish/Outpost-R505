using Content.Shared._WG.ChatInput;
using Robust.Shared.Player;

namespace Content.Server._WG.ChatInput;

/// <summary>Tells a player's client that the message it just sent was refused, so it can put the text back.</summary>
public sealed partial class WGChatRefusalSystem : EntitySystem
{
    /// <summary>Sends the refusal to <paramref name="player"/>; nothing for a message with no player behind it.</summary>
    public void Refuse(ICommonSession? player)
    {
        if (player != null)
            RaiseNetworkEvent(new WGChatRefusedEvent(), player);
    }
}
