using System.Linq;
using Content.Server._WG.Defcon;
using Content.Server._WG.JoinQueue;
using Content.Server.GameTicking;
using Content.Server.Symphony;
using Content.Shared._WG.Defcon;
using Content.Shared._WG.TitleScreen;
using Content.Shared.GameTicking;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.TitleScreen;

/// <summary>
/// Tells clients what their window title and lobby show: the shift, player count and DEFCON, sent again whenever
/// they change, and the test merges this build carries, sent once on joining.
/// </summary>
public sealed partial class WGTitleScreenSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private JoinQueueManager _joinQueue = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private WGDefconSystem _defcon = default!;

    /// <summary>How often the status is checked for a change.</summary>
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(5);

    private TimeSpan _nextCheck;
    private (int Round, int Players, int? Defcon)? _sent;

    public override void Initialize()
    {
        base.Initialize();
        _players.PlayerStatusChanged += OnPlayerStatusChanged;
        // A new shift or DEFCON level goes out on the next tick, not at the next check.
        SubscribeLocalEvent<GameRunLevelChangedEvent>(_ => _nextCheck = TimeSpan.Zero);
        SubscribeLocalEvent<WGDefconChangedEvent>(_ => _nextCheck = TimeSpan.Zero);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _players.PlayerStatusChanged -= OnPlayerStatusChanged;
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        // The count changes either way, so everyone hears it on the next tick.
        _nextCheck = TimeSpan.Zero;
        if (args.NewStatus != SessionStatus.InGame)
            return;

        RaiseNetworkEvent(StatusEvent(Current()), args.Session);
        RaiseNetworkEvent(new WGTestMergesEvent(TestMerges()), args.Session);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.RealTime;
        if (now < _nextCheck)
            return;

        _nextCheck = now + CheckInterval;
        var status = Current();
        if (_sent == status)
            return;

        _sent = status;
        RaiseNetworkEvent(StatusEvent(status), Filter.Empty().AddPlayers(_players.NetworkedSessions));
    }

    /// <summary>The status as clients should see it now.</summary>
    public (int Round, int Players, int? Defcon) Current()
    {
        int? defcon = _cfg.GetCVar(DefconCVars.Enabled) && _ticker.RunLevel == GameRunLevel.InRound
            ? _defcon.Level
            : null;
        return (_ticker.RoundId, Math.Max(0, _players.PlayerCount - _joinQueue.WaitingCount), defcon);
    }

    private static WGServerStatusEvent StatusEvent((int Round, int Players, int? Defcon) status)
    {
        return new WGServerStatusEvent(status.Round, status.Players, status.Defcon);
    }

    /// <summary>Longest description sent to a client; the stamp writers cut to this already.</summary>
    public const int BodyLimit = 20000;

    /// <summary>The build's merged pull requests, from the Symphony stamp.</summary>
    public static List<WGTestMergeEntry> TestMerges()
    {
        return SymphonyTestMerges.MergedPullRequests
            .Select(pr => new WGTestMergeEntry(pr.Number, pr.Title, pr.Author, pr.Url, Cut(pr.Body ?? ""),
                // A stamp from a writer that doesn't mark cuts still shows one by a body at the limit.
                pr.Truncated || (pr.Body?.Length ?? 0) >= BodyLimit))
            .ToList();
    }

    private static string Cut(string body)
    {
        if (body.Length <= BodyLimit)
            return body;
        // Never between the two halves of an emoji.
        return body[..(char.IsHighSurrogate(body[BodyLimit - 1]) ? BodyLimit - 1 : BodyLimit)];
    }
}
