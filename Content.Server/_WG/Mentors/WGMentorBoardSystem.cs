using System.Linq;
using System.Threading.Tasks;
using Content.Server.Database;
using Content.Shared._WG.Mentors;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Mentors;

/// <summary>
/// The mentor leaderboard and My stats: counted from the ticket tables by period, cached five minutes per period,
/// for mentors (their window), staff (the Mentors tab, with escalations and fallbacks) and the panel.
/// </summary>
public sealed partial class WGMentorBoardSystem : EntitySystem
{
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private WGMentorSystem _mentors = default!;
    [Dependency] private WGMentorStaffSystem _staff = default!;
    [Dependency] private IGameTiming _timing = default!;

    private static readonly TimeSpan CacheTime = TimeSpan.FromMinutes(5);

    /// <summary>The ranked board for a period with mentors' names, and the period's fallbacks.</summary>
    public sealed record Board(List<(Guid User, MentorBoardRow Row)> Rows, int Fallbacks);

    private readonly Dictionary<MentorBoardPeriod, (TimeSpan At, Task<Board> Board)> _cache = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGMentorBoardRequestEvent>((ev, args) => _ = SendAsync(args.SenderSession, ev.Period));
    }

    /// <summary>The board for a period, from the cache when it is under five minutes old.</summary>
    public Task<Board> GetAsync(MentorBoardPeriod period)
    {
        var now = _timing.RealTime;
        if (_cache.TryGetValue(period, out var cached) && now - cached.At < CacheTime && !cached.Board.IsFaulted)
            return cached.Board;

        var board = BuildAsync(period);
        _cache[period] = (now, board);
        return board;
    }

    private async Task<Board> BuildAsync(MentorBoardPeriod period)
    {
        var since = MentorBoard.Since(period, DateTime.UtcNow);
        var tickets = await _db.GetMentorBoardTicketsAsync(since);

        // Players on the roster now, and staff who answered as staff in the period; staff who help count as mentors
        // do. Former Mentors drop off the board.
        var listed = (await _db.GetMentorsAsync())
            .Where(MentorRows.OnRoster)
            .Select(m => m.UserId)
            .ToHashSet();
        listed.UnionWith(tickets.SelectMany(t => t.StaffResponders ?? Enumerable.Empty<Guid>()));

        var ranked = MentorBoard.Compute(tickets).Where(s => listed.Contains(s.Mentor)).ToList();
        var names = await _db.GetPlayerNamesAsync(ranked.Select(s => s.Mentor).ToList());

        var rows = new List<(Guid, MentorBoardRow)>();
        foreach (var stats in ranked)
        {
            rows.Add((stats.Mentor, new MentorBoardRow
            {
                Name = names.GetValueOrDefault(stats.Mentor) ?? stats.Mentor.ToString(),
                Resolved = stats.Resolved,
                Helpful = stats.Helpful,
                Rated = stats.Rated,
                MedianFirstAnswer = stats.MedianFirstAnswer is { } median ? (float) median : null,
                Assists = stats.Assists,
                Watches = stats.Watches,
                CritterVisits = stats.CritterVisits,
                Escalations = stats.Escalations,
            }));
        }

        return new Board(rows, tickets.Count(t => t.CloseReason == "fallback"));
    }

    private async Task SendAsync(ICommonSession session, MentorBoardPeriod period)
    {
        var staff = _staff.IsStaff(session);
        if (!staff && !_mentors.IsMentor(session.UserId))
            return;

        Board board;
        try
        {
            board = await GetAsync(period);
        }
        catch (Exception e)
        {
            Log.Error($"The mentor leaderboard for {period} failed: {e}");
            return;
        }

        var ev = new WGMentorBoardEvent { Period = period, Staff = staff, Fallbacks = staff ? board.Fallbacks : 0 };
        for (var i = 0; i < board.Rows.Count; i++)
        {
            var (user, row) = board.Rows[i];
            var own = user == session.UserId.UserId;

            // Below the threshold a mentor's ratings are kept from other mentors; staff and the mentor see them.
            var shown = staff || own || row.Rated >= MentorBoardRules.MinRatingsShown;
            var copy = new MentorBoardRow
            {
                Name = row.Name,
                Resolved = row.Resolved,
                Helpful = shown ? row.Helpful : 0,
                Rated = shown ? row.Rated : 0,
                MedianFirstAnswer = row.MedianFirstAnswer,
                Assists = row.Assists,
                Watches = row.Watches,
                CritterVisits = row.CritterVisits,
                Escalations = staff ? row.Escalations : 0,
            };

            ev.Rows.Add(copy);
            if (own)
            {
                ev.Mine = copy;
                ev.MyRank = i + 1;
            }
        }

        if (session.Status != SessionStatus.Disconnected)
            RaiseNetworkEvent(ev, session);
    }
}
