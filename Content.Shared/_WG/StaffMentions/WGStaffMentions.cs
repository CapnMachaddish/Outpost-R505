using Content.Shared._WG.ChatFilters;

namespace Content.Shared._WG.StaffMentions;

/// <summary>What the server and the client agree on for a staff ping.</summary>
public static class WGStaffMentions
{
    /// <summary>
    /// The sound a pinged player hears. A chat message carrying it is a ping: only the server sets a message's sound,
    /// so no player can fake one by typing.
    /// </summary>
    public const string PingSound = "/Audio/Effects/Cargo/ping.ogg";

    public const float PingVolume = -2f;

    /// <summary>The attribute on a ping's colour tag, beside the chat filters' hit mark.</summary>
    public const string Attribute = "wgmention";

    /// <summary>The colour the server writes; the client swaps in the player's highlight colour.</summary>
    public const string ServerColor = "#FFD54AFF";

    /// <summary>The colour of the names a sender sees on their own line where the pings were taken out.</summary>
    public const string SentColor = "#9A9A9AFF";

    /// <summary>The opening tag of a pinged name in <paramref name="color"/>, marked as a filter hit so it stays bright.</summary>
    public static string Open(string color)
    {
        return $"[color={color} {WGChatFilterMatcher.HitAttribute}=1 {Attribute}=1][bold]";
    }

    public const string Close = "[/bold][/color]";
}
