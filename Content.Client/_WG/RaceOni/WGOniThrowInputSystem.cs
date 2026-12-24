using Content.Client.ContextMenu.UI;
using Content.Shared._WG.RaceOni.ThrowMe;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Shared.Input;
using Robust.Shared.Input.Binding;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Client._WG.RaceOni;

/// <summary>
/// The right mouse button while the player holds a friend over their head: held it aims, let go it throws. The right-click
/// menu stays shut for as long.
/// </summary>
public sealed partial class WGOniThrowInputSystem : EntitySystem
{
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>How often the server is told where the player points.</summary>
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(0.1);

    private bool _aiming;
    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        CommandBinds.Builder
            .BindBefore(EngineKeyFunctions.UseSecondary,
                new PointerInputCmdHandler(OnSecondary, ignoreUp: false, outsidePrediction: true),
                typeof(EntityMenuUIController))
            .Register<WGOniThrowInputSystem>();
    }

    /// <inheritdoc/>
    public override void Shutdown()
    {
        base.Shutdown();
        CommandBinds.Unregister<WGOniThrowInputSystem>();
    }

    private bool OnSecondary(in PointerInputCmdHandler.PointerInputCmdArgs args)
    {
        if (!HasComp<WGOniLiftingComponent>(_player.LocalEntity))
        {
            _aiming = false;
            return false;
        }

        if (args.State == BoundKeyState.Down)
        {
            _aiming = true;
            _next = _timing.RealTime + Interval;
            if (args.Coordinates.IsValid(EntityManager))
                RaiseNetworkEvent(new WGOniThrowAimEvent(GetNetCoordinates(args.Coordinates)));

            return true;
        }

        if (!_aiming)
            return false;

        _aiming = false;
        if (args.Coordinates.IsValid(EntityManager))
            RaiseNetworkEvent(new WGOniThrowReleaseEvent(GetNetCoordinates(args.Coordinates)));

        return true;
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_aiming || _timing.RealTime < _next)
            return;

        _next = _timing.RealTime + Interval;
        if (!HasComp<WGOniLiftingComponent>(_player.LocalEntity))
        {
            _aiming = false;
            return;
        }

        var mouse = _input.MouseScreenPosition;
        if (!mouse.IsValid)
            return;

        var at = _eye.PixelToMap(mouse);
        if (at.MapId != MapId.Nullspace)
            RaiseNetworkEvent(new WGOniThrowAimEvent(GetNetCoordinates(_transform.ToCoordinates(at))));
    }
}
