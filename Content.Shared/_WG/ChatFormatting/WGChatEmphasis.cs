using System.Text.RegularExpressions;
using Robust.Shared.Utility;

namespace Content.Shared._WG.ChatFormatting;

/// <summary>
/// Player chat emphasis: |italic|, +bold+ and ^small^, with ~ escaping a delimiter. The server applies it to chat;
/// the client uses it to preview a message before sending.
/// </summary>
public static class WGChatEmphasis
{
    // The atomic group gives every character one reading: "~" before a delimiter is an escape, anything else is
    // itself. Without it a run of tildes after an unclosed opener backtracks exponentially, and muffled whispers
    // are mostly tildes.
    private static readonly Regex Pattern = new(
        @"~([|+^])|([|+^])((?>~[|+^]|(?!\2).)+?)\2",
        RegexOptions.Singleline,
        // Player input on the game thread: one message must never hold the tick.
        TimeSpan.FromMilliseconds(100));

    /// <summary>
    /// A player's words made safe to put in a chat wrap: any markup they typed is escaped, so it shows as text, and
    /// only the emphasis delimiters become tags.
    /// </summary>
    public static string Safe(string message)
    {
        return Convert(FormattedMessage.EscapeText(message));
    }

    /// <summary>Converts |italic|, +bold+ and ^small^ to BBCode; an input that times out comes back unchanged.</summary>
    public static string Convert(string message)
    {
        try
        {
            return Parse(message);
        }
        catch (RegexMatchTimeoutException)
        {
            return message;
        }
    }

    private static string Parse(string input)
    {
        return Pattern.Replace(input, m =>
        {
            // An escaped delimiter like ~+ becomes the bare character.
            if (m.Groups[1].Success)
                return m.Groups[1].Value;

            var ch = m.Groups[2].Value[0];
            var content = Parse(m.Groups[3].Value);

            return ch switch
            {
                '|' => $"[italic]{content}[/italic]",
                '+' => $"[bold]{content}[/bold]",
                _ => $"[font size=8]{content}[/font]",
            };
        });
    }
}
