using System.Numerics;
using Content.Server._WG.Numob;
using Content.Server.NPC.Components;
using Content.Shared.Movement.Components;

namespace Content.Server.NPC.Systems;

/// <summary>
/// Distant walkers hold their course between steering updates on open floor.
/// </summary>
public sealed partial class NPCSteeringSystem
{
    /// <summary>Slack on the distance a mob covers before its next steer, in tiles.</summary>
    private const float HoldMargin = 0.15f;

    /// <summary>
    /// Whether the mob holds its last course this tick instead of being steered. It is steered every tick when it
    /// could reach its next path node or its destination before its next turn, when that node takes handling, such as a
    /// door, and when it stands still with a path to walk. When it is steered, <paramref name="frameTime"/> becomes the
    /// time since its last steer.
    /// </summary>
    private bool HoldsCourse(EntityUid uid, NPCSteeringComponent steering, InputMoverComponent mover,
        TransformComponent xform, ref float frameTime)
    {
        if (!_numob.InLowEnergy(uid, out var senses))
            return false;

        var tick = _timing.CurTick;
        // Double the steering interval only on distant, quiet walks. Recheck clearance each tick.
        var slowdown = senses.LowEnergySlowdown;
        if (senses.Far && slowdown < 6)
            slowdown = Math.Min(6, slowdown * 2);

        var period = (uint) slowdown;
        var untilTurn = ((uint) uid.Id % period + period - tick.Value % period) % period;
        if (untilTurn != 0 && MayHold(uid, steering, mover, xform, frameTime * untilTurn))
        {
            // Movement input only counts on the tick it was given.
            mover.LastInputTick = tick;
            mover.LastInputSubTick = ushort.MaxValue;
            return true;
        }

        frameTime *= Math.Clamp((int) (tick.Value - senses.SteeredTick.Value), 1, slowdown);
        senses.SteeredTick = tick;
        return false;
    }

    /// <summary>Whether nothing the mob steers by can change over the given time.</summary>
    private bool MayHold(EntityUid uid, NPCSteeringComponent steering, InputMoverComponent mover, TransformComponent xform,
        float time)
    {
        // Only input this system gave on the last tick is carried on.
        if (steering.Status != SteeringStatus.Moving
            || !mover.CanMove
            || mover.LastInputTick.Value + 1 != _timing.CurTick.Value)
            return false;

        var moves = mover.CurTickWalkMovement != Vector2.Zero || mover.CurTickSprintMovement != Vector2.Zero;
        if (steering.CurrentPath.Count == 0)
            return !moves && steering.Pathfind; // It stands waiting for its path.

        var node = steering.CurrentPath.Peek();
        if (!moves
            || steering.DirectMove
            || !node.IsValid()
            || !node.Data.IsFreeSpace
            || node.GraphUid != xform.ParentUid
            || !_physicsQuery.TryGetComponent(uid, out var body))
            return false;

        var position = xform.LocalPosition;
        var reach = body.LinearVelocity.Length() * time + HoldMargin;
        if ((node.Box.ClosestPoint(position) - position).LengthSquared() <= reach * reach)
            return false;

        if (steering.Coordinates.EntityId != xform.ParentUid)
            return true;

        reach += steering.Range;
        return (steering.Coordinates.Position - position).LengthSquared() > reach * reach;
    }
}
