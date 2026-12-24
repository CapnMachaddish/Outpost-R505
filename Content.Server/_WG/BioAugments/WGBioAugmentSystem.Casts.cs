using System.Numerics;
using Content.Shared._WG.RMCCore.Tether;
using Content.Shared._WG.RMCCore.Deafness;
using Content.Shared._WG.RMCCore.Stun;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Eye.Blinding.Systems;
using Content.Shared.StatusEffect;
using Content.Shared.Projectiles;
using Content.Shared.Stunnable;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Shared._Onyx.Wounds;
using Content.Server.Weapons.Ranged.Systems;
using Content.Shared._WG.BioAugments;
using Content.Shared.Actions;
using Content.Shared.Buckle.Components;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Components;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Spawners;

namespace Content.Server._WG.BioAugments;

/// <summary>A stationary acid pool or a scald that travels with its victim.</summary>
[RegisterComponent]
public sealed partial class WGBioSecretionComponent : Component
{
    public EntityUid Source;
    public int Damage;
    public int Pulses;
    public bool Pool;
    public EntityUid? Splatter;
    public TimeSpan NextPulse;
}

/// <summary>Stores the caster and damage on a marked tile until its warning expires.</summary>
[RegisterComponent]
public sealed partial class WGBioRuptureComponent : Component
{
    public EntityUid Source;
    public int Damage;
}

/// <summary>Blindness duration fixed when the glob leaves its source.</summary>
[RegisterComponent]
public sealed partial class WGChimeraBileComponent : Component
{
    public TimeSpan Duration;
}

/// <summary>Weapon and participants marked by the barbed tendon until it retracts.</summary>
[RegisterComponent]
public sealed partial class WGChimeraSnatchComponent : Component
{
    public EntityUid Source;
    public EntityUid Target;
    public EntityUid Weapon;
}

public sealed partial class WGBioAugmentSystem
{
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private StatusEffectsSystem _status = default!;
    [Dependency] private SharedDeafnessSystem _deafness = default!;
    [Dependency] private RMCDazedSystem _daze = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private BloodstreamSystem _blood = default!;
    [Dependency] private GunSystem _gun = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private WGBioSwarmSystem _swarm = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;

    private const string Spines = "WGSpineGlands";
    private const string Tendril = "WGAbductingTendril";

    /// <summary>Charge only after the action system validates access and the mutation accepts the target.</summary>
    private bool Spend(Entity<WGBioHostComponent> ent, BaseActionEvent args, float doses, string power,
        Func<bool>? apply = null, string? sound = null, bool showCast = true)
    {
        var state = ent.Comp.Reserve;
        var cost = (int) (doses * WGBioReserve.Units);
        if (state.Fuel < cost)
        {
            _popup.PopupEntity(Loc.GetString("wg-bio-insufficient"), ent, ent);
            return false;
        }

        if (apply != null && !apply())
            return false;

        args.Handled = true;
        var before = state.Fuel;
        state.Fuel -= cost;
        WarnDepletion(ent, before, state.Fuel);
        Refresh(ent, ent.Comp);
        if (showCast)
            ShowCast(ent, power);
        _audio.PlayPvs(new SoundPathSpecifier($"/Audio/_WG/BioAugments/{(sound ?? power).ToLowerInvariant()}.ogg"), ent);
        return true;
    }

    private void OnSpines(Entity<WGBioHostComponent> ent, ref WGBioSpinesEvent args)
    {
        var stage = ActiveStage(ent, Spines);
        if (args.Handled || stage == 0 || _containers.IsEntityInContainer(ent.Owner))
            return;

        if (_swarm.Covered(ent))
        {
            _popup.PopupEntity(Loc.GetString("wg-bio-shrouded"), ent, ent);
            return;
        }

        var origin = _transform.GetMapCoordinates(ent);
        var offset = _transform.ToMapCoordinates(args.Target).Position - origin.Position;
        var range = 3 + 2 * stage;
        if (offset.LengthSquared() < 0.01f || offset.LengthSquared() > range * range ||
            !Spend(ent, args, stage * 0.5f, "Spines"))
            return;

        const float speed = 18f;
        for (var i = 0; i < 2; i++)
        {
            var barb = Spawn("WGBioBarb", origin);
            Comp<TimedDespawnComponent>(barb).Lifetime = range / speed;
            Comp<ProjectileComponent>(barb).Damage.DamageDict["Piercing"] = FixedPoint2.New(17.5f + 2.5f * stage);
            var angle = Angle.FromDegrees(i == 0 ? -1 : 1);
            _gun.ShootProjectile(barb, angle.RotateVec(offset), default, ent, ent, speed);
        }
    }

