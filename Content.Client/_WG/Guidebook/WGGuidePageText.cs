using System.Text;
using System.Text.RegularExpressions;

namespace Content.Client._WG.Guidebook;

/// <summary>A heading on a guide page: 1 for <c>#</c>, 2 for <c>##</c>, 3 for <c>###</c>, and a slug unique on its page.</summary>
public sealed record WGGuideHeading(int Level, string Text, string Slug)
{
    /// <summary>False for a <c>#</c> line the page parser reads as part of the paragraph above it, so never draws as a heading.</summary>
    public bool Drawn { get; init; } = true;
}

/// <summary>A link on a guide page: its target entry ID, the text it shows and whether it opens the lore book.</summary>
public sealed record WGGuideLink(string Target, string Text, bool Lore);

/// <summary>Reads guide page markup for search, outlines and links without building any controls.</summary>
public static class WGGuidePageText
{
    // An opener after an odd run of backslashes is escaped: text the page shows, such as an example, and not a tag.
    // A page is read in two stages. The page parser takes comments, tags and its own escapes (PageEscape) first; what
    // is left of a paragraph is rich text, which reads its backslashes again. So tags in angle brackets are matched in
    // the page as written, and links and other bracket tags only after UnescapePage.
    private const string Unescaped = @"(?<=(?<!\\)(?:\\\\)*)";

    private static readonly Regex PageEscape = new(@"\\([<>\\\-="" nt])");

    private static readonly Regex Comment = new(Unescaped + "<!--.*?-->", RegexOptions.Singleline);
    private static readonly Regex Heading = new(@"^[ \t]*(#{1,3})[ \t]*([^\r\n]+)", RegexOptions.Multiline);
    private static readonly Regex Link = new(Unescaped + "\\[(textlink|lorelink)\\s*=\\s*\"([^\"]*)\"[^\\]]*?\\blink\\s*=\\s*\"([^\"]+)\"[^\\]]*\\]");
    private static readonly Regex Embed = new(Unescaped + "<\\s*GuideEntityEmbed\\b[^>]*?\\bEntity\\s*=\\s*\"([^\"]+)\"");
    private static readonly Regex XmlTag = new(Unescaped + "<[^<>]*>");
    private static readonly Regex MarkupTag = new(Unescaped + @"\[/?[A-Za-z][^\[\]]*\]");
    private static readonly Regex LineMarks = new(@"^[ \t]*(#{1,3}|-{1,2})[ \t]*", RegexOptions.Multiline);
    private static readonly Regex Escape = new(@"\\(.)");
    private static readonly Regex Spaces = new(@"\s+");
    private static readonly Regex SlugTag = new(@"\[[^\]]*\]");

    /// <summary>The markup with comments removed. Everything else here reads from this.</summary>
    public static string StripComments(string text)
    {
        return Comment.Replace(text, string.Empty);
    }

    /// <summary>The headings in page order.</summary>
    public static List<WGGuideHeading> Headings(string text)
    {
        var headings = new List<WGGuideHeading>();
        var used = new HashSet<string>();
        var stripped = StripComments(text);
        var drawnEnd = -1;
        foreach (Match match in Heading.Matches(stripped))
        {
            var title = match.Groups[2].Value.Trim();
            if (title.Length == 0)
                continue;

            var drawn = StartsBlock(stripped, match.Index, drawnEnd);
            if (drawn)
                drawnEnd = match.Index + match.Length;

            headings.Add(new WGGuideHeading(match.Groups[1].Value.Length, title, UniqueSlug(title, used)) { Drawn = drawn });
        }

        return headings;
    }

    /// <summary>
    /// Whether a heading line starts a block, which the page parser needs to draw it as a heading: first in the text,
    /// after a tag, after a blank line, or straight after a drawn heading ending at <paramref name="drawnEnd"/>.
    /// Otherwise it is one more line of the paragraph above.
    /// </summary>
    private static bool StartsBlock(string text, int at, int drawnEnd)
    {
        var newlines = 0;
        var i = at - 1;
        for (; i >= 0 && char.IsWhiteSpace(text[i]); i--)
        {
            if (text[i] == '\n')
                newlines++;
        }

        return i < 0 || text[i] == '>' || newlines >= 2 || i < drawnEnd;
    }

    /// <summary>
    /// Where each of <see cref="Headings"/> starts in <see cref="Plain"/> of the same text. <paramref name="length"/> is
    /// the plain length the pieces between headings add up to; it differs from the real one when the text can't be cut
    /// at its heading lines, such as with a tag left open across one, and the offsets are then no use.
    /// </summary>
    public static List<int> HeadingOffsets(string text, out int length)
    {
        var stripped = StripComments(text);
        var offsets = new List<int>();
        var from = 0;
        length = 0;
        foreach (Match match in Heading.Matches(stripped))
        {
            if (match.Groups[2].Value.Trim().Length == 0)
                continue;

            length = PlainJoined(length, stripped.Substring(from, match.Index - from));
            offsets.Add(length == 0 ? 0 : length + 1);
            from = match.Index;
        }

        length = PlainJoined(length, stripped.Substring(from));
        return offsets;
    }

