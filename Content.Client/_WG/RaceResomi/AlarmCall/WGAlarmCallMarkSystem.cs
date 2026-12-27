using System.Numerics;
using Content.Shared._WG.RaceResomi.AlarmCall;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.RaceResomi.AlarmCall;

/// <summary>Keeps the marks of the alarm calls this player heard, and startles their own body.</summary>
public sealed partial class WGAlarmCallMarkSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly EntProtoId Startle = "WhistleExclamation";

    /// <summary>Where each call came from, a spot on the side it pointed to, and until when it shows.</summary>
    public readonly List<(EntityCoordinates Spot, EntityCoordinates Aim, TimeSpan Until)> Marks = new();

    private WGAlarmCallOverlay _overlay = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        _overlay = new WGAlarmCallOverlay(EntityManager, _player, _transform, this);
        SubscribeNetworkEvent<WGAlarmCallHeardEvent>(OnHeard);
    }

    /// <inheritdoc/>
    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_overlay);
    }

    private void OnHeard(WGAlarmCallHeardEvent args)
    {
        Marks.Add((GetCoordinates(args.Spot), GetCoordinates(args.Aim), _timing.CurTime + args.Time));
        if (!_overlays.HasOverlay<WGAlarmCallOverlay>())
            _overlays.AddOverlay(_overlay);

        if (_player.LocalEntity is { } body)
            SpawnAttachedTo(Startle, new EntityCoordinates(body, Vector2.Zero));
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (Marks.Count == 0)
            return;

        var now = _timing.CurTime;
        Marks.RemoveAll(mark => mark.Until <= now);
        if (Marks.Count == 0)
            _overlays.RemoveOverlay(_overlay);
    }
}
