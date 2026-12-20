using System.Threading.Tasks;
using Content.Shared._WG.AHelpTickets;
using Robust.Shared.Network;

namespace Content.Server.Discord.DiscordLink;

/// <summary>One forum thread per ahelp ticket: created once, archived when the ticket closes.</summary>
public sealed partial class DiscordChatLink
{
    private readonly object _wgThreadLock = new();

    /// <summary>Threads being created, so messages sent meanwhile wait for them.</summary>
    private readonly Dictionary<NetUserId, Task<ulong?>> _wgPendingThreads = new();

    /// <summary>Creations whose ticket closed before the thread existed: archive the thread once it does.</summary>
    private readonly Dictionary<Task<ulong?>, (int Number, AHelpTicketState State)> _wgClosedBeforeCreated = new();

    /// <summary>How many tickets each player has had closed, and the latest, so a line held up can tell it missed one.</summary>
    private readonly Dictionary<NetUserId, (int Count, int Number, AHelpTicketState State)> _wgCloses = new();

    /// <summary>Whether ahelp lines go to Discord threads at all: an ahelp channel is set.</summary>
    public bool WGThreadsConfigured => _ahelpChannelId != null;

    /// <summary>A mark to hand to <see cref="WGClosedSince"/> later.</summary>
    public int WGCloseCount(NetUserId userId)
    {
        lock (_wgThreadLock)
        {
            return _wgCloses.TryGetValue(userId, out var closes) ? closes.Count : 0;
        }
    }

    /// <summary>
    /// Whether a ticket of the player's closed since the mark was taken. If so, <paramref name="archiveAfter"/> is the
    /// closed ticket when the player has no thread now: a line sent then opens one that should be archived at once.
    /// When they do have one, it belongs to a newer ticket and the late line should stay out of it.
    /// </summary>
    public bool WGClosedSince(NetUserId userId, int mark, out (int Number, AHelpTicketState State)? archiveAfter)
    {
        archiveAfter = null;
        lock (_wgThreadLock)
        {
            if (!_wgCloses.TryGetValue(userId, out var closes) || closes.Count == mark)
                return false;

            if (!_ahelpThreads.ContainsKey(userId) && !_wgPendingThreads.ContainsKey(userId))
                archiveAfter = (closes.Number, closes.State);
            return true;
        }
    }

    /// <summary>
    /// The player's thread: its id, or the creation to wait for. Starts the creation when there is neither, and then
    /// says so with <c>Creating</c>. Messages are sent from the thread pool, so this is locked.
    /// </summary>
    private (ulong ThreadId, Task<ulong?>? Pending, bool Creating) WGThreadFor(NetUserId userId, Func<Task<ulong?>> create)
    {
        lock (_wgThreadLock)
        {
            if (_ahelpThreads.TryGetValue(userId, out var threadId))
                return (threadId, null, false);

            if (_wgPendingThreads.TryGetValue(userId, out var pending))
                return (0, pending, false);

            pending = create();
            _wgPendingThreads[userId] = pending;
            return (0, pending, true);
        }
    }

    /// <summary>Registers a finished creation for the player, or archives it if its ticket already closed.</summary>
    private void WGThreadCreated(NetUserId userId, Task<ulong?> pending, ulong? threadId)
    {
        (int Number, AHelpTicketState State) closed;
        lock (_wgThreadLock)
        {
            if (!_wgClosedBeforeCreated.Remove(pending, out closed))
            {
                // A newer creation for the same player keeps its place; only this one's entry is replaced.
                if (_wgPendingThreads.TryGetValue(userId, out var current) && current == pending)
                {
                    _wgPendingThreads.Remove(userId);
                    if (threadId is { } id)
                        _ahelpThreads[userId] = id;
                }

                return;
            }
        }

        if (threadId is { } made)
            WGArchive(made, closed.Number, closed.State);
    }

    /// <summary>Renames the player's thread to the closed ticket and archives it; their next ticket gets a new one.</summary>
    public void WGCloseAhelpThread(NetUserId userId, int number, AHelpTicketState state)
    {
        WGCloseThread(userId, number, state, ticketClosed: true);
    }

    /// <summary>
    /// Archives the thread a late line just opened for a ticket that had already closed. No ticket closes here, so
    /// it isn't counted: another line still waiting on its lookup mustn't take it for its own ticket closing.
    /// </summary>
    public void WGArchiveLateThread(NetUserId userId, int number, AHelpTicketState state)
    {
        WGCloseThread(userId, number, state, ticketClosed: false);
    }

    private void WGCloseThread(NetUserId userId, int number, AHelpTicketState state, bool ticketClosed)
    {
        ulong threadId;
        lock (_wgThreadLock)
        {
            if (ticketClosed)
            {
                var count = _wgCloses.TryGetValue(userId, out var closes) ? closes.Count : 0;
                _wgCloses[userId] = (count + 1, number, state);
            }

            if (_wgPendingThreads.Remove(userId, out var pending))
            {
                _wgClosedBeforeCreated[pending] = (number, state);
                return;
            }

            if (!_ahelpThreads.Remove(userId, out threadId))
                return;
        }

        WGArchive(threadId, number, state);
    }

    private void WGArchive(ulong threadId, int number, AHelpTicketState state)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await _discordLink.WGArchiveThreadAsync(threadId, number, state.ToString());
            }
            catch (Exception e)
            {
                _sawmill.Error($"Error while archiving ahelp thread: {e}");
            }
        });
    }
}
