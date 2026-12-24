using Content.Server._WG.NanoChat;
using Content.Shared._WG.ChatLimits;
using Content.Shared.Players.RateLimiting;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server.Chat.Systems;

public sealed partial class ChatSystem
{
    /// <summary>
    /// Takes typed words that are knocked instead of spoken through what any in-character line goes through: mutes, rate
    /// and length limits, and the filters. Returns them as plain words on one line, or null if they may not be sent.
    /// Nothing is raised for them, so no radio, microphone or recorder hears them.
    /// </summary>
    public string? WgKnockedWords(EntityUid source, string typed, ICommonSession? player)
    {
        var message = WGEmojiFilter.Strip(typed).Trim();
        if (message.Length == 0 || !_actionBlocker.CanSpeak(source))
            return null;

        if (player != null && (_chatManager.HandleRateLimit(player) != RateLimitStatus.Allowed
                               || _chatManager.WgHandleCharRateLimit(player, message.Length) != RateLimitStatus.Allowed))
            return null;

        if (!CanSendInGame(message, null, player, _configurationManager.GetCVar(WGChatLimitCVars.IcMaxMessageLength)))
            return null;

        using var style = WgBeginStyle(source, ref message, player);
        message = SanitizeInGameICMessage(source, FormattedMessage.RemoveMarkupPermissive(WgOneLine(message)), out _);
        return string.IsNullOrWhiteSpace(message) ? null : message;
    }
}
