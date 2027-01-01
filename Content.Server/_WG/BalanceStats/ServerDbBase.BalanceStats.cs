using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server._WG.BalanceStats;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

public abstract partial class ServerDbBase
{
    /// <summary>
    /// Replaces everything stored for a round with these tallies, all or nothing. Writing the whole round again makes a
    /// second try after a lost answer harmless.
    /// </summary>
    public async Task SaveBalanceFightsAsync(int round, DateTime day, IReadOnlyList<WGFightTally> tallies,
        IReadOnlySet<string> rare, CancellationToken cancel = default)
    {
        var rows = WGFightRows.Build(round, day, tallies, rare);
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;
        await using var transaction = await ctx.Database.BeginTransactionAsync(cancel);
        await ctx.WolfgateBalanceFight.Where(f => f.RoundId == round).ExecuteDeleteAsync(cancel);
        ctx.WolfgateBalanceFight.AddRange(rows);
        await ctx.SaveChangesAsync(cancel);
        await transaction.CommitAsync(cancel);
    }

    /// <summary>A round's fight statistics.</summary>
    public async Task<List<WolfgateBalanceFight>> GetBalanceFightsAsync(int round, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        return await db.DbContext.WolfgateBalanceFight.AsNoTracking()
            .Where(f => f.RoundId == round)
            .OrderBy(f => f.Id)
            .ToListAsync(cancel);
    }

    /// <summary>Deletes the fight statistics of days before this one. Returns how many rows went.</summary>
    public async Task<int> PruneBalanceFightsAsync(DateTime before, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        return await db.DbContext.WolfgateBalanceFight
            .Where(f => f.Day < before)
            .ExecuteDeleteAsync(cancel);
    }
}
