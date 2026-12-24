using Content.Shared._WG.RaceOni.DrunkenSchool;
using Content.Shared._WG.RaceOni.TwoPalms;
using Robust.Client.GameObjects;
using Robust.Client.Player;
using Robust.Shared.Input;
using Robust.Shared.Timing;

namespace Content.Client._WG.RaceOni;

/// <summary>
/// Sends each press of the attack button while it stands for something else: a pull at a caught blade, or a trip from the
/// floor. Holding it down is one press.
/// </summary>
public sealed partial class WGOniClickSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InputSystem _input = default!;
    [Dependency] private IPlayerManager _player = default!;

    private bool _down;

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_timing.IsFirstTimePredicted)
            return;

        var down = _input.CmdStates.GetState(EngineKeyFunctions.Use) == BoundKeyState.Down;
        var pressed = down && !_down;
        _down = down;
        if (pressed && _player.LocalEntity is { } uid && (HasComp<WGPalmLockComponent>(uid) || HasComp<WGFellFlatComponent>(uid)))
            RaiseNetworkEvent(new WGOniClickEvent());
    }
}
