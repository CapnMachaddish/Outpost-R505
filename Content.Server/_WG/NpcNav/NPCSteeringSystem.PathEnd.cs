using System.Numerics;
using Content.Server.NPC.Components;
using Content.Shared.Physics;
using Robust.Shared.Physics.Components;

namespace Content.Server.NPC.Systems;

public sealed partial class NPCSteeringSystem
{
    /// <summary>
    /// Whether a path to the goal would end on the tile the NPC stands on. The pathfinder measures the goal's range from
    /// the middle of a tile, so the NPC itself can still be a step out of range there. It walks that step straight, and
    /// drops what is left of a path to where its target stood before if the way to the target is clear.
    /// </summary>
    private bool WgPathEndsHere(EntityUid uid, NPCSteeringComponent steering, TransformComponent xform)
    {
        if (_pathfindingSystem.GetPoly(xform.Coordinates) is not { } here
            || !here.Coordinates.TryDistance(EntityManager, steering.Coordinates, out var distance)
            || distance > steering.Range)
            return false;

        if (steering.CurrentPath.Count > 0
            && steering.Coordinates.Position.Equals(Vector2.Zero)
            && TryComp<PhysicsComponent>(uid, out var physics)
            && _interaction.InRangeUnobstructed(uid, steering.Coordinates.EntityId, range: 30f, (CollisionGroup) physics.CollisionMask))
            steering.CurrentPath.Clear();

        return true;
    }
}
