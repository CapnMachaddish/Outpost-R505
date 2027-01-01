using System.Numerics;
using Content.Shared._WG.RaceMoth;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Timing;

namespace Content.Client._WG.RaceMoth;

/// <summary>
/// Draws the specks of wing dust. They are drawn under the lighting and the fog of war, so they show only where light
/// falls and never through a wall, and over the body, so a cloak doesn't hide them.
/// </summary>
public sealed class WGWingDustOverlay : Overlay
{
    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;

    private const int Specks = 9;

    /// <summary>Half the width of a speck, in tiles.</summary>
    private const float Size = 0.02f;

    private readonly IEntityManager _entMan;
    private readonly IGameTiming _timing;
    private readonly SharedContainerSystem _containers;
    private readonly SharedTransformSystem _transform;

    public WGWingDustOverlay(IEntityManager entMan, IGameTiming timing)
    {
        _entMan = entMan;
        _timing = timing;
        _containers = entMan.System<SharedContainerSystem>();
        _transform = entMan.System<SharedTransformSystem>();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var bounds = args.WorldAABB.Enlarged(1f);
        var time = (float) (_timing.RealTime.TotalSeconds % 3600d);
        var query = _entMan.EntityQueryEnumerator<WGWingDustedComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var dust, out var xform))
        {
            // Floor dust has no sprite. A sprite switched off, as under the ground, takes its dust with it.
            if (xform.MapID != args.MapId || _containers.IsEntityInContainer(uid)
                || _entMan.TryGetComponent(uid, out SpriteComponent? sprite) && !sprite.Visible)
                continue;

            var center = _transform.GetWorldPosition(xform);
            if (!bounds.Contains(center))
                continue;

            // The same specks every frame, each brightening in its own time.
            var seed = uid.Id * 12.9898f;
            for (var i = 0; i < Specks; i++)
            {
                var x = Scatter(seed + i * 78.233f);
                var y = Scatter(seed + i * 37.719f + 4.1f);
                var phase = Scatter(seed + i * 11.135f + 9.7f) * MathF.Tau;
                var glint = MathF.Max(0f, MathF.Sin(time * 2.2f + phase));
                var spot = center + new Vector2(x * 2f - 1f, y * 2f - 1f) * dust.Spread;
                handle.DrawRect(Box2.CenteredAround(spot, new Vector2(Size * 2f)), dust.Color.WithAlpha(0.2f + 0.7f * glint * glint));
            }
        }
    }

    /// <summary>A number from 0 to 1 that looks random and is always the same for the same seed.</summary>
    private static float Scatter(float seed)
    {
        var value = MathF.Sin(seed) * 43758.547f;
        return value - MathF.Floor(value);
    }
}
