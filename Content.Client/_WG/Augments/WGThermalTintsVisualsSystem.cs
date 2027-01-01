using Content.Client._WG.Augments.UI;
using Content.Shared._White.Overlays;
using Content.Shared._WG.Augments;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Client._WG.Augments;

/// <summary>
/// Gives the local player's thermal vision its pulse length and wash, opens the wheel of night-vision phosphors, and plays
/// the swap glitch.
/// </summary>
public sealed partial class WGThermalTintsVisualsSystem : EntitySystem
{
    [Dependency] private IClyde _display = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;

    private WGThermalGlitchOverlay _glitch = default!;
    private WGPhosphorWheel? _wheel;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGThermalTintsComponent, WGThermalTintSwappedEvent>(OnSwapped);
        SubscribeLocalEvent<WGThermalTintsComponent, WGOpenPhosphorWheelEvent>(OnOpenWheel);
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(_ => _wheel?.Close());

        _glitch = new WGThermalGlitchOverlay();
        _overlays.AddOverlay(_glitch);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_glitch);
        _wheel?.Close();
    }

    /// <summary>
    /// Copies the eyes' mirror of the thermal vision back onto it. The thermal vision arrives in its own state, in no set
    /// order with the eyes', so this checks every frame instead of on state.
    /// </summary>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        if (!TryComp<WGThermalTintsComponent>(_player.LocalEntity, out var eyes)
            || !TryComp<ThermalVisionComponent>(_player.LocalEntity, out var thermal))
            return;

        thermal.Tint = eyes.ThermalTint;
        if (thermal.PulseTime == eyes.ThermalPulseTime)
            return;

        // Starts idle: a pulse runs only while the accumulator is short of the pulse length.
        thermal.PulseTime = eyes.ThermalPulseTime;
        thermal.PulseAccumulator = eyes.ThermalPulseTime;
    }

    /// <summary>Opens the wheel under the mouse. The action stays unhandled, so only a pick starts its delay.</summary>
    private void OnOpenWheel(Entity<WGThermalTintsComponent> ent, ref WGOpenPhosphorWheelEvent args)
    {
        if (ent.Owner != _player.LocalEntity || !_timing.IsFirstTimePredicted)
            return;

        _wheel?.Close();

        var action = GetNetEntity(args.Action.Owner);
        var wheel = new WGPhosphorWheel(ent.Comp);
        wheel.OnPicked += index => RaisePredictiveEvent(new WGPhosphorPickEvent { Action = action, Index = index });
        wheel.OnClose += () =>
        {
            if (_wheel == wheel)
                _wheel = null;
        };
        _wheel = wheel;
        wheel.OpenCenteredAt(_input.MouseScreenPosition.Position / _display.ScreenSize);
    }

    private void OnSwapped(Entity<WGThermalTintsComponent> ent, ref WGThermalTintSwappedEvent args)
    {
        if (ent.Owner == _player.LocalEntity)
            _glitch.Start(args.Color);
    }
}
