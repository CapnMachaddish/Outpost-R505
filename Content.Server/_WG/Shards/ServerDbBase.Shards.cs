using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using EntityState = Microsoft.EntityFrameworkCore.EntityState;

namespace Content.Server.Database;

// Which zones a server has, and which file of each counts.
public abstract partial class ServerDbBase
{
    public async Task<List<WolfgateShard>> GetShardsAsync(int server, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var shards = await db.DbContext.WolfgateShard.AsNoTracking()
            .Where(shard => shard.ServerId == server)
            .ToListAsync(cancel);
        foreach (var shard in shards)
        {
            shard.ChangedAt = NormalizeDatabaseTime(shard.ChangedAt);
            shard.DeletedAt = NormalizeDatabaseTime(shard.DeletedAt);
        }

        return shards;
    }

    public async Task SetShardsAsync(IReadOnlyCollection<WolfgateShard> shards, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var ids = shards.Select(shard => shard.Id).ToList();
        var known = await db.DbContext.WolfgateShard.Where(row => ids.Contains(row.Id)).Select(row => row.Id).ToListAsync(cancel);
        foreach (var shard in shards)
        {
            db.DbContext.Entry(shard).State = known.Contains(shard.Id) ? EntityState.Modified : EntityState.Added;
        }

        // One call is one transaction: all of them change or none does.
        await db.DbContext.SaveChangesAsync(cancel);
    }

    public async Task DeleteShardAsync(Guid id, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        await db.DbContext.WolfgateShard.Where(shard => shard.Id == id).ExecuteDeleteAsync(cancel);
    }
}
