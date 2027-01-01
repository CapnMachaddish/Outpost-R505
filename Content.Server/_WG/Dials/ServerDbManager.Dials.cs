using System.Threading;
using System.Threading.Tasks;

namespace Content.Server.Database;

public partial interface IServerDbManager
{
    /// <summary>What staff changed on a server and didn't change back.</summary>
    Task<List<WolfgateDial>> GetDialsAsync(int server, CancellationToken cancel = default);

    /// <summary>Keeps changes and writes them down, all in one save. Each gets its id.</summary>
    Task SetDialsAsync(IReadOnlyList<WolfgateDialChange> changes, CancellationToken cancel = default);

    /// <summary>The changes made on a server, the newest first.</summary>
    Task<List<WolfgateDialChange>> GetDialChangesAsync(int server, string? dial, int? before, int limit, CancellationToken cancel = default);

    /// <summary>One change made on a server, or null.</summary>
    Task<WolfgateDialChange?> GetDialChangeAsync(int server, int id, CancellationToken cancel = default);
}

public sealed partial class ServerDbManager
{
    public Task<List<WolfgateDial>> GetDialsAsync(int server, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetDialsAsync(server, cancel));
    }

    public Task SetDialsAsync(IReadOnlyList<WolfgateDialChange> changes, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SetDialsAsync(changes, cancel));
    }

    public Task<List<WolfgateDialChange>> GetDialChangesAsync(int server, string? dial, int? before, int limit, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetDialChangesAsync(server, dial, before, limit, cancel));
    }

    public Task<WolfgateDialChange?> GetDialChangeAsync(int server, int id, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetDialChangeAsync(server, id, cancel));
    }
}
