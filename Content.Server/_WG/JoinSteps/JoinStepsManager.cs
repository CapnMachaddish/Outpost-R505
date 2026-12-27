using System.Net;
using System.Threading.Tasks;
using Content.Shared._WG.JoinSteps;
using Prometheus;
using Robust.Server.Player;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.JoinSteps;

/// <summary>What a joining player has reached, in order.</summary>
public enum JoinStep : byte
{
    /// <summary>The server accepted the first contact. Refusals before this are inside the engine and can't be counted.</summary>
    Contact,

    /// <summary>The account service confirmed the login.</summary>
    Login,

    /// <summary>Not banned, whitelisted and so on.</summary>
    Allowed,

    /// <summary>Names exchanged and the file channel open.</summary>
    Channel,

    /// <summary>The server's files and settings arrived. Players in the join queue wait here.</summary>
    Session,

    /// <summary>In the lobby or the round.</summary>
    Game,
}

/// <summary>
/// Counts how many joins reach each step and where the others stop, and closes the connection of players who say they
/// are leaving. Keeps numbers only.
/// </summary>
public sealed partial class JoinStepsManager
{
    /// <summary>The engine's own words for leaving on purpose, which the logs and their readers already know.</summary>
    public const string LeaveReason = "Disconnect command used.";

    private static readonly Counter ReachedCounter = Metrics.CreateCounter(
        "wg_join_reached_total",
        "Joins that reached each step",
        new CounterConfiguration { LabelNames = ["step"] });

    private static readonly Counter StoppedCounter = Metrics.CreateCounter(
        "wg_join_stopped_total",
        "Joins that ended before the game, by the last step they reached",
        new CounterConfiguration { LabelNames = ["step"] });

    private static readonly Counter TooOftenCounter = Metrics.CreateCounter(
        "wg_join_too_often_total",
        "Times an address used up its joins in a row, after which the engine refuses it");

    [Dependency] private IServerNetManager _net = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ILogManager _log = default!;

    private readonly int[] _reached = new int[Enum.GetValues<JoinStep>().Length];
    private readonly int[] _stopped = new int[Enum.GetValues<JoinStep>().Length];

    /// <summary>The last step of each open connection that isn't in the game yet.</summary>
    private readonly Dictionary<INetChannel, JoinStep> _joining = new();

    private readonly RapidJoinWatch _rapid = new();
    private ISawmill _sawmill = default!;

    /// <summary>Times an address used up its joins in a row since the server started.</summary>
    public int TooOften { get; private set; }

    public void Initialize()
    {
        _sawmill = _log.GetSawmill("join.steps");
        _net.RegisterNetMessage<MsgLeaving>(message => message.MsgChannel.Disconnect(LeaveReason));

        // The only sign of a connection before its login. It lets everyone through.
        _net.HandleApprovalCallback = OnApproval;
        _net.Connecting += OnConnecting;
        _net.Connected += OnConnected;
        _net.Disconnect += OnDisconnect;
        _players.PlayerStatusChanged += OnStatusChanged;
    }

    /// <summary>Joins that reached a step since the server started.</summary>
    public int Reached(JoinStep step) => _reached[(int) step];

    /// <summary>
    /// Joins that got to a step and no further. One that is still under way at <see cref="JoinStep.Contact"/> counts
    /// too, as the engine doesn't report a login that breaks off.
    /// </summary>
    public int Stopped(JoinStep step)
    {
        return step == JoinStep.Contact
            ? Math.Max(0, Reached(JoinStep.Contact) - Reached(JoinStep.Login))
            : _stopped[(int) step];
    }

    private Task<NetApproval> OnApproval(NetApprovalEventArgs args)
    {
        Reach(JoinStep.Contact);

        var address = args.Connection.RemoteEndPoint.Address;
        var max = _cfg.GetCVar(CVars.NetMaxRapidConnections);
        if (_rapid.Count(address,
                _timing.RealTime,
                max,
                TimeSpan.FromSeconds(_cfg.GetCVar(CVars.NetRapidConnectionWindow)),
                _cfg.GetCVar(CVars.NetRapidConnectionDecay)))
        {
            TooOften++;
            TooOftenCounter.Inc();
            _sawmill.Warning($"{address} has used up its {max} joins in a row. The engine refuses it until it pauses, and does not log that.");
        }

        return Task.FromResult(NetApproval.Allow());
    }

    // Subscribed after the connection manager, so the checks have been made.
    private Task OnConnecting(NetConnectingArgs args)
    {
        Reach(JoinStep.Login);
        if (args.IsDenied)
            Stop(JoinStep.Login);
        else
            Reach(JoinStep.Allowed);

        return Task.CompletedTask;
    }

    private void OnConnected(object? sender, NetChannelArgs args)
    {
        Reach(JoinStep.Channel);
        _joining[args.Channel] = JoinStep.Channel;
    }

    private void OnStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (!_joining.ContainsKey(args.Session.Channel))
            return;

        if (args.NewStatus == SessionStatus.Connected)
        {
            Reach(JoinStep.Session);
            _joining[args.Session.Channel] = JoinStep.Session;
        }
        else if (args.NewStatus == SessionStatus.InGame)
        {
            Reach(JoinStep.Game);
            _joining[args.Session.Channel] = JoinStep.Game;
        }
    }

    private void OnDisconnect(object? sender, NetDisconnectedArgs args)
    {
        // A connection opens when the player is let in, and only shows up here before its file channel is ready.
        var step = _joining.Remove(args.Channel, out var last) ? last : JoinStep.Allowed;
        if (step != JoinStep.Game)
            Stop(step);
    }

    private void Reach(JoinStep step)
    {
        _reached[(int) step]++;
        ReachedCounter.WithLabels(step.ToString()).Inc();
    }

    private void Stop(JoinStep step)
    {
        _stopped[(int) step]++;
        StoppedCounter.WithLabels(step.ToString()).Inc();
    }
}
