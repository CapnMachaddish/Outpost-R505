using Content.Server._WG.JoinQueue;
using Robust.Shared.Network;

namespace Content.Server.GameTicking;

public sealed partial class GameTicker
{
    [Dependency] private JoinQueueManager _joinQueue = default!;

    /// <summary>
    /// Forgets that a player was in the lobby, so the round start and the join commands pass over them while they wait
    /// in the queue. They are entered again when let in.
    /// </summary>
    public void WgForgetLobbyPlayer(NetUserId user)
    {
        _playerGameStatuses.Remove(user);
    }
}
