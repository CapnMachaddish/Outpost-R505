using Content.Shared._WG.JoinQueue;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Client._WG.JoinQueue;

/// <summary>
/// Tells the server that the player in the lobby is at their computer, so time in the character editor or the
/// guidebook doesn't count as idle.
/// </summary>
public sealed partial class LobbyActivitySystem : EntitySystem
{
    /// <summary>Least time between two reports.</summary>
    private static readonly TimeSpan ReportInterval = TimeSpan.FromSeconds(10);

    [Dependency] private IInputManager _input = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IClyde _clyde = default!;

    private ScreenCoordinates _mouse;
    private bool _active;
    private TimeSpan _nextReport;

    public override void Initialize()
    {
        base.Initialize();
        _input.FirstChanceOnKeyEvent += OnKey;
        SubscribeNetworkEvent<LobbyIdleWarningEvent>(OnWarning);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _input.FirstChanceOnKeyEvent -= OnKey;
    }

    /// <summary>Notes that the player did something.</summary>
    public void NoteInput()
    {
        _active = true;
    }

    private void OnKey(KeyEventArgs args, KeyEventType type)
    {
        NoteInput();
    }

    private void OnWarning(LobbyIdleWarningEvent ev)
    {
        _nextReport = TimeSpan.Zero;
        _clyde.RequestWindowAttention();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var mouse = _input.MouseScreenPosition;
        if (mouse != _mouse)
        {
            _mouse = mouse;
            NoteInput();
        }

        // Only a player in the lobby has no entity.
        if (_player.LocalEntity != null)
        {
            _active = false;
            return;
        }

        if (!_active || _timing.RealTime < _nextReport)
            return;

        _active = false;
        _nextReport = _timing.RealTime + ReportInterval;
        RaiseNetworkEvent(new LobbyActivityEvent());
    }
}
