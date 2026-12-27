using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

public abstract partial class ServerDbBase
{
    /// <summary>Whether staff blocked the player from styling their chat.</summary>
    public async Task<bool> GetChatStyleBlockedAsync(Guid userId, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        return await db.DbContext.Player.AsNoTracking().AnyAsync(p => p.UserId == userId && p.ChatStyleBlocked, cancel);
    }

    /// <summary>Blocks the player from styling their chat, or lifts the block. False when there is no such player.</summary>
    public async Task<bool> SetChatStyleBlockedAsync(Guid userId, bool blocked, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var changed = await db.DbContext.Player
            .Where(p => p.UserId == userId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(p => p.ChatStyleBlocked, blocked), cancel);
        return changed > 0;
    }
}
