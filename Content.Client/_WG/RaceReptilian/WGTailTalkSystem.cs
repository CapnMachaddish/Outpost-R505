using Content.Shared._WG.RaceReptilian;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Client._WG.RaceReptilian;

/// <summary>Opens the wheel of tail thumps and sends the one picked. The server decides whether it happens.</summary>
public sealed partial class WGTailTalkSystem : EntitySystem
{
    [Dependency] private IClyde _display = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IPlayerManager _player = default!;

    private WGTailTalkWheel? _wheel;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGTailTalkComponent, WGTailTalkActionEvent>(OnOpenWheel);
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(_ => _wheel?.Close());
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _wheel?.Close();
    }

    private void OnOpenWheel(Entity<WGTailTalkComponent> ent, ref WGTailTalkActionEvent args)
    {
        if (ent.Owner != _player.LocalEntity || !_timing.IsFirstTimePredicted)
            return;

        _wheel?.Close();

        var wheel = new WGTailTalkWheel();
        wheel.OnPicked += pattern => RaiseNetworkEvent(new WGTailThumpMessage { Pattern = (WGTailThump) pattern });
        wheel.OnClose += () =>
        {
            if (_wheel == wheel)
                _wheel = null;
        };
        _wheel = wheel;
        wheel.OpenCenteredAt(_input.MouseScreenPosition.Position / _display.ScreenSize);
    }
}
