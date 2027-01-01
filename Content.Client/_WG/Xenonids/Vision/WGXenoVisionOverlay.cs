using System.Numerics;
using Content.Client.Stealth;
using Content.Shared._WG.RMCCore.Stealth;
using Content.Shared._WG.Xenonids;
using Content.Shared._WG.Xenonids.Burrow;
using Content.Shared._WG.Xenonids.Vision;
using Content.Shared.Mobs.Components;
using Content.Shared.Overlays;
using Content.Shared.Stealth.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Enums;
using Robust.Shared.Map;

namespace Content.Client._WG.Xenonids.Vision;

/// <summary>
/// RMC-14's night vision overlay: draws hive structures, xenos and every other mob above the field of view for a
/// local entity with <see cref="WGXenoVisionComponent"/> while its night vision is on.
/// </summary>
public sealed partial class WGXenoVisionOverlay : Overlay
{
    /// <summary>Tiles past the screen edge still drawn, so large sprites don't pop in.</summary>
    private const float BoundsMargin = 2f;

    /// <summary>A stealthed entity below this visibility stays hidden.</summary>
    private const float MinStealthVisibility = 0.5f;

    [Dependency] private IEntityManager _entity = default!;
    [Dependency] private IPlayerManager _players = default!;

    private readonly ContainerSystem _container;
    private readonly SpriteSystem _sprite;
    private readonly StealthSystem _stealth;
    private readonly TransformSystem _transform;

    private readonly EntityQuery<XenoBurrowComponent> _burrowQuery;
    private readonly EntityQuery<EntityActiveInvisibleComponent> _invisibleQuery;
    private readonly EntityQuery<StealthComponent> _stealthQuery;
    private readonly EntityQuery<RMCNightVisionVisibleComponent> _visibleQuery;
    private readonly EntityQuery<XenoComponent> _xenoQuery;

    private readonly List<RenderEntry> _entries = new();

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public WGXenoVisionOverlay()
    {
        IoCManager.InjectDependencies(this);

        _container = _entity.System<ContainerSystem>();
        _sprite = _entity.System<SpriteSystem>();
        _stealth = _entity.System<StealthSystem>();
        _transform = _entity.System<TransformSystem>();

        _burrowQuery = _entity.GetEntityQuery<XenoBurrowComponent>();
        _invisibleQuery = _entity.GetEntityQuery<EntityActiveInvisibleComponent>();
        _stealthQuery = _entity.GetEntityQuery<StealthComponent>();
        _visibleQuery = _entity.GetEntityQuery<RMCNightVisionVisibleComponent>();
        _xenoQuery = _entity.GetEntityQuery<XenoComponent>();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (_players.LocalEntity is not { } player ||
            !_entity.TryGetComponent(player, out WGXenoVisionComponent? vision) ||
            !_entity.TryGetComponent(player, out NightVisionComponent? nightVision) ||
            !nightVision.Enabled ||
            args.Viewport.Eye is not { } eye)
        {
            return;
        }

        var map = eye.Position.MapId;
        var bounds = args.WorldAABB.Enlarged(BoundsMargin);

        _entries.Clear();

        var visible = _entity.EntityQueryEnumerator<RMCNightVisionVisibleComponent, SpriteComponent, TransformComponent>();
        while (visible.MoveNext(out var uid, out var comp, out var sprite, out var xform))
        {
            // a burrowed xeno is hidden from plain sight but shows here, translucent
            if (!sprite.Visible && !(_burrowQuery.TryComp(uid, out var burrow) && burrow.HiddenByBurrow))
                continue;

            TryAdd(uid, sprite, xform, map, bounds, vision.SeeThroughContainers, comp.Priority, comp.Transparency);
        }

        // RMC marks every species and simple mob; here every mob shows, so no upstream prototype needs the marker
        var mobs = _entity.EntityQueryEnumerator<MobStateComponent, SpriteComponent, TransformComponent>();
        while (mobs.MoveNext(out var uid, out _, out var sprite, out var xform))
        {
            if (!sprite.Visible || _visibleQuery.HasComp(uid))
                continue;

            TryAdd(uid, sprite, xform, map, bounds, vision.SeeThroughContainers, 0, null);
        }

        _entries.Sort(SortPriority);

        var handle = args.WorldHandle;
        foreach (var entry in _entries)
        {
            Render(entry, handle, eye.Rotation);
        }

        handle.SetTransform(Matrix3x2.Identity);
    }

    private void TryAdd(EntityUid uid,
        SpriteComponent sprite,
        TransformComponent xform,
        MapId map,
        Box2 bounds,
        bool seeThroughContainers,
        int priority,
        float? transparency)
    {
        if (xform.MapID != map || _invisibleQuery.HasComp(uid))
            return;

        var (position, rotation) = _transform.GetWorldPositionRotation(xform);
        if (!bounds.Contains(position))
            return;

        var seeThrough = seeThroughContainers && !_xenoQuery.HasComp(uid);
        if (!seeThrough && _container.IsEntityOrParentInContainer(uid, xform: xform))
            return;

        if (_stealthQuery.TryComp(uid, out var stealth) &&
            _stealth.GetVisibility(uid, stealth) < MinStealthVisibility)
        {
            return;
        }

        _entries.Add(new RenderEntry(uid, sprite, position, rotation, priority, transparency));
    }

    private static int SortPriority(RenderEntry x, RenderEntry y)
    {
        return x.Priority.CompareTo(y.Priority);
    }

    private void Render(RenderEntry entry, DrawingHandleWorld handle, Angle eyeRot)
    {
        var color = entry.Sprite.Color;
        if (entry.Transparency is { } transparency)
            _sprite.SetColor((entry.Uid, entry.Sprite), color * Color.White.WithAlpha(transparency));

        _sprite.RenderSprite((entry.Uid, entry.Sprite), handle, eyeRot, entry.Rotation, entry.Position);

        if (entry.Transparency != null)
            _sprite.SetColor((entry.Uid, entry.Sprite), color);
    }

    private readonly record struct RenderEntry(
        EntityUid Uid,
        SpriteComponent Sprite,
        Vector2 Position,
        Angle Rotation,
        int Priority,
        float? Transparency);
}
