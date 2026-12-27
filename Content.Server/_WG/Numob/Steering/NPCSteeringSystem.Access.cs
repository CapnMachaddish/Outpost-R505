using Content.Server._WG.Numob;
using Content.Server.NPC.Components;
using Content.Server.NPC.Pathfinding;
using Content.Shared.Access.Systems;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;

namespace Content.Server.NPC.Systems;

/// <summary>Lets access-aware NPCs use their credentials before falling back to existing obstacle handling.</summary>
public sealed partial class NPCSteeringSystem
{
    [Dependency] private AccessReaderSystem _mobAccessReader = default!;
    [Dependency] private SharedDoorSystem _mobDoors = default!;
    [Dependency] private MobDoorSystem _mobDoorUse = default!;

    /// <summary>Checks both bodies' hard fixtures without the engine helper's duplicated first-body lookup.</summary>
    private bool IsObstacleCollidable(EntityUid uid, EntityUid obstacle)
    {
        if (!_physicsQuery.TryGetComponent(uid, out var body) || !body.CanCollide || !body.Hard ||
            !_physicsQuery.TryGetComponent(obstacle, out var other) || !other.CanCollide || !other.Hard)
            return false;

        var (layer, mask) = _physics.GetHardCollision(uid);
        var (otherLayer, otherMask) = _physics.GetHardCollision(obstacle);
        return (layer & otherMask) != 0 || (otherLayer & mask) != 0;
    }

    /// <summary>
    /// Opens a permitted door normally, respecting power, bolts, and interaction range. A door of the mob's own grid
    /// needs no access.
    /// </summary>
    private bool TryOpenAccessDoor(EntityUid uid, NPCSteeringComponent steering, List<EntityUid> obstacles)
    {
        if ((steering.Flags & (PathFlags.Access | PathFlags.Interact)) != (PathFlags.Access | PathFlags.Interact))
            return false;

        foreach (var obstacle in obstacles)
        {
            if (!TryComp<DoorComponent>(obstacle, out var door) || door.State == DoorState.Open)
                continue;
            if (door.State == DoorState.Opening)
                return true;
            var home = _mobDoorUse.IsHomeDoor(uid, obstacle);
            if (!home && !_mobAccessReader.IsAllowed(uid, obstacle)
                || !_mobDoors.CanOpen(obstacle, door, home ? null : uid))
                continue;

            if (home)
                _mobDoors.StartOpening(obstacle, door);
            else
                _interaction.InteractionActivate(uid, obstacle);
            if (door.State is DoorState.Opening or DoorState.Open)
                return true;
        }
        return false;
    }
}
