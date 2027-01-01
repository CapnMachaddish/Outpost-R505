using Content.Server._WG.Numob;
using Content.Shared._WG.Vehicles.Core;
using Content.Shared._WG.Vehicles.Hardpoint;
using Content.Shared.Damage;
using Content.Shared.Mech.Components;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Melee.Events;

namespace Content.Server._WG.Vehicles.Npc;

/// <summary>Extra wear from a creature's natural melee or projectile attack against machinery.</summary>
[RegisterComponent]
public sealed partial class WGChassisStrikeComponent : Component
{
    /// <summary>Structural damage before mech armour.</summary>
    [DataField] public int Structural;

    /// <summary>Direct vehicle frame damage in addition to the normal hit against the hardpoints.</summary>
    [DataField] public float Frame;

    /// <summary>Damage to each wheel or track.</summary>
    [DataField] public float Wheels;
}

/// <summary>Hull attackers pursue the mech instead of the pilot and damage only the chassis they hit.</summary>
public sealed partial class WGChassisStrikeSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private HardpointSystem _hardpoints = default!;
    [Dependency] private VehicleWheelSystem _wheels = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGChassisStrikeComponent, MobSenseHostilesEvent>(OnHostiles);
        SubscribeLocalEvent<WGChassisStrikeComponent, MeleeHitEvent>(OnHit);
        SubscribeLocalEvent<WGChassisStrikeComponent, ProjectileHitEvent>(OnImpact);
    }

    private void OnHostiles(Entity<WGChassisStrikeComponent> ent, ref MobSenseHostilesEvent args)
    {
        for (var i = args.Hostiles.Count - 1; i >= 0; i--)
        {
            var uid = args.Hostiles[i];
            if (!TryComp<MechPilotComponent>(uid, out var pilot))
                continue;

            args.Held.Add(uid);
            if (args.Hostiles.Contains(pilot.Mech))
                args.Hostiles.RemoveAt(i);
            else
                args.Hostiles[i] = pilot.Mech;
        }
    }

    private void OnImpact(Entity<WGChassisStrikeComponent> ent, ref ProjectileHitEvent args)
    {
        if (!args.Handled)
            Strike(ent, args.Target, ent.Comp.Structural, ent.Comp.Frame, ent.Comp.Wheels);
    }

    private void OnHit(Entity<WGChassisStrikeComponent> ent, ref MeleeHitEvent args)
    {
        foreach (var target in args.HitEntities)
            Strike(ent, target, ent.Comp.Structural, ent.Comp.Frame, ent.Comp.Wheels);
    }

    /// <summary>Damage the frame and running gear separately, or apply a structural hit to a mech.</summary>
    public void Strike(EntityUid source, EntityUid target, int structural, float frame, float wheels)
    {
        if (HasComp<MechComponent>(target))
        {
            if (structural > 0)
                _damage.TryChangeDamage(target, new DamageSpecifier { DamageDict = { ["Structural"] = structural } }, origin: source);
            return;
        }

        if (!HasComp<HardpointSlotsComponent>(target))
            return;

        if (frame > 0)
            _hardpoints.DamageHardpoint(target, target, frame);
        if (wheels > 0)
            _wheels.DamageWheels(target, wheels);
    }
}