    private void OnTendril(Entity<WGBioHostComponent> ent, ref WGBioTendrilEvent args)
    {
        var target = args.Target;
        var stage = ActiveStage(ent, Tendril);
        if (args.Handled || stage == 0 || target == ent.Owner || !HasComp<MobStateComponent>(target) ||
            _mobs.IsDead(target) || Transform(target).Anchored || HasComp<ThrownItemComponent>(target) ||
            CompOrNull<BuckleComponent>(target) is { Buckled: true })
            return;

        var offset = _transform.GetWorldPosition(ent) - _transform.GetWorldPosition(target);
        var distance = offset.Length();
        if (distance <= 1f || distance > 2 + 2 * stage || !Spend(ent, args, 2, "Tendril"))
            return;

        var hook = SpawnAttachedTo("WGBioTether", new EntityCoordinates(target, Vector2.Zero));
        var tether = Comp<RMCTetherComponent>(hook);
        tether.TetherOrigin = ent.Owner;
        Dirty(hook, tether);
        _stun.TryKnockdown(target, TimeSpan.FromSeconds(0.5 + 0.5 * stage), true);
        _throwing.TryThrow(target, offset * ((distance - 0.8f) / distance), 12f, ent, pushbackRatio: 0f,
            compensateFriction: true, recoil: false, animated: false, playSound: false, doSpin: false);
    }

    private void OnTransfusion(Entity<WGBioHostComponent> ent, ref WGBioTransfusionEvent args)
    {
        var target = args.Target;
        var stage = ActiveStage(ent, "WGSymbioticTransfusion");
        if (args.Handled || stage == 0)
            return;

        if (target == ent.Owner || !TryComp<BloodstreamComponent>(target, out var blood) ||
            !HasComp<MobStateComponent>(target) || _mobs.IsDead(target) || !HasComp<DamageableComponent>(target))
        {
            _popup.PopupEntity(Loc.GetString("wg-bio-transfusion-invalid"), ent, ent);
            return;
        }

        if (!Spend(ent, args, 3, "Transfusion", () => Transfuse(ent, target, blood, stage)))
            return;

        _popup.PopupEntity(Loc.GetString("wg-bio-transfusion-sent", ("patient", target)), ent, ent);
        _popup.PopupEntity(Loc.GetString("wg-bio-transfusion-received"), target, target);
    }

    /// <summary>Treat open wounds independently of part damage and replenish the patient's own blood type.</summary>
    private bool Transfuse(EntityUid user, EntityUid target, BloodstreamComponent blood, int stage)
    {
        var budget = FixedPoint2.New(6 + 6 * stage);
        var heal = new DamageSpecifier();
        var treated = false;
        foreach (var type in Physical)
        {
            heal.DamageDict[type] = -budget;
            treated |= _stasis.CloseWounds(target, type, budget) < budget;
        }

        if (HasComp<WoundHostComponent>(target))
            treated |= _routing.TryApplyDamage(target, heal, origin: user, ignoreResistances: true, healWounds: false);
        else
            treated |= _damage.TryChangeDamage(target, heal, ignoreResistances: true, origin: user) is { Empty: false };

        if (_solutions.ResolveSolution(target, blood.BloodSolutionName, ref blood.BloodSolution, out var solution)
            && solution.AvailableVolume > 0)
            treated |= _blood.TryModifyBloodLevel(target, FixedPoint2.Min(solution.AvailableVolume, 15 * stage), blood);

        if (!treated)
            _popup.PopupEntity(Loc.GetString("wg-bio-transfusion-healthy"), user, user);
        return treated;
    }

