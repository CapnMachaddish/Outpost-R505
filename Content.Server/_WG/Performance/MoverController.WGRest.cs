using System.Numerics;
using Content.Shared._WG.GridMomentum;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Robust.Shared.Physics.Components;

namespace Content.Server.Physics.Controllers;

public sealed partial class MoverController
{
    [Dependency] private EntityQuery<WGGridMomentumComponent> _wgMomentumQuery = default!;

    /// <summary>
    /// Whether a mover is asleep with no input, its camera settled and its grid noted, so a step of movement would only
    /// repeat the last one. Records for this step whether the mob moves itself, as the step would have.
    /// </summary>
    public bool WGTryRest(Entity<InputMoverComponent> ent)
    {
        var (uid, mover) = ent;
        if ((mover.HeldMoveButtons & MoveButtons.AnyDirection) != MoveButtons.None
            || mover.WishDir != Vector2.Zero
            || Timing.CurTick <= mover.LastInputTick
            && (mover.CurTickWalkMovement != Vector2.Zero || mover.CurTickSprintMovement != Vector2.Zero)
            || !PhysicsQuery.TryComp(uid, out var body)
            || body.Awake
            || body.LinearVelocity != Vector2.Zero
            || body.AngularVelocity != 0f
            || !WgRotationSettled(mover)
            || !XformQuery.TryComp(uid, out var xform)
            || mover.RelativeEntity != (xform.GridUid ?? xform.MapUid)
            || _wgRelaySourceQuery.HasComp(uid))
        {
            return false;
        }

        _wgMomentumQuery.TryComp(uid, out var momentum);
        var ghost = _ghostQuery.HasComp(uid);

        // Adrift, only a ghost: a body there may be slowing against the grid it left.
        if (xform.GridUid == null)
        {
            return ghost
                && (momentum == null || momentum.Grid == null && momentum.Left == null && momentum.Frame == Vector2.Zero);
        }

        if (momentum == null || momentum.Grid != xform.GridUid || momentum.Left != null || momentum.Frame != Vector2.Zero)
            return false;

        // One that can't move, or a ghost, which nothing pushes, needs no record: none means it doesn't move itself.
        if (ghost || !mover.CanMove)
            return true;

        if (body.BodyStatus != BodyStatus.OnGround
            || PullableQuery.TryComp(uid, out var pullable) && pullable.BeingPulled)
        {
            return false;
        }

        UsedMobMovement[uid] = true;
        return true;
    }
}
