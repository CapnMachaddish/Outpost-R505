using System.Text.RegularExpressions;
using Robust.Shared.Utility;

namespace Content.Shared._WG.ChatFormatting;

/// <summary>One emphasised stretch of a message: where its two delimiters sit, and which delimiter they are.</summary>
public readonly record struct WGEmphasisSpan(int Open, int Close, char Delimiter);

/// <summary>
/// Player chat emphasis: |italic|, +bold+ and ^small^, with ~ escaping a delimiter. The server applies it to chat;
/// the client uses it to preview a message before sending.
/// </summary>
/// <remarks>
/// A rich-text tag swaps the whole font, so a tag inside another replaces its style instead of adding to it. Every
/// tag written here therefore names all the emphasis in force where it opens: bold inside italic is
/// <c>[bolditalic]</c>, and small keeps the style around it as <c>[bold size=8]</c>.
/// </remarks>
public static class WGChatEmphasis
{
    public const char ItalicDelimiter = '|';
    public const char BoldDelimiter = '+';
    public const char SmallDelimiter = '^';

    /// <summary>The font size of ^small^ text.</summary>
    public const int SmallSize = 8;

    [Flags]
    private enum Style : byte
    {
        None = 0,
        Bold = 1,
        Italic = 2,
        Small = 4,
    }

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
    /// only the emphasis delimiters become tags. <paramref name="italic"/> says the wrap already sets the words in
    /// italics, as an emote's does, so bold in them comes out bold italic.
    /// </summary>
    public static string Safe(string message, bool italic = false)
    {
        return Convert(FormattedMessage.EscapeText(message), italic);
    }

    /// <summary>
    /// Converts |italic|, +bold+ and ^small^ to BBCode; an input that times out comes back unchanged.
    /// <paramref name="italic"/> is as in <see cref="Safe"/>.
    /// </summary>
    public static string Convert(string message, bool italic = false)
    {
        try
        {
            return Parse(message, italic ? Style.Italic : Style.None);
        }
        catch (RegexMatchTimeoutException)
        {
            return message;
        }
    }

    /// <summary>
    /// The emphasised stretches of <paramref name="message"/> as <see cref="Convert"/> reads them, outer ones before
    /// the ones inside them. Empty when the input times out.
    /// </summary>
    public static List<WGEmphasisSpan> Spans(string message)
    {
        var spans = new List<WGEmphasisSpan>();
        try
        {
            AddSpans(message, 0, spans);
        }
        catch (RegexMatchTimeoutException)
        {
            spans.Clear();
        }

        return spans;
    }

    private static void AddSpans(string input, int offset, List<WGEmphasisSpan> spans)
    {
        foreach (Match match in Pattern.Matches(input))
        {
            if (!match.Groups[2].Success)
                continue;

            var open = offset + match.Index;
            spans.Add(new WGEmphasisSpan(open, open + match.Length - 1, match.Groups[2].Value[0]));
            AddSpans(match.Groups[3].Value, offset + match.Groups[3].Index, spans);
        }
    }

    private static string Parse(string input, Style outer)
    {
        return Pattern.Replace(input, m =>
        {
            // An escaped delimiter like ~+ becomes the bare character.
            if (m.Groups[1].Success)
                return m.Groups[1].Value;

            var style = outer | m.Groups[2].Value[0] switch
            {
                ItalicDelimiter => Style.Italic,
                BoldDelimiter => Style.Bold,
                _ => Style.Small,
            };

            var tag = Tag(style);
            var open = (style & Style.Small) != 0 ? $"[{tag} size={SmallSize}]" : $"[{tag}]";
            return $"{open}{Parse(m.Groups[3].Value, style)}[/{tag}]";
        });
    }

    /// <summary>The one tag that draws every emphasis in <paramref name="style"/>; small is its size attribute.</summary>
    private static string Tag(Style style)
    {
        return (style & (Style.Bold | Style.Italic)) switch
        {
            Style.Bold | Style.Italic => "bolditalic",
            Style.Bold => "bold",
            Style.Italic => "italic",
            _ => "font",
        };
    }
}
