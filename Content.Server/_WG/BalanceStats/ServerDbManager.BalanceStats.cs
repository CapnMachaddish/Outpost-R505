using System.Threading;
using System.Threading.Tasks;
using Content.Server._WG.BalanceStats;

namespace Content.Server.Database;

public partial interface IServerDbManager
{
    /// <summary>Replaces everything stored for a round with these tallies. The rows are built on a database thread.</summary>
    Task SaveBalanceFightsAsync(int round, DateTime day, IReadOnlyList<WGFightTally> tallies, IReadOnlySet<string> rare,
        CancellationToken cancel = default);

    /// <summary>A round's fight statistics.</summary>
    Task<List<WolfgateBalanceFight>> GetBalanceFightsAsync(int round, CancellationToken cancel = default);

    /// <summary>Deletes the fight statistics of days before this one. Returns how many rows went.</summary>
    Task<int> PruneBalanceFightsAsync(DateTime before, CancellationToken cancel = default);
}

public sealed partial class ServerDbManager
{
    public Task SaveBalanceFightsAsync(int round, DateTime day, IReadOnlyList<WGFightTally> tallies, IReadOnlySet<string> rare,
        CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SaveBalanceFightsAsync(round, day, tallies, rare, cancel));
    }

    public Task<List<WolfgateBalanceFight>> GetBalanceFightsAsync(int round, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetBalanceFightsAsync(round, cancel));
    }

    public Task<int> PruneBalanceFightsAsync(DateTime before, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.PruneBalanceFightsAsync(before, cancel));
    }
}
