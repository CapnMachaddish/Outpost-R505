using System.Threading;
using System.Threading.Tasks;

namespace Content.Server.Database;

public partial interface IServerDbManager
{
    /// <summary>The zones of a server, those on their way out included.</summary>
    Task<List<WolfgateShard>> GetShardsAsync(int server, CancellationToken cancel = default);

    /// <summary>
    /// Writes zones down, in the place of what was there: all of them or, if it fails, none. From then on the files they
    /// name are the ones that count.
    /// </summary>
    Task SetShardsAsync(IReadOnlyCollection<WolfgateShard> shards, CancellationToken cancel = default);

    /// <summary>Strikes a zone off for good.</summary>
    Task DeleteShardAsync(Guid id, CancellationToken cancel = default);
}

public sealed partial class ServerDbManager
{
    public Task<List<WolfgateShard>> GetShardsAsync(int server, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetShardsAsync(server, cancel));
    }

    public Task SetShardsAsync(IReadOnlyCollection<WolfgateShard> shards, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SetShardsAsync(shards, cancel));
    }

    public Task DeleteShardAsync(Guid id, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.DeleteShardAsync(id, cancel));
    }
}
