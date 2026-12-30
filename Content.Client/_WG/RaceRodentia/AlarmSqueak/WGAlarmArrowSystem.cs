using Content.Shared._WG.RaceRodentia.AlarmSqueak;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Client._WG.RaceRodentia.AlarmSqueak;

/// <summary>Keeps the arrows to where alarm squeaks came from, each for as long as the server said.</summary>
public sealed partial class WGAlarmArrowSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>The spots pointed at, and until when.</summary>
    public readonly List<(EntityCoordinates Spot, TimeSpan Until)> Arrows = new();

    private WGAlarmArrowOverlay _overlay = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        _overlay = new WGAlarmArrowOverlay(EntityManager, _player, _transform, this);
        SubscribeNetworkEvent<WGAlarmArrowEvent>(OnArrow);
    }

    /// <inheritdoc/>
    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_overlay);
    }

    private void OnArrow(WGAlarmArrowEvent args)
    {
        Arrows.Add((GetCoordinates(args.Spot), _timing.CurTime + args.Time));
        if (!_overlays.HasOverlay<WGAlarmArrowOverlay>())
            _overlays.AddOverlay(_overlay);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (Arrows.Count == 0)
            return;

        var now = _timing.CurTime;
        Arrows.RemoveAll(arrow => arrow.Until <= now);
        if (Arrows.Count == 0)
            _overlays.RemoveOverlay(_overlay);
    }
}
