using System.Numerics;
using Content.Shared._WG.RaceVulpkanin;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Timing;

namespace Content.Client._WG.RaceVulpkanin;

/// <summary>Draws wisps of smell as a few soft circles drifting low over the floor.</summary>
public sealed class WGNoseWispOverlay : Overlay
{
    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;

    private const int Puffs = 3;
    private const float PuffRadius = 0.2f;
    private const float PuffAlpha = 0.16f;
    private const float Drift = 0.16f;
    private const float FadeSeconds = 1f;

    // A dog's eyes can still tell these apart.
    private static readonly Color TrailColor = Color.FromHex("#FFE27A");
    private static readonly Color CacheColor = Color.FromHex("#9FC4FF");
    private static readonly Color TruffleColor = Color.FromHex("#F4F0E4");

    private readonly IEntityManager _entMan;
    private readonly IGameTiming _timing;
    private readonly SharedTransformSystem _transform;
    private readonly WGNoseWispSystem _nose;

    public WGNoseWispOverlay(IEntityManager entMan, WGNoseWispSystem nose, IGameTiming timing)
    {
        _entMan = entMan;
        _nose = nose;
        _timing = timing;
        _transform = entMan.System<SharedTransformSystem>();
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _nose.Groups.Count > 0;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var time = (float) (_timing.RealTime.TotalSeconds % 3600d);
        foreach (var (kind, group) in _nose.Groups)
        {
            var left = (float) (group.Until - _timing.RealTime).TotalSeconds;
            if (left <= 0f || !_entMan.TryGetComponent(group.Grid, out TransformComponent? xform) || xform.MapID != args.MapId)
                continue;

            handle.SetTransform(_transform.GetWorldMatrix(xform));
            var fade = Math.Min(1f, left / FadeSeconds);
            var color = ColorOf(kind);
            foreach (var wisp in group.Wisps)
            {
                var seed = wisp.Position.X * 1.7f + wisp.Position.Y * 2.3f;
                for (var i = 0; i < Puffs; i++)
                {
                    var phase = time * 0.7f + seed + i * 2.1f;
                    var drift = new Vector2(MathF.Sin(phase), MathF.Cos(phase * 0.8f)) * Drift;
                    handle.DrawCircle(wisp.Position + drift, PuffRadius - i * 0.04f, color.WithAlpha(PuffAlpha * wisp.Strength * fade));
                }
            }
        }

        handle.SetTransform(Matrix3x2.Identity);
    }

    private static Color ColorOf(WGWispKind kind)
    {
        return kind switch
        {
            WGWispKind.Cache => CacheColor,
            WGWispKind.Truffle => TruffleColor,
            _ => TrailColor,
        };
    }
}
