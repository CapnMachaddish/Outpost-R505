using Content.Server.Administration.Managers;
using Content.Server.Chat.Managers;
using Content.Server.GameTicking;
using Content.Shared._WG.JoinQueue;
using Content.Shared.GameTicking;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.JoinQueue;

/// <summary>
/// While players wait in the join queue, disconnects those who sit inactive in the lobby, as many as it takes to
/// let everyone waiting in. Admins stay.
/// </summary>
public sealed partial class LobbyIdleSystem : EntitySystem
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(1);

    /// <summary>Longest time between the warning and the disconnect.</summary>
    private static readonly TimeSpan MaxNotice = TimeSpan.FromMinutes(1);

    [Dependency] private JoinQueueManager _queue = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private GameTicker _ticker = default!;

    private readonly LobbyIdleList _idle = new();
    private TimeSpan _nextCheck;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<LobbyActivityEvent>(OnActivity);
        _players.PlayerStatusChanged += OnStatusChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _players.PlayerStatusChanged -= OnStatusChanged;
    }

    /// <summary>How long the player has been inactive in the lobby; null if they aren't there or are an admin.</summary>
    public TimeSpan? IdleFor(ICommonSession session)
    {
        return _idle.IdleFor(session.UserId, _timing.RealTime);
    }

    private void OnActivity(LobbyActivityEvent ev, EntitySessionEventArgs args)
    {
        _idle.Active(args.SenderSession.UserId, _timing.RealTime);
    }

    private void OnStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus == SessionStatus.Disconnected)
            _idle.Leave(args.Session.UserId);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.RealTime;
        if (now < _nextCheck)
            return;

        _nextCheck = now + CheckInterval;
        foreach (var session in _players.Sessions)
        {
            if (InLobby(session))
                _idle.Enter(session.UserId, now);
            else
                _idle.Leave(session.UserId);
        }

        var limit = TimeSpan.FromMinutes(Math.Max(0f, _cfg.GetCVar(JoinQueueCVars.LobbyIdleMinutes)));
        var notice = limit / 10 < MaxNotice ? limit / 10 : MaxNotice;
        var (warn, remove) = _idle.Review(now, limit, notice, limit > TimeSpan.Zero ? _queue.SlotsNeeded : 0);

        foreach (var user in warn)
        {
            if (!_players.TryGetSessionById(user, out var session))
                continue;

            _chat.DispatchServerMessage(session, Loc.GetString("join-queue-idle-warning",
                ("seconds", (int) Math.Ceiling(notice.TotalSeconds))));
            RaiseNetworkEvent(new LobbyIdleWarningEvent(), session.Channel);
        }

        foreach (var user in remove)
        {
            if (!_players.TryGetSessionById(user, out var session))
                continue;

            var minutes = (int) (_idle.IdleFor(user, now)?.TotalMinutes ?? 0);
            Log.Info($"Disconnecting {session.Name}, idle in the lobby for {minutes} minutes, for the join queue");
            _chat.SendAdminAnnouncement(Loc.GetString("join-queue-admin-idle", ("name", session.Name), ("minutes", minutes)));
            _idle.Leave(user);
            _queue.GiveUpSlot(user);
            session.Channel.Disconnect(Loc.GetString("join-queue-idle-disconnected", ("minutes", minutes)));
        }
    }

    private bool InLobby(ICommonSession session)
    {
        // One an admin put in a body has no lobby screen, and reports no input.
        return session.Status == SessionStatus.InGame
            && session.AttachedEntity == null
            && _ticker.PlayerGameStatuses.TryGetValue(session.UserId, out var status)
            && status != PlayerGameStatus.JoinedGame
            && !_admins.IsAdmin(session, includeDeAdmin: true);
    }
}
