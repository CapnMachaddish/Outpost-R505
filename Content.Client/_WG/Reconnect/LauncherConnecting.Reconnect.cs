using System.Collections.Generic;
using Content.Client._WG.Reconnect;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Localization;
using Robust.Shared.Network;

namespace Content.Client.Launcher;

public sealed partial class LauncherConnecting
{
    [Dependency] private ReconnectManager _reconnect = default!;

    private readonly List<Control> _leftovers = new();
    private bool _hideAgain;

    public RejoinPlan Rejoin => _reconnect.Plan;

    /// <summary>Takes the next step of the plan once it is due.</summary>
    public void UpdateRejoin()
    {
        if (_hideAgain)
        {
            _hideAgain = false;
            HideLeftovers();
        }

        if (!CanReconnectJoin)
            return;

        switch (Rejoin.Update(JoinNow))
        {
            case RejoinStep.Connect:
                RetryConnect();
                break;
            case RejoinStep.Relaunch:
                // The plan is over by now, so a failure here ends on this screen with its reason and doesn't come back.
                if (!Redial())
                    RetryConnect();
                break;
        }
    }

    /// <summary>Takes the planned step now, if one is waiting for its time.</summary>
    public bool RejoinNow()
    {
        return CanReconnectJoin && Rejoin.Hurry(JoinNow);
    }

    /// <summary>
    /// Hides every window the end of the session left open, so that this screen can be seen and used. They come back
    /// with what was typed in them once the player is in again.
    /// </summary>
    private void HideLeftoverWindows()
    {
        HideLeftovers();

        // This screen opens in the middle of the disconnect, and what is told of it later can still open a window.
        _hideAgain = true;
    }

    private void HideLeftovers()
    {
        var hidden = false;
        foreach (var control in new List<Control>(_userInterfaceManager.WindowRoot.Children))
        {
            if (!control.Visible)
                continue;

            control.Visible = false;
            _leftovers.Add(control);
            hidden = true;
        }

        // Open menus belong to what was just hidden.
        foreach (var control in new List<Control>(_userInterfaceManager.ModalRoot.Children))
        {
            if (control is Popup popup)
                popup.Close();
        }

        // Typing would go on in a field nobody can see.
        if (hidden)
            _userInterfaceManager.ReleaseKeyboardFocus();
    }

    private void ShowLeftoverWindows()
    {
        foreach (var control in _leftovers)
        {
            control.Visible = true;
        }

        _leftovers.Clear();
    }

    /// <summary>The player takes over: no more tries by themselves.</summary>
    public void StopRejoin()
    {
        Rejoin.Stop();
    }

    /// <summary>The Stop button: also breaks off a try that is under way.</summary>
    public void StopRejoinAndTry()
    {
        StopRejoin();
        if (_clientNetManager.ClientConnectState == ClientConnectionState.NotConnecting)
            return;

        var reason = Loc.GetString("reconnect-stopped-reason");
        _baseClient.DisconnectFromServer(reason);

        // The engine reports only some broken off attempts as failed, and the others would leave this page waiting.
        if (CurrentPage != Page.Connecting)
            return;

        ConnectFailReason = Explanation(JoinFault.Cancelled, reason, null);
        CurrentPage = Page.ConnectFailed;
    }

    /// <summary>A failed attempt in plain words, with its code and the original text.</summary>
    private string ExplainFailure(NetConnectFailArgs args)
    {
        var fault = _reconnect.Explain(args, out var refusal);
        return Explanation(fault, args.Reason, refusal);
    }

    /// <summary>The end of a connection in plain words, with its code and the original text.</summary>
    private static string? ExplainEnd(string? reason)
    {
        return string.IsNullOrEmpty(reason) ? reason : Explanation(JoinFaults.OfEnd(reason), reason, null);
    }

    private static string Explanation(JoinFault fault, string reason, string? refusal)
    {
        var code = JoinFaults.Code(fault, refusal);
        if (JoinFaults.ShownAsWritten(fault))
            return Loc.GetString("reconnect-as-written", ("reason", JoinFaults.Plain(reason)), ("code", code));

        return Loc.GetString("reconnect-explained",
            ("text", Loc.GetString($"reconnect-fault-{fault}")),
            ("code", code),
            ("reason", reason));
    }
}
