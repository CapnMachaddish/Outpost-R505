using System.Threading;
using System.Threading.Tasks;
using Content.Server.Administration.Logs;
using Content.Server.Database;
using Content.Shared.Database;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._WG.ChatFormatting;

/// <summary>Players staff stopped from colouring their chat. Their tags are dropped and their words go out plain.</summary>
public sealed partial class WGChatStyleBlockSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private UserDbDataManager _userDb = default!;

    /// <summary>The blocked players who are connected.</summary>
    private readonly HashSet<NetUserId> _blocked = new();

    /// <summary>Each player's last load or change, so the next waits for it and none overtakes another.</summary>
    private readonly Dictionary<NetUserId, Task> _queues = new();

    public override void Initialize()
    {
        base.Initialize();
        _userDb.AddOnLoadPlayer(LoadPlayer);
        // The queue stays until its last load or change finishes, so one still running is never overtaken.
        _userDb.AddOnPlayerDisconnect(player => _blocked.Remove(player.UserId));
    }

    /// <summary>Whether a connected player's chat styling is blocked.</summary>
    public bool IsBlocked(NetUserId user)
    {
        return _blocked.Contains(user);
    }

    /// <summary>Blocks a player's chat styling, or lifts the block, until changed again. False when the database doesn't know them.</summary>
    public Task<bool> SetBlocked(NetUserId user, bool blocked, string actor)
    {
        return InTurn(user, async () =>
        {
            if (!await _db.SetChatStyleBlockedAsync(user.UserId, blocked))
                return false;

            // Kept for a player who isn't connected too: they load it again when they join.
            Remember(user, blocked);
            _adminLog.Add(LogType.Chat, LogImpact.Medium,
                $"{actor} {(blocked ? "blocked" : "unblocked")} chat styling for {user.UserId}");
            return true;
        });
    }

    private Task LoadPlayer(ICommonSession player, CancellationToken cancel)
    {
        return InTurn(player.UserId, async () =>
        {
            var blocked = await _db.GetChatStyleBlockedAsync(player.UserId.UserId, cancel);
            cancel.ThrowIfCancellationRequested();
            Remember(player.UserId, blocked);
            return blocked;
        });
    }

    private void Remember(NetUserId user, bool blocked)
    {
        if (blocked)
            _blocked.Add(user);
        else
            _blocked.Remove(user);
    }

    /// <summary>Runs <paramref name="work"/> once the player's last load or change has finished, whether or not it failed.</summary>
    private Task<T> InTurn<T>(NetUserId user, Func<Task<T>> work)
    {
        var before = _queues.GetValueOrDefault(user) ?? Task.CompletedTask;
        var task = After(before, work);
        _queues[user] = task;
        _ = Forget(user, task);
        return task;

        static async Task<T> After(Task before, Func<Task<T>> work)
        {
            try
            {
                await before;
            }
            catch
            {
                // The one before failed on its own; this one still runs.
            }

            return await work();
        }
    }

    /// <summary>Drops a player's queue once <paramref name="task"/> is done, unless something was queued behind it.</summary>
    private async Task Forget(NetUserId user, Task task)
    {
        try
        {
            await task;
        }
        catch
        {
            // Whoever started it sees the failure; the queue only needs to know it ended.
        }

        if (_queues.TryGetValue(user, out var last) && last == task)
            _queues.Remove(user);
    }
}
