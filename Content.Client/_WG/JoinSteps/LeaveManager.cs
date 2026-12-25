using Content.Shared._WG.JoinSteps;
using Robust.Client;
using Robust.Client.Console;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Client._WG.JoinSteps;

/// <summary>
/// Leaves the server by asking it to close the connection. When the client closes it, its file channel often breaks
/// first and the server records an ordinary leave as a transfer error.
/// </summary>
public sealed partial class LeaveManager
{
    // A server that doesn't answer isn't worth waiting for.
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(1);

    [Dependency] private IClientNetManager _net = default!;
    [Dependency] private IBaseClient _client = default!;
    [Dependency] private IClientConsoleHost _console = default!;

    private Action? _leave;
    private bool _quits;
    private int _attempt;

    public void Initialize()
    {
        _net.RegisterNetMessage<MsgLeaving>();
        _net.Disconnect += OnDisconnect;
    }

    /// <summary>Goes back to the connect screen or the main menu.</summary>
    public void Disconnect()
    {
        Leave(() => _console.ExecuteCommand("disconnect"), false);
    }

    /// <summary>Closes the game.</summary>
    public void Quit()
    {
        Leave(() => _console.ExecuteCommand("quit"), true);
    }

    /// <summary>Asks the server to close the connection, and does it from here if that takes too long.</summary>
    /// <param name="leave">Leaves without the server's help.</param>
    /// <param name="quits">Whether <paramref name="leave"/> is still to run once the connection is closed.</param>
    public void Leave(Action leave, bool quits)
    {
        // A second press doesn't wait.
        if (_leave != null || !_net.IsConnected || _client.RunLevel is not (ClientRunLevel.Connected or ClientRunLevel.InGame))
        {
            _leave = null;
            leave();
            return;
        }

        _leave = leave;
        _quits = quits;
        var attempt = ++_attempt;
        _net.ClientSendMessage(new MsgLeaving());

        Timer.Spawn(Patience, () =>
        {
            if (_leave == null || attempt != _attempt)
                return;

            _leave = null;
            leave();
        });
    }

    private void OnDisconnect(object? sender, NetDisconnectedArgs args)
    {
        var leave = _leave;
        _leave = null;
        if (_quits)
            leave?.Invoke();
    }
}
