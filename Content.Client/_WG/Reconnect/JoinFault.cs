using System.Collections.Generic;

namespace Content.Client._WG.Reconnect;

/// <summary>Why a connection failed or ended, as far as the game can tell.</summary>
public enum JoinFault : byte
{
    /// <summary>The server gave a text this list doesn't know, such as a kick. It is shown as written.</summary>
    Other,

    /// <summary>A check on the server refused the player. Its text is shown as written.</summary>
    Refused,
    NoAnswer,

    /// <summary>No answer after many tries, which is also what a server sends that has stopped replying to them.</summary>
    NoAnswerManyTries,
    AddressNotFound,
    TooManyTries,
    TooManyFromNetwork,
    ServerFull,
    KeyChanged,
    LoginRefused,
    LoginNeeded,
    LoginService,
    LoginSlow,
    ServerFault,
    AlreadyJoining,
    LostLine,
    LostFiles,
    Restarting,
    OtherConnection,
    Left,
    Cancelled,
}

/// <summary>Recognizes the engine's and the server's reasons, and gives each a short code for staff.</summary>
public static class JoinFaults
{
    /// <summary>This many unanswered tries within <see cref="TryWindow"/> may have silenced the server.</summary>
    public const int ManyTries = 5;

    public static readonly TimeSpan TryWindow = TimeSpan.FromMinutes(5);

    private const string FailedPrefix = "Connection failed: ";
    private const string EndedPrefix = "Disconnected: ";
    private const string DeniedPrefix = "Connect denied: ";

    // The engine's own words. A reason that must match in full can't be imitated by part of a kick message.
    private const string TimedOut = "Connection timed out";
    private const string TransferLost = "Error in transfer socket";
    private const string ShuttingDown = "Server shutting down";

    private static readonly (string Text, JoinFault Fault)[] Known =
    {
        ("no response from remote host", JoinFault.NoAnswer),
        ("Unable to resolve domain", JoinFault.AddressNotFound),
        ("has no associated IP addresses", JoinFault.AddressNotFound),
        ("too many connection attempts", JoinFault.TooManyTries),
        ("Too many connections from your network", JoinFault.TooManyFromNetwork),
        ("Token decryption failed", JoinFault.KeyChanged),
        ("Failed to validate login", JoinFault.LoginRefused),
        ("requires authentication", JoinFault.LoginNeeded),
        ("took too long to log in", JoinFault.LoginSlow),
        ("Unknown server error", JoinFault.ServerFault),
        ("Stop trying to connect multiple times", JoinFault.AlreadyJoining),
        ("Connection attempt cancelled", JoinFault.Cancelled),
    };

    private static readonly Dictionary<JoinFault, string> Codes = new()
    {
        { JoinFault.Other, "WG-CLOSED" },
        { JoinFault.Refused, "WG-REFUSED" },
        { JoinFault.NoAnswer, "WG-NO-ANSWER" },
        { JoinFault.NoAnswerManyTries, "WG-NO-ANSWER-TRIES" },
        { JoinFault.AddressNotFound, "WG-DNS" },
        { JoinFault.TooManyTries, "WG-WAIT" },
        { JoinFault.TooManyFromNetwork, "WG-WAIT-NETWORK" },
        { JoinFault.ServerFull, "WG-FULL" },
        { JoinFault.KeyChanged, "WG-KEY" },
        { JoinFault.LoginRefused, "WG-LOGIN" },
        { JoinFault.LoginNeeded, "WG-LOGIN-NEEDED" },
        { JoinFault.LoginService, "WG-AUTH" },
        { JoinFault.LoginSlow, "WG-LOGIN-SLOW" },
        { JoinFault.ServerFault, "WG-SERVER" },
        { JoinFault.AlreadyJoining, "WG-TWICE" },
        { JoinFault.LostLine, "WG-TIMEOUT" },
        { JoinFault.LostFiles, "WG-FILES" },
        { JoinFault.Restarting, "WG-RESTART" },
        { JoinFault.OtherConnection, "WG-OTHER-GAME" },
        { JoinFault.Left, "WG-LEFT" },
        { JoinFault.Cancelled, "WG-CANCELLED" },
    };

    /// <summary>Works out why an attempt to connect failed.</summary>
    /// <param name="reason">The engine's reason.</param>
    /// <param name="refusal">The server's <see cref="Content.Shared._WG.Reconnect.ReconnectKeys.Refusal"/>, if any.</param>
    /// <param name="loggingIn">Whether the attempt had reached the login, which talks to the account service.</param>
    /// <param name="recentTries">The player's own tries within <see cref="TryWindow"/>, this one included.</param>
    public static JoinFault OfFailure(string reason, string? refusal, bool loggingIn, int recentTries)
    {
        if (refusal != null || reason.Contains(DeniedPrefix, StringComparison.Ordinal))
            return JoinFault.Refused;

        foreach (var (text, fault) in Known)
        {
            if (!reason.Contains(text, StringComparison.OrdinalIgnoreCase))
                continue;

            return fault == JoinFault.NoAnswer && recentTries >= ManyTries ? JoinFault.NoAnswerManyTries : fault;
        }

        var plain = Plain(reason);
        if (plain == "Server full")
            return JoinFault.ServerFull;

        var ended = OfEnd(reason);
        if (ended != JoinFault.Other)
            return ended;

        // What is left at this stage and isn't the server hanging up is the web request to the account service.
        return loggingIn && !reason.StartsWith(EndedPrefix, StringComparison.Ordinal)
            ? JoinFault.LoginService
            : JoinFault.Other;
    }

    /// <summary>Works out why an open connection ended.</summary>
    public static JoinFault OfEnd(string reason)
    {
        var plain = Plain(reason);
        return plain switch
        {
            TimedOut => JoinFault.LostLine,
            TransferLost => JoinFault.LostFiles,
            "Another connection has been made with your account." => JoinFault.OtherConnection,
            "Disconnect command used." => JoinFault.Left,
            _ => plain.StartsWith(ShuttingDown, StringComparison.Ordinal) ? JoinFault.Restarting : JoinFault.Other,
        };
    }

    /// <summary>The code staff can look up. A refusal's code names the check that refused.</summary>
    public static string Code(JoinFault fault, string? refusal = null)
    {
        var code = Codes[fault];
        return fault == JoinFault.Refused && !string.IsNullOrEmpty(refusal)
            ? $"{code}-{refusal.ToUpperInvariant()}"
            : code;
    }

    /// <summary>Whether the text itself is the best explanation, so it isn't replaced by a sentence.</summary>
    public static bool ShownAsWritten(JoinFault fault)
    {
        return fault is JoinFault.Other or JoinFault.Refused;
    }

    /// <summary>The reason without the words the engine puts in front of it.</summary>
    public static string Plain(string reason)
    {
        reason = reason.Trim();
        foreach (var prefix in new[] { FailedPrefix, EndedPrefix, DeniedPrefix })
        {
            if (reason.StartsWith(prefix, StringComparison.Ordinal))
                reason = reason.Substring(prefix.Length);
        }

        return reason;
    }

    /// <summary>How long the engine's refusal for too many tries asks the player to wait.</summary>
    public static TimeSpan? AskedToWait(string reason)
    {
        if (!reason.Contains("too many connection attempts", StringComparison.OrdinalIgnoreCase))
            return null;

        var words = reason.Replace('\n', ' ').Split(' ');
        for (var i = 0; i < words.Length - 1; i++)
        {
            if (words[i] == "wait" && int.TryParse(words[i + 1], out var minutes) && minutes > 0)
                return TimeSpan.FromMinutes(minutes);
        }

        return null;
    }
}
