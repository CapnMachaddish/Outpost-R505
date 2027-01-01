using System.Numerics;
using Content.Shared._WG.RaceOni.TwoPalms;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;

namespace Content.Client._WG.RaceOni;

/// <summary>The bar over someone with a blade between their palms: right is theirs, left is the other's.</summary>
public sealed class WGPalmLockOverlay : Overlay
{
    private static readonly Color Back = Color.FromHex("#1b1e26").WithAlpha(0.85f);
    private static readonly Color Ahead = Color.FromHex("#f2c14e");
    private static readonly Color Behind = Color.FromHex("#c0605a");

    private readonly IEntityManager _entities;
    private readonly SharedTransformSystem _transform;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;

    public WGPalmLockOverlay(IEntityManager entities)
    {
        _entities = entities;
        _transform = entities.System<SharedTransformSystem>();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.MapId == MapId.Nullspace)
            return;

        var handle = args.WorldHandle;
        var upright = -(args.Viewport.Eye?.Rotation ?? Angle.Zero);
        var query = _entities.EntityQueryEnumerator<WGPalmLockComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var xform))
        {
            if (!comp.Palms || xform.MapID != args.MapId || _entities.System<GhostHide.WGGhostHideSystem>().Hides(uid))
                continue;

            var at = _transform.GetWorldPosition(xform);
            if (!args.WorldAABB.Enlarged(1f).Contains(at))
                continue;

            handle.SetTransform(at, upright);
            handle.DrawRect(Box2.CenteredAround(new Vector2(0f, 1.05f), new Vector2(1.1f, 0.16f)), Back);
            var mark = Math.Clamp(comp.Lead, -1f, 1f) * 0.5f;
            handle.DrawRect(new Box2(MathF.Min(0f, mark), 1f, MathF.Max(0f, mark), 1.1f), comp.Lead >= 0f ? Ahead : Behind);
            handle.DrawRect(Box2.CenteredAround(new Vector2(mark, 1.05f), new Vector2(0.06f, 0.2f)), Color.White);
        }

        handle.SetTransform(Matrix3x2.Identity);
    }
}

/// <summary>Keeps the overlay for as long as the client runs.</summary>
public sealed partial class WGPalmLockOverlaySystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;

    private WGPalmLockOverlay _overlay = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        _overlay = new WGPalmLockOverlay(EntityManager);
        _overlays.AddOverlay(_overlay);
    }

    /// <inheritdoc/>
    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_overlay);
    }
}
