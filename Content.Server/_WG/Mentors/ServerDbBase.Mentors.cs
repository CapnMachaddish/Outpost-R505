using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

/// <summary>
/// A closed ticket as the leaderboard counts it: who held it, how it ended, everyone who answered, who watched or
/// visited as a critter (each once a ticket), and who answered as staff.
/// </summary>
public sealed record MentorBoardTicket(
    Guid? ClaimedBy,
    string CloseReason,
    DateTime OpenedAt,
    DateTime? FirstAnswerAt,
    int? Rating,
    List<Guid> Responders,
    List<Guid> Watches,
    List<Guid> CritterVisits,
    List<Guid>? StaffResponders = null);

// The mentor roster and applications.
public abstract partial class ServerDbBase
{
    public async Task<WolfgateMentor?> GetMentorAsync(Guid userId, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var mentor = await db.DbContext.WolfgateMentor
            .AsNoTracking()
            .SingleOrDefaultAsync(m => m.UserId == userId, cancel);

        return mentor == null ? null : NormalizeTimes(mentor);
    }

    public async Task<List<WolfgateMentor>> GetMentorsAsync(CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var mentors = await db.DbContext.WolfgateMentor
            .AsNoTracking()
            .OrderBy(m => m.GrantedAt)
            .ToListAsync(cancel);

        return mentors.Select(NormalizeTimes).ToList();
    }

    public async Task SaveMentorAsync(WolfgateMentor mentor, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        if (await db.DbContext.WolfgateMentor.AnyAsync(m => m.UserId == mentor.UserId, cancel))
            db.DbContext.WolfgateMentor.Update(mentor);
        else
            db.DbContext.WolfgateMentor.Add(mentor);

        await db.DbContext.SaveChangesAsync(cancel);
    }

    public async Task<bool> SetMentorLastActiveAsync(Guid userId, DateTime when, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        return await db.DbContext.WolfgateMentor
            .Where(m => m.UserId == userId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(m => m.LastActiveAt, when), cancel) > 0;
    }

    public async Task<bool> DeleteMentorAsync(Guid userId, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        return await db.DbContext.WolfgateMentor.Where(m => m.UserId == userId).ExecuteDeleteAsync(cancel) > 0;
    }

    public async Task<int> AddMentorApplicationAsync(WolfgateMentorApplication application, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        db.DbContext.WolfgateMentorApplication.Add(application);
        await db.DbContext.SaveChangesAsync(cancel);
        return application.Id;
    }

    public async Task UpdateMentorApplicationAsync(WolfgateMentorApplication application, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        db.DbContext.WolfgateMentorApplication.Update(application);
        await db.DbContext.SaveChangesAsync(cancel);
    }

    public async Task<List<WolfgateMentorApplication>> GetMentorApplicationsAsync(
        string? state,
        Guid? userId,
        CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var applications = await db.DbContext.WolfgateMentorApplication
            .AsNoTracking()
            .Where(a => state == null || a.State == state)
            .Where(a => userId == null || a.UserId == userId)
            .OrderByDescending(a => a.Id)
            .ToListAsync(cancel);

        return applications.Select(NormalizeTimes).ToList();
    }

    public async Task<WolfgateMentorApplication?> GetMentorApplicationAsync(int id, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var application = await db.DbContext.WolfgateMentorApplication
            .AsNoTracking()
            .SingleOrDefaultAsync(a => a.Id == id, cancel);

        return application == null ? null : NormalizeTimes(application);
    }

