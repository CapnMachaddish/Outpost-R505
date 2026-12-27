using Content.Client._WG.CombatConsole;
using Robust.Client.UserInterface;

namespace Content.Client._Mono.FireControl.UI;

public sealed partial class FireControlWindow
{
    /// <summary>The ship this console stands on, which the radar is placed by.</summary>
    private EntityUid? WgShip => _currentState?.NavState.Coordinates is { } at &&
        _entityManager.TryGetEntity(at.NetEntity, out var parent) &&
        _entityManager.TryGetComponent(parent, out TransformComponent? xform) ? xform.GridUid : null;

    /// <summary>The pilot's speed, turn and drift gauges, to read only. They sample the ship itself, so the server sends nothing for them.</summary>
    private Control WgMotionGauges()
    {
        var transforms = _entityManager.System<SharedTransformSystem>();
        var gauges = WGInstrumentTheme.Row();
        gauges.Name = "WgGunneryMotion";
        foreach (var (caption, axis) in new[]
        {
            ("wg-gauge-speed", WGMotionGauge.Speed), ("wg-gauge-yaw", WGMotionGauge.Turn),
            ("wg-gauge-forward", WGMotionGauge.Forward), ("wg-gauge-lateral", WGMotionGauge.Lateral),
        })
        {
            gauges.AddChild(new WGGlassGauge(caption, () => WGMotionGauge.Read(_entityManager, transforms, WgShip, axis), true)
                { SetHeight = 44, CompactStrip = true });
        }
        return gauges;
    }
}
