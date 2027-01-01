using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server._WG.Guidebook;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

// Guidebook settings, page totals, ratings and suggested page edits.
public abstract partial class ServerDbBase
{
    private const int WGGuideTermLength = 64;

    public async Task<string?> GetGuidebookPlayerDataAsync(Guid userId, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        return await db.DbContext.WolfgateGuidebookPlayer
            .Where(p => p.PlayerUserId == userId)
            .Select(p => p.Data)
            .SingleOrDefaultAsync(cancel);
    }

    public async Task SaveGuidebookPlayerDataAsync(Guid userId, string data, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;
        var now = DateTime.UtcNow;

        Task<int> Update()
        {
            return ctx.WolfgateGuidebookPlayer
                .Where(p => p.PlayerUserId == userId)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(p => p.Data, data)
                    .SetProperty(p => p.Saved, now), cancel);
        }

        if (await Update() > 0)
            return;

        var entry = new WolfgateGuidebookPlayer { PlayerUserId = userId, Data = data, Saved = now };
        ctx.WolfgateGuidebookPlayer.Add(entry);
        try
        {
            await ctx.SaveChangesAsync(cancel);
        }
        catch (DbUpdateException)
        {
            // Another server made the row first.
            ctx.Entry(entry).State = Microsoft.EntityFrameworkCore.EntityState.Detached;
            await Update();
        }
    }

    public async Task AddGuidebookPageStatsAsync(DateTime day, IReadOnlyCollection<WGGuidePageStatDelta> deltas,
        CancellationToken cancel = default)
    {
        day = WGGuideDay(day);
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;

        foreach (var delta in deltas)
        {
            Task<int> Update()
            {
                return ctx.WolfgateGuidebookPageStat
                    .Where(s => s.Day == day && s.Page == delta.Page)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(s => s.Views, s => s.Views + delta.Views)
                        .SetProperty(s => s.UniquePlayers, s => s.UniquePlayers + delta.UniquePlayers)
                        .SetProperty(s => s.Seconds, s => s.Seconds + delta.Seconds), cancel);
            }

            if (await Update() > 0)
                continue;

            var row = new WolfgateGuidebookPageStat
            {
                Day = day,
                Page = delta.Page,
                Views = delta.Views,
                UniquePlayers = delta.UniquePlayers,
                Seconds = delta.Seconds,
            };
            ctx.WolfgateGuidebookPageStat.Add(row);
            try
            {
                await ctx.SaveChangesAsync(cancel);
            }
            catch (DbUpdateException)
            {
                // Another server made the row first; add to it instead.
                ctx.Entry(row).State = Microsoft.EntityFrameworkCore.EntityState.Detached;
                await Update();
            }
        }
    }

    public async Task<List<WGGuidePageStatRow>> GetGuidebookPageStatsAsync(DateTime from, DateTime to, string? page = null,
        CancellationToken cancel = default)
    {
        from = WGGuideDay(from);
        to = WGGuideDay(to);
        await using var db = await GetDb(cancel);

        var rows = await db.DbContext.WolfgateGuidebookPageStat
            .AsNoTracking()
            .Where(s => s.Day >= from && s.Day <= to && (page == null || s.Page == page))
            .OrderBy(s => s.Day)
            .ThenBy(s => s.Page)
            .ToListAsync(cancel);

        return rows
            .Select(s => new WGGuidePageStatRow(NormalizeDatabaseTime(s.Day), s.Page, s.Views, s.UniquePlayers, s.Seconds))
            .ToList();
    }

    public async Task AddGuidebookSearchMissesAsync(DateTime day, IReadOnlyDictionary<string, int> counts,
        CancellationToken cancel = default)
    {
        day = WGGuideDay(day);
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;

        foreach (var (rawTerm, count) in counts)
        {
            if (string.IsNullOrEmpty(rawTerm))
                continue;

            var term = rawTerm.Length > WGGuideTermLength ? rawTerm[..WGGuideTermLength] : rawTerm;

            Task<int> Update()
            {
                return ctx.WolfgateGuidebookSearchMiss
                    .Where(m => m.Day == day && m.Term == term)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(m => m.Count, m => m.Count + count), cancel);
            }

            if (await Update() > 0)
                continue;

            var row = new WolfgateGuidebookSearchMiss { Day = day, Term = term, Count = count };
            ctx.WolfgateGuidebookSearchMiss.Add(row);
            try
            {
                await ctx.SaveChangesAsync(cancel);
            }
            catch (DbUpdateException)
            {
                // Another server made the row first; add to it instead.
                ctx.Entry(row).State = Microsoft.EntityFrameworkCore.EntityState.Detached;
                await Update();
            }
        }
    }

    public async Task<List<WGGuideSearchMissTotal>> GetGuidebookSearchMissesAsync(DateTime from, DateTime to, int limit,
        CancellationToken cancel = default)
    {
        from = WGGuideDay(from);
        to = WGGuideDay(to);
        await using var db = await GetDb(cancel);

        var totals = await db.DbContext.WolfgateGuidebookSearchMiss
            .Where(m => m.Day >= from && m.Day <= to)
            .GroupBy(m => m.Term)
            .Select(g => new { Term = g.Key, Count = g.Sum(m => m.Count) })
            .OrderByDescending(t => t.Count)
            .ThenBy(t => t.Term)
            .Take(limit)
            .ToListAsync(cancel);

        return totals.Select(t => new WGGuideSearchMissTotal(t.Term, t.Count)).ToList();
    }

    public async Task SetGuidebookRatingAsync(Guid userId, string page, string pageHash, bool helpful, string? reason,
        CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;
        var now = DateTime.UtcNow;

        Task<int> Update()
        {
            return ctx.WolfgateGuidebookRating
                .Where(r => r.PlayerUserId == userId && r.Page == page)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(r => r.PageHash, pageHash)
                    .SetProperty(r => r.Helpful, helpful)
                    .SetProperty(r => r.Reason, reason)
                    .SetProperty(r => r.Time, now), cancel);
        }

        if (await Update() > 0)
            return;

        var row = new WolfgateGuidebookRating
        {
            PlayerUserId = userId,
            Page = page,
            PageHash = pageHash,
            Helpful = helpful,
            Reason = reason,
            Time = now,
        };
        ctx.WolfgateGuidebookRating.Add(row);
        try
        {
            await ctx.SaveChangesAsync(cancel);
        }
        catch (DbUpdateException)
        {
            // The same player voted from another server in the meantime; the later vote wins.
            ctx.Entry(row).State = Microsoft.EntityFrameworkCore.EntityState.Detached;
            await Update();
        }
    }

    public async Task<WGGuideRating?> GetGuidebookRatingAsync(Guid userId, string page, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var row = await db.DbContext.WolfgateGuidebookRating
            .AsNoTracking()
            .SingleOrDefaultAsync(r => r.PlayerUserId == userId && r.Page == page, cancel);

        return row == null ? null : new WGGuideRating(row.PageHash, row.Helpful, row.Reason, NormalizeDatabaseTime(row.Time));
    }

    public async Task<List<WGGuideRatingTotal>> GetGuidebookRatingTotalsAsync(string? page = null, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var groups = await db.DbContext.WolfgateGuidebookRating
            .Where(r => page == null || r.Page == page)
            .GroupBy(r => new { r.Page, r.PageHash, r.Helpful, r.Reason })
            .Select(g => new { g.Key.Page, g.Key.PageHash, g.Key.Helpful, g.Key.Reason, Count = g.Count() })
            .ToListAsync(cancel);

        var totals = new Dictionary<(string Page, string Hash), WGGuideRatingTotal>();
        foreach (var group in groups)
        {
            var key = (group.Page, group.PageHash);
            if (!totals.TryGetValue(key, out var total))
            {
                total = new WGGuideRatingTotal(group.Page, group.PageHash, 0, 0, new Dictionary<string, int>());
                totals[key] = total;
            }

            total = group.Helpful
                ? total with { Yes = total.Yes + group.Count }
                : total with { No = total.No + group.Count };

            if (!group.Helpful && group.Reason != null)
            {
                total.Reasons.TryGetValue(group.Reason, out var reasons);
                total.Reasons[group.Reason] = reasons + group.Count;
            }

            totals[key] = total;
        }

        return totals.Values
            .OrderBy(t => t.Page, StringComparer.Ordinal)
            .ThenBy(t => t.PageHash, StringComparer.Ordinal)
            .ToList();
    }

    public async Task<int> AddGuidebookRevisionAsync(WolfgateGuidebookRevision revision, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        db.DbContext.WolfgateGuidebookRevision.Add(revision);
        await db.DbContext.SaveChangesAsync(cancel);
        return revision.Id;
    }

    public async Task<WGGuideRevision?> GetGuidebookRevisionAsync(int id, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var row = await db.DbContext.WolfgateGuidebookRevision
            .AsNoTracking()
            .SingleOrDefaultAsync(r => r.Id == id, cancel);

        if (row == null)
            return null;

        return new WGGuideRevision(row.Id, row.Page, row.AuthorUserId, row.AuthorName, row.BaseHash, row.Text, row.Summary,
            row.Status, row.ReviewerUserId, row.ReviewerName, row.ReviewNote, NormalizeDatabaseTime(row.Created),
            NormalizeDatabaseTime(row.Reviewed), row.Live);
    }

    public async Task<List<WGGuideRevisionSummary>> GetGuidebookRevisionsAsync(string? status, string? page, int limit,
        CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var rows = await db.DbContext.WolfgateGuidebookRevision
            .Where(r => (status == null || r.Status == status) && (page == null || r.Page == page))
            .OrderByDescending(r => r.Id)
            .Take(limit)
            .Select(r => new
            {
                r.Id, r.Page, r.AuthorUserId, r.AuthorName, r.BaseHash, r.Summary, r.Status, r.ReviewerName,
                r.Created, r.Reviewed, r.Live,
            })
            .ToListAsync(cancel);

        return rows
            .Select(r => new WGGuideRevisionSummary(r.Id, r.Page, r.AuthorUserId, r.AuthorName, r.BaseHash, r.Summary, r.Status,
                r.ReviewerName, NormalizeDatabaseTime(r.Created), NormalizeDatabaseTime(r.Reviewed), r.Live))
            .ToList();
    }

    public async Task<int> CountGuidebookRevisionsSinceAsync(Guid authorUserId, DateTime since, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        return await db.DbContext.WolfgateGuidebookRevision
            .CountAsync(r => r.AuthorUserId == authorUserId && r.Created > since, cancel);
    }

    public async Task<bool> SetGuidebookRevisionStatusAsync(int id, string status, Guid? reviewerUserId, string? reviewerName,
        string? note, DateTime reviewed, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var changed = await db.DbContext.WolfgateGuidebookRevision
            .Where(r => r.Id == id)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(r => r.Status, status)
                .SetProperty(r => r.ReviewerUserId, reviewerUserId)
                .SetProperty(r => r.ReviewerName, reviewerName)
                .SetProperty(r => r.ReviewNote, note)
                .SetProperty(r => r.Reviewed, (DateTime?) reviewed), cancel);

        return changed > 0;
    }

    public async Task<bool> SetGuidebookRevisionLiveAsync(int id, bool live, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;
        await using var transaction = await ctx.Database.BeginTransactionAsync(cancel);

        var page = await ctx.WolfgateGuidebookRevision
            .Where(r => r.Id == id)
            .Select(r => r.Page)
            .SingleOrDefaultAsync(cancel);

        if (page == null)
            return false;

        if (live)
        {
            await ctx.WolfgateGuidebookRevision
                .Where(r => r.Page == page && r.Live && r.Id != id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(r => r.Live, false), cancel);
        }

        await ctx.WolfgateGuidebookRevision
            .Where(r => r.Id == id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(r => r.Live, live), cancel);

        await transaction.CommitAsync(cancel);
        return true;
    }

    public async Task<List<WGGuideLiveRevision>> GetGuidebookLiveRevisionsAsync(CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        return await db.DbContext.WolfgateGuidebookRevision
            .Where(r => r.Live)
            .OrderBy(r => r.Page)
            .Select(r => new WGGuideLiveRevision(r.Id, r.Page, r.Text, r.BaseHash))
            .ToListAsync(cancel);
    }

    public async Task<List<WGGuideRevisionAuthor>> GetGuidebookRevisionAuthorsAsync(string page, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var authors = await db.DbContext.WolfgateGuidebookRevision
            .Where(r => r.Page == page
                && (r.Status == WGGuideRevisionStatus.Approved || r.Status == WGGuideRevisionStatus.Merged))
            .GroupBy(r => r.AuthorUserId)
            .Select(g => new { UserId = g.Key, Name = g.Max(r => r.AuthorName), First = g.Min(r => r.Id) })
            .OrderBy(a => a.First)
            .ToListAsync(cancel);

        return authors.Select(a => new WGGuideRevisionAuthor(a.UserId, a.Name ?? string.Empty)).ToList();
    }

    public async Task AddGuidebookVisitsAsync(IReadOnlyCollection<WGGuideVisit> visits, CancellationToken cancel = default)
    {
        if (visits.Count == 0)
            return;

        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;

        foreach (var visit in visits)
        {
            ctx.WolfgateGuidebookVisit.Add(new WolfgateGuidebookVisit
            {
                PlayerUserId = visit.Player,
                Page = visit.Page,
                Opened = WGGuideUtc(visit.Opened),
                Seconds = visit.Seconds,
            });
        }

        await ctx.SaveChangesAsync(cancel);
    }

    public async Task<List<WGGuideVisit>> GetGuidebookPlayerVisitsAsync(Guid userId, DateTime? before, int limit,
        CancellationToken cancel = default)
    {
        DateTime? until = before == null ? null : WGGuideUtc(before.Value);
        await using var db = await GetDb(cancel);

        var rows = await db.DbContext.WolfgateGuidebookVisit
            .AsNoTracking()
            .Where(v => v.PlayerUserId == userId && (until == null || v.Opened < until))
            .OrderByDescending(v => v.Opened)
            .ThenByDescending(v => v.Id)
            .Take(limit)
            .ToListAsync(cancel);

        return rows
            .Select(v => new WGGuideVisit(v.PlayerUserId, v.Page, NormalizeDatabaseTime(v.Opened), v.Seconds))
            .ToList();
    }

    public async Task<List<WGGuideVisitor>> GetGuidebookPageVisitorsAsync(string page, DateTime from, DateTime to, int limit,
        CancellationToken cancel = default)
    {
        from = WGGuideDay(from);
        var end = WGGuideDay(to).AddDays(1);
        await using var db = await GetDb(cancel);

        var groups = await db.DbContext.WolfgateGuidebookVisit
            .Where(v => v.Page == page && v.Opened >= from && v.Opened < end)
            .GroupBy(v => v.PlayerUserId)
            .Select(g => new
            {
                Player = g.Key,
                Views = g.Count(),
                Seconds = g.Sum(v => (long) v.Seconds),
                Last = g.Max(v => v.Opened),
            })
            .OrderByDescending(g => g.Views)
            .ThenBy(g => g.Player)
            .Take(limit)
            .ToListAsync(cancel);

        return groups
            .Select(g => new WGGuideVisitor(g.Player, g.Views, g.Seconds, NormalizeDatabaseTime(g.Last)))
            .ToList();
    }

    public async Task<List<WGGuidePageReaders>> GetGuidebookReadersAsync(DateTime from, DateTime to, string? page = null,
        CancellationToken cancel = default)
    {
        from = WGGuideDay(from);
        var end = WGGuideDay(to).AddDays(1);
        await using var db = await GetDb(cancel);

        var groups = await db.DbContext.WolfgateGuidebookVisit
            .Where(v => v.Opened >= from && v.Opened < end && (page == null || v.Page == page))
            .GroupBy(v => v.Page)
            .Select(g => new { Page = g.Key, Readers = g.Select(v => v.PlayerUserId).Distinct().Count() })
            .ToListAsync(cancel);

        return groups
            .OrderBy(g => g.Page, StringComparer.Ordinal)
            .Select(g => new WGGuidePageReaders(g.Page, g.Readers))
            .ToList();
    }

    public async Task<int> PruneGuidebookVisitsAsync(DateTime before, CancellationToken cancel = default)
    {
        before = WGGuideUtc(before);
        await using var db = await GetDb(cancel);

        return await db.DbContext.WolfgateGuidebookVisit
            .Where(v => v.Opened < before)
            .ExecuteDeleteAsync(cancel);
    }

    public async Task<int> AddGuidebookReportAsync(WolfgateGuidebookReport report, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        db.DbContext.WolfgateGuidebookReport.Add(report);
        await db.DbContext.SaveChangesAsync(cancel);
        return report.Id;
    }

    public async Task<int> CountGuidebookReportsSinceAsync(Guid userId, DateTime since, CancellationToken cancel = default)
    {
        since = WGGuideUtc(since);
        await using var db = await GetDb(cancel);

        return await db.DbContext.WolfgateGuidebookReport
            .CountAsync(r => r.PlayerUserId == userId && r.Created > since, cancel);
    }

    public async Task<WGGuideReport?> GetGuidebookReportAsync(int id, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var row = await db.DbContext.WolfgateGuidebookReport
            .AsNoTracking()
            .SingleOrDefaultAsync(r => r.Id == id, cancel);

        return row == null ? null : WGGuideReportRecord(row);
    }

    public async Task<List<WGGuideReport>> GetGuidebookReportsAsync(string? status, string? page, int? beforeId, int limit,
        CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var rows = await db.DbContext.WolfgateGuidebookReport
            .AsNoTracking()
            .Where(r => (status == null || r.Status == status)
                && (page == null || r.Page == page)
                && (beforeId == null || r.Id < beforeId))
            .OrderByDescending(r => r.Id)
            .Take(limit)
            .ToListAsync(cancel);

        return rows.Select(WGGuideReportRecord).ToList();
    }

    public async Task<bool> DecideGuidebookReportAsync(int id, string status, string? reply, Guid? handledByUserId,
        string? handledByName, DateTime handledAt, CancellationToken cancel = default)
    {
        handledAt = WGGuideUtc(handledAt);
        await using var db = await GetDb(cancel);

        var changed = await db.DbContext.WolfgateGuidebookReport
            .Where(r => r.Id == id)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(r => r.Status, status)
                .SetProperty(r => r.Reply, reply)
                .SetProperty(r => r.ReplySeen, false)
                .SetProperty(r => r.HandledByUserId, handledByUserId)
                .SetProperty(r => r.HandledByName, handledByName)
                .SetProperty(r => r.HandledAt, (DateTime?) handledAt), cancel);

        return changed > 0;
    }

    public async Task<List<WGGuideReport>> GetGuidebookUnseenRepliesAsync(Guid userId, int limit, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var rows = await db.DbContext.WolfgateGuidebookReport
            .AsNoTracking()
            .Where(r => r.PlayerUserId == userId && r.Status != WGGuideReportStatus.Open && r.Reply != null && !r.ReplySeen)
            .OrderBy(r => r.Id)
            .Take(limit)
            .ToListAsync(cancel);

        return rows.Select(WGGuideReportRecord).ToList();
    }

    public async Task<int> MarkGuidebookRepliesSeenAsync(Guid userId, IReadOnlyCollection<int> ids, CancellationToken cancel = default)
    {
        if (ids.Count == 0)
            return 0;

        var list = ids.ToList();
        await using var db = await GetDb(cancel);

        return await db.DbContext.WolfgateGuidebookReport
            .Where(r => r.PlayerUserId == userId && list.Contains(r.Id) && r.Reply != null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(r => r.ReplySeen, true), cancel);
    }

    public async Task<Dictionary<string, int>> GetGuidebookOpenReportCountsAsync(string? page = null, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var groups = await db.DbContext.WolfgateGuidebookReport
            .Where(r => r.Status == WGGuideReportStatus.Open && (page == null || r.Page == page))
            .GroupBy(r => r.Page)
            .Select(g => new { Page = g.Key, Count = g.Count() })
            .ToListAsync(cancel);

        return groups.ToDictionary(g => g.Page, g => g.Count);
    }

    private WGGuideReport WGGuideReportRecord(WolfgateGuidebookReport row)
    {
        return new WGGuideReport(row.Id, row.PlayerUserId, row.Page, row.Heading, row.PageHash, row.Text, row.Status,
            NormalizeDatabaseTime(row.Created), row.HandledByUserId, row.HandledByName, NormalizeDatabaseTime(row.HandledAt),
            row.Reply, row.ReplySeen);
    }

    /// <summary>A time as UTC, which the Postgres provider requires of timestamps.</summary>
    private static DateTime WGGuideUtc(DateTime time)
    {
        return time.Kind switch
        {
            DateTimeKind.Local => time.ToUniversalTime(),
            DateTimeKind.Unspecified => DateTime.SpecifyKind(time, DateTimeKind.Utc),
            _ => time,
        };
    }

    /// <summary>Midnight UTC of the day a time falls on, as the daily tables store it.</summary>
    private static DateTime WGGuideDay(DateTime time)
    {
        if (time.Kind == DateTimeKind.Local)
            time = time.ToUniversalTime();

        return DateTime.SpecifyKind(time.Date, DateTimeKind.Utc);
    }
}
