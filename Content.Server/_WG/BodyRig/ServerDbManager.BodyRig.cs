using System.Threading;
using System.Threading.Tasks;
using Content.Server._WG.BodyRig;
using Content.Shared._WG.BodyRig;

namespace Content.Server.Database;

public partial interface IServerDbManager
{
    /// <summary>A player's library of custom bodies, oldest first.</summary>
    Task<List<WolfgateBodyRigEntry>> GetBodyRigsAsync(Guid userId, CancellationToken cancel = default);

    /// <summary>
    /// Adds a body to a player's library, or changes their entry with this id. A new body is stored under its
    /// hash; a null one keeps the entry's own.
    /// </summary>
    /// <param name="limit">Most entries the library may hold; adding past it fails.</param>
    /// <param name="dailyLimit">Most new entries the player may store bodies for in a day, 0 for no limit.</param>
    /// <param name="slot">The character slot a new entry is offered to, or null for every character.</param>
    /// <param name="part">Whether it is a part, not a whole body.</param>
    /// <param name="worn">Bodies worn in the round, kept when earlier versions of the player's are dropped.</param>
    /// <param name="unshare">Whether the entry is no longer shared, as the body is one that can't be.</param>
    Task<BodyRigSaveResult> SaveBodyRigAsync(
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
        CancellationToken cancel = default);

    /// <summary>
    /// Offers an entry to one character slot, or to every character with null. A slot no character holds shares
    /// it instead.
    /// </summary>
    Task<bool> SetBodyRigSlotAsync(Guid userId, int id, int? slot, CancellationToken cancel = default);

    /// <summary>Removes an entry from a player's library. The body stays, as saved characters may wear it.</summary>
    Task<bool> DeleteBodyRigAsync(Guid userId, int id, CancellationToken cancel = default);

    /// <summary>
    /// Shares an entry with every player on the server, or stops sharing it. Returns its body's hash, or the Fluent id
    /// of why it isn't shared.
    /// </summary>
    /// <param name="expected">The body it was checked with, if any: nothing changes when the entry has another by now.</param>
    Task<(string? Hash, string? Error)> SetBodyRigPublishedAsync(Guid userId, int id, bool published, string? expected = null, int mostBytes = int.MaxValue, CancellationToken cancel = default);

    /// <summary>What players share, newest first: bodies or parts whose name or author has a text in it.</summary>
    Task<List<BodyRigShared>> GetSharedBodyRigsAsync(bool part, string search, int skip, int take, CancellationToken cancel = default);

    /// <summary>The encoded body stored under a hash, or null when there is none or it is blocked.</summary>
    Task<byte[]?> GetBodyRigDataAsync(string hash, CancellationToken cancel = default);

    /// <summary>
    /// Blocks or unblocks a body; one blocked is no longer shared. Returns who first saved it and whose libraries hold
    /// it, or null when none has this hash.
    /// </summary>
    Task<(Guid Uploader, List<Guid> Owners)?> SetBodyRigBlockedAsync(string hash, bool blocked, CancellationToken cancel = default);

    /// <summary>Stored bodies or parts of all players, newest first, whose name, owner or hash has a text in it.</summary>
    Task<List<BodyRigAdminRow>> GetBodyRigAdminRowsAsync(
        BodyRigAdminFilter filter,
        bool part,
        string search,
        int skip,
        int take,
        CancellationToken cancel = default);

    /// <summary>The encoded body stored under a hash, blocked or not, or null when there is none.</summary>
    Task<byte[]?> GetAnyBodyRigDataAsync(string hash, CancellationToken cancel = default);

    /// <summary>
    /// Takes a body out of the shared library or lets it be shared again. Returns whose libraries have it, or null
    /// when none has this hash.
    /// </summary>
    Task<List<Guid>?> SetBodyRigUnlistedAsync(string hash, bool unlisted, CancellationToken cancel = default);

    /// <summary>
    /// Stops a player from sharing bodies and parts, and shares none of theirs any more; or lets them again. False
    /// when there is no such player or they weren't stopped.
    /// </summary>
    Task<bool> SetBodyRigSharingBanAsync(Guid userId, bool banned, string actor, CancellationToken cancel = default);

    /// <summary>
    /// Notes bodies nothing uses (no library holds one and no saved character wears it) and deletes those noted at
    /// least <paramref name="keep"/> ago. Blocked bodies are left alone. Bodies in a round aren't looked at, so this
    /// is for when there are none.
    /// </summary>
    Task<(int Found, int Deleted)> PurgeUnusedBodyRigsAsync(TimeSpan keep, CancellationToken cancel = default);
}

public sealed partial class ServerDbManager
{
    public Task<List<WolfgateBodyRigEntry>> GetBodyRigsAsync(Guid userId, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetBodyRigsAsync(userId, cancel));
    }

    public Task<BodyRigSaveResult> SaveBodyRigAsync(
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
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SaveBodyRigAsync(userId, id, name, hash, data, limit, dailyLimit, slot, part, worn, unshare, cancel));
    }

    public Task<bool> SetBodyRigSlotAsync(Guid userId, int id, int? slot, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SetBodyRigSlotAsync(userId, id, slot, cancel));
    }

    public Task<bool> DeleteBodyRigAsync(Guid userId, int id, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.DeleteBodyRigAsync(userId, id, cancel));
    }

    public Task<(string? Hash, string? Error)> SetBodyRigPublishedAsync(Guid userId, int id, bool published, string? expected = null, int mostBytes = int.MaxValue, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SetBodyRigPublishedAsync(userId, id, published, expected, mostBytes, cancel));
    }

    public Task<List<BodyRigShared>> GetSharedBodyRigsAsync(bool part, string search, int skip, int take, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetSharedBodyRigsAsync(part, search, skip, take, cancel));
    }

    public Task<byte[]?> GetBodyRigDataAsync(string hash, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetBodyRigDataAsync(hash, cancel));
    }

    public Task<(Guid Uploader, List<Guid> Owners)?> SetBodyRigBlockedAsync(string hash, bool blocked, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SetBodyRigBlockedAsync(hash, blocked, cancel));
    }

    public Task<List<BodyRigAdminRow>> GetBodyRigAdminRowsAsync(
        BodyRigAdminFilter filter,
        bool part,
        string search,
        int skip,
        int take,
        CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetBodyRigAdminRowsAsync(filter, part, search, skip, take, cancel));
    }

    public Task<byte[]?> GetAnyBodyRigDataAsync(string hash, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetAnyBodyRigDataAsync(hash, cancel));
    }

    public Task<List<Guid>?> SetBodyRigUnlistedAsync(string hash, bool unlisted, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SetBodyRigUnlistedAsync(hash, unlisted, cancel));
    }

    public Task<bool> SetBodyRigSharingBanAsync(Guid userId, bool banned, string actor, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SetBodyRigSharingBanAsync(userId, banned, actor, cancel));
    }

    public Task<(int Found, int Deleted)> PurgeUnusedBodyRigsAsync(TimeSpan keep, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.PurgeUnusedBodyRigsAsync(keep, cancel));
    }
}
