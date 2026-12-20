using System.Text;

namespace Content.Shared._WG.Guidebook.Editing;

/// <summary>
/// The guide page hash both sides use: FNV-1a 64 over the text's UTF-16 code units, the same as the client's
/// <c>WGGuidePageText.Hash</c>. <see cref="ContentHash"/> first turns CRLF into LF, so a page read from a Windows
/// checkout and the same page from a Linux build hash alike.
/// </summary>
public static class WGGuideTextHash
{
    private const ulong Offset = 14695981039346656037UL;
    private const ulong Prime = 1099511628211UL;

    /// <summary>FNV-1a 64 of the text exactly as given.</summary>
    public static ulong Hash(string text)
    {
        var hash = Offset;
        foreach (var c in text)
        {
            hash ^= c;
            hash *= Prime;
        }

        return hash;
    }

    /// <summary>A hash as 16 lowercase hex digits, the form stored and sent.</summary>
    public static string Hex(ulong hash)
    {
        return hash.ToString("x16");
    }

    /// <summary>The text with a leading byte order mark dropped and every CRLF or lone CR made LF.</summary>
    public static string Normalize(string text)
    {
        if (text.Length > 0 && text[0] == '\uFEFF')
            text = text.Substring(1);

        if (text.IndexOf('\r') < 0)
            return text;

        var builder = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c != '\r')
            {
                builder.Append(c);
                continue;
            }

            builder.Append('\n');
            if (i + 1 < text.Length && text[i + 1] == '\n')
                i++;
        }

        return builder.ToString();
    }

    /// <summary>The hex hash of the normalized text: what edits compare pages by.</summary>
    public static string ContentHash(string text)
    {
        return Hex(Hash(Normalize(text)));
    }

    /// <summary>Whether a string looks like a stored hash: 16 lowercase hex digits.</summary>
    public static bool IsHash(string? value)
    {
        if (value is not { Length: 16 })
            return false;

        foreach (var c in value)
        {
            if (c is not (>= '0' and <= '9' or >= 'a' and <= 'f'))
                return false;
        }

        return true;
    }
}