    /// <summary>Every <c>textlink</c> and <c>lorelink</c> in page order, repeats included.</summary>
    public static List<WGGuideLink> Links(string text)
    {
        var links = new List<WGGuideLink>();
        foreach (Match match in Link.Matches(UnescapePage(StripComments(text))))
        {
            links.Add(new WGGuideLink(match.Groups[3].Value, match.Groups[2].Value, match.Groups[1].Value == "lorelink"));
        }

        return links;
    }

    /// <summary>The entity prototype IDs of the page's <c>GuideEntityEmbed</c> tags, each once, in page order.</summary>
    public static List<string> Embeds(string text)
    {
        var embeds = new List<string>();
        var seen = new HashSet<string>();
        foreach (Match match in Embed.Matches(StripComments(text)))
        {
            var id = match.Groups[1].Value;
            if (seen.Add(id))
                embeds.Add(id);
        }

        return embeds;
    }

    /// <summary>The words a reader sees: tags, comments and heading and list marks gone, link text kept, spaces collapsed.</summary>
    public static string Plain(string text)
    {
        var plain = StripComments(text);
        plain = XmlTag.Replace(plain, " ");
        plain = UnescapePage(plain);
        plain = Link.Replace(plain, match => match.Groups[2].Value);
        plain = MarkupTag.Replace(plain, string.Empty);
        plain = LineMarks.Replace(plain, string.Empty);
        plain = Escape.Replace(plain, match => match.Groups[1].Value);
        return Spaces.Replace(plain, " ").Trim();
    }

    /// <summary>
    /// Which drawn heading label each heading owns: for every heading, an index into <paramref name="labels"/> (the
    /// level and plain text of each label the page parser drew, in page order), or -1. An undrawn heading gets none,
    /// and takes none from a later heading with the same text.
    /// </summary>
    public static int[] PairHeadings(IReadOnlyList<WGGuideHeading> headings, IReadOnlyList<(int Level, string Text)> labels)
    {
        var pairs = new int[headings.Count];
        var next = 0;
        for (var i = 0; i < headings.Count; i++)
        {
            pairs[i] = -1;
            if (!headings[i].Drawn)
                continue;

            var level = Math.Clamp(headings[i].Level, 1, 3);
            var text = Plain(headings[i].Text);
            for (var j = next; j < labels.Count; j++)
            {
                if (labels[j].Level != level || labels[j].Text != text)
                    continue;

                pairs[i] = j;
                next = j + 1;
                break;
            }
        }

        return pairs;
    }

    /// <summary>The text with the page parser's own escapes taken out, as rich text then reads it.</summary>
    private static string UnescapePage(string text)
    {
        return PageEscape.Replace(text, match => match.Value[1] switch
        {
            'n' => "\n",
            't' => "\t",
            var c => c.ToString(),
        });
    }

    /// <summary>
    /// A slug such as <c>core-rules</c>, the same one the web guide makes: markup tags removed, A to Z lowercased, each
    /// run of characters outside <c>a-z0-9</c> one dash, no dash at either end, <c>section</c> if nothing is left.
    /// </summary>
    public static string Slug(string title)
    {
        var builder = new StringBuilder();
        var dash = false;
        foreach (var c in SlugTag.Replace(title, string.Empty).Trim())
        {
            var lower = c is >= 'A' and <= 'Z' ? (char) (c + ('a' - 'A')) : c;
            if (lower is >= 'a' and <= 'z' or >= '0' and <= '9')
            {
                if (dash && builder.Length > 0)
                    builder.Append('-');
                builder.Append(lower);
                dash = false;
            }
            else
            {
                dash = true;
            }
        }

        return builder.Length > 0 ? builder.ToString() : "section";
    }

    /// <summary>FNV-1a over the text's UTF-16 code units. The same text gives the same hash in every session.</summary>
    public static ulong Hash(string text)
    {
        var hash = 14695981039346656037UL;
        foreach (var c in text)
        {
            hash ^= c;
            hash *= 1099511628211UL;
        }

        return hash;
    }

    /// <summary>The length of plain text once this piece's plain text follows it after one space.</summary>
    private static int PlainJoined(int length, string piece)
    {
        var plain = Plain(piece).Length;
        return plain == 0 ? length : length == 0 ? plain : length + 1 + plain;
    }

    private static string UniqueSlug(string title, HashSet<string> used)
    {
        var slug = Slug(title);
        if (used.Add(slug))
            return slug;

        for (var i = 2; ; i++)
        {
            var numbered = string.Concat(slug, "-", i.ToString());
            if (used.Add(numbered))
                return numbered;
        }
    }
}