    private void OnShroud(Entity<WGBioHostComponent> ent, ref WGBioShroudEvent args)
    {
        var stage = ActiveStage(ent, "WGAmberShroud");
        if (args.Handled || stage == 0 || !Spend(ent, args, 4, "Shroud"))
            return;

        var cloud = Spawn("WGBioShroud", _transform.ToMapCoordinates(args.Target));
        Comp<TimedDespawnComponent>(cloud).Lifetime = 3 + 3 * stage;
    }

    private void OnAcid(Entity<WGBioHostComponent> ent, ref WGBioAcidEvent args)
    {
        var stage = ActiveStage(ent, "WGCorrosiveSecretion");
        if (args.Handled || stage == 0 || _containers.IsEntityInContainer(ent.Owner) || !Spend(ent, args, 2, "Acid"))
            return;

        var pool = Spawn("WGBioPool", _transform.ToMapCoordinates(args.Target));
        var acid = AddComp<WGBioSecretionComponent>(pool);
        acid.Source = ent;
        acid.Pool = true;
        acid.Damage = 1 + stage;
        acid.Pulses = 16;
        acid.NextPulse = _time.CurTime;
    }

    /// <summary>A grounded spring follows the ordinary throw path and collides with obstacles.</summary>
    private void OnPounce(Entity<WGBioHostComponent> ent, ref WGChimeraPounceEvent args)
    {
        var transform = Transform(ent);
        if (args.Handled || ent.Comp.MoltUntil <= _time.CurTime || ActiveStage(ent, Molt) == 0 ||
            !HasComp<WGChimeraMoltComponent>(ent) || transform.Anchored || HasComp<ThrownItemComponent>(ent) ||
            _containers.IsEntityInContainer(ent.Owner) || CompOrNull<BuckleComponent>(ent) is { Buckled: true } ||
            transform.GridUid is not { } grid || _transform.GetGrid(args.Target) != grid ||
            !TryChimeraFloor(grid, args.Target, out var center, CollisionGroup.MobMask) ||
            !_interaction.InRangeUnobstructed(ent.Owner, center, 5f))
            return;

        var offset = _transform.ToMapCoordinates(center).Position - _transform.GetWorldPosition(ent);
        if (offset.LengthSquared() is < 0.25f or > 25f)
            return;

        _throwing.TryThrow(ent.Owner, offset, 13f, pushbackRatio: 0f, compensateFriction: true,
            recoil: false, animated: false, doSpin: false);
        if (!HasComp<ThrownItemComponent>(ent))
            return;

        args.Handled = true;
        var rush = SpawnAttachedTo("WGBioRush", new EntityCoordinates(ent.Owner, Vector2.Zero));
        Comp<TimedDespawnComponent>(rush).Lifetime = 0.45f;
    }

    /// <summary>Fire a dodgeable glob with no direct injury or permanent eye damage.</summary>
    private void OnBile(Entity<WGBioHostComponent> ent, ref WGChimeraBileEvent args)
    {
        var stage = ActiveStage(ent, "WGChimeraBile");
        if (args.Handled || stage == 0 || _swarm.Covered(ent) || _containers.IsEntityInContainer(ent.Owner))
            return;

        var origin = _transform.GetMapCoordinates(ent);
        var target = _transform.ToMapCoordinates(args.Target);
        var offset = target.Position - origin.Position;
        if (origin.MapId != target.MapId || offset.LengthSquared() is < 0.01f or > 36f ||
            !Spend(ent, args, 3, "Acid", showCast: false))
            return;

        var glob = Spawn("WGChimeraBileGlob", origin);
        Comp<WGChimeraBileComponent>(glob).Duration = TimeSpan.FromSeconds(0.5 + 0.5 * stage);
        _gun.ShootProjectile(glob, offset, default, ent, ent, 12f);
    }

