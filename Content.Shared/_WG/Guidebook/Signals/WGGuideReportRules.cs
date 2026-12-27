namespace Content.Shared._WG.Guidebook.Signals;

/// <summary>The limits page reports are held to, on the client before sending and on the server on arrival.</summary>
public static class WGGuideReportRules
{
    /// <summary>A report shorter than this, once trimmed, is refused.</summary>
    public const int MinTextLength = 5;

    /// <summary>The longest report text accepted.</summary>
    public const int MaxTextLength = 1000;

    /// <summary>The longest staff reply stored.</summary>
    public const int MaxReplyLength = 1000;

    /// <summary>The longest section slug accepted.</summary>
    public const int MaxHeadingLength = 128;

    /// <summary>The most replies sent to a player at once.</summary>
    public const int MaxRepliesPerMessage = 10;

    /// <summary>The status of a report staff closed without a fix, as a reply carries it.</summary>
    public const string StatusDismissed = "dismissed";

    /// <summary>
    /// Report text as stored: trimmed, with control characters other than line breaks and tabs removed. Null when it is
    /// shorter than <see cref="MinTextLength"/> or longer than <see cref="MaxTextLength"/>.
    /// </summary>
    public static string? CleanText(string? raw)
    {
        if (raw == null)
            return null;

        var text = raw.Trim();
        if (text.Length > MaxTextLength)
            return null;

        var builder = new System.Text.StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (char.IsControl(c) && c != '\n' && c != '\t')
                continue;

            builder.Append(c);
        }

        var clean = builder.ToString();
        return clean.Length < MinTextLength ? null : clean;
    }

    /// <summary>Whether a section slug is shaped like one: short, and lowercase letters, digits or '-' only.</summary>
    public static bool ValidHeading(string? heading)
    {
        if (string.IsNullOrEmpty(heading) || heading.Length > MaxHeadingLength)
            return false;

        foreach (var c in heading)
        {
            if (c is not (>= 'a' and <= 'z' or >= '0' and <= '9' or '-'))
                return false;
        }

        return true;
    }
}
