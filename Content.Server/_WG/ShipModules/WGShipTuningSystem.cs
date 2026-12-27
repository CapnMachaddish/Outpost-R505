using Content.Server._Crescent.ShipShields;
using Content.Server._Mono.Detection;
using Content.Server._Mono.FireControl;
using Content.Server.Shuttles.Components;
using Content.Shared._Crescent.Hardpoints;
using Content.Shared._Mono.ArmorPiercing;
using Content.Shared._Mono.ShipGuns;
using Content.Shared._Mono.Weapons.Hitscan.Components;
using Content.Shared._Mono.Weapons.Hitscan.Systems;
using Content.Shared._WG.RMCCore.Damage;
using Content.Shared._WG.ShipModules;
using Content.Shared._WG.ShipShields;
using Content.Shared.Damage;
using Content.Shared.Explosion.Components;
using Content.Shared.Weapons.Hitscan.Components;
using Content.Shared.Weapons.Hitscan.Events;
using Content.Shared.Weapons.Hitscan.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;

namespace Content.Server._WG.ShipModules;

/// <summary>
/// Adds up what a ship's active modules change about it (<see cref="WGShipTuning"/>) and applies that to its guns, armor
/// and signature. Its heat, field and thrust read the total through <see cref="Get"/>.
/// </summary>
public sealed partial class WGShipTuningSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private ShipShieldsSystem _shields = default!;

    private static readonly WGShipTuning Untuned = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGShipModuleActivatedEvent>(OnActivated);
        SubscribeLocalEvent<WGShipModuleDeactivatedEvent>(OnDeactivated);
        SubscribeLocalEvent<WGShipTuningComponent, GetThermalSignatureEvent>(OnSignature);

        SubscribeLocalEvent<FireControllableComponent, GunDamageModifierEvent>(OnGunDamage);
        SubscribeLocalEvent<FireControllableComponent, QueryFireRateMultiplierEvent>(OnGunRate);
        SubscribeLocalEvent<FireControllableComponent, AmmoShotEvent>(OnGunFired);
        SubscribeLocalEvent<HitscanAmmoComponent, HitscanTraceEvent>(OnBeam,
            before: [typeof(HitscanBasicRaycastSystem), typeof(HitscanMultiRaycastSystem)]);

        SubscribeLocalEvent<ArmorThicknessComponent, DamageModifyAfterResistEvent>(OnArmorDamaged);
        SubscribeLocalEvent<FireControllableComponent, DamageModifyAfterResistEvent>(OnGunDamaged);
        SubscribeLocalEvent<ThrusterComponent, DamageModifyAfterResistEvent>(OnThrusterDamaged);
        SubscribeLocalEvent<HardpointComponent, DamageModifyAfterResistEvent>(OnHardpointDamaged);
    }

    /// <summary>What a ship's active modules change about it, all together. Read only.</summary>
    public WGShipTuning Get(EntityUid grid)
    {
        return CompOrNull<WGShipTuningComponent>(grid)?.Total ?? Untuned;
    }

    /// <summary>Adds a change that outlasts its module, such as a burnout, or takes it off again with null.</summary>
    public void SetExtra(EntityUid grid, string key, WGShipTuning? tuning)
    {
        if (TerminatingOrDeleted(grid))
            return;

        var comp = EnsureComp<WGShipTuningComponent>(grid);
        if (tuning == null)
            comp.Extra.Remove(key);
        else
            comp.Extra[key] = tuning;
        Recompute(grid);
    }

    private void OnActivated(ref WGShipModuleActivatedEvent args)
    {
        if (args.Module.Tuning != null)
            Recompute(args.Grid);
    }

    private void OnDeactivated(ref WGShipModuleDeactivatedEvent args)
    {
        if (args.Module.Tuning != null)
            Recompute(args.Grid);
    }

    /// <summary>Adds the ship's changes up again after a module started or stopped.</summary>
    private void Recompute(EntityUid grid)
    {
        if (TerminatingOrDeleted(grid))
            return;

        var comp = EnsureComp<WGShipTuningComponent>(grid);
        var total = new WGShipTuning();
        if (TryComp<WGShipModuleBayComponent>(grid, out var bay))
        {
            foreach (var fitted in bay.Fitted)
            {
                if (fitted.Active && _prototype.TryIndex(fitted.Module, out var module) && module.Tuning is { } tuning)
                    total.Add(tuning);
            }
        }

        foreach (var extra in comp.Extra.Values)
        {
            total.Add(extra);
        }

        comp.Total = total;
        _shields.RefreshWolfgateShipTuning(grid);
    }

    private void OnSignature(Entity<WGShipTuningComponent> grid, ref GetThermalSignatureEvent args)
    {
        args.Signature += MathF.Max(0f, grid.Comp.Total.Signature);
    }

    #region Guns

    /// <summary>The changes to the ship a gun is bolted to; none for a missile launcher.</summary>
    private WGShipTuning GunTuning(EntityUid gun)
    {
        var xform = Transform(gun);
        return xform.Anchored && xform.GridUid is { } grid
               && !(TryComp<ShipGunTypeComponent>(gun, out var type) && type.Type == ShipGunType.Missile)
            ? Get(grid)
            : Untuned;
    }

    private void OnGunDamage(Entity<FireControllableComponent> gun, ref GunDamageModifierEvent args)
    {
        args.Modifier *= GunTuning(gun).GunDamage;
    }

    private void OnGunRate(Entity<FireControllableComponent> gun, ref QueryFireRateMultiplierEvent args)
    {
        args.ReloadTimeMul /= MathF.Max(GunTuning(gun).FireRate, 0.01f);
    }

    /// <summary>Shortens or draws out the pause after a gun's burst as its rate of fire is; called once per shot.</summary>
    public void ScaleBurstPause(EntityUid uid)
    {
        var rate = MathF.Max(GunTuning(uid).FireRate, 0.01f);
        if (rate == 1f || !TryComp<GunComponent>(uid, out var gun) || gun.SelectedMode != SelectiveFire.Burst || gun.BurstActivated)
            return;

        gun.NextFire -= TimeSpan.FromSeconds(gun.BurstCooldown * (1f - 1f / rate));
        DirtyField(uid, gun, nameof(GunComponent.NextFire));
    }

    /// <summary>Scales a shell's blast with its gun's damage, over the same area, and its flight time with the gun's range.</summary>
    private void OnGunFired(Entity<FireControllableComponent> gun, ref AmmoShotEvent args)
    {
        var tuning = GunTuning(gun);
        if (tuning.GunDamage == 1f && tuning.GunRange == 1f)
            return;

        foreach (var shot in args.FiredProjectiles)
        {
            if (HasComp<WGShipMissileComponent>(shot))
                continue;

            if (tuning.GunDamage != 1f && TryComp<ExplosiveComponent>(shot, out var blast))
            {
                blast.TotalIntensity *= tuning.GunDamage;
                blast.MaxIntensity *= tuning.GunDamage;
                blast.IntensitySlope *= tuning.GunDamage;
            }

            if (tuning.GunRange != 1f && TryComp<TimedDespawnComponent>(shot, out var flight))
                flight.Lifetime *= tuning.GunRange;
        }
    }

    /// <summary>Scales a beam's reach with its gun's range, once however often the beam is reflected.</summary>
    private void OnBeam(Entity<HitscanAmmoComponent> beam, ref HitscanTraceEvent args)
    {
        if (!HasComp<FireControllableComponent>(args.Gun) || HasComp<WGTunedBeamComponent>(beam))
            return;

        var range = GunTuning(args.Gun).GunRange;
        if (range == 1f)
            return;

        AddComp<WGTunedBeamComponent>(beam);
        if (TryComp<HitscanBasicRaycastComponent>(beam, out var basic))
            basic.MaxDistance *= range;
        if (TryComp<HitscanMultiRaycastComponent>(beam, out var multi))
            multi.MaxDistance *= range;
    }

    #endregion

    #region Armor

    // A part with more than one of these is only counted once, by the first that applies.
    private void OnArmorDamaged(Entity<ArmorThicknessComponent> part, ref DamageModifyAfterResistEvent args)
    {
        ScaleDamage(part, args);
    }

    private void OnGunDamaged(Entity<FireControllableComponent> part, ref DamageModifyAfterResistEvent args)
    {
        if (!HasComp<ArmorThicknessComponent>(part))
            ScaleDamage(part, args);
    }

    private void OnThrusterDamaged(Entity<ThrusterComponent> part, ref DamageModifyAfterResistEvent args)
    {
        if (!HasComp<ArmorThicknessComponent>(part) && !HasComp<FireControllableComponent>(part))
            ScaleDamage(part, args);
    }

    private void OnHardpointDamaged(Entity<HardpointComponent> part, ref DamageModifyAfterResistEvent args)
    {
        if (!HasComp<ArmorThicknessComponent>(part) && !HasComp<FireControllableComponent>(part) && !HasComp<ThrusterComponent>(part))
            ScaleDamage(part, args);
    }

    /// <summary>Scales the damage a part of a ship takes; repairs are left alone.</summary>
    private void ScaleDamage(EntityUid part, DamageModifyAfterResistEvent args)
    {
        if (Transform(part).GridUid is not { } grid || Get(grid).DamageTaken is var factor && factor == 1f)
            return;

        // The damage is the caller's own object, so it is copied rather than changed.
        var scaled = new DamageSpecifier(args.Damage);
        foreach (var (type, amount) in args.Damage.DamageDict)
        {
            if (amount > 0)
                scaled.DamageDict[type] = amount * factor;
        }

        args.Damage = scaled;
    }

    #endregion
}

/// <summary>What the active modules of a ship change about it, on its grid.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGShipTuningComponent : Component
{
    /// <summary>Every change together.</summary>
    [ViewVariables]
    public WGShipTuning Total = new();

    /// <summary>Changes that aren't an active module's own, by what made them.</summary>
    [ViewVariables]
    public Dictionary<string, WGShipTuning> Extra = new();
}

/// <summary>On a beam whose reach was already scaled.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGTunedBeamComponent : Component;