    private void OnBileHit(Entity<WGChimeraBileComponent> ent, ref ProjectileHitEvent args)
    {
        var target = args.Target;
        if (args.Handled || target == args.Shooter || !TryComp<BlindableComponent>(target, out var eyes) ||
            eyes.IsBlind || _mobs.IsDead(target))
            return;

        var protection = new GetEyeProtectionEvent();
        RaiseLocalEvent(target, protection);
        var duration = ent.Comp.Duration - protection.Protection;
        if (duration <= TimeSpan.Zero || !_status.TryAddStatusEffect<TemporaryBlindnessComponent>(
                target, TemporaryBlindnessSystem.BlindingStatusEffect, duration, true))
            return;

        var splash = SpawnAttachedTo("WGChimeraBileSplash", new EntityCoordinates(target, Vector2.Zero));
        Comp<TimedDespawnComponent>(splash).Lifetime = (float) duration.TotalSeconds;
        _popup.PopupEntity(Loc.GetString("wg-chimera-bile-hit"), target, target);
    }

    /// <summary>Disorient exposed listeners without paralysis or knockdown.</summary>
    private void OnShriek(Entity<WGBioHostComponent> ent, ref WGChimeraShriekEvent args)
    {
        var stage = ActiveStage(ent, "WGChimeraShriek");
        if (args.Handled || stage == 0 || _containers.IsEntityInContainer(ent.Owner) ||
            !Spend(ent, args, 5, "Shriek", sound: "Boil"))
            return;

        var duration = TimeSpan.FromSeconds(1 + stage);
        foreach (var target in Exposed(_transform.GetMapCoordinates(ent), 4f))
        {
            if (target == ent.Owner || _containers.IsEntityInContainer(target) ||
                _deafness.HasEarProtection(target) || HasComp<DeafComponent>(target))
                continue;

            _daze.TryDaze(target, duration, stutter: true);
        }
    }

    private const string ArmBlade = "WGChimeraMantle";
    private const int BladeSecondsPerUnit = 15;
    private const string Snatch = "WGChimeraMarrow";

    /// <summary>Retract the host's own blade from either hand and restore the idle rate.</summary>
    internal bool RetractBlade(EntityUid body, EntityUid item)
    {
        if (!TryComp<WGBioHostComponent>(body, out var host) || host.ArmBlade != item)
            return false;

        host.ArmBlade = null;
        QueueDel(item);
        Refresh(body, host);
        return true;
    }

    /// <summary>Charge only for deployed time, independently of the 30-second DNA upkeep.</summary>
    private void SustainBlade(EntityUid uid, WGBioHostComponent host, EntityUid blade, TimeSpan now)
    {
        if (!Exists(blade) || !_hands.IsHolding(uid, blade) || ActiveStage((uid, host), ArmBlade) == 0)
        {
            RetractBlade(uid, blade);
            return;
        }

        if (now < host.NextBladeTick)
            return;

        var seconds = 1 + (int) (now - host.NextBladeTick).TotalSeconds;
        host.NextBladeTick += TimeSpan.FromSeconds(seconds);
        var before = host.Reserve.Fuel;
        host.Reserve.Fuel = Math.Max(0, before - seconds * (WGBioReserve.Units / BladeSecondsPerUnit));
        WarnDepletion(uid, before, host.Reserve.Fuel);
        if (host.Reserve.Fuel == 0)
        {
            RetractBlade(uid, blade);
            return;
        }

        var status = Comp<WGBioStatusComponent>(uid);
        status.State = host.Reserve.Pack();
        Dirty(uid, status);
    }

    /// <summary>Toggle the blade without requiring its hand to be selected for retraction.</summary>
    private void OnArmBlade(Entity<WGBioHostComponent> ent, ref WGChimeraArmBladeEvent args)
    {
        var stage = ActiveStage(ent, ArmBlade);
        if (args.Handled || stage == 0 || _containers.IsEntityInContainer(ent.Owner))
            return;

        if (ent.Comp.ArmBlade is { } deployed)
        {
            args.Handled = RetractBlade(ent.Owner, deployed);
            return;
        }

        if (!FreeHand(ent.Owner))
            return;

        if (ent.Comp.Reserve.Fuel <= WGBioReserve.Units)
        {
            _popup.PopupEntity(Loc.GetString("wg-chimera-blade-low"), ent, ent);
            return;
        }

        Spend(ent, args, 1, "Spines", Grow, showCast: false);

        bool Grow()
        {
            var blade = SpawnAttachedTo("WGChimeraArmBlade", Transform(ent).Coordinates);
            var melee = Comp<MeleeWeaponComponent>(blade);
            melee.Damage.DamageDict["Slash"] += FixedPoint2.New((stage - 1) * 2);
            Dirty(blade, melee);
            if (!_hands.TryPickup(ent.Owner, blade, animate: false))
            {
                Del(blade);
                return false;
            }

            ent.Comp.ArmBlade = blade;
            ent.Comp.NextBladeTick = _time.CurTime + TimeSpan.FromSeconds(1);
            return true;
        }
    }

