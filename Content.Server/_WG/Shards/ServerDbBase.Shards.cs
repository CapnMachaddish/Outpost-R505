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

    public async Task SetShardAsync(WolfgateShard shard, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var known = await db.DbContext.WolfgateShard.AnyAsync(row => row.Id == shard.Id, cancel);
        db.DbContext.Entry(shard).State = known ? EntityState.Modified : EntityState.Added;
        await db.DbContext.SaveChangesAsync(cancel);
    }

    public async Task DeleteShardAsync(Guid id, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        await db.DbContext.WolfgateShard.Where(shard => shard.Id == id).ExecuteDeleteAsync(cancel);
    }
}
