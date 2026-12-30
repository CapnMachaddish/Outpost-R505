using System.Numerics;
using Content.Shared._WG.GridMomentum;
using Robust.Shared.Network;
using Robust.Shared.Physics.Components;

namespace Content.Shared.Movement.Systems;

/// <summary>
/// A mob that floats off a moving grid carries the grid's velocity away with it: beside that grid, it slows and pushes
/// off relative to that velocity, taken once as it leaves, not to the map. Nothing nearby drags it along afterwards.
/// Past <see cref="WgGridFrameRange"/> from the grid, or once the grid has stopped or turned away from it, the velocity is
/// dropped and the mob slows against the map again: kept for good, it drove the mob on at the ship's speed through whatever
/// it hit or tried to hold on to, or pressed it against a wall of the stopped ship.
/// </summary>
public abstract partial class SharedMoverController
{
    [Dependency] private INetManager _wgNet = default!;

    /// <summary>How far from the grid it floated off a mob still moves with that grid's velocity, in metres.</summary>
    private const float WgGridFrameRange = 4f;

    /// <summary>The velocity the mob slows towards while weightless: zero on a grid, else what it carried off one.</summary>
    private Vector2 WgGridFrame(EntityUid uid, TransformComponent xform)
    {
        return xform.GridUid == null && TryComp<WGGridMomentumComponent>(uid, out var momentum) ? momentum.Frame : Vector2.Zero;
    }

    /// <summary>
    /// Notes the grid a mob stands on, and on the tick it leaves, what that grid was doing where it left. Runs before
    /// anything that stops the mob moving itself, so a mob pulled or knocked off a ship still keeps its speed.
    /// </summary>
    private void WgTrackGrid(EntityUid uid, TransformComponent xform)
    {
        if (!TryComp<WGGridMomentumComponent>(uid, out var momentum))
        {
            // Added by the server; the client predicts with it once it has arrived.
            if (_wgNet.IsClient || xform.GridUid == null)
                return;
            momentum = EnsureComp<WGGridMomentumComponent>(uid);
        }

        if (xform.GridUid is { } grid)
        {
            if (momentum.Grid != grid || momentum.Frame != Vector2.Zero || momentum.Left != null)
            {
                momentum.Grid = grid;
                momentum.Left = null;
                momentum.Frame = Vector2.Zero;
                Dirty(uid, momentum);
            }

            return;
        }

        // Just floated off: keep what the grid was doing at the spot it was left.
        if (momentum.Grid is { } left)
        {
            momentum.Grid = null;
            momentum.Left = left;
            momentum.Frame = !TerminatingOrDeleted(left) && PhysicsQuery.TryComp(left, out var body)
                ? WgVelocityAt(left, body, xform)
                : Vector2.Zero;
            Dirty(uid, momentum);
            return;
        }

        // Drifted away from the grid it left, or the grid is gone: it is on its own now.
        if ((momentum.Frame != Vector2.Zero || momentum.Left != null) && !WgBeside(xform, momentum.Left))
        {
            momentum.Left = null;
            momentum.Frame = Vector2.Zero;
            Dirty(uid, momentum);
            return;
        }

        // The grid stopped or turned: the map is now the closer match for what it does, so let go of its old speed.
        if (momentum.Frame != Vector2.Zero && momentum.Left is { } beside && PhysicsQuery.TryComp(beside, out var besideBody))
        {
            var velocity = WgVelocityAt(beside, besideBody, xform);
            if (velocity.LengthSquared() < (velocity - momentum.Frame).LengthSquared())
            {
                momentum.Frame = Vector2.Zero;
                Dirty(uid, momentum);
            }
        }
    }

    /// <summary>The map velocity of a grid at the spot a mob is at.</summary>
    private Vector2 WgVelocityAt(EntityUid grid, PhysicsComponent body, TransformComponent xform)
    {
        return PhysicsSystem.GetLinearVelocity(grid, Vector2.Transform(_transform.GetWorldPosition(xform), _transform.GetInvWorldMatrix(grid)), body);
    }

    /// <summary>Whether a mob is within <see cref="WgGridFrameRange"/> of a grid's bounds.</summary>
    private bool WgBeside(TransformComponent xform, EntityUid? grid)
    {
        if (grid is not { } left || TerminatingOrDeleted(left) || !MapGridQuery.TryComp(left, out var gridComp) ||
            Transform(left).MapID != xform.MapID)
            return false;

        var local = Vector2.Transform(_transform.GetWorldPosition(xform), _transform.GetInvWorldMatrix(left));
        var bounds = gridComp.LocalAABB;
        var nearest = Vector2.Clamp(local, bounds.BottomLeft, bounds.TopRight);
        return (nearest - local).LengthSquared() <= WgGridFrameRange * WgGridFrameRange;
    }
}
