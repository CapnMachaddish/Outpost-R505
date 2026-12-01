using System.Threading;
using System.Threading.Tasks;
using Content.Shared._WG.LogInvestigator;

namespace Content.Server.Database;

public partial interface IServerDbManager
{
    /// <summary>
    /// A page of a round's logs matching the query, newest or oldest first by id, after <paramref name="afterId"/>.
    /// With <paramref name="count"/> also how many match, up to <see cref="ServerDbBase.InvestigatorCountCap"/>.
    /// With <paramref name="newer"/>, the logs newer than <paramref name="afterId"/> instead, newest first.
    /// </summary>
    /// <param name="gridPlayers">With a grid filter, the players aboard it, whose logs count as on it.</param>
    Task<(List<LogRow> Rows, bool HasMore, int? Total)> GetInvestigatorLogsAsync(
        LogQuery query, DateTime? roundStart, int? afterId, int limit, bool count, CancellationToken cancel = default, bool newer = false, IReadOnlyCollection<Guid>? gridPlayers = null);

    /// <summary>Stores samples of where players were.</summary>
    Task AddPlayerPositionsAsync(List<WolfgatePlayerPosition> positions, CancellationToken cancel = default);

    /// <summary>Where players were in a round between two moments (UTC), oldest first.</summary>
    Task<List<WolfgatePlayerPosition>> GetPlayerPositionsAsync(int roundId, DateTime from, DateTime to, CancellationToken cancel = default);

    /// <summary>When the round itself began, after its lobby: its first round-start spawn.</summary>
    Task<DateTime?> GetRoundBeganAsync(int roundId, CancellationToken cancel = default);

    /// <summary>Each player's last sampled character name in a round.</summary>
    Task<Dictionary<Guid, string>> GetRoundCharacterNamesAsync(int roundId, CancellationToken cancel = default);

    /// <summary>One player's position samples in a window, oldest first.</summary>
    Task<List<WolfgatePlayerPosition>> GetPlayerTrackAsync(int roundId, Guid player, DateTime from, DateTime to, CancellationToken cancel = default);

    /// <summary>Every sample on a grid in a window, oldest first.</summary>
    Task<List<WolfgatePlayerPosition>> GetGridPositionsAsync(int roundId, int grid, DateTime from, DateTime to, CancellationToken cancel = default);
}

public sealed partial class ServerDbManager
{
    public Task<(List<LogRow> Rows, bool HasMore, int? Total)> GetInvestigatorLogsAsync(
        LogQuery query, DateTime? roundStart, int? afterId, int limit, bool count, CancellationToken cancel = default, bool newer = false, IReadOnlyCollection<Guid>? gridPlayers = null)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetInvestigatorLogsAsync(query, roundStart, afterId, limit, count, cancel, newer, gridPlayers));
    }

    public Task AddPlayerPositionsAsync(List<WolfgatePlayerPosition> positions, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.AddPlayerPositionsAsync(positions, cancel));
    }

    public Task<List<WolfgatePlayerPosition>> GetPlayerPositionsAsync(int roundId, DateTime from, DateTime to, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetPlayerPositionsAsync(roundId, from, to, cancel));
    }

    public Task<DateTime?> GetRoundBeganAsync(int roundId, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetRoundBeganAsync(roundId, cancel));
    }

    public Task<Dictionary<Guid, string>> GetRoundCharacterNamesAsync(int roundId, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetRoundCharacterNamesAsync(roundId, cancel));
    }

    public Task<List<WolfgatePlayerPosition>> GetPlayerTrackAsync(int roundId, Guid player, DateTime from, DateTime to, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetPlayerTrackAsync(roundId, player, from, to, cancel));
    }

    public Task<List<WolfgatePlayerPosition>> GetGridPositionsAsync(int roundId, int grid, DateTime from, DateTime to, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetGridPositionsAsync(roundId, grid, from, to, cancel));
    }
}
