using Content.Server._WG.ColdWar;
using Content.Shared._Crescent.ShipShields;
using Content.Shared._WG.ShipShields;

namespace Content.Server._Crescent.ShipShields;

public sealed partial class ShipShieldsSystem
{
    /// <summary>The share of its capacity a held field can be worn to; past that, hits do nothing more.</summary>
    private const float WgPeaceShieldWear = 0.5f;

    [Dependency] private WGPeaceShieldSystem _wgPeaceShields = default!;

    /// <summary>Keeps a faction base's generator from overloading while its shield is held. False if it isn't.</summary>
    private bool HoldWolfgatePeaceShield(EntityUid uid, ShipShieldEmitterComponent emitter)
    {
        if (emitter.Damage <= 0f || !_wgPeaceShields.Holds(Transform(uid).GridUid))
            return false;

        var capacity = WGShipShieldEffects.EffectiveCapacity(emitter.DamageLimit, emitter.MaxDraw, emitter.PowerModifier, emitter.DamageExp);
        var wear = capacity * WgPeaceShieldWear;
        if (emitter.Damage > wear)
        {
            emitter.Damage = wear;
            // The hit may already have shown the field as spent.
            if (emitter.Shield is { } shield && TryComp<WGShipShieldVisualsComponent>(shield, out var visuals))
                UpdateWolfgateShieldHealth(shield, visuals, uid);
        }

        return true;
    }
}
