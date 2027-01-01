using Content.Shared.CCVar;
using Content.Shared.Chat;
using Robust.Shared.Configuration;

namespace Content.Shared._WG.ChatLimits;

/// <summary>Which channels take long messages, and each channel's length limit. The client and server both use it.</summary>
public static class WGChatLimits
{
    /// <summary>Whether the channel takes in-character-length messages rather than the shorter OOC limit.</summary>
    public static bool IsLong(ChatSelectChannel channel)
    {
        return channel is ChatSelectChannel.Local
            or ChatSelectChannel.Whisper
            or ChatSelectChannel.Emotes
            or ChatSelectChannel.Radio
            or ChatSelectChannel.LOOC
            or ChatSelectChannel.CollectiveMind
            or ChatSelectChannel.Subtle;
    }

    /// <summary>The longest message the channel accepts, in characters.</summary>
    public static int MaxFor(IConfigurationManager cfg, ChatSelectChannel channel)
    {
        return IsLong(channel) ? cfg.GetCVar(WGChatLimitCVars.IcMaxMessageLength) : cfg.GetCVar(CCVars.ChatMaxMessageLength);
    }
}
