namespace Content.Server._WG.Guidebook;

/// <summary>The statuses a suggested guidebook edit moves through, as stored.</summary>
public static class WGGuideRevisionStatus
{
    public const string Pending = "pending";
    public const string Approved = "approved";
    public const string Rejected = "rejected";
    public const string Superseded = "superseded";
    public const string Stale = "stale";
    public const string Merged = "merged";
}

/// <summary>What one page gained on one day, added to its stored totals.</summary>
public sealed record WGGuidePageStatDelta(string Page, int Views, int UniquePlayers, long Seconds);

/// <summary>One page's stored totals for one UTC day.</summary>
public sealed record WGGuidePageStatRow(DateTime Day, string Page, int Views, int UniquePlayers, long Seconds);

/// <summary>A search term that found nothing, and how often it was made over the days asked for.</summary>
public sealed record WGGuideSearchMissTotal(string Term, int Count);

/// <summary>A player's stored vote on one page.</summary>
public sealed record WGGuideRating(string PageHash, bool Helpful, string? Reason, DateTime Time);

/// <summary>
/// The votes on one page cast against one version of its text. <see cref="Reasons"/> counts the unhelpful votes
/// that gave a reason, by reason.
/// </summary>
public sealed record WGGuideRatingTotal(string Page, string PageHash, int Yes, int No, Dictionary<string, int> Reasons);

/// <summary>A suggested page edit, text and all.</summary>
public sealed record WGGuideRevision(
    int Id,
    string Page,
    Guid AuthorUserId,
    string AuthorName,
    string BaseHash,
    string Text,
    string Summary,
    string Status,
    Guid? ReviewerUserId,
    string? ReviewerName,
    string? ReviewNote,
    DateTime Created,
    DateTime? Reviewed,
    bool Live);

/// <summary>A suggested page edit without its text: what review lists need.</summary>
public sealed record WGGuideRevisionSummary(
    int Id,
    string Page,
    Guid AuthorUserId,
    string AuthorName,
    string BaseHash,
    string Summary,
    string Status,
    string? ReviewerName,
    DateTime Created,
    DateTime? Reviewed,
    bool Live);

/// <summary>The revision of a page served to clients in place of its shipped text.</summary>
public sealed record WGGuideLiveRevision(int Id, string Page, string Text, string BaseHash);

/// <summary>A player credited for a page: they wrote an approved or merged edit to it.</summary>
public sealed record WGGuideRevisionAuthor(Guid UserId, string Name);

/// <summary>The statuses a guidebook page report moves through, as stored.</summary>
public static class WGGuideReportStatus
{
    public const string Open = "open";
    public const string Resolved = "resolved";
    public const string Dismissed = "dismissed";

    /// <summary>Every status, in the order the panel lists them.</summary>
    public static readonly string[] All = { Open, Resolved, Dismissed };
}

/// <summary>One look at a page by one player: when it was opened, UTC, and how long it stayed open.</summary>
public sealed record WGGuideVisit(Guid Player, string Page, DateTime Opened, int Seconds);

/// <summary>One player's looks at one page over a range: how many, how long in all, and the latest.</summary>
public sealed record WGGuideVisitor(Guid Player, int Views, long Seconds, DateTime LastOpened);

/// <summary>How many different players opened a page over a range.</summary>
public sealed record WGGuidePageReaders(string Page, int Readers);

/// <summary>A player's report of a problem with a page, with how staff handled it.</summary>
public sealed record WGGuideReport(
    int Id,
    Guid Player,
    string Page,
    string? Heading,
    string PageHash,
    string Text,
    string Status,
    DateTime Created,
    Guid? HandledByUserId,
    string? HandledByName,
    DateTime? HandledAt,
    string? Reply,
    bool ReplySeen);
