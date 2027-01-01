using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

// What staff changed about a server's settings, and the history of it.
public abstract partial class ServerDbBase
{
    public async Task<List<WolfgateDial>> GetDialsAsync(int server, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var dials = await db.DbContext.WolfgateDial.AsNoTracking()
            .Where(dial => dial.ServerId == server)
            .OrderBy(dial => dial.Dial)
            .ToListAsync(cancel);
        dials.ForEach(dial => dial.ChangedAt = NormalizeDatabaseTime(dial.ChangedAt));
        return dials;
    }

    public async Task SetDialsAsync(IReadOnlyList<WolfgateDialChange> changes, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        foreach (var change in changes)
        {
            var kept = await db.DbContext.WolfgateDial.SingleOrDefaultAsync(dial => dial.ServerId == change.ServerId && dial.Dial == change.Dial, cancel);
            if (change.NewValue == null)
            {
                if (kept != null)
                    db.DbContext.WolfgateDial.Remove(kept);
            }
            else
            {
                if (kept == null)
                    db.DbContext.WolfgateDial.Add(kept = new WolfgateDial { ServerId = change.ServerId, Dial = change.Dial });

                kept.Value = change.NewValue;
                kept.ChangedBy = change.ChangedBy;
                kept.ChangedAt = change.ChangedAt;
            }

            db.DbContext.WolfgateDialChange.Add(change);
        }

        await db.DbContext.SaveChangesAsync(cancel);
    }

    public async Task<List<WolfgateDialChange>> GetDialChangesAsync(int server, string? dial, int? before, int limit, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var changes = await db.DbContext.WolfgateDialChange.AsNoTracking()
            .Where(change => change.ServerId == server && (dial == null || change.Dial == dial) && (before == null || change.Id < before))
            .OrderByDescending(change => change.Id)
            .Take(limit)
            .ToListAsync(cancel);
        changes.ForEach(change => change.ChangedAt = NormalizeDatabaseTime(change.ChangedAt));
        return changes;
    }

    public async Task<WolfgateDialChange?> GetDialChangeAsync(int server, int id, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        return await db.DbContext.WolfgateDialChange.AsNoTracking().SingleOrDefaultAsync(change => change.ServerId == server && change.Id == id, cancel);
    }
}
