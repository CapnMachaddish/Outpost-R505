using System.Numerics;
using Content.Server._WG.Numob.HTN;
using Content.Server._WG.Vehicles.Npc;
using Content.Shared._WG.Vehicles.Grid;
using Robust.Shared.Map;
using Robust.Shared.Physics;

namespace Content.Server.NPC.HTN.PrimitiveTasks.Operators;

public sealed partial class MoveToOperator
{
    /// <summary>Approach the nearest face of an occupied hull. The final attack still checks reach and obstruction.</summary>
    private EntityCoordinates WgMeleeDestination(NPCBlackboard board, EntityUid owner, EntityCoordinates original)
    {
        if (RangeKey != NumobBlackboard.MeleeRange || TargetKey != NumobBlackboard.TargetCoordinates ||
            !board.TryGetValue<EntityUid>(NumobBlackboard.Target, out var hull, _entManager) ||
            !_entManager.HasComponent<WGOccupiedVehicleComponent>(hull) ||
            !_entManager.TryGetComponent<FixturesComponent>(hull, out var fixtures) ||
            !GridVehicleMoverSystem.TryGetFixtureLocalAabb(fixtures, out var bounds))
            return original;

        var local = Vector2.Transform(_transform.GetWorldPosition(owner), _transform.GetInvWorldMatrix(hull));
        return new EntityCoordinates(hull, bounds.ClosestPoint(local));
    }
}
