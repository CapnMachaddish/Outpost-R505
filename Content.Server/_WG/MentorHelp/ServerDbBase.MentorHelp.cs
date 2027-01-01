using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

// Mentor Help tickets, their messages and the canned answers.
public abstract partial class ServerDbBase
{
    public async Task<int> AddMentorTicketAsync(WolfgateMentorTicket ticket, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        db.DbContext.WolfgateMentorTicket.Add(ticket);
        await db.DbContext.SaveChangesAsync(cancel);
        return ticket.Id;
    }

    public async Task<bool> UpdateMentorTicketAsync(WolfgateMentorTicket ticket, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        return await db.DbContext.WolfgateMentorTicket
            .Where(t => t.Id == ticket.Id)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(t => t.CharacterName, ticket.CharacterName)
                .SetProperty(t => t.Topic, ticket.Topic)
                .SetProperty(t => t.SecretRole, ticket.SecretRole)
                .SetProperty(t => t.Newbie, ticket.Newbie)
                .SetProperty(t => t.FromAhelp, ticket.FromAhelp)
                .SetProperty(t => t.FirstAnswerAt, ticket.FirstAnswerAt)
                .SetProperty(t => t.ClaimedBy, ticket.ClaimedBy)
                .SetProperty(t => t.ClosedAt, ticket.ClosedAt)
                .SetProperty(t => t.CloseReason, ticket.CloseReason)
                .SetProperty(t => t.Rating, ticket.Rating)
                .SetProperty(t => t.RatingComment, ticket.RatingComment), cancel) > 0;
    }

    public async Task<int> AddMentorTicketMessageAsync(WolfgateMentorTicketMessage message, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        db.DbContext.WolfgateMentorTicketMessage.Add(message);
        await db.DbContext.SaveChangesAsync(cancel);
        return message.Id;
    }

    public async Task<WolfgateMentorTicket?> GetMentorTicketAsync(int id, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var ticket = await db.DbContext.WolfgateMentorTicket
            .AsNoTracking()
            .Include(t => t.Messages.OrderBy(m => m.Id))
            .SingleOrDefaultAsync(t => t.Id == id, cancel);

        if (ticket == null)
            return null;

        foreach (var message in ticket.Messages)
        {
            message.SentAt = NormalizeDatabaseTime(message.SentAt);
        }

        return NormalizeTimes(ticket);
    }

    public async Task<List<WolfgateMentorTicket>> GetMentorTicketsAsync(
        Guid? playerId,
        Guid? mentorId,
        DateTime? since,
        int limit,
        CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var tickets = await db.DbContext.WolfgateMentorTicket
            .AsNoTracking()
            .Where(t => playerId == null || t.PlayerUserId == playerId)
            .Where(t => mentorId == null
                        || t.ClaimedBy == mentorId
                        || t.Messages.Any(m => m.SenderUserId == mentorId))
            .Where(t => since == null || t.OpenedAt >= since)
            .OrderByDescending(t => t.Id)
            .Take(limit)
            .ToListAsync(cancel);

        return tickets.Select(NormalizeTimes).ToList();
    }

    public async Task<List<WolfgateMentorTicket>> SearchMentorTicketsAsync(MentorTicketSearch search, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        IQueryable<WolfgateMentorTicket> query = db.DbContext.WolfgateMentorTicket.AsNoTracking();
        var before = search.Before;
        if (before > 0)
            query = query.Where(t => t.Id < before);

        var viewer = search.Viewer;
        if (viewer != null)
        {
            query = query.Where(t => t.PlayerUserId == viewer || t.ClaimedBy == viewer || t.Messages.Any(m => m.SenderUserId == viewer));
            if (!search.Secrets)
                query = query.Where(t => !t.SecretRole || t.PlayerUserId == viewer);
        }

        // Each part of the search is added only when given, so a short search never scans the message text.
        Expression<Func<WolfgateMentorTicket, bool>>? match = null;
        if (search.Number is { } number)
            match = MentorOr(match, t => t.Id == number);

        if (search.Name is { } name)
        {
            // A Mentor isn't told who asked someone else's spoiler-safe question, so the name doesn't find it either.
            match = viewer == null
                ? MentorOr(match, t => t.CharacterName.ToLower().Contains(name))
                : MentorOr(match, t => t.CharacterName.ToLower().Contains(name) && (!t.SecretRole || t.PlayerUserId == viewer));
        }

        if (search.User is { } user)
        {
            // A Mentor finds responders by name, never askers, and not on their own questions, where responders are only "Mentor".
            match = viewer == null
                ? MentorOr(match, t => t.PlayerUserId == user || t.ClaimedBy == user || t.Messages.Any(m => m.SenderUserId == user))
                : MentorOr(match, t => t.PlayerUserId != viewer && (t.ClaimedBy == user
                    || t.Messages.Any(m => m.SenderUserId == user && (m.SenderRole == "mentor" || m.SenderRole == "staff"))));
        }

        if (search.Text is { } text)
        {
            // Only lines the reader is shown: no visit rows, and no notes on a Mentor's own question.
            match = MentorOr(match, t => t.Messages.Any(m => m.Text.ToLower().Contains(text)
                && (m.SenderRole == "player" || m.SenderRole == "mentor" || m.SenderRole == "staff" || m.SenderRole == "system"
                    || m.SenderRole == "note" && (viewer == null || t.PlayerUserId != viewer))));
        }

        if (match != null)
            query = query.Where(match);

        var tickets = await query
            .OrderByDescending(t => t.Id)
            .Take(search.Limit)
            .ToListAsync(cancel);

        return tickets.Select(NormalizeTimes).ToList();
    }

    /// <summary>Either condition, on one parameter, as EF can translate it.</summary>
    private static Expression<Func<T, bool>> MentorOr<T>(Expression<Func<T, bool>>? first, Expression<Func<T, bool>> second)
    {
        if (first == null)
            return second;

        var body = new MentorSwapParameter(second.Parameters[0], first.Parameters[0]).Visit(second.Body);
        return Expression.Lambda<Func<T, bool>>(Expression.OrElse(first.Body, body), first.Parameters);
    }

    /// <summary>Puts one lambda parameter in place of another.</summary>
    private sealed class MentorSwapParameter : ExpressionVisitor
    {
        private readonly ParameterExpression _from;
        private readonly ParameterExpression _to;

        public MentorSwapParameter(ParameterExpression from, ParameterExpression to)
        {
            _from = from;
            _to = to;
        }

        protected override Expression VisitParameter(ParameterExpression node)
        {
            return node == _from ? _to : base.VisitParameter(node);
        }
    }

    public async Task<int> ClearMentorTranscriptsAsync(DateTime closedBefore, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var cleared = await db.DbContext.WolfgateMentorTicketMessage
            .Where(m => m.Text != "" && m.Ticket.ClosedAt != null && m.Ticket.ClosedAt < closedBefore)
            .ExecuteUpdateAsync(setters => setters.SetProperty(m => m.Text, ""), cancel);

        await db.DbContext.WolfgateMentorTicket
            .Where(t => t.RatingComment != null && t.ClosedAt != null && t.ClosedAt < closedBefore)
            .ExecuteUpdateAsync(setters => setters.SetProperty(t => t.RatingComment, (string?) null), cancel);

        return cleared;
    }

    public async Task<int> CloseMentorTicketsOpenBeforeAsync(DateTime openedBefore, int? serverId, DateTime closedAt, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        return await db.DbContext.WolfgateMentorTicket
            .Where(t => t.ClosedAt == null && t.OpenedAt < openedBefore && (serverId == null || t.ServerId == serverId))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(t => t.ClosedAt, (DateTime?) closedAt)
                .SetProperty(t => t.CloseReason, "round_end"), cancel);
    }

    public async Task<List<WolfgateMentorCanned>> GetMentorCannedAsync(CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var canned = await db.DbContext.WolfgateMentorCanned
            .AsNoTracking()
            .OrderBy(c => c.Title)
            .ToListAsync(cancel);

        foreach (var answer in canned)
        {
            answer.UpdatedAt = NormalizeDatabaseTime(answer.UpdatedAt);
        }

        return canned;
    }

    public async Task<int> SaveMentorCannedAsync(WolfgateMentorCanned canned, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        if (canned.Id == 0)
            db.DbContext.WolfgateMentorCanned.Add(canned);
        else
            db.DbContext.WolfgateMentorCanned.Update(canned);

        await db.DbContext.SaveChangesAsync(cancel);
        return canned.Id;
    }

    public async Task<bool> DeleteMentorCannedAsync(int id, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        return await db.DbContext.WolfgateMentorCanned.Where(c => c.Id == id).ExecuteDeleteAsync(cancel) > 0;
    }

    private WolfgateMentorTicket NormalizeTimes(WolfgateMentorTicket ticket)
    {
        ticket.OpenedAt = NormalizeDatabaseTime(ticket.OpenedAt);
        ticket.FirstAnswerAt = NormalizeDatabaseTime(ticket.FirstAnswerAt);
        ticket.ClosedAt = NormalizeDatabaseTime(ticket.ClosedAt);
        return ticket;
    }
}
