using Content.Shared._WG.Biotype;
using Content.Shared._WG.RaceIpc;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Client._WG.RaceIpc;

/// <summary>Opens the wheel of gauges and sends the one picked. The server takes the reading.</summary>
public sealed partial class WGMachineReadingSystem : EntitySystem
{
    [Dependency] private IClyde _display = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedWGBiotypeSystem _biotype = default!;

    private WGMachineReadingWheel? _wheel;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMachineReadingComponent, WGMachineReadingActionEvent>(OnOpenWheel);
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(_ => _wheel?.Close());
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _wheel?.Close();
    }

    private void OnOpenWheel(Entity<WGMachineReadingComponent> ent, ref WGMachineReadingActionEvent args)
    {
        if (ent.Owner != _player.LocalEntity || !_timing.IsFirstTimePredicted)
            return;

        _wheel?.Close();

        // The biotype is on the body here too. The server checks the gauge again.
        var wheel = new WGMachineReadingWheel(_biotype.GetBiotype(ent) == WGBiotype.Synthetic);
        wheel.OnPicked += gauge => RaiseNetworkEvent(new WGPickGaugeMessage { Gauge = (WGReadingGauge) gauge });
        wheel.OnClose += () =>
        {
            if (_wheel == wheel)
                _wheel = null;
        };
        _wheel = wheel;
        wheel.OpenCenteredAt(_input.MouseScreenPosition.Position / _display.ScreenSize);
    }
}
