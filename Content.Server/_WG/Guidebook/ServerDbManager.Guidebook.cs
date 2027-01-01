using System.Threading;
using System.Threading.Tasks;
using Content.Server._WG.Guidebook;
using Content.Server._WG.ProfileSaves;
using Robust.Shared.Network;

namespace Content.Server.Database;

public partial interface IServerDbManager
{
    /// <summary>A player's guidebook settings as JSON, or null when they have none.</summary>
    Task<string?> GetGuidebookPlayerDataAsync(Guid userId, CancellationToken cancel = default);

    /// <summary>Saves a player's guidebook settings, replacing the ones they had.</summary>
    Task SaveGuidebookPlayerDataAsync(Guid userId, string data, CancellationToken cancel = default);

    /// <summary>Adds each page's views, players and reading time to its totals for the UTC day of <paramref name="day"/>.</summary>
    Task AddGuidebookPageStatsAsync(DateTime day, IReadOnlyCollection<WGGuidePageStatDelta> deltas, CancellationToken cancel = default);

    /// <summary>Daily page totals from the day of <paramref name="from"/> to the day of <paramref name="to"/>, both included.</summary>
    /// <param name="page">Only this page, or every page when null.</param>
    Task<List<WGGuidePageStatRow>> GetGuidebookPageStatsAsync(DateTime from, DateTime to, string? page = null,
        CancellationToken cancel = default);

    /// <summary>
    /// Adds how often each search term found nothing to its count for the UTC day of <paramref name="day"/>. Terms
    /// are cut to 64 characters; empty ones are skipped.
    /// </summary>
    Task AddGuidebookSearchMissesAsync(DateTime day, IReadOnlyDictionary<string, int> counts, CancellationToken cancel = default);

    /// <summary>The <paramref name="limit"/> most made searches that found nothing over the days given, both included.</summary>
    Task<List<WGGuideSearchMissTotal>> GetGuidebookSearchMissesAsync(DateTime from, DateTime to, int limit,
        CancellationToken cancel = default);

    /// <summary>Stores a player's vote on a page, replacing the one they had there.</summary>
    /// <param name="pageHash">The hash of the page text voted on, 16 hex digits.</param>
    /// <param name="reason">"outdated", "unclear", "missing" or "wrong" for an unhelpful vote, or null.</param>
    Task SetGuidebookRatingAsync(Guid userId, string page, string pageHash, bool helpful, string? reason,
        CancellationToken cancel = default);

    /// <summary>A player's vote on a page, or null when they have not voted on it.</summary>
    Task<WGGuideRating?> GetGuidebookRatingAsync(Guid userId, string page, CancellationToken cancel = default);

    /// <summary>
    /// The votes on each page, one total per version of its text voted on. Callers keep the total whose hash matches
    /// the page as it is now.
    /// </summary>
    /// <param name="page">Only this page, or every page when null.</param>
    Task<List<WGGuideRatingTotal>> GetGuidebookRatingTotalsAsync(string? page = null, CancellationToken cancel = default);

    /// <summary>Stores a suggested page edit and returns its number. Times are UTC.</summary>
    Task<int> AddGuidebookRevisionAsync(WolfgateGuidebookRevision revision, CancellationToken cancel = default);

    /// <summary>The suggested edit with this number, text and all, or null.</summary>
    Task<WGGuideRevision?> GetGuidebookRevisionAsync(int id, CancellationToken cancel = default);

    /// <summary>Suggested edits without their text, newest first.</summary>
    /// <param name="status">Only edits with this status, or any when null.</param>
    /// <param name="page">Only edits to this page, or any when null.</param>
    Task<List<WGGuideRevisionSummary>> GetGuidebookRevisionsAsync(string? status, string? page, int limit,
        CancellationToken cancel = default);

    /// <summary>How many edits a player has suggested since a time, for the daily limit.</summary>
    Task<int> CountGuidebookRevisionsSinceAsync(Guid authorUserId, DateTime since, CancellationToken cancel = default);

    /// <summary>Sets an edit's status and review. False when no edit has this number.</summary>
    Task<bool> SetGuidebookRevisionStatusAsync(int id, string status, Guid? reviewerUserId, string? reviewerName, string? note,
        DateTime reviewed, CancellationToken cancel = default);

    /// <summary>
    /// Makes an edit the one served for its page, clearing any other there, or stops serving it. False when no edit
    /// has this number.
    /// </summary>
    Task<bool> SetGuidebookRevisionLiveAsync(int id, bool live, CancellationToken cancel = default);

    /// <summary>Every edit served in place of its page's shipped text.</summary>
    Task<List<WGGuideLiveRevision>> GetGuidebookLiveRevisionsAsync(CancellationToken cancel = default);

