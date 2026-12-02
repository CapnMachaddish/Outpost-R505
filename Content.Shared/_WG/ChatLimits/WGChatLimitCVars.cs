using Robust.Shared.Configuration;

namespace Content.Shared._WG.ChatLimits;

/// <summary>Chat length, size and history limits.</summary>
[CVarDefs]
public sealed class WGChatLimitCVars
{
    /// <summary>
    /// The longest message in the in-character channels and LOOC: say, whisper, emote, subtle, radio, collective mind.
    /// OOC, dead, admin and event chat keep <c>chat.max_message_length</c>.
    /// </summary>
    public static readonly CVarDef<int> IcMaxMessageLength =
        CVarDef.Create("wg.chat.ic_max_message_length", 5000, CVar.SERVER | CVar.REPLICATED);

    /// <summary>How many characters a player may send across all channels in one chat rate-limit period. 0 turns it off.</summary>
    public static readonly CVarDef<int> RateLimitChars =
        CVarDef.Create("wg.chat.rate_limit_chars", 12000, CVar.SERVERONLY);

    /// <summary>How many chat messages the client keeps for refilling its chat boxes.</summary>
    public static readonly CVarDef<int> HistoryMax =
        CVarDef.Create("wg.chat.history_max", 2000, CVar.CLIENTONLY | CVar.ARCHIVE);
}
