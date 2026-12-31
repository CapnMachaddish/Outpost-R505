using System.Data.Common;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server._WG.BodyRig;
using Content.Shared._WG.BodyRig;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

// Custom bodies and each player's library of them.
public abstract partial class ServerDbBase
{
    private const int BodyRigPurgeBatch = 200;

    /// <summary>How many bodies nothing uses any more are kept for each player until the cleanup, newest first.</summary>
    private const int BodyRigSpares = 10;

    public async Task<List<WolfgateBodyRigEntry>> GetBodyRigsAsync(Guid userId, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        return await db.DbContext.WolfgateBodyRigEntry
            .Where(e => e.PlayerUserId == userId)
            .OrderBy(e => e.Id)
            .ToListAsync(cancel);
    }

    public async Task<BodyRigSaveResult> SaveBodyRigAsync(
        Guid userId,
        int id,
        string name,
        string? hash,
        byte[]? data,
        int limit,
        int dailyLimit = 0,
        int? slot = null,
        bool part = false,
        IReadOnlyCollection<string>? worn = null,
        bool unshare = false,
        CancellationToken cancel = default)
    {
        Task<BodyRigSaveResult> Save() => SaveBodyRigOnce(userId, id, name, hash, data, limit, dailyLimit, slot, part, worn, unshare, cancel);

        try
        {
            return await Save();
        }
        catch (DbUpdateException)
        {
            // Somebody else saved the same body, or it was cleared out, in between. The second time that is known.
            return await Save();
        }
    }

    private async Task<BodyRigSaveResult> SaveBodyRigOnce(
        Guid userId,
        int id,
        string name,
        string? hash,
        byte[]? data,
        int limit,
        int dailyLimit,
        int? slot,
        bool part,
        IReadOnlyCollection<string>? worn,
        bool unshare,
        CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;

        WolfgateBodyRigEntry? entry = null;
        if (id != 0)
        {
            entry = await ctx.WolfgateBodyRigEntry.SingleOrDefaultAsync(e => e.Id == id && e.PlayerUserId == userId && e.Part == part, cancel);
            if (entry == null)
                return BodyRigSaveResult.Fail("wg-body-rig-error-missing");
        }
        else if (hash == null || data == null)
        {
            return BodyRigSaveResult.Fail("wg-body-rig-error-invalid");
        }
        else if (await ctx.WolfgateBodyRigEntry.CountAsync(e => e.PlayerUserId == userId && e.Part == part, cancel) >= limit)
        {
            return BodyRigSaveResult.Fail(part ? "wg-body-rig-error-full-parts" : "wg-body-rig-error-full");
        }

        var unlisted = false;
        if (hash != null && data != null)
        {
            var stored = await ctx.WolfgateBodyRig
                .Where(b => b.Hash == hash)
                .Select(b => new { b.Blocked, b.Unlisted })
                .SingleOrDefaultAsync(cancel);

            if (stored is { Blocked: true })
                return BodyRigSaveResult.Fail("wg-body-rig-error-blocked");

            unlisted = stored is { Unlisted: true };
            if (stored == null)
            {
                // Working on what the library holds already takes no room in it, so it doesn't count.
                if (dailyLimit > 0 && entry == null)
                {
                    var since = DateTime.UtcNow - TimeSpan.FromDays(1);
                    var today = await ctx.WolfgateBodyRig.CountAsync(b => b.UploaderUserId == userId && b.UploadedAt > since && !b.Revision, cancel);
                    if (today >= dailyLimit)
                        return BodyRigSaveResult.Fail("wg-body-rig-error-daily");
                }

                ctx.WolfgateBodyRig.Add(new WolfgateBodyRig
                {
                    Hash = hash,
                    Data = data,
                    UploaderUserId = userId,
                    UploadedAt = DateTime.UtcNow,
                    Revision = entry != null,
                });
            }
        }

        if (entry == null)
        {
            entry = new WolfgateBodyRigEntry
            {
                PlayerUserId = userId,
                Part = part,
                Slot = part ? null : await LiveSlot(ctx, userId, slot, cancel),
            };
            ctx.WolfgateBodyRigEntry.Add(entry);
        }

        if (hash != null)
            entry.BodyHash = hash;

        // A shared entry saved over with a body that is out of the gallery, or can't be in it, is no longer shared.
        if (unlisted || unshare)
        {
            entry.PublishedAt = null;
            // Written with the body even if it wasn't shared when it was read, as it may be by now.
            if (id != 0)
                ctx.Entry(entry).Property(e => e.PublishedAt).IsModified = true;
        }

        entry.Name = name;
        entry.UpdatedAt = DateTime.UtcNow;
        await ctx.SaveChangesAsync(cancel);
        if (hash != null)
            await DropSpareBodyRigs(ctx, userId, dailyLimit, worn ?? Array.Empty<string>(), cancel);

        return new BodyRigSaveResult(entry, null);
    }

