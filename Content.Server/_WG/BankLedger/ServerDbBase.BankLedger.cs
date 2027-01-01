using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server._WG.BankLedger;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

public abstract partial class ServerDbBase
{
    /// <summary>
    /// Writes bank ledger rows all together or, when it throws, not at all, each to the character in its player's slot,
    /// then keeps only the newest <paramref name="keep"/> rows of each character written to. Returns the rows it left
    /// out: those whose slot has no saved character, and those <paramref name="deleted"/> says belonged to a deleted one.
    /// </summary>
    public async Task<List<WGBankLedgerWrite>> AddBankLedgerAsync(IReadOnlyList<WGBankLedgerWrite> rows, int keep,
        Func<WGBankLedgerWrite, bool>? deleted = null, CancellationToken cancel = default)
    {
        var unsaved = new List<WGBankLedgerWrite>();
        if (rows.Count == 0)
            return unsaved;

        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;
        var users = rows.Select(r => r.UserId).Distinct().ToList();
        var profiles = await ctx.Profile.AsNoTracking()
            .Where(p => users.Contains(p.Preference.UserId))
            .Select(p => new { p.Preference.UserId, p.Slot, p.Id })
            .ToListAsync(cancel);
        var ids = profiles.ToDictionary(p => (p.UserId, p.Slot), p => p.Id);

        // A batch can fail after it was stored, when only the answer was lost, so a second try looks first.
        var stored = new HashSet<(int Profile, DateTime Time)>();
        var retried = rows.Where(r => r.Retried).ToList();
        if (retried.Count > 0)
        {
            var since = retried.Min(r => r.Time);
            var owners = ids.Values.ToList();
            var found = await ctx.WolfgateBankLedger.AsNoTracking()
                .Where(l => owners.Contains(l.ProfileId) && l.Time >= since)
                .Select(l => new { l.ProfileId, l.Time })
                .ToListAsync(cancel);
            stored.UnionWith(found.Select(l => (l.ProfileId, l.Time)));
        }

        var written = new HashSet<int>();
        foreach (var row in rows)
        {
            // Asked after the characters are read: a deletion that starts later takes the row along or refuses the batch.
            if (!ids.TryGetValue((row.UserId, row.Slot), out var profile) || deleted?.Invoke(row) == true)
            {
                unsaved.Add(row);
                continue;
            }

            written.Add(profile);
            if (row.Retried && stored.Contains((profile, row.Time)))
                continue;

            ctx.WolfgateBankLedger.Add(new WolfgateBankLedger
            {
                ProfileId = profile,
                ServerId = WGSide?.ServerId,
                Time = row.Time,
                Kind = (int) row.Kind,
                Amount = row.Amount,
                BalanceAfter = row.BalanceAfter,
                Note = row.Note,
            });
        }

        await ctx.SaveChangesAsync(cancel);

        // The rows are stored by now: a failure here must not send them back to be written again.
        try
        {
            foreach (var profile in written)
                await TrimBankLedger(ctx, profile, keep, cancel);
        }
        catch (Exception e)
        {
            _opsLog.Error($"Failed to trim bank ledgers, which the next write to them does: {e}");
        }

        return unsaved;
    }

    /// <summary>Deletes all but a character's newest bank ledger rows.</summary>
    /// <remarks>Servers that share the database trim their own rows, so a busy one doesn't push out the other's.</remarks>
    private async Task TrimBankLedger(ServerDbContext ctx, int profile, int keep, CancellationToken cancel)
    {
        var rows = ctx.WolfgateBankLedger.Where(l => l.ProfileId == profile);
        if (WGSide is { } side)
        {
            var (id, main) = (side.ServerId, !side.IsSide);
            rows = rows.Where(l => l.ServerId == id || main && l.ServerId == null);
        }

        var oldest = await rows.AsNoTracking()
            .OrderByDescending(l => l.Time).ThenByDescending(l => l.Id)
            .Skip(keep)
            .Select(l => new { l.Time, l.Id })
            .FirstOrDefaultAsync(cancel);
        if (oldest == null)
            return;

        var (time, row) = (oldest.Time, oldest.Id);
        await rows
            .Where(l => l.Time < time || l.Time == time && l.Id <= row)
            .ExecuteDeleteAsync(cancel);
    }

    /// <summary>The newest bank ledger rows of the character in a player's slot, newest first.</summary>
    public async Task<List<WolfgateBankLedger>> GetBankLedgerAsync(Guid userId, int slot, int count, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        return await db.DbContext.WolfgateBankLedger.AsNoTracking()
            .Where(l => l.Profile.Preference.UserId == userId && l.Profile.Slot == slot)
            .OrderByDescending(l => l.Time).ThenByDescending(l => l.Id)
            .Take(count)
            .ToListAsync(cancel);
    }
}
