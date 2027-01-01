using System.Threading;
using System.Threading.Tasks;
using Content.Server._WG.FactionLock;

namespace Content.Server.Database;

public partial interface IServerDbManager
{
    /// <summary>Every character slot for a player with its profile id, name and optional faction lock.</summary>
    Task<List<WGStoredCharacterFaction>> GetCharacterFactionLocksAsync(Guid userId, CancellationToken cancel = default);

    /// <summary>Persists a character's faction lock, or removes it when <paramref name="faction"/> is null.</summary>
    Task SetCharacterFactionLockAsync(int profileId, string? faction, CancellationToken cancel = default);

    /// <summary>The newest admin log entries about staff changing this player's faction locks, over all rounds.</summary>
    Task<List<(DateTime When, string Text)>> GetFactionLockLogsAsync(Guid userId, int limit, CancellationToken cancel = default);

    /// <summary>Accounts with this text in their last username, those that start with it first, then the last seen.</summary>
    Task<List<(Guid User, string Username)>> FindFactionLockAccountsAsync(string text, int limit, CancellationToken cancel = default);
}

public sealed partial class ServerDbManager
{
    public Task<List<WGStoredCharacterFaction>> GetCharacterFactionLocksAsync(Guid userId, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetCharacterFactionLocksAsync(userId, cancel));
    }

    public Task SetCharacterFactionLockAsync(int profileId, string? faction, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SetCharacterFactionLockAsync(profileId, faction, cancel));
    }

    public Task<List<(DateTime When, string Text)>> GetFactionLockLogsAsync(Guid userId, int limit, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetFactionLockLogsAsync(userId, limit, cancel));
    }

    public Task<List<(Guid User, string Username)>> FindFactionLockAccountsAsync(string text, int limit, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.FindFactionLockAccountsAsync(text, limit, cancel));
    }
}
