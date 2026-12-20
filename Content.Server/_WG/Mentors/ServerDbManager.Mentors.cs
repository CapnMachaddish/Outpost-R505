using System.Threading;
using System.Threading.Tasks;

namespace Content.Server.Database;

public partial interface IServerDbManager
{
    /// <summary>A player's roster row, in any state, or null.</summary>
    Task<WolfgateMentor?> GetMentorAsync(Guid userId, CancellationToken cancel = default);

    /// <summary>Every roster row, in any state, oldest grant first.</summary>
    Task<List<WolfgateMentor>> GetMentorsAsync(CancellationToken cancel = default);

    /// <summary>Adds the row or replaces the one with the same user.</summary>
    Task SaveMentorAsync(WolfgateMentor mentor, CancellationToken cancel = default);

    /// <summary>Sets last_active_at. False when the player has no row.</summary>
    Task<bool> SetMentorLastActiveAsync(Guid userId, DateTime when, CancellationToken cancel = default);

    /// <summary>Removes the row and its history. False when there was none.</summary>
    Task<bool> DeleteMentorAsync(Guid userId, CancellationToken cancel = default);

    /// <summary>Stores a new application. Returns its id.</summary>
    Task<int> AddMentorApplicationAsync(WolfgateMentorApplication application, CancellationToken cancel = default);

    /// <summary>Replaces an application's row, as after a review.</summary>
    Task UpdateMentorApplicationAsync(WolfgateMentorApplication application, CancellationToken cancel = default);

    /// <summary>Applications, newest first, filtered by state and player when given.</summary>
    Task<List<WolfgateMentorApplication>> GetMentorApplicationsAsync(
        string? state,
        Guid? userId,
        CancellationToken cancel = default);

    /// <summary>One application by id, in any state, or null.</summary>
    Task<WolfgateMentorApplication?> GetMentorApplicationAsync(int id, CancellationToken cancel = default);

    /// <summary>Decides a pending application. False when it wasn't pending any more, and then nothing changed.</summary>
    Task<bool> ReviewMentorApplicationAsync(
        int id,
        string state,
        Guid? reviewedBy,
        DateTime reviewedAt,
        string? reason,
        DateTime? reapplyAfter,
        CancellationToken cancel = default);

    /// <summary>Closes every pending application of a player with a state, as when staff put them on the roster. Returns how many.</summary>
    Task<int> CloseMentorApplicationsAsync(
        Guid userId,
        string state,
        Guid? reviewedBy,
        DateTime reviewedAt,
        CancellationToken cancel = default);

    /// <summary>
    /// A mentor's resolved tickets (resolved, or ended by the asker after an answer), closed since a time when given,
    /// how many were rated and how many helpful.
    /// </summary>
    Task<(int Resolved, int Rated, int Helpful)> GetMentorCreditAsync(
        Guid mentor,
        DateTime? since = null,
        CancellationToken cancel = default);

    /// <summary>Every mentor's all-time credit in one query, by user.</summary>
    Task<Dictionary<Guid, (int Resolved, int Rated, int Helpful)>> GetMentorCreditsAsync(CancellationToken cancel = default);

    /// <summary>The last seen usernames of players, by user; players with no record are left out.</summary>
    Task<Dictionary<Guid, string>> GetPlayerNamesAsync(IReadOnlyCollection<Guid> users, CancellationToken cancel = default);

    /// <summary>Tickets closed since a time (all when null), for the leaderboard.</summary>
    Task<List<MentorBoardTicket>> GetMentorBoardTicketsAsync(DateTime? since, CancellationToken cancel = default);
}

public sealed partial class ServerDbManager
{
    public Task<WolfgateMentor?> GetMentorAsync(Guid userId, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetMentorAsync(userId, cancel));
    }

    public Task<List<WolfgateMentor>> GetMentorsAsync(CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetMentorsAsync(cancel));
    }

    public Task SaveMentorAsync(WolfgateMentor mentor, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SaveMentorAsync(mentor, cancel));
    }

    public Task<bool> SetMentorLastActiveAsync(Guid userId, DateTime when, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SetMentorLastActiveAsync(userId, when, cancel));
    }

    public Task<bool> DeleteMentorAsync(Guid userId, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.DeleteMentorAsync(userId, cancel));
    }

    public Task<int> AddMentorApplicationAsync(WolfgateMentorApplication application, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.AddMentorApplicationAsync(application, cancel));
    }

    public Task UpdateMentorApplicationAsync(WolfgateMentorApplication application, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.UpdateMentorApplicationAsync(application, cancel));
    }

    public Task<List<WolfgateMentorApplication>> GetMentorApplicationsAsync(
        string? state,
        Guid? userId,
        CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetMentorApplicationsAsync(state, userId, cancel));
    }

    public Task<WolfgateMentorApplication?> GetMentorApplicationAsync(int id, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetMentorApplicationAsync(id, cancel));
    }

    public Task<bool> ReviewMentorApplicationAsync(
        int id,
        string state,
        Guid? reviewedBy,
        DateTime reviewedAt,
        string? reason,
        DateTime? reapplyAfter,
        CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.ReviewMentorApplicationAsync(id, state, reviewedBy, reviewedAt, reason, reapplyAfter, cancel));
    }

    public Task<int> CloseMentorApplicationsAsync(
        Guid userId,
        string state,
        Guid? reviewedBy,
        DateTime reviewedAt,
        CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.CloseMentorApplicationsAsync(userId, state, reviewedBy, reviewedAt, cancel));
    }

    public Task<(int Resolved, int Rated, int Helpful)> GetMentorCreditAsync(
        Guid mentor,
        DateTime? since = null,
        CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetMentorCreditAsync(mentor, since, cancel));
    }

    public Task<Dictionary<Guid, (int Resolved, int Rated, int Helpful)>> GetMentorCreditsAsync(CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetMentorCreditsAsync(cancel));
    }

    public Task<Dictionary<Guid, string>> GetPlayerNamesAsync(IReadOnlyCollection<Guid> users, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetPlayerNamesAsync(users, cancel));
    }

    public Task<List<MentorBoardTicket>> GetMentorBoardTicketsAsync(DateTime? since, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetMentorBoardTicketsAsync(since, cancel));
    }
}
