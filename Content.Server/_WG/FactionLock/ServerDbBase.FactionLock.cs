using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server._WG.FactionLock;
using Content.Shared.Database;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

// Per-character faction locks persisted across rounds.
public abstract partial class ServerDbBase
{
    public async Task<List<WGStoredCharacterFaction>> GetCharacterFactionLocksAsync(Guid userId, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;
        var profiles = await ctx.Profile.AsNoTracking()
            .Where(p => p.Preference.UserId == userId)
            .OrderBy(p => p.Slot)
            .Select(p => new { p.Slot, p.Id, p.CharacterName })
            .ToListAsync(cancel);
        var locks = await ctx.WolfgateCharacterFaction.AsNoTracking()
            .Where(f => f.Profile.Preference.UserId == userId)
            .ToDictionaryAsync(f => f.ProfileId, f => f.Faction, cancel);
        return profiles
            .Select(p => new WGStoredCharacterFaction(p.Slot, p.Id, p.CharacterName, locks.GetValueOrDefault(p.Id)))
            .ToList();
    }

    public async Task SetCharacterFactionLockAsync(int profileId, string? faction, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;
        var existing = await ctx.WolfgateCharacterFaction.SingleOrDefaultAsync(f => f.ProfileId == profileId, cancel);
        if (faction == null)
        {
            if (existing == null)
                return;
            ctx.WolfgateCharacterFaction.Remove(existing);
        }
        else if (existing == null)
        {
            ctx.WolfgateCharacterFaction.Add(new WolfgateCharacterFaction
            {
                ProfileId = profileId,
                Faction = faction,
                LockedAt = DateTime.UtcNow,
            });
        }
        else
        {
            existing.Faction = faction;
            existing.LockedAt = DateTime.UtcNow;
        }
        await ctx.SaveChangesAsync(cancel);
    }

    public async Task<List<(DateTime When, string Text)>> GetFactionLockLogsAsync(Guid userId, int limit, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        // The type has an index and few entries; the message carries the account's id.
        var id = userId.ToString();
        var rows = await db.DbContext.AdminLog.AsNoTracking()
            .Where(l => l.Type == LogType.WGFactionLock && l.Message.Contains(id))
            .OrderByDescending(l => l.Date)
            .Take(limit)
            .Select(l => new { l.Date, l.Message })
            .ToListAsync(cancel);
        return rows.Select(l => (NormalizeDatabaseTime(l.Date), l.Message)).ToList();
    }

    public async Task<List<(Guid User, string Username)>> FindFactionLockAccountsAsync(string text, int limit, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var search = text.ToLowerInvariant();
        var rows = await db.DbContext.Player.AsNoTracking()
            .Where(p => p.LastSeenUserName.ToLower().Contains(search))
            .OrderByDescending(p => p.LastSeenUserName.ToLower().StartsWith(search))
            .ThenByDescending(p => p.LastSeenTime)
            .Take(limit)
            .Select(p => new { p.UserId, p.LastSeenUserName })
            .ToListAsync(cancel);
        return rows.Select(p => (p.UserId, p.LastSeenUserName)).ToList();
    }
}
