using Content.Client._WG.Reconnect;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Localization;
using Robust.Shared.Maths;

namespace Content.Client.Launcher;

public sealed partial class LauncherConnectingGui
{
    private BoxContainer _rejoinBox = default!;
    private Label _rejoinStatus = default!;
    private Button _rejoinStop = default!;
    private bool _serverAsksToWait;

    /// <summary>
    /// The screen's own pause before a relaunch stays out of the way of the plan's countdown. A wait the server asked
    /// for doesn't.
    /// </summary>
    private bool HidesOwnWait => _state.Rejoin.Active && !_serverAsksToWait;

    /// <summary>Whether the button leads to the launcher. While the plan still looks for the server it is a try.</summary>
    private bool OffersRelaunch => !_state.Rejoin.Active || _state.Rejoin.Relaunching;

    private void InitReconnect()
    {
        _rejoinStatus = new Label { Align = Label.AlignMode.Center, FontColorOverride = _joinStyle.Active };
        _rejoinStop = new Button
        {
            // The join console writes its buttons in capitals.
            Text = Loc.GetString("reconnect-stop").ToUpperInvariant(),
            HorizontalAlignment = HAlignment.Center,
        };
        _rejoinStop.OnPressed += _ => _state.StopRejoinAndTry();

        _rejoinBox = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 4,
            Margin = new Thickness(0, 0, 0, 8),
            Visible = false,
        };
        _rejoinBox.AddChild(_rejoinStatus);
        _rejoinBox.AddChild(_rejoinStop);

        // Under the pages, so it stays in place while a try moves the screen from one to another.
        ConnectingAddress.Parent!.AddChild(_rejoinBox);
        _rejoinBox.SetPositionInParent(ConnectingAddress.GetPositionInParent());
    }

    private void UpdateReconnect()
    {
        _state.UpdateRejoin();

        var plan = _state.Rejoin;
        _rejoinBox.Visible = _state.CanReconnectJoin && (plan.Active || plan.GaveUp);
        if (!_rejoinBox.Visible)
            return;

        _rejoinStop.Visible = plan.Active;
        _rejoinStatus.Text = RejoinStatus(plan);
    }

    private string RejoinStatus(RejoinPlan plan)
    {
        if (plan.GaveUp)
            return Loc.GetString("reconnect-gave-up", ("tries", plan.Tries));

        if (plan.Remaining(_state.JoinNow) is not { } remaining)
            return Loc.GetString("reconnect-trying", ("try", plan.Tries), ("total", plan.MaxTries));

        var seconds = (int) Math.Ceiling(remaining.TotalSeconds);
        if (plan.Relaunching)
            return Loc.GetString("reconnect-relaunching", ("seconds", seconds));

        return Loc.GetString($"reconnect-waiting-{plan.Cause}",
            ("seconds", seconds),
            ("try", plan.Tries + 1),
            ("total", plan.MaxTries));
    }
}