    /// <summary>
    /// Deletes what a player saved over before, but for the last few bodies: however often they save, it takes no
    /// more room. Those a library, a saved character or somebody in the round has stay.
    /// </summary>
    private async Task DropSpareBodyRigs(
        ServerDbContext ctx,
        Guid userId,
        int dailyLimit,
        IReadOnlyCollection<string> worn,
        CancellationToken cancel)
    {
        // What counts towards the daily limit stays for as long as it does.
        var since = DateTime.UtcNow - TimeSpan.FromDays(1);
        try
        {
            var spare = await UnusedBodyRigs(ctx)
                .Where(b => b.UploaderUserId == userId && (dailyLimit <= 0 || b.Revision || b.UploadedAt <= since))
                .OrderByDescending(b => b.UploadedAt)
                .Select(b => b.Hash)
                .ToListAsync(cancel);

            var drop = spare.Skip(BodyRigSpares).Where(hash => !worn.Contains(hash)).Take(BodyRigPurgeBatch).ToList();
            if (drop.Count > 0)
                await UnusedBodyRigs(ctx).Where(b => drop.Contains(b.Hash)).ExecuteDeleteAsync(cancel);
        }
        catch (DbException e)
        {
            // Somebody took up a body just as it was to go. What was saved is, and the rest goes another time.
            _opsLog.Warning($"Clearing out the spare custom bodies of {userId} failed: {e}");
        }
    }

    /// <summary>The bodies that no library holds and no saved character wears, but for those admins took out.</summary>
    private static IQueryable<WolfgateBodyRig> UnusedBodyRigs(ServerDbContext ctx)
    {
        return ctx.WolfgateBodyRig
            .Where(b => !b.Blocked
                        && !b.Unlisted
                        && !ctx.WolfgateBodyRigEntry.Any(e => e.BodyHash == b.Hash)
                        && !ctx.Profile.Any(p => p.BodyRig == b.Hash));
    }

    public async Task<(string? Hash, string? Error)> SetBodyRigPublishedAsync(Guid userId, int id, bool published, string? expected = null, int mostBytes = int.MaxValue, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var entry = await db.DbContext.WolfgateBodyRigEntry
            .Include(e => e.Body)
            .SingleOrDefaultAsync(e => e.Id == id && e.PlayerUserId == userId, cancel);

        if (entry == null || expected != null && entry.BodyHash != expected)
            return (null, "wg-body-rig-error-missing");

        if (published && entry.Body.Blocked)
            return (null, "wg-body-rig-error-blocked");

        if (published && entry.Body.Unlisted)
            return (null, "wg-body-rig-error-unlisted");

        if (published && entry.Body.Data.Length > mostBytes)
            return (null, "wg-body-rig-error-share-size");

        if (published && await db.DbContext.WolfgateBodyRigSharingBan.AnyAsync(b => b.PlayerUserId == userId, cancel))
            return (null, "wg-body-rig-error-banned");

        // Only if it still has the body that was looked at: it may have been saved over since.
        var hash = entry.BodyHash;
        DateTime? now = published ? DateTime.UtcNow : null;
        var changed = await db.DbContext.WolfgateBodyRigEntry
            .Where(e => e.Id == id && e.PlayerUserId == userId && (!published || e.BodyHash == hash && e.Body.Data.Length <= mostBytes))
            .ExecuteUpdateAsync(setters => setters.SetProperty(e => e.PublishedAt, now), cancel);
        return changed > 0 ? (hash, null) : (null, "wg-body-rig-error-missing");
    }

    public async Task<List<BodyRigShared>> GetSharedBodyRigsAsync(
        bool part,
        string search,
        int skip,
        int take,
        CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;
        var text = search.ToLowerInvariant();

        var rows = await ctx.WolfgateBodyRigEntry
            .Where(e => e.PublishedAt != null && e.Part == part && !e.Body.Blocked && !e.Body.Unlisted)
            .Select(e => new
            {
                e.Id,
                e.Name,
                e.BodyHash,
                e.PublishedAt,
                Author = ctx.Player.Where(p => p.UserId == e.PlayerUserId).Select(p => p.LastSeenUserName).FirstOrDefault() ?? "",
            })
            .Where(e => text == "" || e.Name.ToLower().Contains(text) || e.Author.ToLower().Contains(text))
            .OrderByDescending(e => e.PublishedAt)
            .ThenByDescending(e => e.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancel);

        return rows.ConvertAll(e => new BodyRigShared(e.Name, e.Author, e.BodyHash));
    }

