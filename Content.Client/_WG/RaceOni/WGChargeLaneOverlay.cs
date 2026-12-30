using System.Numerics;
using Content.Shared._WG.RaceOni.Horns;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Timing;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._WG.RaceOni;

/// <summary>The red lane on the floor ahead of someone with their head down. It fills up as the moment they run comes near.</summary>
public sealed class WGChargeLaneOverlay : Overlay
{
    private static readonly Color Fill = Color.FromHex("#d61818");
    private static readonly Color Rim = Color.FromHex("#ffd8d0");

    private readonly IEntityManager _entities;
    private readonly IGameTiming _timing;
    private readonly SharedTransformSystem _transform;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceEntities;

    public WGChargeLaneOverlay(IEntityManager entities, IGameTiming timing)
    {
        ZIndex = (int) DrawDepth.FloorObjects;
        _entities = entities;
        _timing = timing;
        _transform = entities.System<SharedTransformSystem>();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.MapId == MapId.Nullspace)
            return;

        var handle = args.WorldHandle;
        var now = _timing.CurTime;
        var query = _entities.EntityQueryEnumerator<WGChargingComponent>();
        while (query.MoveNext(out var uid, out var charge))
        {
            if (!charge.Start.IsValid(_entities) || charge.Length <= 0f || _entities.System<GhostHide.WGGhostHideSystem>().Hides(uid))
                continue;

            var start = _transform.ToMapCoordinates(charge.Start);
            if (start.MapId != args.MapId || !args.WorldAABB.Enlarged(charge.Length + 1f).Contains(start.Position))
                continue;

            var wait = (charge.Goes - charge.Lowered).TotalSeconds;
            var share = wait <= 0 ? 1f : (float) Math.Clamp((now - charge.Lowered).TotalSeconds / wait, 0, 1);
            var way = charge.Way;
            var side = new Vector2(-way.Y, way.X) * WGChargingComponent.HalfWidth;
            var end = start.Position + way * (charge.Length + 0.45f);
            Quad(handle, start.Position, end, side, Fill.WithAlpha(0.22f));
            Quad(handle, start.Position, Vector2.Lerp(start.Position, end, share), side, Fill.WithAlpha(0.4f));
            WGFloorInk.Ribbon(handle, new[] { start.Position + side, end + side, end - side, start.Position - side }, 0.06f, Rim.WithAlpha(0.9f), true);

            // Arrowheads, so the way reads without the runner.
            for (var at = 1f; at < charge.Length; at += 1.5f)
            {
                var tip = start.Position + way * at;
                WGFloorInk.Ribbon(handle, new[] { tip - way * 0.25f + side * 0.6f, tip, tip - way * 0.25f - side * 0.6f }, 0.08f, Rim.WithAlpha(0.75f), false);
            }
        }
    }

    private static void Quad(DrawingHandleWorld handle, Vector2 from, Vector2 to, Vector2 side, Color color)
    {
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, new[] { from + side, from - side, to + side, to - side }, color);
    }
}

/// <summary>Keeps the overlay for as long as the client runs.</summary>
public sealed partial class WGChargeLaneOverlaySystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;

    private WGChargeLaneOverlay _overlay = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        _overlay = new WGChargeLaneOverlay(EntityManager, _timing);
        _overlays.AddOverlay(_overlay);
    }

    /// <inheritdoc/>
    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_overlay);
    }
}