    private bool FreeHand(EntityUid user)
    {
        if (HasComp<HandsComponent>(user) && _hands.GetActiveHand(user) is { HeldEntity: null })
            return true;

        _popup.PopupEntity(Loc.GetString("wg-chimera-empty-hand"), user, user);
        return false;
    }

    /// <summary>Track the exact weapon during the windup so swapping hands can break the grip.</summary>
    private void OnSnatch(Entity<WGBioHostComponent> ent, ref WGChimeraSnatchEvent args)
    {
        var stage = ActiveStage(ent, Snatch);
        var target = args.Target;
        if (args.Handled || stage == 0 || target == ent.Owner || !FreeHand(ent.Owner) ||
            !CanReachWeapon(ent.Owner, target, stage))
            return;

        if (_hands.GetActiveItem(target) is not { } weapon || !CanSnatch(target, weapon))
        {
            _popup.PopupEntity(Loc.GetString("wg-chimera-no-weapon"), ent, ent);
            return;
        }

        if (ent.Comp.Reserve.Fuel <= 3 * WGBioReserve.Units)
        {
            _popup.PopupEntity(Loc.GetString("wg-chimera-snatch-low"), ent, ent);
            return;
        }

        if (!Spend(ent, args, 3, "Tendril", showCast: false))
            return;

        var hook = SpawnAttachedTo("WGChimeraTendonHook", new EntityCoordinates(target, Vector2.Zero));
        var strand = Comp<RMCTetherComponent>(hook);
        strand.TetherOrigin = ent.Owner;
        Dirty(hook, strand);
        var grip = AddComp<WGChimeraSnatchComponent>(hook);
        grip.Source = ent.Owner;
        grip.Target = target;
        grip.Weapon = weapon;
        _popup.PopupEntity(Loc.GetString("wg-chimera-snagged"), target, target);
    }

    private bool CanReachWeapon(EntityUid user, EntityUid target, int stage) =>
        HasComp<HandsComponent>(target) && _mobs.IsAlive(target) &&
        !_containers.IsEntityInContainer(user) && !_containers.IsEntityInContainer(target) &&
        _interaction.InRangeUnobstructed(user, target, stage + 3);

    private bool CanSnatch(EntityUid target, EntityUid weapon) =>
        !HasComp<VirtualItemComponent>(weapon) && !HasComp<UnremoveableComponent>(weapon) &&
        (HasComp<GunComponent>(weapon) || HasComp<MeleeWeaponComponent>(weapon)) &&
        _hands.CanDrop(target, weapon);

    /// <summary>Move the original weapon between hands in one pickup. A failed transfer leaves it with its owner.</summary>
    private void OnSnatchImpact(Entity<WGChimeraSnatchComponent> ent, ref TimedDespawnEvent args)
    {
        var grip = ent.Comp;
        var user = grip.Source;
        if (!TryComp<WGBioHostComponent>(user, out var host) || TerminatingOrDeleted(user))
            return;

        var stage = ActiveStage((user, host), Snatch);
        if (stage == 0 || !CanReachWeapon(user, grip.Target, stage) ||
            _hands.GetActiveItem(grip.Target) != grip.Weapon || !CanSnatch(grip.Target, grip.Weapon) ||
            !HasComp<HandsComponent>(user) || _hands.GetActiveHand(user) is not { HeldEntity: null } ||
            !_hands.TryPickup(user, grip.Weapon))
        {
            _popup.PopupEntity(Loc.GetString("wg-chimera-snatch-missed"), user, user);
            return;
        }

        _popup.PopupEntity(Loc.GetString("wg-chimera-snatch-hit", ("weapon", grip.Weapon)), user, user);
    }

