using Content.Server._WG.Numob;
using Content.Server.NPC.Components;
using Robust.Shared.Map;

namespace Content.Server.NPC.Systems;

/// <summary>Mob AI hooks in NPC steering.</summary>
public sealed partial class NPCSteeringSystem
{
    [Dependency] private NumobSystem _numob = default!;
    [Dependency] private MobWindowCareSystem _mobWindowCare = default!;

    /// <summary>Whether a mob with window care leaves the obstacle alone, as smashing it would vent the room.</summary>
    private bool MobSparesObstacle(EntityUid uid, EntityUid obstacle)
    {
        return _numob.Running && _mobWindowCare.SparesObstacle(uid, obstacle);
    }

    /// <summary>
    /// Whether a flying mob has to start braking now to stop at its destination: with no grip a stop takes far more
    /// than the arrival range.
    /// </summary>
    private bool MobBrakesEarly(EntityUid uid, NPCSteeringComponent steering, EntityCoordinates from, float speed,
        float deceleration)
    {
        if (!_numob.Running
            || deceleration <= 0f
            || !HasComp<MobEvaGearComponent>(uid)
            || !from.TryDistance(EntityManager, steering.Coordinates, out var distance))
            return false;

        return speed * speed / (2f * deceleration) >= distance - steering.Range;
    }
}