    public async Task<bool> DeleteBodyRigAsync(Guid userId, int id, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var entry = await db.DbContext.WolfgateBodyRigEntry
            .SingleOrDefaultAsync(e => e.Id == id && e.PlayerUserId == userId, cancel);

        if (entry == null)
            return false;

        db.DbContext.WolfgateBodyRigEntry.Remove(entry);
        await db.DbContext.SaveChangesAsync(cancel);
        return true;
    }

    public async Task<bool> SetBodyRigSlotAsync(Guid userId, int id, int? slot, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var entry = await db.DbContext.WolfgateBodyRigEntry
            .SingleOrDefaultAsync(e => e.Id == id && e.PlayerUserId == userId, cancel);

        // A part is every character's.
        if (entry == null || entry.Part)
            return false;

        entry.Slot = await LiveSlot(db.DbContext, userId, slot, cancel);
        await db.DbContext.SaveChangesAsync(cancel);
        return true;
    }

    /// <summary>Offers a deleted character's bodies to every character. Saved with the deletion.</summary>
    private static async Task ReleaseBodyRigSlot(ServerDbContext db, Guid userId, int slot)
    {
        var entries = await db.WolfgateBodyRigEntry
            .Where(e => e.PlayerUserId == userId && e.Slot == slot)
            .ToListAsync();

        foreach (var entry in entries)
        {
            entry.Slot = null;
        }
    }

    public async Task<byte[]?> GetBodyRigDataAsync(string hash, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        return await db.DbContext.WolfgateBodyRig
            .Where(b => b.Hash == hash && !b.Blocked)
            .Select(b => b.Data)
            .SingleOrDefaultAsync(cancel);
    }

    public async Task<(Guid Uploader, List<Guid> Owners)?> SetBodyRigBlockedAsync(string hash, bool blocked, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        // Without its art, which can be large.
        var uploader = await db.DbContext.WolfgateBodyRig
            .Where(b => b.Hash == hash)
            .Select(b => (Guid?) b.UploaderUserId)
            .SingleOrDefaultAsync(cancel);
        if (uploader == null)
            return null;

        await db.DbContext.WolfgateBodyRig
            .Where(b => b.Hash == hash)
            .ExecuteUpdateAsync(setters => setters.SetProperty(b => b.Blocked, blocked), cancel);

        return (uploader.Value, await BodyRigOwners(db.DbContext, hash, blocked, cancel));
    }

    /// <summary>Whose libraries hold a body. If it was taken out of the shared library, none of them shares it any more.</summary>
    private static async Task<List<Guid>> BodyRigOwners(ServerDbContext ctx, string hash, bool removed, CancellationToken cancel)
    {
        var entries = await ctx.WolfgateBodyRigEntry.Where(e => e.BodyHash == hash).ToListAsync(cancel);

        // Let back in, it is for its owners to share again.
        if (removed)
        {
            entries.ForEach(e => e.PublishedAt = null);
            await ctx.SaveChangesAsync(cancel);
        }

        return entries.ConvertAll(e => e.PlayerUserId);
    }

    public async Task<(int Found, int Deleted)> PurgeUnusedBodyRigsAsync(TimeSpan keep, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;
        var now = DateTime.UtcNow;

        // A body a library holds or a saved character wears is in use, whatever an earlier look found.
        await ctx.WolfgateBodyRig
            .Where(b => b.UnusedSince != null
                        && (ctx.WolfgateBodyRigEntry.Any(e => e.BodyHash == b.Hash) || ctx.Profile.Any(p => p.BodyRig == b.Hash)))
            .ExecuteUpdateAsync(setters => setters.SetProperty(b => b.UnusedSince, (DateTime?) null), cancel);

        var loose = await UnusedBodyRigs(ctx).Select(b => new { b.Hash, b.UnusedSince }).ToListAsync(cancel);

        var found = loose.Where(b => b.UnusedSince == null).Select(b => b.Hash).ToList();
        var old = loose.Where(b => b.UnusedSince is { } since && since <= now - keep).Select(b => b.Hash).ToList();

        foreach (var batch in found.Chunk(BodyRigPurgeBatch))
        {
            await ctx.WolfgateBodyRig
                .Where(b => batch.Contains(b.Hash))
                .ExecuteUpdateAsync(setters => setters.SetProperty(b => b.UnusedSince, (DateTime?) now), cancel);
        }

        var deleted = 0;
        foreach (var batch in old.Chunk(BodyRigPurgeBatch))
        {
            deleted += await UnusedBodyRigs(ctx).Where(b => batch.Contains(b.Hash)).ExecuteDeleteAsync(cancel);
        }

        return (found.Count, deleted);
    }
}