    /// <summary>Grow a short line perpendicular to the cast. Never wall in an occupied or hidden tile.</summary>
    private void OnRampart(Entity<WGBioHostComponent> ent, ref WGRibRampartEvent args)
    {
        var stage = ActiveStage(ent, "WGChimeraCarapace");
        if (args.Handled || stage == 0 || _containers.IsEntityInContainer(ent.Owner) ||
            Transform(ent).GridUid is not { } grid || _transform.GetGrid(args.Target) != grid ||
            !TryComp<MapGridComponent>(grid, out var map))
            return;

        var tile = _map.TileIndicesFor(grid, map, args.Target);
        var offset = tile - _map.TileIndicesFor(grid, map, Transform(ent).Coordinates);
        var across = Math.Abs(offset.X) >= Math.Abs(offset.Y) ? new Vector2i(0, 1) : new Vector2i(1, 0);
        var sections = new List<EntityCoordinates>(3);
        foreach (var index in new[] { tile, tile - across, tile + across })
        {
            var point = _map.GridTileToLocal(grid, map, index);
            if (!TryChimeraFloor(grid, point, out _, CollisionGroup.MobMask) ||
                !_interaction.InRangeUnobstructed(ent.Owner, point, 5f) ||
                _lookup.GetEntitiesInRange<MobStateComponent>(point, 0.5f).Count > 0)
            {
                if (index != tile)
                    continue;

                _popup.PopupEntity(Loc.GetString("wg-chimera-rampart-blocked"), ent, ent);
                return;
            }

            sections.Add(point);
        }

        if (!Spend(ent, args, 6, "Rampart", sound: "Spines"))
            return;

        foreach (var point in sections)
        {
            var ribs = SpawnAttachedTo("WGChimeraRibs", point);
            Comp<TimedDespawnComponent>(ribs).Lifetime = 2 + 2 * stage;
        }
    }

    /// <summary>Find a real floor tile with enough space for the selected growth.</summary>
    private bool TryChimeraFloor(EntityUid grid, EntityCoordinates target, out EntityCoordinates center,
        CollisionGroup mask = CollisionGroup.Impassable)
    {
        center = default;
        if (!TryComp<MapGridComponent>(grid, out var map) ||
            !_map.TryGetTileRef(grid, map, target, out var tile) ||
            _turf.IsSpace(tile) || _turf.IsTileBlocked(tile, mask))
            return false;

        center = _map.GridTileToLocal(grid, map, tile.GridIndices);
        return true;
    }

    /// <summary>Snap to a visible floor tile so the warning stays with a moving grid.</summary>
    private void OnRupture(Entity<WGBioHostComponent> ent, ref WGBioRuptureEvent args)
    {
        var stage = ActiveStage(ent, "WGChimeraRupture");
        if (args.Handled || stage == 0)
            return;

        if (_transform.GetGrid(args.Target) is not { } grid || Transform(ent).GridUid != grid ||
            !TryChimeraFloor(grid, args.Target, out var center))
        {
            _popup.PopupEntity(Loc.GetString("wg-chimera-rupture-floor"), ent, ent);
            return;
        }

        if (!_interaction.InRangeUnobstructed(ent.Owner, center, 6f) ||
            !Spend(ent, args, 4, "Rupture", sound: "Tendril"))
            return;

        var marker = SpawnAttachedTo("WGChimeraRuptureWarning", center);
        var strike = AddComp<WGBioRuptureComponent>(marker);
        strike.Source = ent;
        strike.Damage = 10 + 10 * stage;
    }

