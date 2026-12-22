using Content.Shared._WG.Barricades;
using Content.Shared.Doors.Components;
using Robust.Client.GameObjects;

namespace Content.Client._WG.Barricades;

/// <summary>
/// Draws south-facing barricades over mobs so they cover whoever stands behind them, and folded ones under everybody.
/// </summary>
public sealed partial class RotationDrawDepthSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private EntityQuery<DoorComponent> _doorQuery = default!;

    public override void FrameUpdate(float frameTime)
    {
        var query = EntityQueryEnumerator<RotationDrawDepthComponent, SpriteComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var rotation, out var sprite, out var xform))
        {
            var depth = rotation.DefaultDrawDepth;
            if (_doorQuery.TryComp(uid, out var door) && door.State == DoorState.Open)
                depth = rotation.FoldedDrawDepth;
            else if (xform.LocalRotation.GetCardinalDir() == Direction.South)
                depth = rotation.SouthDrawDepth;

            if (sprite.DrawDepth != depth)
                _sprite.SetDrawDepth((uid, sprite), depth);
        }
    }
}
