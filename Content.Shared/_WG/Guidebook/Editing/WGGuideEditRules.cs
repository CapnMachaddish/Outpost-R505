using System.Text;
using Content.Shared._WG.Guidebook.Markdown;
using Robust.Shared.Utility;

namespace Content.Shared._WG.Guidebook.Editing;

/// <summary>Why a player can't suggest an edit right now.</summary>
public enum WGGuideEditBlock : byte
{
    None,
    Disabled,
    Playtime,
    DailyLimit,

    /// <summary>The server has not read the player's playtime yet.</summary>
    Loading,
}

/// <summary>What happens to a live or pending revision once the shipped page is known.</summary>
public enum WGGuideRevisionCheck : byte
{
    /// <summary>Nothing changes.</summary>
    Keep,

    /// <summary>Stop serving it; its status stays. The shipped page already holds it.</summary>
    Retire,

    /// <summary>The shipped page changed since it was written: mark it stale and stop serving it.</summary>
    Stale,
}

/// <summary>The rules of suggested page edits that need no server: limits, validation, eligibility and staleness.</summary>
public static class WGGuideEditRules
{
    /// <summary>The most a page's stored text may be, in UTF-8 bytes.</summary>
    public const int MaxTextBytes = 64 * 1024;

    /// <summary>Longest summary, as the table stores it.</summary>
    public const int MaxSummary = 256;

    /// <summary>Longest review note, as the table stores it.</summary>
    public const int MaxNote = 512;

    /// <summary>Longest stored player name.</summary>
    public const int MaxName = 64;

    /// <summary>The window the daily limit counts over.</summary>
    public static readonly TimeSpan LimitWindow = TimeSpan.FromHours(24);

    /// <summary>
    /// Whether a player may suggest an edit, and if not why. Staff (<paramref name="staff"/>) skip the playtime floor and
    /// the daily limit. <paramref name="playtime"/> is null while the server has not read it.
    /// </summary>
    public static WGGuideEditBlock Eligibility(bool enabled, bool staff, TimeSpan? playtime, int minMinutes,
        int sentToday, int dailyLimit)
    {
        if (!enabled)
            return WGGuideEditBlock.Disabled;

        if (staff)
            return WGGuideEditBlock.None;

        if (playtime is not { } played)
            return WGGuideEditBlock.Loading;

        if (played.TotalMinutes < minMinutes)
            return WGGuideEditBlock.Playtime;

        return sentToday >= dailyLimit ? WGGuideEditBlock.DailyLimit : WGGuideEditBlock.None;
    }

    /// <summary>Whole minutes of playtime still needed, at least 1 while any is.</summary>
    public static int MinutesLeft(TimeSpan? playtime, int minMinutes)
    {
        var left = minMinutes - (playtime?.TotalMinutes ?? 0);
        return left <= 0 ? 0 : Math.Max(1, (int) Math.Ceiling(left));
    }

    /// <summary>
    /// The file name an approved edit of a page is served under in <c>/Uploaded/guidebook</c>. It takes the extension of
    /// the entry's own page, so the override is in the same format: <c>&lt;EntryId&gt;.md</c> for a Markdown page.
    /// </summary>
    public static string UploadName(string id, ResPath page)
    {
        return WGGuideMarkdown.IsMarkdownPath(page) ? $"{id}.md" : $"{id}.xml";
    }

    /// <summary>
    /// The Fluent id of what keeps a page's text from parsing, or null. The text is in the format of
    /// <paramref name="page"/>, the entry's own page path, and is turned into document markup first, as the book does.
    /// </summary>
    public static string? CheckMarkup(string text, ResPath page, Func<string, bool>? knownTag = null)
    {
        var markup = WGGuidePageSource.ToMarkup(text, page);
        return WGGuideMarkupCheck.ErrorId(WGGuideMarkupCheck.Check(markup, knownTag));
    }

    /// <summary>
    /// The Fluent id of what is wrong with a suggestion's text and summary, or null. <paramref name="original"/> is the
    /// page text, as stored, the writer started from. The markup is checked apart, by <see cref="CheckMarkup"/>.
    /// </summary>
    public static string? Validate(string text, string original, string summary)
    {
        if (string.IsNullOrWhiteSpace(text))
            return "wg-guidebook-edit-error-empty";

        if (Encoding.UTF8.GetByteCount(text) > MaxTextBytes)
            return "wg-guidebook-edit-error-too-long";

        if (WGGuideTextHash.Normalize(text) == WGGuideTextHash.Normalize(original))
            return "wg-guidebook-edit-error-unchanged";

        var trimmed = summary.Trim();
        if (trimmed.Length == 0)
            return "wg-guidebook-edit-error-no-summary";

        return trimmed.Length > MaxSummary ? "wg-guidebook-edit-error-summary-long" : null;
    }

    /// <summary>
    /// What to do with a live revision now that the shipped page's hash is known (null when it can't be read). One
    /// whose text is the shipped page retires; one written against another version of the page goes stale, unless it
    /// was merged, in which case the repository took it in and it retires.
    /// </summary>
    public static WGGuideRevisionCheck CheckLive(string status, string baseHash, string textHash, string? shippedHash)
    {
        if (shippedHash == null)
            return WGGuideRevisionCheck.Keep;

        if (textHash == shippedHash)
            return WGGuideRevisionCheck.Retire;

        if (baseHash == shippedHash)
            return WGGuideRevisionCheck.Keep;

        return status == WGGuideRevisionStatusIds.Merged ? WGGuideRevisionCheck.Retire : WGGuideRevisionCheck.Stale;
    }

    /// <summary>Whether a pending suggestion was written against another version of the shipped page.</summary>
    public static bool PendingIsStale(string baseHash, string? shippedHash)
    {
        return shippedHash != null && baseHash != shippedHash;
    }

    /// <summary>Text fit to store: no NUL, lone surrogates or control characters other than new lines and tabs, LF only.</summary>
    public static string Clean(string? text, int max, bool multiline)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        text = WGGuideTextHash.Normalize(text);
        var builder = new StringBuilder(Math.Min(text.Length, max));
        for (var i = 0; i < text.Length && builder.Length < max; i++)
        {
            var c = text[i];
            if (char.IsHighSurrogate(c))
            {
                if (i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]) && builder.Length + 2 <= max)
                    builder.Append(c).Append(text[++i]);
                continue;
            }

            if (char.IsLowSurrogate(c))
                continue;

            if (c is '\n' or '\t')
                builder.Append(multiline ? c : ' ');
            else if (!char.IsControl(c))
                builder.Append(c);
        }

        return multiline ? builder.ToString() : builder.ToString().Trim();
    }
}

/// <summary>The stored status names, shared so the client can read them in review lists.</summary>
public static class WGGuideRevisionStatusIds
{
    public const string Pending = "pending";
    public const string Approved = "approved";
    public const string Rejected = "rejected";
    public const string Superseded = "superseded";
    public const string Stale = "stale";
    public const string Merged = "merged";
}