    /// <summary>Resolve cover and victims only when the warning ends. The caster alone is immune.</summary>
    private void OnRuptureImpact(Entity<WGBioRuptureComponent> ent, ref TimedDespawnEvent args)
    {
        var transform = Transform(ent);
        if (!transform.Anchored || transform.GridUid is not { } grid ||
            !TryChimeraFloor(grid, transform.Coordinates, out _))
            return;

        SpawnAttachedTo("WGChimeraRuptureStrike", transform.Coordinates);
        _audio.PlayPvs(new SoundCollectionSpecifier("WGFleshPustuleBurst"), transform.Coordinates);
        var damage = new DamageSpecifier();
        damage.DamageDict["Piercing"] = FixedPoint2.New(ent.Comp.Damage);
        EntityUid? source = Exists(ent.Comp.Source) ? ent.Comp.Source : null;
        foreach (var target in Exposed(_transform.GetMapCoordinates(ent), 1.5f))
        {
            if (target != source && Transform(target).GridUid == grid)
                _damage.TryChangeDamage(target, damage, origin: source);
        }
    }

    private void OnBoil(Entity<WGBioHostComponent> ent, ref WGBioBoilEvent args)
    {
        var stage = ActiveStage(ent, "WGBloodBoil");
        if (args.Handled || stage == 0 || _containers.IsEntityInContainer(ent.Owner) || !Spend(ent, args, 4, "Boil"))
            return;

        var center = _transform.ToMapCoordinates(args.Target);
        var damage = 4 + 2 * stage;
        foreach (var target in Exposed(center, 2f))
        {
            if (target == ent.Owner || !HasComp<BloodstreamComponent>(target))
                continue;

            var scald = EnsureComp<WGBioSecretionComponent>(target);
            if (scald.Pulses > 0 && scald.Damage > damage)
                continue;

            if (!Exists(scald.Splatter))
                scald.Splatter = SpawnAttachedTo("WGBioScald", new EntityCoordinates(target, Vector2.Zero));

            scald.Source = ent;
            scald.Damage = damage;
            if (scald.Pulses == 0)
                scald.NextPulse = _time.CurTime + TimeSpan.FromSeconds(1);
            scald.Pulses = 6;
            _popup.PopupEntity(Loc.GetString("wg-bio-boiling"), target, target);
        }
    }

    /// <summary>The same splatter stays attached across refreshes until the last pulse.</summary>
    private void OnSecretionShutdown(Entity<WGBioSecretionComponent> ent, ref ComponentShutdown args)
    {
        QueueDel(ent.Comp.Splatter);
    }

    /// <summary>Exclude dead creatures and bodies behind walls from area effects.</summary>
    private IEnumerable<EntityUid> Exposed(MapCoordinates center, float range)
    {
        foreach (var target in _lookup.GetEntitiesInRange<MobStateComponent>(center, range))
        {
            if (!_mobs.IsDead(target.Owner) && _interaction.InRangeUnobstructed(center, target.Owner, range))
                yield return target.Owner;
        }
    }

    /// <summary>Acid checks occupancy four times a second. Blood boil stays on one victim.</summary>
    private void UpdateSecretions(TimeSpan now)
    {
        var query = EntityQueryEnumerator<WGBioSecretionComponent>();
        while (query.MoveNext(out var uid, out var effect))
        {
            if (effect.Pulses == 0 || effect.NextPulse > now)
                continue;

            effect.NextPulse += TimeSpan.FromSeconds(effect.Pool ? 0.25 : 1);
            var damage = new DamageSpecifier();
            damage.DamageDict[effect.Pool ? "Caustic" : "Heat"] = FixedPoint2.New(effect.Damage);
            EntityUid? source = Exists(effect.Source) ? effect.Source : null;
            if (effect.Pool)
            {
                foreach (var target in Exposed(_transform.GetMapCoordinates(uid), 1.5f))
                {
                    _damage.TryChangeDamage(target, damage, origin: source);
                    // Refresh only the duration. Extra multipliers would stack on every pulse.
                    _stun.TrySlowdown(target, TimeSpan.FromSeconds(0.35), true);
                }
            }
            else if (!_mobs.IsDead(uid))
                _damage.TryChangeDamage(uid, damage, origin: source);

            if (--effect.Pulses == 0)
                RemCompDeferred<WGBioSecretionComponent>(uid);
        }
    }
}
