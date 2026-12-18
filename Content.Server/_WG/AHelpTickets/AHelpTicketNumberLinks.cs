using System.Text.RegularExpressions;

namespace Content.Server._WG.AHelpTickets;

/// <summary>Turns a ticket number such as <c>#12</c> in an admin chat line into a link that opens that ticket for staff.</summary>
public static class AHelpTicketNumberLinks
{
    /// <summary>The client's <c>WGTicketNumberLinkTag</c> reads this tag.</summary>
    public const string TagName = "wgticketnum";

    // Not part of a word, a path or a longer #run, so "x#7", "/#7", "##7" and "#7a" stay text. Nine digits fit an int.
    private static readonly Regex Number = new(@"(?<![\w#/])#([1-9][0-9]{0,8})(?!\w)", RegexOptions.Compiled);

    /// <summary>
    /// Links every ticket number in text that has already been through <c>FormattedMessage.EscapeText</c>, so the
    /// only markup in the result is the links added here.
    /// </summary>
    public static string Link(string escaped)
    {
        return Number.Replace(escaped, match => string.Concat("[", TagName, "=", match.Groups[1].Value, "/]"));
    }
}
