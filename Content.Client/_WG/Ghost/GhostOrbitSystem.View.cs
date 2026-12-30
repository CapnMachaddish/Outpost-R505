using System.Numerics;
using Content.Client._WG.Liquids;
using Content.Client._WG.ShipAdmin;
using Content.Client.Viewport;
using Content.Shared._WG.Ghost;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Ghost;

/// <summary>Where the ghost sees from, for the arrows in the menu. Made once a frame for all of them.</summary>
public readonly record struct GhostOrbitView(MapId Map, Vector2 Position, Vector2 Screen);

// What the menu shows of the world on screen: arrows to targets, and an outline round the one under the pointer.
public sealed partial class GhostOrbitSystem
{
    private const string OutlinePass = "wg-ghost-orbit-outline";

    /// <summary>Closer than this there is nothing to point at.</summary>
    private const float HereRange = 1.5f;

    private static readonly ProtoId<ShaderPrototype> OutlineShader = "SelectionOutlineInrange";

    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private SpriteSystem _sprites = default!;

    /// <summary>What the menu wants outlined, and what is.</summary>
    private NetEntity _pointedAt;
    private EntityUid? _outlined;
    private ShaderInstance? _outline;

    /// <summary>Where the ghost sees from now, or null when it is nowhere.</summary>
    public GhostOrbitView? View()
    {
        if (_player.LocalEntity is not { } local || !TryComp(local, out TransformComponent? xform) || xform.MapID == MapId.Nullspace)
            return null;

        var position = _transform.GetWorldPosition(xform);
        return new GhostOrbitView(xform.MapID, position, _eye.WorldToScreen(position));
    }

    /// <summary>
    /// Points an arrow at a target: by where the client sees it, else by where the last list had it. A dot is for one that is
    /// right here, and nothing for one on another map. It costs no layout.
    /// </summary>
    public void Aim(WGShipAdminCompass compass, GhostOrbitTarget target, GhostOrbitView? view)
    {
        var (map, position) = Locate(target);
        if (view is not { } from || map != from.Map || map == MapId.Nullspace)
            compass.Clear();
        else if (Vector2.Distance(position, from.Position) < HereRange)
            compass.Here();
        else
            compass.Point(_eye.WorldToScreen(position) - from.Screen);
    }

    private (MapId Map, Vector2 Position) Locate(GhostOrbitTarget target)
    {
        // A hull's origin can lie off it, and the list has the middle.
        if (!TryGetEntity(target.Entity, out var uid) || !TryComp(uid, out TransformComponent? xform) || xform.MapID == MapId.Nullspace)
            return (target.Map, target.Position);

        if (!TryComp<MapGridComponent>(uid, out var grid))
            return (xform.MapID, _transform.GetWorldPosition(xform));

        return (xform.MapID, Vector2.Transform(grid.LocalAABB.Center, _transform.GetWorldMatrix(xform)));
    }

    /// <summary>Outlines a target while the pointer is on its entry.</summary>
    public void PointAt(NetEntity target)
    {
        _pointedAt = target;
        UpdateOutline();
    }

    /// <summary>The pointer left an entry. Another may have taken over already.</summary>
    public void StopPointingAt(NetEntity target)
    {
        if (_pointedAt == target)
            PointAt(NetEntity.Invalid);
    }

    /// <summary>
    /// Puts the outline on what is pointed at, once the client has it, and takes it off anything else. It is drawn round the
    /// sprite as the ghost sees it, so what is hidden from the ghost stays hidden.
    /// </summary>
    private void UpdateOutline()
    {
        EntityUid? wanted = _pointedAt.Valid && TryGetEntity(_pointedAt, out var uid) && HasComp<SpriteComponent>(uid) ? uid : null;
        if (wanted == _outlined && OutlineStands())
            return;

        ClearOutline();
        if (wanted is not { } entity || !TryComp<SpriteComponent>(entity, out var sprite))
            return;

        // A sprite with an effect of its own, such as a cloak, is left alone, as the outline of an interaction does.
        if (_sprites.GetPostShaders(sprite) is not ({ Count: 0 } or [{ Id: WGCoatingVisualsSystem.Pass }]))
            return;

        _outline = _prototypes.Index(OutlineShader).InstanceUnique();
        _outline.SetParameter("outline_width", (float) _eye.MainViewport.GetRenderScale());
        _sprites.SetPostShader((entity, sprite), new SpriteComponent.PostShaderArgs(OutlinePass, _outline));
        _outlined = entity;
    }

    /// <summary>Whether what is outlined still is. An effect that came and went, such as a cloak, takes the outline with it.</summary>
    private bool OutlineStands()
    {
        return _outlined is not { } entity || TryComp<SpriteComponent>(entity, out var sprite) && _sprites.HasPostShader((entity, sprite), OutlinePass);
    }

    private void ClearOutline()
    {
        if (_outlined is { } old && TryComp<SpriteComponent>(old, out var sprite))
            _sprites.RemovePostShader((old, sprite), OutlinePass);

        _outlined = null;
        _outline?.Dispose();
        _outline = null;
    }
}
