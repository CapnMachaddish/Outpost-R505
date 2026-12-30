using System.Numerics;
using Content.Shared._CE.ZLevels.Core.Components;
using Robust.Shared.Physics.Collision.Shapes;
using Robust.Shared.Physics.Events;

namespace Content.Shared._WG.Caverns;

/// <summary>
/// Lets a body too wide to reach the top of stairs, such as a large mech, past the strip along their top edge, so it
/// climbs them from below as smaller bodies do.
/// </summary>
public sealed partial class WGWideBodyStairsSystem : EntitySystem
{
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>The widest circle the strip still lets far enough up the stairs to climb them.</summary>
    private const float WidestClimbingRadius = 0.5f;

    /// <summary>Where the strip starts, from the middle of the stairs toward their top.</summary>
    private const float TopStrip = 0.5f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CEZLevelHighGroundComponent, PreventCollideEvent>(OnPreventCollide);
    }

    private void OnPreventCollide(Entity<CEZLevelHighGroundComponent> ent, ref PreventCollideEvent args)
    {
        if (!args.OurFixture.Hard
            || args.OtherFixture.Shape is not PhysShapeCircle { Radius: > WidestClimbingRadius }
            || !HasComp<CEZPhysicsComponent>(args.OtherEntity))
        {
            return;
        }

        // Passable only from the stairs' side of the strip; from beyond their top it is still a wall.
        var local = Vector2.Transform(_transform.GetWorldPosition(args.OtherEntity), _transform.GetInvWorldMatrix(ent));

        if (local.Y < TopStrip)
            args.Cancelled = true;
    }
}
