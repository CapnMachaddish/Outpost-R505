using Content.Shared._WG.RaceOni.Challenge;
using Robust.Client.Player;
using Robust.Shared.Timing;

namespace Content.Client._WG.RaceOni;

/// <summary>Opens the arm wrestling window for as long as the player is at it. Closing it lets go.</summary>
public sealed partial class WGArmWrestleUiSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;

    private WGArmWrestleWindow? _window;

    /// <summary>The game whose window the player closed, so it doesn't open again.</summary>
    private TimeSpan? _left;

    /// <inheritdoc/>
    public override void Shutdown()
    {
        base.Shutdown();
        Drop();
    }

    /// <inheritdoc/>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_player.LocalEntity is not { } uid || !TryComp<WGArmWrestlingComponent>(uid, out var own))
        {
            Drop();
            _left = null;
            return;
        }

        if (_left == own.Start)
            return;

        if (_window == null)
        {
            _window = new WGArmWrestleWindow(_timing);
            _window.Pushed += pushing => RaisePredictiveEvent(new WGArmWrestlePushEvent(pushing));
            _window.OnClose += OnClosed;
            _window.OpenCentered();
        }

        _window.Show(own, CompOrNull<WGArmWrestlingComponent>(own.Opponent));
    }

    private void OnClosed()
    {
        if (_window == null)
            return;

        _window = null;
        if (_player.LocalEntity is not { } uid || !TryComp<WGArmWrestlingComponent>(uid, out var own))
            return;

        _left = own.Start;
        RaisePredictiveEvent(new WGArmWrestleYieldEvent());
    }

    /// <summary>Takes the window away without letting go.</summary>
    private void Drop()
    {
        var window = _window;
        _window = null;
        window?.Close();
    }
}
