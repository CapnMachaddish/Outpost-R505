using System.Numerics;
using Content.Shared._Crescent.ShipShields;
using Content.Server._Crescent.ShipShields.Components;
using Content.Server._WG.ShipShields;
using Content.Shared._WG.ShipShields;
using Content.Server.Power.Components;
using Robust.Shared.Physics.Components;

namespace Content.Server._Crescent.ShipShields;

public sealed partial class ShipShieldsSystem
{
    private const float RamAbsorption = 0.5f;
    private const float DeflectorAbsorption = 0.25f;

    /// <summary>Applies a Lattice or Pyramid hit with the field's full directional strength.</summary>
    public float AbsorbWolfgateFieldHit(EntityUid grid, Vector2 worldPoint, float energy, float damagePerEnergy)
    {
        return AbsorbWolfgateImpact(grid, worldPoint, energy, damagePerEnergy, null);
    }

    /// <summary>Charges the field for the part of a hull impact it can stop and returns the rest.</summary>
    public float AbsorbWolfgateCollision(EntityUid grid, Vector2 worldPoint, float energy, float damagePerEnergy, bool ramming = false)
    {
        return AbsorbWolfgateImpact(grid, worldPoint, energy, damagePerEnergy, ramming ? RamAbsorption : 1f);
    }

    /// <summary>Only physical hull contacts have a limit on the share of incoming energy a field may absorb.</summary>
    private float AbsorbWolfgateImpact(EntityUid grid, Vector2 worldPoint, float energy, float damagePerEnergy, float? hullLimit)
    {
        if (!float.IsFinite(energy) || energy <= 0f || !float.IsFinite(damagePerEnergy) || damagePerEnergy <= 0f ||
            !float.IsFinite(worldPoint.X) || !float.IsFinite(worldPoint.Y) ||
            !TryComp<ShipShieldedComponent>(grid, out var shielded) || shielded.Source is not { } source ||
            !IsWolfgateShieldLive(shielded.Shield) || !TryComp<PhysicsComponent>(shielded.Shield, out var physics) ||
            !physics.CanCollide || HasComp<ShipShieldDisabledGridComponent>(grid) || !TryComp<ShipShieldEmitterComponent>(source, out var emitter) ||
            emitter.Recharging || emitter.OverloadAccumulator > 0f || !IsWolfgateShieldEnabled(grid) ||
            TerminatingOrDeleted(source) || EntityManager.IsQueuedForDeletion(source) ||
            emitter.Shield != shielded.Shield || emitter.Shielded != grid ||
            !TryComp<ShipShieldComponent>(shielded.Shield, out var field) || field.Source != source ||
            !TryComp<WGShipShieldVisualsComponent>(shielded.Shield, out var visuals) || visuals.Grid != grid ||
            Transform(source).GridUid != grid || !Transform(source).Anchored ||
            !TryComp<ApcPowerReceiverComponent>(source, out var power) || !power.Powered)
            return energy;

        var capacity = WGShipShieldEffects.EffectiveCapacity(emitter.DamageLimit, emitter.MaxDraw, emitter.PowerModifier, emitter.DamageExp);
        // The generator is charged its share of the damage, so the ship still takes the rest of its own capacity too.
        var share = WolfgateGeneratorShare(source, emitter);
        var remaining = MathF.Max(0f, capacity - emitter.Damage) / share;
        if (remaining <= 0f)
        {
            ExhaustWolfgateCollisionShield(grid, source, emitter);
            return energy;
        }
        var strength = 1f;
        if (TryComp<WGShipShieldShuntComponent>(grid, out var allocation))
        {
            var local = Vector2.Transform(worldPoint, _transformSystem.GetInvWorldMatrix(grid));
            strength = WGShipShieldShuntMath.StrengthMultiplier(local, allocation.Center, allocation.DirectionRadians,
                allocation.Concentration, allocation.ArcRadians);
        }
        if (strength <= 0f || !float.IsFinite(strength))
            return energy;
        var eligible = energy;
        if (hullLimit is { } limit)
        {
            // Shunting can expose a hull, but concentrating the field cannot reinforce it against a ram.
            strength = MathF.Min(1f, strength);
            if (HasComp<WGShipShieldDeflectorComponent>(source))
                limit = MathF.Min(limit, DeflectorAbsorption);
            eligible *= limit;
        }

        var availableEnergy = (double)remaining * strength / damagePerEnergy;
        var absorbed = Math.Min(eligible, availableEnergy);
        if (absorbed <= 0d)
            return energy;
        var damage = (float)(absorbed * damagePerEnergy / strength);
        emitter.Damage = absorbed >= availableEnergy ? capacity : Math.Min(capacity, emitter.Damage + damage * share);
        UpdateWolfgateShieldHealth(shielded.Shield, visuals, source);
        var position = GetWolfgateCollisionImpactPosition(shielded.Shield, worldPoint);
        WolfgateShieldImpact(shielded.Shield, position, WGShipShieldEffects.ImpactStrength(damage * share, capacity));
        if (emitter.Damage >= capacity)
            ExhaustWolfgateCollisionShield(grid, source, emitter);
        return MathF.Max(0f, energy - (float)absorbed);
    }

    /// <summary>Finds the visible perimeter point nearest a world-space hull contact.</summary>
    public Vector2 GetWolfgateCollisionImpactPosition(EntityUid shield, Vector2 worldPoint)
    {
        var visuals = Comp<WGShipShieldVisualsComponent>(shield);
        var reference = visuals.Grid ?? shield;
        var local = Vector2.Transform(worldPoint, _transformSystem.GetInvWorldMatrix(reference));
        return WGShipShieldGeometry.ClosestPoint(visuals.Contours, local);
    }

    /// <summary>Stops protection immediately when a collision consumes the remaining operating capacity.</summary>
    private void ExhaustWolfgateCollisionShield(EntityUid grid, EntityUid source, ShipShieldEmitterComponent emitter)
    {
        if (HoldWolfgatePeaceShield(source, emitter))
            return;

        emitter.Recharging = true;
        // A ship generator always waits out an overload; its recharge mode ends as soon as it cools a little.
        if (emitter.Damage >= emitter.DamageLimit || HasComp<WGShipShieldCostComponent>(source))
            emitter.OverloadAccumulator = MathF.Max(emitter.OverloadAccumulator, WolfgateOverloadWait(source, emitter));
        if (RemoveWolfgateEmitterShield(source, emitter, "collision capacity exhausted"))
        {
            PlayWolfgateShieldPowerSound(source, grid, false);
            LockWolfgateShieldGuns(grid, source);
        }
        emitter.Shield = null;
        emitter.Shielded = null;
    }
}
