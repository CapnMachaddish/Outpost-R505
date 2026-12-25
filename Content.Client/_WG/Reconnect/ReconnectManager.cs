using System.Collections.Generic;
using Content.Shared._WG.Reconnect;
using Robust.Client;
using Robust.Client.Console;
using Robust.Shared.Network;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Client._WG.Reconnect;

/// <summary>
/// Watches how connections fail and end, and keeps the plan for coming back. The connect screen shows the plan and
/// carries it out.
/// </summary>
public sealed partial class ReconnectManager
{
    [Dependency] private IClientNetManager _net = default!;
    [Dependency] private IBaseClient _client = default!;
    [Dependency] private IClientConsoleHost _console = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;

    private readonly List<TimeSpan> _ownTries = new();
    private bool _stayOut;

    public RejoinPlan Plan { get; } = new();

    /// <summary>
    /// What the player had typed to staff when the session ended: the form for a new ticket and the chat line. Their
    /// window is thrown away with the session and takes this back when it is opened again.
    /// </summary>
    public (string Form, string Line) AHelpDraft { get; set; } = (string.Empty, string.Empty);

    public void Initialize()
    {
        _net.Disconnect += OnDisconnect;
        _net.ConnectFailed += OnConnectFailed;
        _net.Connected += (_, _) => _stayOut = false;
        _net.ClientConnectStateChanged += OnConnectState;
        _client.RunLevelChanged += OnRunLevelChanged;

        // During a pause there is no connection whose end would tell of this.
        _console.AnyCommandExecuted += (_, name, _, _) =>
        {
            if (name == "disconnect")
                Plan.Stop();
        };
    }

    /// <summary>The next loss of connection is meant, so don't come back from it.</summary>
    public void StayOut()
    {
        _stayOut = true;
    }

    /// <summary>Explains a failed attempt. Call it while the engine reports the failure.</summary>
    public JoinFault Explain(INetStructuredReason reason, out string? refusal)
    {
        refusal = reason.Message.StringOf(ReconnectKeys.Refusal);
        return JoinFaults.OfFailure(reason.Reason,
            refusal,
            _net.ClientConnectState == ClientConnectionState.Handshake,
            RecentTries());
    }

    private void OnDisconnect(object? sender, NetDisconnectedArgs args)
    {
        var fault = JoinFaults.OfEnd(args.Reason);
        if (_stayOut)
            Plan.Stop();
        else if (fault is JoinFault.LostLine or JoinFault.LostFiles)
            Plan.Lost(RejoinCause.LostLine, _timing.RealTime, _random.NextDouble());
        else if (fault == JoinFault.Restarting && args.RedialFlag) // a kick can hold any text, but not the flag
            Plan.Lost(RejoinCause.Restart, _timing.RealTime, _random.NextDouble());
        else
            Plan.Stop();
    }

    private void OnConnectFailed(object? sender, NetConnectFailArgs args)
    {
        var fault = Explain(args, out _);

        // Only what a dead line or a server still starting looks like. Any answer from the server ends the plan. The
        // file channel opens after the login, so its loss always comes through OnDisconnect.
        var again = fault is JoinFault.NoAnswer
            or JoinFault.NoAnswerManyTries
            or JoinFault.AddressNotFound
            or JoinFault.LostLine
            or JoinFault.Restarting;

        Plan.Failed(again, args.RedialFlag && fault == JoinFault.KeyChanged, _timing.RealTime, _random.NextDouble());
    }

    private void OnRunLevelChanged(object? sender, RunLevelChangedEventArgs args)
    {
        if (args.NewLevel == ClientRunLevel.Connected)
            Plan.Joined(_timing.RealTime);
    }

    private void OnConnectState(ClientConnectionState state)
    {
        // Planned tries keep their distance and mostly meet a server that is down, so they aren't counted.
        if (state == ClientConnectionState.ResolvingHost && !Plan.Active)
            _ownTries.Add(_timing.RealTime);
    }

    private int RecentTries()
    {
        var since = _timing.RealTime - JoinFaults.TryWindow;
        _ownTries.RemoveAll(time => time < since);
        return _ownTries.Count;
    }
}
