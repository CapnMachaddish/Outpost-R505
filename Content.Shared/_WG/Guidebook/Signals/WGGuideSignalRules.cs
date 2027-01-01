using System.Text;

namespace Content.Shared._WG.Guidebook.Signals;

/// <summary>The limits reading totals, missed searches and votes are held to, on the client before sending and on the server on arrival.</summary>
public static class WGGuideSignalRules
{
    /// <summary>Shorter views are not counted.</summary>
    public const int MinViewSeconds = 2;

    /// <summary>A longer view counts as this long.</summary>
    public const int MaxViewSeconds = 600;

    /// <summary>The most views one batch carries.</summary>
    public const int MaxViewsPerBatch = 30;

    /// <summary>The most missed searches one batch carries.</summary>
    public const int MaxTermsPerBatch = 20;

    public const int MinTermLength = 3;
    public const int MaxTermLength = 64;

    /// <summary>The longest page ID accepted.</summary>
    public const int MaxPageLength = 128;

    /// <summary>A page hash is this many lowercase hex digits.</summary>
    public const int HashLength = 16;

    public const string ReasonOutdated = "outdated";
    public const string ReasonUnclear = "unclear";
    public const string ReasonMissing = "missing";
    public const string ReasonWrong = "wrong";

    /// <summary>Why a page didn't help, as stored. Each has a wg-guidebook-signals-reason-* string.</summary>
    public static readonly string[] Reasons = { ReasonOutdated, ReasonUnclear, ReasonMissing, ReasonWrong };

    /// <summary>The seconds a view counts for: null when it is too short to count, capped at <see cref="MaxViewSeconds"/>.</summary>
    public static int? ViewSeconds(double seconds)
    {
        if (double.IsNaN(seconds) || seconds < MinViewSeconds)
            return null;

        return seconds >= MaxViewSeconds ? MaxViewSeconds : (int) seconds;
    }

    /// <summary>Whether a view arriving from a client has seconds the client could have measured.</summary>
    public static bool ValidViewSeconds(int seconds)
    {
        return seconds >= MinViewSeconds && seconds <= MaxViewSeconds;
    }

    /// <summary>Whether a page ID is shaped like one: non-empty, short, and letters, digits, '_' or '-' only.</summary>
    public static bool ValidPageId(string? page)
    {
        if (string.IsNullOrEmpty(page) || page.Length > MaxPageLength)
            return false;

        foreach (var c in page)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c != '_' && c != '-')
                return false;
        }

        return true;
    }

    /// <summary>
    /// A search term as counted: trimmed, lower-cased, runs of spaces made one. Null when it has a control character or
    /// is shorter than <see cref="MinTermLength"/> or longer than <see cref="MaxTermLength"/> after that.
    /// </summary>
    public static string? NormalizeTerm(string? raw)
    {
        if (raw == null)
            return null;

        var builder = new StringBuilder(Math.Min(raw.Length, MaxTermLength + 1));
        var space = false;
        foreach (var c in raw)
        {
            if (char.IsControl(c))
                return null;

            if (char.IsWhiteSpace(c))
            {
                space = builder.Length > 0;
                continue;
            }

            if (space)
                builder.Append(' ');

            space = false;
            builder.Append(char.ToLowerInvariant(c));
            if (builder.Length > MaxTermLength)
                return null;
        }

        return builder.Length < MinTermLength ? null : builder.ToString();
    }

    /// <summary>Whether a page hash is <see cref="HashLength"/> lowercase hex digits, as page data writes it.</summary>
    public static bool ValidHash(string? hash)
    {
        if (hash == null || hash.Length != HashLength)
            return false;

        foreach (var c in hash)
        {
            if (c is not (>= '0' and <= '9' or >= 'a' and <= 'f'))
                return false;
        }

        return true;
    }

    /// <summary>Whether a vote holds together: a helpful vote has no reason, an unhelpful one has one of <see cref="Reasons"/>.</summary>
    public static bool ValidVote(bool helpful, string? reason)
    {
        return helpful ? reason == null : reason != null && Array.IndexOf(Reasons, reason) >= 0;
    }
}
