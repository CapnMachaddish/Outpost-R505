using System.Threading;
using System.Threading.Tasks;
using Content.Shared._WG.GhostHide;

namespace Content.Server.Database;

public partial interface IServerDbManager
{
    /// <summary>Whom a player hid, with what staff undid while they were away, oldest first.</summary>
    Task<List<WolfgateGhostHide>> GetGhostHidesAsync(Guid player, CancellationToken cancel = default);

    /// <summary>Everybody's hides with the usernames for staff, those asked to be undone first and then the newest.</summary>
    Task<List<WGGhostHideRow>> GetGhostHideRowsAsync(int limit, CancellationToken cancel = default);

    /// <summary>Saves a hide and gives its id. It throws when the player hid the other already.</summary>
    Task<int> AddGhostHideAsync(WolfgateGhostHide hide, CancellationToken cancel = default);

    /// <summary>Notes that a player asked for a hide to be undone.</summary>
    Task RequestGhostHideUndoAsync(int id, DateTime at, CancellationToken cancel = default);

    /// <summary>Ends a hide and gives it, or null when there is none. The row stays until the player was told.</summary>
    Task<WolfgateGhostHide?> UndoGhostHideAsync(int id, DateTime at, CancellationToken cancel = default);

    /// <summary>Deletes hides for good.</summary>
    Task DeleteGhostHidesAsync(IReadOnlyCollection<int> ids, CancellationToken cancel = default);
}

public sealed partial class ServerDbManager
{
    public Task<List<WolfgateGhostHide>> GetGhostHidesAsync(Guid player, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetGhostHidesAsync(player, cancel));
    }

    public Task<List<WGGhostHideRow>> GetGhostHideRowsAsync(int limit, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetGhostHideRowsAsync(limit, cancel));
    }

    public Task<int> AddGhostHideAsync(WolfgateGhostHide hide, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.AddGhostHideAsync(hide, cancel));
    }

    public Task RequestGhostHideUndoAsync(int id, DateTime at, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.RequestGhostHideUndoAsync(id, at, cancel));
    }

    public Task<WolfgateGhostHide?> UndoGhostHideAsync(int id, DateTime at, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.UndoGhostHideAsync(id, at, cancel));
    }

    public Task DeleteGhostHidesAsync(IReadOnlyCollection<int> ids, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.DeleteGhostHidesAsync(ids, cancel));
    }
}
