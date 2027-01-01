using System.Numerics;
using Content.Server._Crescent.ShipShields;
using Content.Server._WG.NpcCrew.Systems;

namespace Content.Server.Shuttles.Systems;

public sealed partial class ShuttleSystem
{
    [Dependency] private ShipShieldsSystem _wgCollisionShields = default!;

    /// <summary>Limits the ship driving a ram. Equal head-on speeds count against both hulls.</summary>
    public float AbsorbWolfgateHullCollision(EntityUid grid, Vector2 worldPoint, float energy,
        Vector2 velocity, Vector2 otherVelocity, Vector2 normal, float closingSpeed)
    {
        // Only motion along the contact normal contributes to the impact.
        var ramming = closingSpeed >= WGCrewRammingSystem.RamSpeed &&
            MathF.Abs(Vector2.Dot(velocity, normal)) >= MathF.Abs(Vector2.Dot(otherVelocity, normal));
        return _wgCollisionShields.AbsorbWolfgateCollision(grid, worldPoint, energy,
            _damageMultiplier * (1f + _structuralDamage), ramming);
    }
}
