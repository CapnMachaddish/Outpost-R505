using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Shared._WG.BodyRig;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

// What admins see of all players' custom bodies and parts, and what they take out of the shared library.
public abstract partial class ServerDbBase
{
    public async Task<List<BodyRigAdminRow>> GetBodyRigAdminRowsAsync(
        BodyRigAdminFilter filter,
        bool part,
        string search,
        int skip,
        int take,
        CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;
        var text = search.ToLowerInvariant();
        var bodies = filter is BodyRigAdminFilter.Unlisted or BodyRigAdminFilter.Blocked;

        // What admins took out is listed whether or not a library still has it, so that it can be let back in.
        var query = bodies
            ? ctx.WolfgateBodyRig
                .Where(b => filter == BodyRigAdminFilter.Blocked ? b.Blocked : b.Unlisted)
                .Where(b => ctx.WolfgateBodyRigEntry.Any(e => e.BodyHash == b.Hash && e.Part == part)
                            || !ctx.WolfgateBodyRigEntry.Any(e => e.BodyHash == b.Hash))
                .Select(b => new
                {
                    Name = ctx.WolfgateBodyRigEntry.Where(e => e.BodyHash == b.Hash).OrderBy(e => e.Id).Select(e => e.Name).FirstOrDefault() ?? "",
                    Owner = b.UploaderUserId,
                    b.Hash,
                    Time = b.UploadedAt,
                    Shared = ctx.WolfgateBodyRigEntry.Any(e => e.BodyHash == b.Hash && e.PublishedAt != null),
                    b.Unlisted,
                    b.Blocked,
                    Id = 0,
                })
            : ctx.WolfgateBodyRigEntry
                .Where(e => e.Part == part)
                .Where(e => filter == BodyRigAdminFilter.Saved || e.PublishedAt != null && !e.Body.Blocked && !e.Body.Unlisted)
                .Select(e => new
                {
                    e.Name,
                    Owner = e.PlayerUserId,
                    Hash = e.BodyHash,
                    // What was shared long ago and saved over since is as new as what it became.
                    Time = e.PublishedAt != null && e.PublishedAt > e.UpdatedAt ? e.PublishedAt.Value : e.UpdatedAt,
                    Shared = e.PublishedAt != null,
                    e.Body.Unlisted,
                    e.Body.Blocked,
                    e.Id,
                });

        var rows = await query
            .Select(r => new
            {
                Row = r,
                OwnerName = ctx.Player.Where(p => p.UserId == r.Owner).Select(p => p.LastSeenUserName).FirstOrDefault() ?? "",
            })
            .Where(r => text == "" || r.Row.Name.ToLower().Contains(text) || r.OwnerName.ToLower().Contains(text) || r.Row.Hash.Contains(text))
            .OrderByDescending(r => r.Row.Time)
            .ThenByDescending(r => r.Row.Id)
            .ThenBy(r => r.Row.Hash)
            .Skip(skip)
            .Take(take)
            .Select(r => new
            {
                r.Row,
                r.OwnerName,
                Kept = ctx.WolfgateBodyRigEntry.Count(e => e.BodyHash == r.Row.Hash),
                Worn = ctx.Profile.Count(p => p.BodyRig == r.Row.Hash),
                Banned = ctx.WolfgateBodyRigSharingBan.Any(b => b.PlayerUserId == r.Row.Owner),
            })
            .ToListAsync(cancel);

        return rows.ConvertAll(r => new BodyRigAdminRow(r.Row.Name, r.Row.Owner, r.OwnerName, r.Row.Hash,
            DateTime.SpecifyKind(r.Row.Time, DateTimeKind.Utc), r.Kept, r.Worn, r.Row.Shared, r.Row.Unlisted, r.Row.Blocked, r.Banned));
    }

    public async Task<byte[]?> GetAnyBodyRigDataAsync(string hash, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        return await db.DbContext.WolfgateBodyRig
            .Where(b => b.Hash == hash)
            .Select(b => b.Data)
            .SingleOrDefaultAsync(cancel);
    }

    public async Task<List<Guid>?> SetBodyRigUnlistedAsync(string hash, bool unlisted, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;

        if (await ctx.WolfgateBodyRig
                .Where(b => b.Hash == hash)
                .ExecuteUpdateAsync(setters => setters.SetProperty(b => b.Unlisted, unlisted), cancel) == 0)
            return null;

        return await BodyRigOwners(ctx, hash, unlisted, cancel);
    }

    public async Task<bool> SetBodyRigSharingBanAsync(Guid userId, bool banned, string actor, CancellationToken cancel = default)
    {
        try
        {
            return await SetBodyRigSharingBanOnce(userId, banned, actor, cancel);
        }
        catch (DbUpdateException)
        {
            // Another admin did the same in between. The second time that is known.
            return await SetBodyRigSharingBanOnce(userId, banned, actor, cancel);
        }
    }

    private async Task<bool> SetBodyRigSharingBanOnce(Guid userId, bool banned, string actor, CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;

        var ban = await ctx.WolfgateBodyRigSharingBan.SingleOrDefaultAsync(b => b.PlayerUserId == userId, cancel);
        if (!banned)
        {
            if (ban == null)
                return false;

            ctx.WolfgateBodyRigSharingBan.Remove(ban);
            await ctx.SaveChangesAsync(cancel);
            return true;
        }

        if (!await ctx.Player.AnyAsync(p => p.UserId == userId, cancel))
            return false;

        if (ban == null)
        {
            ctx.WolfgateBodyRigSharingBan.Add(new WolfgateBodyRigSharingBan
            {
                PlayerUserId = userId,
                BannedBy = actor,
                BannedAt = DateTime.UtcNow,
            });
        }

        foreach (var entry in await ctx.WolfgateBodyRigEntry.Where(e => e.PlayerUserId == userId && e.PublishedAt != null).ToListAsync(cancel))
        {
            entry.PublishedAt = null;
        }

        await ctx.SaveChangesAsync(cancel);
        return true;
    }
}
