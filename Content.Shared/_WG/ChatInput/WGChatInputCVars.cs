using Robust.Shared.Configuration;

namespace Content.Shared._WG.ChatInput;

/// <summary>Chat input preferences.</summary>
[CVarDefs]
public sealed class WGChatInputCVars
{
    /// <summary>Whether Escape also clears what was typed. Off keeps the draft for when the chat is focused again.</summary>
    public static readonly CVarDef<bool> EscapeClears =
        CVarDef.Create("wg.chat.escape_clears", false, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// When the channel selector shows the characters left in place of the channel's name, as a
    /// <see cref="WGChatRemainingMode"/>: below a fifth of the limit, always while typing, or never.
    /// </summary>
    public static readonly CVarDef<int> ShowRemaining =
        CVarDef.Create("wg.chat.show_remaining", (int) WGChatRemainingMode.BelowFifth, CVar.CLIENTONLY | CVar.ARCHIVE);
}

/// <summary>When the channel selector shows the characters left; see <see cref="WGChatInputCVars.ShowRemaining"/>.</summary>
public enum WGChatRemainingMode
{
    BelowFifth = 0,
    Always = 1,
    Never = 2,
}

/// <summary>The rules for the channel selector's count and bar, kept apart from the control for unit tests.</summary>
public static class WGChatRemaining
{
    /// <summary>The share of the limit below which the count shows and warns.</summary>
    public const int WarnDivisor = 5;

    /// <summary>Whether <paramref name="left"/> of <paramref name="limit"/> is low enough to warn.</summary>
    public static bool IsLow(int left, int limit)
    {
        return left * WarnDivisor < limit;
    }

    /// <summary>Whether the selector shows the count in place of the channel's name.</summary>
    public static bool ShowsCount(WGChatRemainingMode mode, int left, int limit)
    {
        return mode switch
        {
            WGChatRemainingMode.Always => true,
            WGChatRemainingMode.Never => false,
            _ => left < 0 || IsLow(left, limit),
        };
    }

    /// <summary>How full the bar is: the share of the limit still free, from 0 to 1.</summary>
    public static float BarFill(int left, int limit)
    {
        return limit <= 0 ? 0 : Math.Clamp((float) left / limit, 0, 1);
    }
}
