using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server._WG.RaceSkrell.Chronicle;
using Content.Shared._WG.RaceSkrell.Chronicle;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

public abstract partial class ServerDbBase
{
    /// <summary>The pages a character's chronicle keeps, newest first.</summary>
    public async Task<List<WolfgateChronicleEntry>> GetChronicleAsync(int profileId, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        return await db.DbContext.WolfgateChronicleEntry.AsNoTracking()
            .Where(e => e.ProfileId == profileId)
            .OrderByDescending(e => e.Id)
            .Take(WGChronicleRules.MaxEntries)
            .ToListAsync(cancel);
    }

    /// <summary>The chronicles of all of a player's characters, newest page first, for staff.</summary>
    public async Task<List<WGStaffChroniclePage>> GetPlayerChroniclesAsync(Guid userId, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        return await db.DbContext.WolfgateChronicleEntry.AsNoTracking()
            .Where(e => e.Profile.Preference.UserId == userId)
            .OrderByDescending(e => e.Id)
            .Select(e => new WGStaffChroniclePage(e.Id, e.Profile.CharacterName, e.RoundId, e.Time, e.Text, e.Signatures))
            .ToListAsync(cancel);
    }

    /// <summary>
    /// Adds a page and lets the oldest fall out past <paramref name="keep"/>. Returns its id, or null when the character
    /// already has a page for that round.
    /// </summary>
    public async Task<int?> AddChronicleEntryAsync(WolfgateChronicleEntry entry, int keep, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;
        var (profile, round) = (entry.ProfileId, entry.RoundId);
        if (await ctx.WolfgateChronicleEntry.AnyAsync(e => e.ProfileId == profile && e.RoundId == round, cancel))
            return null;

        ctx.WolfgateChronicleEntry.Add(entry);
        await ctx.SaveChangesAsync(cancel);

        // The page is stored by now, so a failure here must not read as one that isn't. The next page trims again.
        try
        {
            var oldest = await ctx.WolfgateChronicleEntry.AsNoTracking()
                .Where(e => e.ProfileId == profile)
                .OrderByDescending(e => e.Id)
                .Skip(keep)
                .Select(e => e.Id)
                .FirstOrDefaultAsync(cancel);
            if (oldest != 0)
                await ctx.WolfgateChronicleEntry.Where(e => e.ProfileId == profile && e.Id <= oldest).ExecuteDeleteAsync(cancel);
        }
        catch (Exception e)
        {
            _opsLog.Error($"Failed to trim the chronicle of profile {profile}: {e}");
        }

        return entry.Id;
    }

    /// <summary>Replaces the signatures under a page. False when the page is gone.</summary>
    public async Task<bool> SetChronicleSignaturesAsync(int id, string signatures, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var changed = await db.DbContext.WolfgateChronicleEntry
            .Where(e => e.Id == id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(e => e.Signatures, signatures), cancel);
        return changed > 0;
    }

    /// <summary>Deletes a page and returns it, or null when there is none.</summary>
    public async Task<WolfgateChronicleEntry?> DeleteChronicleEntryAsync(int id, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;
        var entry = await ctx.WolfgateChronicleEntry.SingleOrDefaultAsync(e => e.Id == id, cancel);
        if (entry == null)
            return null;

        ctx.WolfgateChronicleEntry.Remove(entry);
        await ctx.SaveChangesAsync(cancel);
        return entry;
    }
}
