using System.Numerics;
using Content.Shared._WG.MeleeCombat;
using Content.Shared._WG.RaceOni.OpenHands;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Timing;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._WG.RaceOni;

/// <summary>
/// The ring on the floor around everyone who stands in a school, with a shape for each: three corners for Mountain, a wave
/// for River, a bell's mouth for Bell.
/// </summary>
public sealed class WGStanceOverlay : Overlay
{
    private const float Radius = 0.68f;
    private const float Width = 0.07f;

    private readonly IEntityManager _entities;
    private readonly IGameTiming _timing;
    private readonly SharedTransformSystem _transform;
    private readonly WGMeleeCombatSystem _combat;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceEntities;

    public WGStanceOverlay(IEntityManager entities, IGameTiming timing)
    {
        ZIndex = (int) DrawDepth.FloorObjects;
        _entities = entities;
        _timing = timing;
        _transform = entities.System<SharedTransformSystem>();
        _combat = entities.System<WGMeleeCombatSystem>();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.MapId == MapId.Nullspace)
            return;

        var handle = args.WorldHandle;
        var bounds = args.WorldAABB.Enlarged(1f);
        var time = (float) (_timing.RealTime.TotalSeconds % 600d);
        var query = _entities.EntityQueryEnumerator<WGHandSchoolsComponent, TransformComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out _, out var xform, out var sprite))
        {
            if (xform.MapID != args.MapId || !sprite.Visible || _combat.Stance(uid) is not { Ring: not WGStanceRing.None } stance)
                continue;

            var position = _transform.GetWorldPosition(xform);
            if (bounds.Contains(position))
                DrawRing(handle, position, stance.Ring, stance.Color.WithAlpha(0.75f), time);
        }
    }

    private static void DrawRing(DrawingHandleWorld handle, Vector2 at, WGStanceRing ring, Color color, float time)
    {
        switch (ring)
        {
            case WGStanceRing.Triangle:
                // A mountain doesn't turn.
                foreach (var size in new[] { Radius * 1.25f, Radius * 0.95f })
                {
                    var corners = new Vector2[3];
                    for (var i = 0; i < corners.Length; i++)
                    {
                        var angle = MathF.PI / 2f + i * MathF.Tau / 3f;
                        corners[i] = at + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * size;
                    }

                    WGFloorInk.Ribbon(handle, corners, Width, color, true);
                }

                break;
            case WGStanceRing.Wave:
                WGFloorInk.Ring(handle, at, angle => Radius + 0.07f * MathF.Sin(angle * 7f), Width, color, time * 0.6f, 84);
                break;
            case WGStanceRing.Bell:
                WGFloorInk.Ring(handle, at, _ => Radius, Width * 1.6f, color, 0f);
                WGFloorInk.Ring(handle, at, _ => Radius * 0.72f, Width * 0.7f, color, 0f);
                for (var i = 0; i < 4; i++)
                {
                    var angle = MathF.PI / 4f + i * MathF.PI / 2f;
                    var way = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
                    WGFloorInk.Ribbon(handle, new[] { at + way * Radius * 0.72f, at + way * Radius * 1.12f }, Width * 1.4f, color, false);
                }

                break;
            case WGStanceRing.Broken:
                // Two rings that can't agree on where the middle is.
                var sway = new Vector2(MathF.Sin(time * 1.7f), MathF.Cos(time * 1.1f)) * 0.14f;
                WGFloorInk.Ring(handle, at + sway, _ => Radius * 0.9f, Width, color, 0f);
                WGFloorInk.Ring(handle, at - sway, _ => Radius * 0.9f, Width, color.WithAlpha(0.4f), 0f);
                break;
        }
    }
}

/// <summary>Keeps the overlay for as long as the client runs.</summary>
public sealed partial class WGStanceOverlaySystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;

    private WGStanceOverlay _overlay = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        _overlay = new WGStanceOverlay(EntityManager, _timing);
        _overlays.AddOverlay(_overlay);
    }

    /// <inheritdoc/>
    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_overlay);
    }
}
