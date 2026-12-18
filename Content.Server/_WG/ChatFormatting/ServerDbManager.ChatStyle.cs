using System.Threading;
using System.Threading.Tasks;

namespace Content.Server.Database;

public partial interface IServerDbManager
{
    /// <summary>Whether staff blocked the player from styling their chat.</summary>
    Task<bool> GetChatStyleBlockedAsync(Guid userId, CancellationToken cancel = default);

    /// <summary>Blocks the player from styling their chat, or lifts the block. False when there is no such player.</summary>
    Task<bool> SetChatStyleBlockedAsync(Guid userId, bool blocked, CancellationToken cancel = default);
}

public sealed partial class ServerDbManager
{
    public Task<bool> GetChatStyleBlockedAsync(Guid userId, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetChatStyleBlockedAsync(userId, cancel));
    }

    public Task<bool> SetChatStyleBlockedAsync(Guid userId, bool blocked, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SetChatStyleBlockedAsync(userId, blocked, cancel));
    }
}
