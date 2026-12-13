using System.Text;
using Robust.Shared.Utility;

namespace Content.Shared._WG.ChatFormatting;

/// <summary>One emphasised stretch of a message: where its two delimiters sit, and which delimiter they are.</summary>
public readonly record struct WGEmphasisSpan(int Open, int Close, char Delimiter);

/// <summary>
/// Player chat emphasis: |italic|, +bold+ and ^small^, with ~ escaping a delimiter. The server applies it to chat;
/// the client uses it to preview a message before sending.
/// </summary>
/// <remarks>
/// <para>
/// Each delimiter pairs with the next one like it. A pair with no text between, as in <c>C++</c>, and a delimiter left
/// without a pair show as typed. Stretches of different emphasis may cross, as in <c>+a |b+ c|</c>: the tags are closed and
/// opened again where they cross, so the markup always nests.
/// </para>
/// <para>
/// A rich-text tag swaps the whole font, so a tag inside another replaces its style instead of adding to it. Every
/// tag written here therefore names all the emphasis in force where it opens: bold inside italic is
/// <c>[bolditalic]</c>, and small keeps the style around it as <c>[bold size=8]</c>.
/// </para>
/// </remarks>
public static class WGChatEmphasis
{
    public const char ItalicDelimiter = '|';
    public const char BoldDelimiter = '+';
    public const char SmallDelimiter = '^';

    /// <summary>The font size of ^small^ text.</summary>
    public const int SmallSize = 8;

    private const char Escape = '~';

    [Flags]
    private enum Style : byte
    {
        None = 0,
        Bold = 1,
        Italic = 2,
        Small = 4,
    }

    /// <summary>
    /// A player's words made safe to put in a chat wrap: any markup they typed is escaped, so it shows as text, and
    /// only the emphasis delimiters become tags. <paramref name="italic"/> says the wrap already sets the words in
    /// italics, as an emote's does, so bold in them comes out bold italic.
    /// </summary>
    public static string Safe(string message, bool italic = false)
    {
        return Convert(FormattedMessage.EscapeText(message), italic);
    }

    /// <summary>Converts |italic|, +bold+ and ^small^ to BBCode. <paramref name="italic"/> is as in <see cref="Safe"/>.</summary>
    public static string Convert(string message, bool italic = false)
    {
        var partners = Pair(message);
        var outer = italic ? Style.Italic : Style.None;
        var result = new StringBuilder(message.Length + 32);

        // The delimiters open here, outermost first, and how many of them have had their tag written. A tag is only
        // written before text, so a stretch closed and opened again where two cross leaves no empty pair of tags.
        var open = new List<char>(3);
        var written = 0;

        for (var i = 0; i < message.Length; i++)
        {
            if (IsEscape(message, i))
                continue;

            var partner = partners[i];
            if (partner > i)
            {
                open.Add(message[i]);
                continue;
            }

            if (partner >= 0)
            {
                // Whatever opened inside this stretch is closed with it, and opens again after it.
                var at = open.LastIndexOf(message[i]);
                for (var level = written - 1; level >= at; level--)
                {
                    result.Append("[/").Append(Tag(StyleAt(open, level, outer))).Append(']');
                }

                written = Math.Min(written, at);
                open.RemoveAt(at);
                continue;
            }

            for (; written < open.Count; written++)
            {
                var style = StyleAt(open, written, outer);
                result.Append('[').Append(Tag(style));
                if ((style & Style.Small) != 0)
                    result.Append(" size=").Append(SmallSize);
                result.Append(']');
            }

            result.Append(message[i]);
        }

        return result.ToString();
    }

    /// <summary>The emphasised stretches of <paramref name="message"/> as <see cref="Convert"/> reads them, in the order they open.</summary>
    public static List<WGEmphasisSpan> Spans(string message)
    {
        var partners = Pair(message);
        var spans = new List<WGEmphasisSpan>();
        for (var i = 0; i < message.Length; i++)
        {
            if (partners[i] > i)
                spans.Add(new WGEmphasisSpan(i, partners[i], message[i]));
        }

        return spans;
    }

    /// <summary>
    /// Whether <paramref name="message"/> opens with a ^small^ stretch rather than a language prefix: its first ^ pairs
    /// with a later one, and no ^ is left over for a prefix to have used.
    /// </summary>
    public static bool OpensSmall(string message)
    {
        if (message.Length == 0 || message[0] != SmallDelimiter)
            return false;

        if (Pair(message)[0] < 0)
            return false;

        var count = 0;
        for (var i = 0; i < message.Length; i++)
        {
            if (message[i] == SmallDelimiter && !IsEscaped(message, i))
                count++;
        }

        return count % 2 == 0;
    }

    /// <summary>For each character, the index of the delimiter it pairs with, or -1.</summary>
    private static int[] Pair(string message)
    {
        var partners = new int[message.Length];
        Array.Fill(partners, -1);

        // The last delimiter of each kind still waiting for its pair: italic, bold, small. With each, how much text came
        // before it, so a pair that would hold nothing but other delimiters is seen.
        var waiting = new[] { -1, -1, -1 };
        var textBefore = new[] { 0, 0, 0 };
        var text = 0;
        for (var i = 0; i < message.Length; i++)
        {
            if (!IsDelimiter(message[i]) || IsEscaped(message, i))
            {
                if (!IsEscape(message, i))
                    text++;
                continue;
            }

            var kind = message[i] switch
            {
                ItalicDelimiter => 0,
                BoldDelimiter => 1,
                _ => 2,
            };

            var opener = waiting[kind];
            if (opener < 0)
            {
                waiting[kind] = i;
                textBefore[kind] = text;
                continue;
            }

            // A pair with no text between, as in "C++" or "|+|", holds nothing, and both stay as typed.
            if (text > textBefore[kind])
            {
                partners[opener] = i;
                partners[i] = opener;
            }

            waiting[kind] = -1;
        }

        return partners;
    }

    private static bool IsDelimiter(char character)
    {
        return character is ItalicDelimiter or BoldDelimiter or SmallDelimiter;
    }

    /// <summary>Whether the character at <paramref name="index"/> is a ~ that makes the delimiter after it plain text.</summary>
    private static bool IsEscape(string message, int index)
    {
        return message[index] == Escape && index + 1 < message.Length && IsDelimiter(message[index + 1]);
    }

    private static bool IsEscaped(string message, int index)
    {
        return index > 0 && message[index - 1] == Escape;
    }

    /// <summary>The emphasis in force at a level of the open delimiters: that one's and every one outside it.</summary>
    private static Style StyleAt(List<char> open, int level, Style outer)
    {
        var style = outer;
        for (var i = 0; i <= level; i++)
        {
            style |= open[i] switch
            {
                ItalicDelimiter => Style.Italic,
                BoldDelimiter => Style.Bold,
                _ => Style.Small,
            };
        }

        return style;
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
