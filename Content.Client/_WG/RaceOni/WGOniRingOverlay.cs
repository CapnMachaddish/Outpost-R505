using Content.Shared._WG.RaceOni.Ring;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._WG.RaceOni;

/// <summary>Draws rings on the floor, under everything that stands on it. White while someone waits, gold during a bout.</summary>
public sealed class WGOniRingOverlay : Overlay
{
    private readonly IEntityManager _entities;
    private readonly SharedTransformSystem _transform;

    private static readonly Color Waiting = Color.FromHex("#f0ece2").WithAlpha(0.8f);
    private static readonly Color Live = Color.FromHex("#f2c14e").WithAlpha(0.95f);

    /// <summary>How wide the line is, in tiles.</summary>
    private const float Width = 0.12f;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceEntities;

    public WGOniRingOverlay(IEntityManager entities)
    {
        ZIndex = (int) DrawDepth.FloorObjects;
        _entities = entities;
        _transform = entities.System<SharedTransformSystem>();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.MapId == MapId.Nullspace)
            return;

        var rings = _entities.EntityQueryEnumerator<WGOniRingComponent, TransformComponent>();
        while (rings.MoveNext(out var ring, out var xform))
        {
            if (xform.MapID != args.MapId)
                continue;

            var middle = _transform.GetWorldPosition(xform);
            if (!args.WorldAABB.Enlarged(ring.Radius).Contains(middle))
                continue;

            var radius = ring.Radius;
            WGFloorInk.Ring(args.WorldHandle, middle, _ => radius, Width, ring.Live ? Live : Waiting, 0f);
        }
    }
}