    /// <summary>The players who wrote an approved or merged edit to a page, first contributor first.</summary>
    Task<List<WGGuideRevisionAuthor>> GetGuidebookRevisionAuthorsAsync(string page, CancellationToken cancel = default);

    /// <summary>Stores page visits, all in one write.</summary>
    Task AddGuidebookVisitsAsync(IReadOnlyCollection<WGGuideVisit> visits, CancellationToken cancel = default);

    /// <summary>A player's visits, newest first.</summary>
    /// <param name="before">Only visits opened before this time, for the next page of results, or all when null.</param>
    Task<List<WGGuideVisit>> GetGuidebookPlayerVisitsAsync(Guid userId, DateTime? before, int limit, CancellationToken cancel = default);

    /// <summary>
    /// Who opened a page from the UTC day of <paramref name="from"/> to that of <paramref name="to"/>, both included: each
    /// player's views, seconds and latest visit, most views first.
    /// </summary>
    Task<List<WGGuideVisitor>> GetGuidebookPageVisitorsAsync(string page, DateTime from, DateTime to, int limit,
        CancellationToken cancel = default);

    /// <summary>How many different players opened each page over the UTC days given, both included.</summary>
    /// <param name="page">Only this page, or every page when null.</param>
    Task<List<WGGuidePageReaders>> GetGuidebookReadersAsync(DateTime from, DateTime to, string? page = null,
        CancellationToken cancel = default);

    /// <summary>Deletes visits opened before a time and returns how many went.</summary>
    Task<int> PruneGuidebookVisitsAsync(DateTime before, CancellationToken cancel = default);

    /// <summary>Stores a page report and returns its number. Times are UTC.</summary>
    Task<int> AddGuidebookReportAsync(WolfgateGuidebookReport report, CancellationToken cancel = default);

    /// <summary>How many page reports a player has sent since a time, for the daily limit.</summary>
    Task<int> CountGuidebookReportsSinceAsync(Guid userId, DateTime since, CancellationToken cancel = default);

    /// <summary>The page report with this number, or null.</summary>
    Task<WGGuideReport?> GetGuidebookReportAsync(int id, CancellationToken cancel = default);

    /// <summary>Page reports, newest first.</summary>
    /// <param name="status">Only reports with this status, or any when null.</param>
    /// <param name="page">Only reports on this page, or any when null.</param>
    /// <param name="beforeId">Only reports numbered below this, for the next page of results, or all when null.</param>
    Task<List<WGGuideReport>> GetGuidebookReportsAsync(string? status, string? page, int? beforeId, int limit,
        CancellationToken cancel = default);

    /// <summary>
    /// Sets a report's status, reply and who handled it, and marks the reply unseen. False when no report has this
    /// number.
    /// </summary>
    Task<bool> DecideGuidebookReportAsync(int id, string status, string? reply, Guid? handledByUserId, string? handledByName,
        DateTime handledAt, CancellationToken cancel = default);

    /// <summary>A player's handled reports with a reply they have not dismissed, oldest first.</summary>
    Task<List<WGGuideReport>> GetGuidebookUnseenRepliesAsync(Guid userId, int limit, CancellationToken cancel = default);

    /// <summary>Marks the replies on these reports of the player's as seen and returns how many changed.</summary>
    Task<int> MarkGuidebookRepliesSeenAsync(Guid userId, IReadOnlyCollection<int> ids, CancellationToken cancel = default);

    /// <summary>Open reports per page.</summary>
    /// <param name="page">Only this page, or every page when null.</param>
    Task<Dictionary<string, int>> GetGuidebookOpenReportCountsAsync(string? page = null, CancellationToken cancel = default);
}

public sealed partial class ServerDbManager
{
    /// <summary>Keeps one player's guidebook writes in order, so an older document never lands after a newer one.</summary>
    private readonly WGUserWriteQueue _wgGuidebookWrites = new();

