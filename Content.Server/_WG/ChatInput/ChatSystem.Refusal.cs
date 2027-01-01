using Robust.Shared.Player;

namespace Content.Server.Chat.Systems;

public sealed partial class ChatSystem
{
    /// <summary>
    /// Tells the player in <paramref name="source"/> that what it tried to say or emote was refused, as when muted.
    /// Always true, so it can end the condition that refuses.
    /// </summary>
    private bool WgRefuseSpeech(EntityUid source)
    {
        if (TryComp<ActorComponent>(source, out var actor))
            _chatManager.WgRefuse(actor.PlayerSession);

        return true;
    }
}
