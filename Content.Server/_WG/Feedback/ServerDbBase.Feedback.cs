using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Content.Server._WG.Feedback;
using Content.Shared._WG.Feedback;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

// Player bug reports and suggestions.
public abstract partial class ServerDbBase
{
    public async Task<int?> AddFeedbackReportAsync(WolfgateFeedbackReport report, int dailyLimit, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        if (dailyLimit > 0)
        {
            var since = report.CreatedAt - TimeSpan.FromDays(1);
            var today = await db.DbContext.WolfgateFeedbackReport
                .CountAsync(r => r.PlayerUserId == report.PlayerUserId && r.CreatedAt > since, cancel);

            if (today >= dailyLimit)
                return null;
        }

        db.DbContext.WolfgateFeedbackReport.Add(report);
        await db.DbContext.SaveChangesAsync(cancel);
        return report.Id;
    }

    public async Task<int?> FindFeedbackReportAsync(WolfgateFeedbackReport report, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var since = report.CreatedAt - TimeSpan.FromDays(1);
        var withdrawn = FeedbackRules.StatusId(FeedbackStatus.Withdrawn);
        return await db.DbContext.WolfgateFeedbackReport
            .Where(r => r.PlayerUserId == report.PlayerUserId
                        && r.CreatedAt > since
                        && r.Kind == report.Kind
                        && r.Category == report.Category
                        && r.Severity == report.Severity
                        && r.Title == report.Title
                        && r.Description == report.Description
                        && r.Steps == report.Steps
                        && r.Expected == report.Expected
                        && r.Status != withdrawn)
            .OrderByDescending(r => r.Id)
            .Select(r => (int?) r.Id)
            .FirstOrDefaultAsync(cancel);
    }

    public async Task<WolfgateFeedbackReport?> GetFeedbackReportAsync(int id, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        return await db.DbContext.WolfgateFeedbackReport
            .AsNoTracking()
            .SingleOrDefaultAsync(r => r.Id == id, cancel);
    }

    public async Task<List<FeedbackReportSummary>> GetFeedbackReportsAsync(Guid userId, bool unseenOnly, int limit, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var rows = await db.DbContext.WolfgateFeedbackReport
            .Where(r => r.PlayerUserId == userId && (!unseenOnly || r.NotifyPlayer))
            .OrderByDescending(r => r.Id)
            .Take(limit)
            .Select(r => new { r.Id, r.Kind, r.Title, r.CreatedAt, r.Status, r.StaffMessage })
            .ToListAsync(cancel);

        return rows
            .Select(r => new FeedbackReportSummary(r.Id, r.Kind, r.Title, NormalizeDatabaseTime(r.CreatedAt), r.Status, r.StaffMessage))
            .ToList();
    }

    public async Task<Guid?> SetFeedbackStatusAsync(int id, string status, string? message, bool notify, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        // Asked for on its own, so the context and screenshot are never loaded to change four columns.
        var owner = await db.DbContext.WolfgateFeedbackReport
            .Where(r => r.Id == id)
            .Select(r => (Guid?) r.PlayerUserId)
            .SingleOrDefaultAsync(cancel);

        if (owner == null)
            return null;

        var now = DateTime.UtcNow;
        await db.DbContext.WolfgateFeedbackReport
            .Where(r => r.Id == id)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(r => r.Status, status)
                .SetProperty(r => r.StaffMessage, message)
                .SetProperty(r => r.StatusChangedAt, (DateTime?) now)
                .SetProperty(r => r.NotifyPlayer, notify), cancel);

        return owner;
    }

    public async Task<bool> WithdrawFeedbackReportAsync(Guid userId, int id, string? reason, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var report = await db.DbContext.WolfgateFeedbackReport
            .Where(r => r.Id == id && r.PlayerUserId == userId)
            .Select(r => new { r.Kind, r.Status, r.Context })
            .SingleOrDefaultAsync(cancel);

        if (report == null || !FeedbackRules.TryParseStatus(report.Status, out var status)
            || !FeedbackRules.CanWithdraw(FeedbackRules.ParseKind(report.Kind), status))
            return false;

        // The context is the one part of the row with room for this; a build that doesn't know it leaves it alone.
        if (JsonNode.Parse(report.Context) is not JsonObject context)
            return false;

        var now = DateTime.UtcNow;
        context["withdrawn"] = new JsonObject
        {
            ["time_utc"] = now.ToString("o"),
            ["reason"] = reason,
            ["was"] = report.Status,
        };
        var text = context.ToJsonString();
        var withdrawn = FeedbackRules.StatusId(FeedbackStatus.Withdrawn);

        // Only while the status is still the one read, so an answer staff give in the meantime stands.
        var changed = await db.DbContext.WolfgateFeedbackReport
            .Where(r => r.Id == id && r.Status == report.Status)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(r => r.Status, withdrawn)
                .SetProperty(r => r.Context, text)
                .SetProperty(r => r.StatusChangedAt, (DateTime?) now)
                .SetProperty(r => r.NotifyPlayer, false), cancel);

        return changed > 0;
    }

    public async Task MarkFeedbackSeenAsync(Guid userId, int[] ids, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        await db.DbContext.WolfgateFeedbackReport
            .Where(r => r.PlayerUserId == userId && r.NotifyPlayer && ids.Contains(r.Id))
            .ExecuteUpdateAsync(setters => setters.SetProperty(r => r.NotifyPlayer, false), cancel);
    }
}