    public Task<string?> GetGuidebookPlayerDataAsync(Guid userId, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetGuidebookPlayerDataAsync(userId, cancel));
    }

    public Task SaveGuidebookPlayerDataAsync(Guid userId, string data, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return _wgGuidebookWrites.Run(new NetUserId(userId), () => RunDbCommand(() => _db.SaveGuidebookPlayerDataAsync(userId, data, cancel)));
    }

    public Task AddGuidebookPageStatsAsync(DateTime day, IReadOnlyCollection<WGGuidePageStatDelta> deltas, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.AddGuidebookPageStatsAsync(day, deltas, cancel));
    }

    public Task<List<WGGuidePageStatRow>> GetGuidebookPageStatsAsync(DateTime from, DateTime to, string? page = null,
        CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetGuidebookPageStatsAsync(from, to, page, cancel));
    }

    public Task AddGuidebookSearchMissesAsync(DateTime day, IReadOnlyDictionary<string, int> counts, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.AddGuidebookSearchMissesAsync(day, counts, cancel));
    }

    public Task<List<WGGuideSearchMissTotal>> GetGuidebookSearchMissesAsync(DateTime from, DateTime to, int limit,
        CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetGuidebookSearchMissesAsync(from, to, limit, cancel));
    }

    public Task SetGuidebookRatingAsync(Guid userId, string page, string pageHash, bool helpful, string? reason,
        CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SetGuidebookRatingAsync(userId, page, pageHash, helpful, reason, cancel));
    }

    public Task<WGGuideRating?> GetGuidebookRatingAsync(Guid userId, string page, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetGuidebookRatingAsync(userId, page, cancel));
    }

    public Task<List<WGGuideRatingTotal>> GetGuidebookRatingTotalsAsync(string? page = null, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetGuidebookRatingTotalsAsync(page, cancel));
    }

    public Task<int> AddGuidebookRevisionAsync(WolfgateGuidebookRevision revision, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.AddGuidebookRevisionAsync(revision, cancel));
    }

    public Task<WGGuideRevision?> GetGuidebookRevisionAsync(int id, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetGuidebookRevisionAsync(id, cancel));
    }

    public Task<List<WGGuideRevisionSummary>> GetGuidebookRevisionsAsync(string? status, string? page, int limit,
        CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetGuidebookRevisionsAsync(status, page, limit, cancel));
    }

    public Task<int> CountGuidebookRevisionsSinceAsync(Guid authorUserId, DateTime since, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.CountGuidebookRevisionsSinceAsync(authorUserId, since, cancel));
    }

    public Task<bool> SetGuidebookRevisionStatusAsync(int id, string status, Guid? reviewerUserId, string? reviewerName, string? note,
        DateTime reviewed, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SetGuidebookRevisionStatusAsync(id, status, reviewerUserId, reviewerName, note, reviewed, cancel));
    }

    public Task<bool> SetGuidebookRevisionLiveAsync(int id, bool live, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SetGuidebookRevisionLiveAsync(id, live, cancel));
    }

    public Task<List<WGGuideLiveRevision>> GetGuidebookLiveRevisionsAsync(CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetGuidebookLiveRevisionsAsync(cancel));
    }

    public Task<List<WGGuideRevisionAuthor>> GetGuidebookRevisionAuthorsAsync(string page, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetGuidebookRevisionAuthorsAsync(page, cancel));
    }

    public Task AddGuidebookVisitsAsync(IReadOnlyCollection<WGGuideVisit> visits, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.AddGuidebookVisitsAsync(visits, cancel));
    }

    public Task<List<WGGuideVisit>> GetGuidebookPlayerVisitsAsync(Guid userId, DateTime? before, int limit,
        CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetGuidebookPlayerVisitsAsync(userId, before, limit, cancel));
    }

    public Task<List<WGGuideVisitor>> GetGuidebookPageVisitorsAsync(string page, DateTime from, DateTime to, int limit,
        CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetGuidebookPageVisitorsAsync(page, from, to, limit, cancel));
    }

    public Task<List<WGGuidePageReaders>> GetGuidebookReadersAsync(DateTime from, DateTime to, string? page = null,
        CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetGuidebookReadersAsync(from, to, page, cancel));
    }

    public Task<int> PruneGuidebookVisitsAsync(DateTime before, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.PruneGuidebookVisitsAsync(before, cancel));
    }

    public Task<int> AddGuidebookReportAsync(WolfgateGuidebookReport report, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.AddGuidebookReportAsync(report, cancel));
    }

    public Task<int> CountGuidebookReportsSinceAsync(Guid userId, DateTime since, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.CountGuidebookReportsSinceAsync(userId, since, cancel));
    }

    public Task<WGGuideReport?> GetGuidebookReportAsync(int id, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetGuidebookReportAsync(id, cancel));
    }

    public Task<List<WGGuideReport>> GetGuidebookReportsAsync(string? status, string? page, int? beforeId, int limit,
        CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetGuidebookReportsAsync(status, page, beforeId, limit, cancel));
    }

    public Task<bool> DecideGuidebookReportAsync(int id, string status, string? reply, Guid? handledByUserId, string? handledByName,
        DateTime handledAt, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.DecideGuidebookReportAsync(id, status, reply, handledByUserId, handledByName, handledAt, cancel));
    }

    public Task<List<WGGuideReport>> GetGuidebookUnseenRepliesAsync(Guid userId, int limit, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetGuidebookUnseenRepliesAsync(userId, limit, cancel));
    }

    public Task<int> MarkGuidebookRepliesSeenAsync(Guid userId, IReadOnlyCollection<int> ids, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.MarkGuidebookRepliesSeenAsync(userId, ids, cancel));
    }

    public Task<Dictionary<string, int>> GetGuidebookOpenReportCountsAsync(string? page = null, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetGuidebookOpenReportCountsAsync(page, cancel));
    }
}
