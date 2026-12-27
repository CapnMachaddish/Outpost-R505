using System.Numerics;
using Content.Shared._WG.Billiards;
using Robust.Client.ComponentTrees;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._WG.Billiards;

/// <summary>
/// Draws people behind or beside a billiards table under it, as its art reaches past its footprint. They keep their
/// own draw depth and order outside the drawing of a frame, so nothing else that reads or saves them sees the change.
/// </summary>
public sealed partial class BilliardsDrawOrderSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SpriteTreeSystem _spriteTree = default!;

    /// <summary>How far from a table's footprint its art and a person's can still overlap, in tiles.</summary>
    private const float Reach = 0.9f;

    /// <summary>
    /// How far past a table's footprint someone still counts as standing on it. It covers the gaps between the pieces of
    /// one table, and is less than the space a person beside the table takes up.
    /// </summary>
    private const float OnTable = 0.2f;

    /// <summary>How far below a table's nearest point someone beside it may stand and not be in front of it, in tiles.</summary>
    private const float Beside = 0.05f;

    /// <summary>The furthest a table's centre can be off screen with its edge still in view.</summary>
    private const float ViewMargin = 3f;

    private readonly List<Table> _tables = new();
    private readonly List<Entity<SpriteComponent, TransformComponent>> _nearby = new();
    private readonly List<(SpriteComponent Sprite, EntityUid Uid, int Depth, uint Order)> _lowered = new();

    public override void Initialize()
    {
        base.Initialize();
        _overlays.AddOverlay(new BilliardsDrawOrderOverlay(this));
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay<BilliardsDrawOrderOverlay>();
        Restore();
    }

    /// <summary>
    /// Moves everyone behind or beside a table in view to the tables' depth, where whoever stands further up the screen
    /// is drawn first.
    /// </summary>
    public void Lower(MapId mapId, Box2 view, Angle eyeRotation)
    {
        Restore();
        _tables.Clear();
        _nearby.Clear();

        var seen = view.Enlarged(ViewMargin);
        var query = EntityQueryEnumerator<WGBilliardsTableComponent, FixturesComponent, TransformComponent>();
        while (query.MoveNext(out _, out var fixtures, out var xform))
        {
            if (xform.MapID != mapId)
                continue;

            var (position, rotation) = _transform.GetWorldPositionRotation(xform);
            if (!seen.Contains(position) || !TryGetFootprint(fixtures, out var footprint))
                continue;

            _tables.Add(new Table(position, rotation, footprint));
            var around = new Box2Rotated(footprint.Enlarged(Reach).Translated(position), rotation, position);
            _spriteTree.QueryAabb(_nearby, mapId, around);
        }

        foreach (var (uid, sprite, xform) in _nearby)
        {
            // Someone near two tables is listed twice, but is off this depth the second time.
            if (sprite.DrawDepth != (int) DrawDepth.Mobs
                || !IsBehind(_transform.GetWorldPosition(xform), eyeRotation))
            {
                continue;
            }

            _lowered.Add((sprite, uid, sprite.DrawDepth, sprite.RenderOrder));
            _sprite.SetDrawDepth((uid, sprite), (int) DrawDepth.Objects);
            // A highlight raises this, which would put them back over the table.
            sprite.RenderOrder = 0;
        }
    }

    /// <summary>Gives everyone <see cref="Lower"/> moved their own depth and order back.</summary>
    public void Restore()
    {
        foreach (var (sprite, uid, depth, order) in _lowered)
        {
            _sprite.SetDrawDepth((uid, sprite), depth);
            sprite.RenderOrder = order;
        }

        _lowered.Clear();
    }

    /// <summary>
    /// Whether someone is close behind or beside one of the tables, rather than in front of them or on one. They are in
    /// front of a table when its nearest point is above them on screen.
    /// </summary>
    private bool IsBehind(Vector2 person, Angle eyeRotation)
    {
        var behind = false;
        foreach (var table in _tables)
        {
            var local = (-table.Rotation).RotateVec(person - table.Position);
            if (table.Footprint.Enlarged(OnTable).Contains(local))
                return false;

            if (behind || !table.Footprint.Enlarged(Reach).Contains(local))
                continue;

            var toTable = table.Footprint.ClosestPoint(local) - local;
            behind = (table.Rotation + eyeRotation).RotateVec(toTable).Y <= Beside;
        }

        return behind;
    }

    /// <summary>The bounds of a table's solid fixtures, as it stands unturned.</summary>
    private static bool TryGetFootprint(FixturesComponent fixtures, out Box2 footprint)
    {
        footprint = default;
        var found = false;
        foreach (var fixture in fixtures.Fixtures.Values)
        {
            if (!fixture.Hard)
                continue;

            for (var child = 0; child < fixture.Shape.ChildCount; child++)
            {
                var bounds = fixture.Shape.ComputeAABB(new Transform(Vector2.Zero, Angle.Zero), child);
                footprint = found ? footprint.Union(bounds) : bounds;
                found = true;
            }
        }

        return found;
    }

    /// <summary>A table in view: where it stands in the world, and its footprint around that point before it is turned.</summary>
    private readonly record struct Table(Vector2 Position, Angle Rotation, Box2 Footprint);
}

/// <summary>Draws nothing: runs <see cref="BilliardsDrawOrderSystem"/> just before sprites are sorted and once they are drawn.</summary>
public sealed class BilliardsDrawOrderOverlay : Overlay
{
    private readonly BilliardsDrawOrderSystem _order;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowEntities | OverlaySpace.WorldSpaceBelowFOV;

    public BilliardsDrawOrderOverlay(BilliardsDrawOrderSystem order)
    {
        _order = order;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.Space == OverlaySpace.WorldSpaceBelowEntities)
            _order.Lower(args.MapId, args.WorldAABB, args.Viewport.Eye?.Rotation ?? Angle.Zero);
        else
            _order.Restore();
    }
}
