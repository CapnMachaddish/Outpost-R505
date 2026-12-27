using System.Numerics;
using Content.Shared._WG.RaceOni.ThrowMe;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._WG.RaceOni;

/// <summary>A dotted line on the floor from an Oni who aims a friend to where the friend will land. Red over open space.</summary>
public sealed class WGOniThrowOverlay : Overlay
{
    private readonly IEntityManager _entities;
    private readonly SharedTransformSystem _transform;

    private static readonly Color Landing = Color.FromHex("#8fe3a0").WithAlpha(0.95f);
    private static readonly Color Void = Color.FromHex("#ff6a5a").WithAlpha(0.95f);

    /// <summary>How far apart the dots are and how wide each is, in tiles.</summary>
    private const float Gap = 0.5f;
    private const float Dot = 0.08f;

    /// <summary>The ring around the spot, in tiles.</summary>
    private const float Ring = 0.42f;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceEntities;

    public WGOniThrowOverlay(IEntityManager entities)
    {
        ZIndex = (int) DrawDepth.FloorObjects;
        _entities = entities;
        _transform = entities.System<SharedTransformSystem>();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.MapId == MapId.Nullspace)
            return;

        var query = _entities.EntityQueryEnumerator<WGOniLiftingComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var lifting, out var xform))
        {
            if (xform.MapID != args.MapId || _entities.System<GhostHide.WGGhostHideSystem>().Hides(uid) || lifting.Spot is not { } spot || !spot.IsValid(_entities))
                continue;

            var end = _transform.ToMapCoordinates(spot);
            if (end.MapId != args.MapId)
                continue;

            var color = lifting.Open ? Void : Landing;
            var start = _transform.GetWorldPosition(xform);
            var way = end.Position - start;
            var length = way.Length();
            for (var at = Gap; at < length - Ring; at += Gap)
            {
                args.WorldHandle.DrawCircle(start + way * (at / length), Dot, color);
            }

            WGFloorInk.Ring(args.WorldHandle, end.Position, _ => Ring, 0.08f, color, 0f, 24);
        }
    }
}

/// <summary>Keeps the overlay for as long as the client runs.</summary>
public sealed partial class WGOniThrowOverlaySystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;

    private WGOniThrowOverlay _overlay = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        _overlay = new WGOniThrowOverlay(EntityManager);
        _overlays.AddOverlay(_overlay);
    }

    /// <inheritdoc/>
    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_overlay);
    }
}
