using System.Numerics;
using Content.Shared._Mono.Detection;
using Content.Shared._WG.InnateOrgans;
using Content.Shared.Shuttles.Components;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;

namespace Content.Client.Shuttles.UI;

public partial class ShuttleNavControl
{
    private static readonly Color WgSonarColor = Color.FromHex("#9FE8FF");

    /// <summary>Seconds the sweep takes to go round.</summary>
    private const float WgSonarPeriod = 3f;

    /// <summary>What the sweep last passed over: where it was, its size in metres and when.</summary>
    private readonly Dictionary<EntityUid, (Vector2 At, float Size, TimeSpan Time)> _wgSonarHits = new();
    private readonly List<EntityUid> _wgSonarGone = new();
    private IPlayerManager? _wgPlayers;
    private float _wgSonarHand;

    /// <summary>
    /// The radar for a pilot who sees by sonar: a hand that sweeps round, and blips that only move when it passes.
    /// Returns false for everyone else, who get the ordinary one.
    /// </summary>
    private bool DrawWgSonar(DrawingHandleScreen handle, Matrix3x2 worldToView, Vector2 centre, TransformComponent xform)
    {
        _wgPlayers ??= IoCManager.Resolve<IPlayerManager>();
        if (!EntManager.HasComponent<WGSonarSightComponent>(_wgPlayers.LocalEntity))
            return false;

        _grids.Clear();
        _mapManager.FindGridsIntersecting(xform.MapID, new Box2(centre - MaxRadarRangeVector, centre + MaxRadarRangeVector), ref _grids, approx: true, includeMap: false);

        var now = Timing.RealTime;
        var before = _wgSonarHand;
        var hand = (float) (now.TotalSeconds % WgSonarPeriod / WgSonarPeriod) * MathF.Tau;
        _wgSonarHand = hand;
        var origin = Vector2.Transform(_transform.GetWorldPosition(xform), worldToView);
        var radius = ScaledMinimapRadius * 1.42f;

        for (var ring = 1; ring <= 4; ring++)
        {
            handle.DrawCircle(origin, ScaledMinimapRadius * ring / 4f, WgSonarColor.WithAlpha(0.15f), false);
        }

        var tip = new Vector2(MathF.Cos(hand), MathF.Sin(hand)) * radius;
        handle.DrawLine(origin, origin + tip, WgSonarColor.WithAlpha(0.8f));

        // The ship itself, which they feel rather than hear.
        if (xform.GridUid is { } own && EntManager.TryGetComponent<MapGridComponent>(own, out var ownGrid))
            DrawGrid(handle, _transform.GetWorldMatrix(own) * worldToView, (own, ownGrid), WgSonarColor);

        foreach (var grid in _grids)
        {
            if (grid.Owner == xform.GridUid || !EntManager.TryGetComponent<PhysicsComponent>(grid.Owner, out var body))
                continue;

            EntManager.TryGetComponent<IFFComponent>(grid.Owner, out var iff);
            var hidden = iff != null && (iff.Flags & IFFFlags.HideLabel) != 0x0
                && _consoleEntity != null && GetGridDetected(grid.Owner) == DetectionLevel.Undetected;
            if (hidden || !_shuttles.CanDraw(grid.Owner, body, iff))
                continue;

            var at = Vector2.Transform(body.LocalCenter, _transform.GetWorldMatrix(grid.Owner));
            Hit(grid.Owner, at, grid.Comp.LocalAABB.MaxDimension / 2f);
        }

        foreach (var blip in _blips.GetCurrentBlips())
        {
            // The guns and engines of a ship are part of its blip.
            if (blip.GridUid is not { Valid: true } && EntManager.TryGetEntity(blip.NetUid, out var uid))
                Hit(uid.Value, _transform.ToMapCoordinates(blip.Position).Position, 0f);
        }

        _wgSonarGone.Clear();
        foreach (var (uid, hit) in _wgSonarHits)
        {
            var age = (float) (now - hit.Time).TotalSeconds / WgSonarPeriod;
            if (age > 1.5f)
            {
                _wgSonarGone.Add(uid);
                continue;
            }

            var at = Vector2.Transform(hit.At, worldToView);
            var size = Math.Clamp(hit.Size * MinimapScale, 3f, 14f);
            var color = WgSonarColor.WithAlpha(1f - age / 1.5f);
            if (hit.Size > 0f)
                handle.DrawCircle(at, size, color, false);
            handle.DrawCircle(at, 2.5f, color);
        }

        foreach (var uid in _wgSonarGone)
        {
            _wgSonarHits.Remove(uid);
        }

        return true;

        void Hit(EntityUid uid, Vector2 at, float size)
        {
            var towards = Vector2.Transform(at, worldToView) - origin;
            var angle = MathF.Atan2(towards.Y, towards.X);
            if (angle < 0f)
                angle += MathF.Tau;

            var passed = hand >= before ? angle >= before && angle < hand : angle >= before || angle < hand;
            if (passed)
                _wgSonarHits[uid] = (at, size, now);
        }
    }
}
