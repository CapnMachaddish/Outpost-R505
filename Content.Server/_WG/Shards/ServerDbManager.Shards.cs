using System.Threading;
using System.Threading.Tasks;

namespace Content.Server.Database;

public partial interface IServerDbManager
{
    /// <summary>The zones of a server, those on their way out included.</summary>
    Task<List<WolfgateShard>> GetShardsAsync(int server, CancellationToken cancel = default);

    /// <summary>Writes a zone down, in the place of what was there. From then on the file it names is the one that counts.</summary>
    Task SetShardAsync(WolfgateShard shard, CancellationToken cancel = default);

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

    public Task SetShardAsync(WolfgateShard shard, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SetShardAsync(shard, cancel));
    }

    public Task DeleteShardAsync(Guid id, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.DeleteShardAsync(id, cancel));
    }
}
