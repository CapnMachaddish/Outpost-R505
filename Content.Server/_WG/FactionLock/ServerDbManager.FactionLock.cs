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
}