    public async Task<bool> ReviewMentorApplicationAsync(
        int id,
        string state,
        Guid? reviewedBy,
        DateTime reviewedAt,
        string? reason,
        DateTime? reapplyAfter,
        CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        // Only a pending application changes, so two reviews of one application can't both go through.
        return await db.DbContext.WolfgateMentorApplication
            .Where(a => a.Id == id && a.State == "pending")
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(a => a.State, state)
                .SetProperty(a => a.ReviewedBy, reviewedBy)
                .SetProperty(a => a.ReviewedAt, reviewedAt)
                .SetProperty(a => a.Reason, reason)
                .SetProperty(a => a.ReapplyAfter, reapplyAfter), cancel) == 1;
    }

    public async Task<int> CloseMentorApplicationsAsync(
        Guid userId,
        string state,
        Guid? reviewedBy,
        DateTime reviewedAt,
        CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        return await db.DbContext.WolfgateMentorApplication
            .Where(a => a.UserId == userId && a.State == "pending")
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(a => a.State, state)
                .SetProperty(a => a.ReviewedBy, reviewedBy)
                .SetProperty(a => a.ReviewedAt, reviewedAt), cancel);
    }

    public async Task<(int Resolved, int Rated, int Helpful)> GetMentorCreditAsync(
        Guid mentor,
        DateTime? since = null,
        CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var ratings = await CreditTickets(db.DbContext)
            .Where(t => t.ClaimedBy == mentor && (since == null || t.ClosedAt >= since))
            .Select(t => t.Rating)
            .ToListAsync(cancel);

        return (ratings.Count, ratings.Count(r => r != null), ratings.Count(r => r > 0));
    }

    public async Task<Dictionary<Guid, (int Resolved, int Rated, int Helpful)>> GetMentorCreditsAsync(
        CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var credits = await CreditTickets(db.DbContext)
            .Where(t => t.ClaimedBy != null)
            .GroupBy(t => t.ClaimedBy)
            .Select(g => new
            {
                Mentor = g.Key,
                Resolved = g.Count(),
                Rated = g.Count(t => t.Rating != null),
                Helpful = g.Count(t => t.Rating > 0),
            })
            .ToListAsync(cancel);

        return credits.ToDictionary(c => c.Mentor!.Value, c => (c.Resolved, c.Rated, c.Helpful));
    }

    /// <summary>Closed tickets that count as resolved for the mentor holding them.</summary>
    private static IQueryable<WolfgateMentorTicket> CreditTickets(ServerDbContext db)
    {
        return db.WolfgateMentorTicket
            .AsNoTracking()
            .Where(t => t.ClosedAt != null)
            .Where(t => t.CloseReason == "resolved" || (t.CloseReason == "player" && t.FirstAnswerAt != null));
    }

    public async Task<Dictionary<Guid, string>> GetPlayerNamesAsync(
        IReadOnlyCollection<Guid> users,
        CancellationToken cancel = default)
    {
        if (users.Count == 0)
            return new Dictionary<Guid, string>();

        var ids = users.Distinct().ToList();
        await using var db = await GetDb(cancel);

        var names = await db.DbContext.Player
            .AsNoTracking()
            .Where(p => ids.Contains(p.UserId))
            .Select(p => new { p.UserId, p.LastSeenUserName })
            .ToListAsync(cancel);

        return names.ToDictionary(p => p.UserId, p => p.LastSeenUserName);
    }

    public async Task<List<MentorBoardTicket>> GetMentorBoardTicketsAsync(DateTime? since, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var tickets = await db.DbContext.WolfgateMentorTicket
            .AsNoTracking()
            .Where(t => t.ClosedAt != null && (since == null || t.ClosedAt >= since))
            .Select(t => new
            {
                t.Id,
                t.ClaimedBy,
                t.CloseReason,
                t.OpenedAt,
                t.FirstAnswerAt,
                t.Rating,
            })
            .ToListAsync(cancel);

        // Who answered, watched or visited as a critter on each ticket: one row per ticket, person and role rather
        // than per message, so each counts once a question.
        var lines = await db.DbContext.WolfgateMentorTicketMessage
            .AsNoTracking()
            .Where(m => (m.SenderRole == "mentor" || m.SenderRole == "staff" || m.SenderRole == "watch" || m.SenderRole == "critter")
                        && m.SenderUserId != null)
            .Where(m => m.Ticket.ClosedAt != null && (since == null || m.Ticket.ClosedAt >= since))
            .Select(m => new { m.TicketId, m.SenderUserId, m.SenderRole })
            .Distinct()
            .ToListAsync(cancel);

        List<Guid> Users(IEnumerable<Guid?> users) => users.OfType<Guid>().Distinct().ToList();

        var responders = lines
            .GroupBy(r => r.TicketId)
            .ToDictionary(g => g.Key, g => (
                Answered: Users(g.Where(r => r.SenderRole is "mentor" or "staff").Select(r => r.SenderUserId)),
                Watches: Users(g.Where(r => r.SenderRole == "watch").Select(r => r.SenderUserId)),
                Critters: Users(g.Where(r => r.SenderRole == "critter").Select(r => r.SenderUserId)),
                Staff: Users(g.Where(r => r.SenderRole == "staff").Select(r => r.SenderUserId))));

        return tickets.Select(t =>
            {
                var who = responders.TryGetValue(t.Id, out var found)
                    ? found
                    : (Answered: new List<Guid>(), Watches: new List<Guid>(), Critters: new List<Guid>(), Staff: new List<Guid>());

                return new MentorBoardTicket(
                    t.ClaimedBy,
                    t.CloseReason ?? "",
                    NormalizeDatabaseTime(t.OpenedAt),
                    NormalizeDatabaseTime(t.FirstAnswerAt),
                    t.Rating,
                    who.Answered,
                    who.Watches,
                    who.Critters,
                    who.Staff);
            })
            .ToList();
    }

    private WolfgateMentor NormalizeTimes(WolfgateMentor mentor)
    {
        mentor.GrantedAt = NormalizeDatabaseTime(mentor.GrantedAt);
        mentor.LastActiveAt = NormalizeDatabaseTime(mentor.LastActiveAt);
        mentor.PromotedAt = NormalizeDatabaseTime(mentor.PromotedAt);
        return mentor;
    }

    private WolfgateMentorApplication NormalizeTimes(WolfgateMentorApplication application)
    {
        application.CreatedAt = NormalizeDatabaseTime(application.CreatedAt);
        application.ReviewedAt = NormalizeDatabaseTime(application.ReviewedAt);
        application.ReapplyAfter = NormalizeDatabaseTime(application.ReapplyAfter);
        return application;
    }
}
