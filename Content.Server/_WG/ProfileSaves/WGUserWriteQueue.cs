using System.Linq;
using System.Threading.Tasks;
using Robust.Shared.Network;

namespace Content.Server._WG.ProfileSaves;

/// <summary>
/// Runs each player's character writes one at a time, in the order they were asked for. Writes for different players
/// still overlap freely.
/// </summary>
public sealed class WGUserWriteQueue
{
    private readonly object _lock = new();
    private readonly Dictionary<NetUserId, Task> _tails = new();

    /// <summary>Runs a write once the player's earlier writes have finished, whether or not they succeeded.</summary>
    public async Task Run(NetUserId user, Func<Task> write)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task? previous;
        lock (_lock)
        {
            _tails.TryGetValue(user, out previous);
            _tails[user] = done.Task;
        }

        try
        {
            // Tails never fault; a failed write only reaches its own caller.
            if (previous != null)
                await previous;

            await write();
        }
        finally
        {
            lock (_lock)
            {
                if (_tails.TryGetValue(user, out var tail) && tail == done.Task)
                    _tails.Remove(user);
            }

            done.SetResult();
        }
    }

    /// <summary>Reserve all participants together so overlapping transfers cannot deadlock or pass a profile save.</summary>
    public async Task RunMany(IEnumerable<NetUserId> users, Func<Task> write)
    {
        var ids = users.Distinct().ToArray();
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task[] previous;
        lock (_lock)
        {
            previous = ids.Where(_tails.ContainsKey).Select(id => _tails[id]).Distinct().ToArray();
            foreach (var id in ids)
                _tails[id] = done.Task;
        }

        try
        {
            await Task.WhenAll(previous);
            await write();
        }
        finally
        {
            lock (_lock)
            {
                foreach (var id in ids)
                {
                    if (_tails.TryGetValue(id, out var tail) && tail == done.Task)
                        _tails.Remove(id);
                }
            }

            done.SetResult();
        }
    }
}
