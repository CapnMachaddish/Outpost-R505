using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Content.Server._WG.Audio.InternetSound;

/// <summary>Tidies a song's title from its source for players to read.</summary>
public static class InternetSoundTitle
{
    // A hashtag: a word that starts a token with # and has a letter in it, so "#shorts" goes but "C#" and "#1" stay.
    private static readonly Regex Hashtag = new(@"(?<!\S)#(?=[\p{L}\p{N}_]*\p{L})[\p{L}\p{N}_]+", RegexOptions.Compiled);
    private static readonly Regex Spaces = new(@"\s{2,}", RegexOptions.Compiled);

    /// <summary>Longest title put in chat.</summary>
    public const int ChatLength = 80;

    /// <summary>The title as one short line of plain text for chat: no control or invisible formatting characters.</summary>
    public static string ForChat(string title)
    {
        var builder = new StringBuilder();
        foreach (var rune in title.EnumerateRunes())
        {
            if (Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format
                or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
                continue;

            if (builder.Length + rune.Utf16SequenceLength > ChatLength)
                return builder.ToString().TrimEnd() + "…";

            builder.Append(rune.ToString());
        }

        return builder.ToString().Trim();
    }

    /// <summary>The title without hashtags, such as YouTube Shorts add; the original when nothing else is left.</summary>
    public static string Clean(string title)
    {
        var cleaned = Spaces.Replace(Hashtag.Replace(title, string.Empty), " ").Trim().TrimEnd('-', '|', '·', ':', ',').TrimEnd();
        return cleaned.Length == 0 ? title.Trim() : cleaned;
    }
}
