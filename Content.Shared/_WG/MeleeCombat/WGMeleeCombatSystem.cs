using System.Numerics;
using Content.Shared._Goobstation.Weapons.Multihit;
using Content.Shared._Mono.Claws;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.CharacterSize;
using Content.Shared._WG.RaceOni.Feats;
using Content.Shared._WG.RaceOni.Tripod;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.NPC;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.Gravity;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Components;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Input;
using Robust.Shared.Input.Binding;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared._WG.MeleeCombat;

/// <summary>
/// Stamina-driven, deterministic melee: guard and parry, deflections, dodges, telegraphed heavy blows, attack modes,
/// feints and clashes. Every number is read through <see cref="WGMeleeStatEvent"/>; no outcome is rolled.
/// </summary>
public sealed partial class WGMeleeCombatSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MovementSpeedModifierSystem _movementSpeed = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private SharedCombatModeSystem _combatMode = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedItemSystem _item = default!;
    [Dependency] private SharedMeleeWeaponSystem _melee = default!;
    [Dependency] private SharedMoverController _mover = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private RotateToFaceSystem _rotateToFace = default!;
    [Dependency] private SharedCharacterSizeSystem _size = default!;
    [Dependency] private StaminaSystem _stamina = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private ThrowingSystem _throwing = default!;

    private static readonly ProtoId<WGMeleeTuningPrototype> DefaultTuning = "WGMeleeDefault";
    private const string StructuralDamage = "Structural";

    private static readonly SoundSpecifier GuardSound = new SoundPathSpecifier("/Audio/Weapons/block_metal1.ogg",
        AudioParams.Default.WithVariation(0.1f));
    private static readonly SoundSpecifier ParrySound = new SoundPathSpecifier("/Audio/Effects/clang.ogg",
        AudioParams.Default.WithVariation(0.05f));
    private static readonly SoundSpecifier ClashSound = new SoundPathSpecifier("/Audio/_WG/Barricades/metalhit.ogg",
        AudioParams.Default.WithVolume(4f));
    private static readonly SoundSpecifier WindupSound = new SoundPathSpecifier("/Audio/Effects/thudswoosh.ogg",
        AudioParams.Default.WithVariation(0.1f).WithVolume(-2f));
    private static readonly SoundSpecifier FeintSound = new SoundPathSpecifier("/Audio/Weapons/punchmiss.ogg",
        AudioParams.Default.WithVariation(0.1f));
    private static readonly SoundSpecifier DodgeSound = new SoundPathSpecifier("/Audio/Effects/thudswoosh.ogg",
        AudioParams.Default.WithPitchScale(1.4f).WithVolume(-4f));
    /// <summary>Heard by everyone nearby when a heavy windup commits: from here a jab no longer stops it.</summary>
    private static readonly SoundSpecifier CommitSound = new SoundPathSpecifier("/Audio/Effects/metal_scrape1.ogg",
        AudioParams.Default.WithPitchScale(1.3f).WithVolume(-4f));
    /// <summary>Heard only by the fighter whose dodge or parry wasn't ready, so the press doesn't feel dropped.</summary>
    private static readonly SoundSpecifier NotReadySound = new SoundPathSpecifier("/Audio/Machines/button.ogg",
        AudioParams.Default.WithVolume(-8f).WithPitchScale(1.3f));

    /// <summary>Tiles behind a body its front cone is measured from, so a foe pressed against it still counts as in front.</summary>
    private const float ConeSetback = 0.3f;

    /// <summary>MouseRotator's own turn speed: no cap.</summary>
    private const double FreeTurnSpeed = float.MaxValue;

    /// <summary>Width, in degrees, of the cone around its facing a released heavy may aim into; slack for network lag.</summary>
    private const float HeavyAimArc = 90f;

    /// <summary>Width, in degrees, of the cone around its facing an NPC's light blow may land in.</summary>
    private const float NpcSwingArc = 90f;

    /// <summary>Seconds between stamina ticks while holding guard, so a held guard doesn't dirty stamina every tick.</summary>
    private const float HoldDrainInterval = 0.25f;

    /// <summary>How long after a released heavy a multihit follow-up still counts as part of it; multihit waits 0.25 s a blade.</summary>
    private static readonly TimeSpan FollowUpWindow = TimeSpan.FromSeconds(1);

    /// <summary>Steps of the stamina bar a fighter's tired speed moves in, so it refreshes now and then, not every tick.</summary>
    public const int WindedSteps = 20;

    /// <summary>Ticks between two looks at the stamina of a body that isn't fighting: a tenth of a second.</summary>
    private const int IdleTicks = 3;

    /// <summary>How long after its last blow, dodge or guard a body still counts as fighting.</summary>
    private static readonly TimeSpan RecentExertion = TimeSpan.FromSeconds(5);

    private float _holdDrainAccumulator;

    /// <summary>On the server, the bodies looked at on the ticks between two walks of them all.</summary>
    private readonly HashSet<EntityUid> _busy = new();
    private readonly List<EntityUid> _busyNow = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeAllEvent<WGHeavyWindupStartEvent>(OnWindupStart);
        SubscribeAllEvent<WGCycleMeleeModeEvent>(OnCycleModeRequest);

        SubscribeLocalEvent<WGMeleeCombatantComponent, RefreshMovementSpeedModifiersEvent>(OnCombatantSpeed);
        // After the claws add their damage to the fists, so a mode converts and scales it too.
        SubscribeLocalEvent<WGMeleeCombatantComponent, GetMeleeDamageEvent>(OnGetMeleeDamage,
            after: [typeof(SharedClawsSystem)]);
        // Ahead of Wolfmed's routing, which reads the armour penetration this adds.
        SubscribeLocalEvent<WGMeleeCombatantComponent, BeforeDamageChangedEvent>(OnBeforeDamage,
            before: [typeof(WoundDamageRoutingSystem)]);
        SubscribeLocalEvent<WGMeleeCombatantComponent, WolfmedWoundRuleAttemptEvent>(OnWoundRuleAttempt);

        SubscribeLocalEvent<WGMeleeStatusComponent, RefreshMovementSpeedModifiersEvent>(OnStatusSpeed);
        SubscribeLocalEvent<WGMeleeStatusComponent, AttackAttemptEvent>(OnStatusAttackAttempt);
        SubscribeLocalEvent<WGMeleeStatusComponent, ShotAttemptedEvent>(OnStatusShotAttempt);
        SubscribeLocalEvent<WGMeleeStatusComponent, AttackedEvent>(OnStatusAttacked);

        SubscribeLocalEvent<WGMeleeCombatantComponent, ShotAttemptedEvent>(OnCombatantShotAttempt);
        SubscribeLocalEvent<GunComponent, QueryFireRateMultiplierEvent>(OnGunQueryFireRate);

        SubscribeLocalEvent<MeleeWeaponComponent, ExaminedEvent>(OnWeaponExamined);

        CommandBinds.Builder
            .Bind(WGMeleeKeys.WGMeleeGuard, new MeleeKeyHandler(this, MeleeKey.Guard))
            .Bind(WGMeleeKeys.WGMeleeDodge, new MeleeKeyHandler(this, MeleeKey.Dodge))
            .Bind(WGMeleeKeys.WGMeleeCycleMode, new MeleeKeyHandler(this, MeleeKey.CycleMode))
            .Register<WGMeleeCombatSystem>();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        CommandBinds.Unregister<WGMeleeCombatSystem>();
    }

    #region Stats

    /// <summary>A melee number for a body and the weapon it uses, after every modifier has had its say.</summary>
    public float Stat(EntityUid user, EntityUid? weapon, WGMeleeStat stat)
    {
        var tuning = TryComp<WGMeleeCombatantComponent>(user, out var combatant) ? combatant.Tuning : DefaultTuning;
        var value = 0f;
        if (_proto.TryIndex(tuning, out var proto))
            proto.Stats.TryGetValue(stat, out value);

        // The body's own numbers, the weapon's, then anything else in hand that changes its holder's.
        if (weapon != user && TryComp<WGMeleeStatModifiersComponent>(user, out var body))
            value = body.Apply(stat, value);
        if (weapon is { } swung && TryComp<WGMeleeStatModifiersComponent>(swung, out var own))
            value = own.Apply(stat, value);
        foreach (var item in _hands.EnumerateHeld(user))
        {
            if (item != weapon && TryComp<WGMeleeStatModifiersComponent>(item, out var offhand) && offhand.Offhand)
                value = offhand.Apply(stat, value);
        }

        if (stat is WGMeleeStat.GuardArc or WGMeleeStat.GuardStaminaRatio or WGMeleeStat.LightGuardShare &&
            HeldShield(user) is { } shield)
        {
            value = stat == WGMeleeStat.GuardArc
                ? value + Stat(user, shield, WGMeleeStat.ShieldGuardArc)
                : value * Stat(user, shield, WGMeleeStat.ShieldGuardCost);
        }

        var ev = new WGMeleeStatEvent(stat, user, weapon, value);
        if (weapon is { } held && held != user)
            RaiseLocalEvent(held, ref ev);
        RaiseLocalEvent(user, ref ev);
        return ev.Value;
    }

    private TimeSpan Seconds(EntityUid user, EntityUid? weapon, WGMeleeStat stat)
    {
        return TimeSpan.FromSeconds(MathF.Max(Stat(user, weapon, stat), 0f));
    }

    #endregion

    #region Status

    private WGMeleeStatusComponent Status(EntityUid uid)
    {
        return EnsureComp<WGMeleeStatusComponent>(uid);
    }

    public bool IsExposed(EntityUid uid)
    {
        return TryComp<WGMeleeStatusComponent>(uid, out var status) && _timing.CurTime < status.ExposedUntil;
    }

    public bool IsVulnerable(EntityUid uid)
    {
        return TryComp<WGMeleeStatusComponent>(uid, out var status) && _timing.CurTime < status.VulnerableUntil;
    }

    public bool IsAttackLocked(EntityUid uid)
    {
        return TryComp<WGMeleeStatusComponent>(uid, out var status) && _timing.CurTime < status.AttackLockUntil;
    }

    /// <summary>Leaves a body open: blows on it hit harder, it can't guard, and it moves slower.</summary>
    public void Expose(EntityUid uid, EntityUid? weapon, TimeSpan duration)
    {
        var status = Status(uid);
        var until = _timing.CurTime + duration;
        if (until > status.ExposedUntil)
            status.ExposedUntil = until;
        status.ExposedBonus = Stat(uid, weapon, WGMeleeStat.ExposedDamageBonus);
        Slow(uid, status, Stat(uid, weapon, WGMeleeStat.ExposedSpeed), duration);
        Dirty(uid, status);
        LowerGuard(uid);
    }

    /// <summary>Ends a body's exposure early: it can guard again and blows no longer hit it harder.</summary>
    public void EndExposure(EntityUid uid)
    {
        if (!TryComp<WGMeleeStatusComponent>(uid, out var status) || _timing.CurTime >= status.ExposedUntil)
            return;

        status.ExposedUntil = _timing.CurTime;
        status.SlowUntil = _timing.CurTime;
        Dirty(uid, status);
    }

    public void LockAttacks(EntityUid uid, TimeSpan duration)
    {
        var status = Status(uid);
        var until = _timing.CurTime + duration;
        if (until <= status.AttackLockUntil)
            return;

        status.AttackLockUntil = until;
        status.AttackLockedTick = _timing.CurTick;
        Dirty(uid, status);
    }

    private void Slow(EntityUid uid, WGMeleeStatusComponent status, float factor, TimeSpan duration)
    {
        var until = _timing.CurTime + duration;
        if (until > status.SlowUntil)
            status.SlowUntil = until;
        status.SlowFactor = Math.Clamp(factor, 0f, 1f);
        status.WasSlowed = true;
        _movementSpeed.RefreshMovementSpeedModifiers(uid);
    }

    private void OnStatusSpeed(Entity<WGMeleeStatusComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (_timing.CurTime < ent.Comp.SlowUntil)
            args.ModifySpeed(ent.Comp.SlowFactor, ent.Comp.SlowFactor);
    }

    private void OnStatusAttackAttempt(EntityUid uid, WGMeleeStatusComponent status, AttackAttemptEvent args)
    {
        if (_timing.CurTime >= status.AttackLockUntil)
            return;

        // Let an in-flight heavy cleave finish resolving against its remaining targets on the tick a deflection locked it.
        if (args.Target != null && status.AttackLockedTick == _timing.CurTick)
            return;

        args.Cancel();
    }

    private void OnStatusShotAttempt(EntityUid uid, WGMeleeStatusComponent status, ref ShotAttemptedEvent args)
    {
        if (_timing.CurTime < status.AttackLockUntil || _timing.CurTime < status.ShootStaggerUntil)
            args.Cancel();
    }

    private void OnCombatantShotAttempt(Entity<WGMeleeCombatantComponent> ent, ref ShotAttemptedEvent args)
    {
        if (args.Cancelled || args.Used.Comp.NextFire > _timing.CurTime)
            return;

        var gunUid = args.Used.Owner;
        if (!HasComp<WieldableComponent>(gunUid))
            return;

        var range = Stat(ent, gunUid, WGMeleeStat.GunCqcRange);
        if (range <= 0f || !IsCrowdedInMelee(ent, range))
            return;

        var spread = Stat(ent, gunUid, WGMeleeStat.GunCqcSpread);
        if (spread <= 0f)
            return;

        var gun = args.Used.Comp;
        var cap = gun.MaxAngleModified.Degrees + spread;
        gun.CurrentAngle = Angle.FromDegrees(Math.Min(gun.CurrentAngle.Degrees + spread, cap));
        DirtyField(gunUid, gun, nameof(GunComponent.CurrentAngle));
    }

    private void OnGunQueryFireRate(Entity<GunComponent> ent, ref QueryFireRateMultiplierEvent args)
    {
        if (!HasComp<WieldableComponent>(ent))
            return;

        var holder = Transform(ent).ParentUid;
        if (!HasComp<WGMeleeCombatantComponent>(holder))
            return;

        var range = Stat(holder, ent, WGMeleeStat.GunCqcRange);
        if (range <= 0f || !IsCrowdedInMelee(holder, range))
            return;

        var mult = Stat(holder, ent, WGMeleeStat.GunCqcFireDelayMultiplier);
        if (mult > 1f)
            args.ReloadTimeMul *= mult;
    }

    /// <summary>The last gunner checked for crowding this tick: each shot asks twice, for its spread and its rate.</summary>
    private (EntityUid Gunner, float Range, GameTick Tick, bool Crowded) _lastCrowded;

    /// <summary>Whether an active combat-mode melee fighter holding a melee weapon is crowding <paramref name="gunner"/>.</summary>
    public bool IsCrowdedInMelee(EntityUid gunner, float range)
    {
        // A client predicts a tick more than once, from other places.
        if (_net.IsClient)
            return FindCrowder(gunner, range);

        var tick = _timing.CurTick;
        if (_lastCrowded.Gunner != gunner || _lastCrowded.Range != range || _lastCrowded.Tick != tick)
            _lastCrowded = (gunner, range, tick, FindCrowder(gunner, range));

        return _lastCrowded.Crowded;
    }

    private bool FindCrowder(EntityUid gunner, float range)
    {
        foreach (var other in _lookup.GetEntitiesInRange<WGMeleeCombatantComponent>(Transform(gunner).Coordinates, range))
        {
            if (other.Owner == gunner || !CanFight(other))
                continue;

            var held = HeldWeapon(other);
            if (held == other.Owner || HasComp<GunComponent>(held))
                continue;

            return true;
        }

        return false;
    }

    private void OnStatusAttacked(EntityUid uid, WGMeleeStatusComponent status, AttackedEvent args)
    {
        if (_timing.CurTime >= status.ExposedUntil || status.ExposedBonus <= 0f ||
            !TryComp<MeleeWeaponComponent>(args.Used, out var melee))
            return;

        // A riposte's bonus takes the place of the exposed one rather than stacking on it.
        if (TryComp<WGMeleeCombatantComponent>(args.User, out var striker) && Riposting(striker))
            return;

        args.BonusDamage += _melee.GetDamage(args.Used, args.User, melee) * status.ExposedBonus;
    }

    #endregion

    #region Swing hooks

    /// <summary>
    /// Called by the melee system before a swing spends its cooldown. A light blow needs the stamina for it and nothing
    /// swings mid-windup. A heavy blow from the player's key needs a finished windup; one made by code (multihit
    /// follow-ups, scripted attacks) doesn't.
    /// </summary>
    public bool CanSwing(EntityUid attacker, EntityUid weapon, AttackEvent attack, bool fromInput)
    {
        if (!TryComp<WGMeleeCombatantComponent>(attacker, out var combatant))
            return CanSwingOnCell(attacker, weapon, attack);

        combatant.Releasing = false;
        combatant.SwingStopped = false;
        combatant.LightLanded = false;
        var now = _timing.CurTime;

        // An NPC holding a reflex guard keeps it up instead of swinging out of it.
        if (combatant.Guarding && now < combatant.NpcGuardUntil)
            return false;

        switch (attack)
        {
            case HeavyAttackEvent:
                if (combatant.WindupWeapon == weapon && now + TimeSpan.FromSeconds(0.05) >= combatant.WindupEnd)
                {
                    // A blow sent off the body's facing isn't the one its wedge showed.
                    if (fromInput && !AimsAhead(attacker, attack))
                        return false;

                    combatant.Releasing = true;
                    KeepBusy(attacker);
                    combatant.ReleasedAt = now;
                    EndWindup((attacker, combatant));
                    _breath.EndSteady(attacker);
                    var released = new WGMeleeHeavyReleasedEvent(weapon, CurrentMode(attacker, weapon));
                    RaiseLocalEvent(attacker, ref released);
                    if (!_gravity.IsWeightless(attacker))
                    {
                        var lunge = Stat(attacker, weapon, WGMeleeStat.HeavyLungeDistance);
                        if (lunge > 0f)
                            Dash(attacker, Facing(attacker) * lunge, Stat(attacker, weapon, WGMeleeStat.HeavyLungeSpeed));
                    }
                    Effect(WGMeleeEffect.HeavyReleased, attacker, null, weapon, attacker, Facing(attacker));
                    return true;
                }

                // A second blade following up a released heavy lands as one too.
                if (!fromInput && HasComp<ActiveMultihitComponent>(weapon) && combatant.ReleasedAt is { } last &&
                    now - last <= FollowUpWindow)
                {
                    combatant.Releasing = true;
                    KeepBusy(attacker);
                }

                // Guns that club with their alt key swing at once.
                return !fromInput || HasComp<AltFireMeleeComponent>(weapon);
            case LightAttackEvent light:
                if (combatant.WindupWeapon != null)
                    return false;

                if (IsNpc(attacker))
                    return !(TryComp<StaminaComponent>(attacker, out var npcStamina) && npcStamina.Critical) &&
                           NpcFacesBlow(attacker, light);

                if (HitsObject(light))
                    return true;

                var cost = LightSwingCost(attacker, weapon, combatant);
                if (CanAfford(attacker, cost))
                    return true;

                TooTired(attacker);
                return false;
            default:
                return true;
        }
    }

    /// <summary>Called by the melee system once a swing is made: it costs stamina and drops the guard.</summary>
    public void OnSwing(EntityUid attacker, EntityUid weapon, AttackEvent attack, int swings)
    {
        if (!TryComp<WGMeleeCombatantComponent>(attacker, out var combatant))
        {
            PayCellSwing(attacker, weapon, attack, swings);
            return;
        }

        if (attack is LightAttackEvent light)
        {
            var now = _timing.CurTime;
            if (now >= combatant.LightChainResetAt)
                combatant.LightChain = 0;

            // A blow that lands, on a body or a wall, neither costs nor builds the chain; a miss or a stopped one does.
            if (!combatant.LightLanded)
            {
                var cost = IsNpc(attacker) ? 0f : LightSwingCost(attacker, weapon, combatant) * swings;
                if (cost > 0f)
                {
                    _stamina.TakeStaminaDamage(attacker, cost, visual: false, immediate: false);
                    Exert(combatant);
                }

                combatant.LightChain += swings;
                combatant.LightChainResetAt = now +
                    TimeSpan.FromSeconds(1f / MathF.Max(_melee.GetAttackRate(weapon, attacker), 0.01f)) +
                    Seconds(attacker, weapon, WGMeleeStat.LightChainGrace);
                Dirty(attacker, combatant);
            }

            var target = GetEntity(light.Target);
            var dir = Facing(attacker);
            var aim = _transform.ToMapCoordinates(GetCoordinates(light.Coordinates));
            var origin = _transform.GetMapCoordinates(attacker);
            if (aim.MapId == origin.MapId)
            {
                var toward = aim.Position - origin.Position;
                if (toward.LengthSquared() > 1e-4f)
                    dir = Vector2.Normalize(toward);
            }

            var effect = _timing.CurTime < combatant.RiposteUntil
                ? WGMeleeEffect.RiposteStrike
                : WGMeleeEffect.LightStrike;
            Effect(effect, attacker, target, weapon, attacker, dir);
        }

        combatant.Releasing = false;
        // A free light swing spends nothing, so it doesn't hold off catching breath.
        if (attack is not LightAttackEvent)
            Exert(combatant);
        if (_timing.CurTime < combatant.RiposteUntil)
            combatant.RiposteUntil = TimeSpan.Zero;

        if (combatant.Guarding)
            SetGuarding((attacker, combatant), false);
        else
            Dirty(attacker, combatant);
    }

    private float SwingCost(EntityUid user, EntityUid weapon, WGMeleeStat stat, bool heavy)
    {
        var mode = CurrentMode(user, weapon);
        var mult = mode.HeavyOnly && !heavy ? 1f : mode.StaminaMultiplier;
        return Stat(user, weapon, stat) * mult;
    }

    /// <summary>
    /// Stamina a light blow costs: a flat part plus a share of its damage. A held guard that stops it pays
    /// <c>LightGuardShare</c> of this.
    /// </summary>
    public float LightCost(EntityUid user, EntityUid weapon)
    {
        var cost = SwingCost(user, weapon, WGMeleeStat.LightStaminaCost, heavy: false);
        if (TryComp<MeleeWeaponComponent>(weapon, out var melee))
        {
            cost += BodyDamage(weapon, user, melee) *
                    SwingCost(user, weapon, WGMeleeStat.LightDamageStamina, heavy: false);
        }

        return cost;
    }

    /// <summary>A weapon's damage against a body: its total without Structural, which only hurts walls and doors.</summary>
    private float BodyDamage(EntityUid weapon, EntityUid user, MeleeWeaponComponent melee)
    {
        var damage = _melee.GetDamage(weapon, user, melee);
        return (damage.GetTotal() - damage.DamageDict.GetValueOrDefault(StructuralDamage)).Float();
    }

    /// <summary>What a light swing costs its swinger: <see cref="LightCost"/>, plus a surcharge per swing already in the chain.</summary>
    private float LightSwingCost(EntityUid user, EntityUid weapon, WGMeleeCombatantComponent combatant)
    {
        var chain = _timing.CurTime < combatant.LightChainResetAt ? combatant.LightChain : 0;
        return LightCost(user, weapon) + chain * Stat(user, weapon, WGMeleeStat.LightChainCost);
    }

    /// <summary>Weapon reach after the swinger's size (CharacterSize) and the active attack mode's spacing multiplier.</summary>
    public float SwingRange(EntityUid user, EntityUid weapon, float baseRange)
    {
        var range = baseRange * _size.Reach(user);
        return HasComp<WGMeleeCombatantComponent>(user)
            ? range * CurrentMode(user, weapon).RangeMultiplier
            : range;
    }

    /// <summary>Weapon heavy arc after the active attack mode's spacing multiplier.</summary>
    public Angle SwingAngle(EntityUid user, EntityUid weapon, Angle baseAngle)
    {
        return HasComp<WGMeleeCombatantComponent>(user)
            ? baseAngle * CurrentMode(user, weapon).AngleMultiplier
            : baseAngle;
    }

    /// <summary>
    /// An awake NPC. Its light swings are free, though not while stamina-critical: it can't pace its stamina, so a cost
    /// only stalled its swings until they landed mid-step.
    /// </summary>
    private bool IsNpc(EntityUid uid)
    {
        return HasComp<ActiveNPCComponent>(uid) && !HasComp<ActorComponent>(uid);
    }

    /// <summary>
    /// Whether an NPC looks at what its light blow aims for. One that doesn't is turned to face it and swings on a later
    /// tick, if the turn holds: an NPC's facing follows its steering, so a swing that comes off cooldown while it still
    /// backs away from its foe would otherwise land on someone behind it.
    /// </summary>
    private bool NpcFacesBlow(EntityUid npc, LightAttackEvent light)
    {
        if (HasComp<NoRotateOnMoveComponent>(npc))
            return true;

        var aim = _transform.ToMapCoordinates(GetCoordinates(light.Coordinates));
        if (GetEntity(light.Target) is { } target && Exists(target))
            aim = _transform.GetMapCoordinates(target);

        var origin = _transform.GetMapCoordinates(npc);
        if (aim.MapId != origin.MapId || FacesPoint(npc, aim.Position, NpcSwingArc))
            return true;

        var toward = aim.Position - origin.Position;
        // A body that can't turn just swings.
        return toward.LengthSquared() <= 1e-6f || !_rotateToFace.TryFaceAngle(npc, toward.ToWorldAngle());
    }

    /// <summary>Whether a light swing is aimed at something that isn't a body, such as a wall, rock or door.</summary>
    private bool HitsObject(LightAttackEvent light)
    {
        return GetEntity(light.Target) is { } target && Exists(target) && !HasComp<MobStateComponent>(target);
    }

    private bool CanAfford(EntityUid uid, float cost)
    {
        return !TryComp<StaminaComponent>(uid, out var stamina) ||
               !stamina.Critical && stamina.StaminaDamage + cost < stamina.CritThreshold;
    }

    private void TooTired(EntityUid uid)
    {
        _popup.PopupClient(Loc.GetString("wg-melee-too-tired"), uid, uid, PopupType.SmallCaution);
    }

    #endregion

    #region Damage hooks

    private void OnGetMeleeDamage(Entity<WGMeleeCombatantComponent> ent, ref GetMeleeDamageEvent args)
    {
        // Raised on the weapon, then the user; fists are both, so only take the user's pass.
        if (args.Weapon == ent.Owner && args.User != ent.Owner)
            return;

        var mode = CurrentMode(ent, args.Weapon);
        var damage = new DamageSpecifier(args.Damage);
        foreach (var conversion in mode.Convert)
        {
            if (!damage.DamageDict.TryGetValue(conversion.From, out var amount) || amount <= FixedPoint2.Zero)
                continue;

            var moved = amount * conversion.Share;
            damage.DamageDict[conversion.From] = amount - moved;
            damage.DamageDict[conversion.To] = damage.DamageDict.GetValueOrDefault(conversion.To) + moved;
        }

        var multiplier = mode.HeavyOnly && !ent.Comp.Releasing ? 1f : mode.DamageMultiplier;
        if (ent.Comp.Releasing)
            multiplier *= Stat(ent, args.Weapon, WGMeleeStat.HeavyDamageMultiplier);
        if (Riposting(ent.Comp))
            multiplier *= 1f + Stat(ent, args.Weapon, WGMeleeStat.RiposteDamageBonus);

        args.Damage = damage * multiplier;
    }

    private void OnBeforeDamage(Entity<WGMeleeCombatantComponent> ent, ref BeforeDamageChangedEvent args)
    {
        // Only a blow from a fighter's own hand: a thrown knife or a beast's bite keeps its plain damage.
        if (args.Cancelled || args.Tool is not { } tool || args.Origin is not { } attacker ||
            !HasComp<WGMeleeCombatantComponent>(attacker) || HeldWeapon(attacker) != tool)
            return;

        // Wolfmed's routed pass re-raises the same blow; its penetration already carries the mode's.
        if (ent.Comp.IncomingTick == _timing.CurTick && ent.Comp.IncomingTool == tool)
            return;

        var mode = CurrentMode(attacker, tool);
        ent.Comp.IncomingMode = mode;
        ent.Comp.IncomingTool = tool;
        ent.Comp.IncomingTick = _timing.CurTick;
        args.ArmorPenetration += mode.ArmorPenetration;
        if (TryComp<WGMeleeCombatantComponent>(attacker, out var striker) && striker.Releasing)
            args.ArmorPenetration += Stat(attacker, tool, WGMeleeStat.HeavyArmorPenetration);
    }

    private void OnWoundRuleAttempt(Entity<WGMeleeCombatantComponent> ent, ref WolfmedWoundRuleAttemptEvent args)
    {
        if (ent.Comp.IncomingTick != _timing.CurTick || ent.Comp.IncomingMode is not { } mode || args.Rule is not { } rule ||
            (args.Cause & (WolfmedWoundCause.Melee | WolfmedWoundCause.Unarmed)) == 0)
            return;

        if (mode.WoundRules.TryGetValue(rule, out var multiplier))
            args.MinDamageMultiplier *= multiplier;
    }

    #endregion

    #region Update

    /// <summary>
    /// Drops the auto-defend attacker once its window has passed or it is gone. A networked reference to a deleted
    /// entity makes every state sent for this fighter log an error.
    /// </summary>
    private void ForgetAutoDefendSource(EntityUid uid, WGMeleeCombatantComponent combatant, TimeSpan now)
    {
        if (!_net.IsServer || combatant.AutoDefendSource is not { } source ||
            now < combatant.AutoDefendUntil && !TerminatingOrDeleted(source))
            return;

        combatant.AutoDefendSource = null;
        Dirty(uid, combatant);
    }

    /// <summary>
    /// Whether a fighter's tired speed is looked at every tick: always on the client, and for one that is fighting or was
    /// lately, or whose stamina just changed. The server walks the rest, which is nearly every body there is, every <see cref="IdleTicks"/>.
    /// </summary>
    private bool EveryTick(WGMeleeCombatantComponent combatant, TimeSpan now)
    {
        return _net.IsClient
               || combatant.StaminaChanged
               || combatant.Guarding
               || combatant.WindupWeapon != null
               || now - combatant.LastExertion < RecentExertion;
    }

    /// <summary>Has a body's tired speed looked at on the next update, as when a stun baton or a drug changes its stamina.</summary>
    public void StaminaChanged(EntityUid uid)
    {
        if (!TryComp<WGMeleeCombatantComponent>(uid, out var combatant))
            return;

        combatant.StaminaChanged = true;
        KeepBusy(uid);
    }

    /// <summary>Has the server look at a body on the next tick, for a guard, a windup or a swing that just began.</summary>
    private void KeepBusy(EntityUid uid)
    {
        if (_net.IsServer)
            _busy.Add(uid);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        // Every mob is a combatant, so between two walks of them all the server visits only the busy ones.
        var everyone = _net.IsClient || _timing.CurTick.Value % IdleTicks == 0;
        var drain = false;
        if (_net.IsServer)
        {
            _holdDrainAccumulator += frameTime;
            // Anyone may be catching their breath, so the drain waits for the tick that walks them all.
            if (everyone && _holdDrainAccumulator >= HoldDrainInterval)
            {
                drain = true;
                _holdDrainAccumulator -= HoldDrainInterval;
            }
        }

        if (everyone)
        {
            var combatants = EntityQueryEnumerator<WGMeleeCombatantComponent>();
            while (combatants.MoveNext(out var uid, out var combatant))
            {
                UpdateCombatant(uid, combatant, now, drain);
            }
        }
        else
        {
            _busyNow.Clear();
            _busyNow.AddRange(_busy);
            foreach (var uid in _busyNow)
            {
                if (!TryComp<WGMeleeCombatantComponent>(uid, out var combatant) || Paused(uid))
                    _busy.Remove(uid);
                else
                    UpdateCombatant(uid, combatant, now, false);
            }
        }

        var statuses = EntityQueryEnumerator<WGMeleeStatusComponent>();
        while (statuses.MoveNext(out var uid, out var status))
        {
            if (status.WasSlowed && now >= status.SlowUntil)
            {
                status.WasSlowed = false;
                _movementSpeed.RefreshMovementSpeedModifiers(uid);
            }

            if (_net.IsServer && !status.WasSlowed && now >= status.ExposedUntil &&
                now >= status.AttackLockUntil && now >= status.ShootStaggerUntil && now >= status.VulnerableUntil)
                RemCompDeferred(uid, status);
        }
    }

    private void UpdateCombatant(EntityUid uid, WGMeleeCombatantComponent combatant, TimeSpan now, bool drain)
    {
        // Set for one swing only; an attack refused after CanSwing never reaches OnSwing to clear it.
        combatant.Releasing = false;
        if (EveryTick(combatant, now))
            KeepBusy(uid);
        else
            _busy.Remove(uid);

        combatant.StaminaChanged = false;
        UpdateWinded(uid, combatant);
        ForgetAutoDefendSource(uid, combatant, now);

        if (!combatant.Guarding && combatant.WindupWeapon == null)
        {
            if (drain)
                CatchBreath(uid, combatant, now);
            return;
        }

        var ent = (uid, combatant);
        if (!CanGuard(uid) || TryComp<StaminaComponent>(uid, out var stamina) && stamina.Critical)
        {
            LowerGuard(ent);
            EndWindup(ent);
            return;
        }

        // A windup ends at once when its body goes down or its weapon leaves the hand, and lapses if its blow never
        // came. A guard holds on the floor.
        if (combatant.WindupWeapon is { } winding && (_standing.IsDown(uid) ||
            HeldWeapon(uid) != winding || now > combatant.WindupEnd + TimeSpan.FromSeconds(1)))
            EndWindup(ent);

        if (_net.IsServer && combatant.WindupWeapon is { } committing && !combatant.CommitCued &&
            Committed(uid, combatant, committing))
        {
            combatant.CommitCued = true;
            _audio.PlayPvs(CommitSound, uid);
        }
        HoldWindupAim(ent);

        if (drain && combatant.Guarding)
        {
            var held = HeldWeapon(uid);
            Wind(uid, Stat(uid, held, WGMeleeStat.GuardHoldDrain) * HoldDrainInterval);
        }
    }

    #endregion

    #region Helpers

    /// <summary>Whether a body is fit to fight: alive, standing, unstunned and in combat mode.</summary>
    public bool CanFight(EntityUid uid)
    {
        return CanGuard(uid) && !_standing.IsDown(uid);
    }

    /// <summary>
    /// Whether a body can guard and parry: alive, unstunned and in combat mode, standing or not, so a floored fighter
    /// can turn blows aside and finish standing. One planted as a gun mount, or in a feat of
    /// strength (RaceOni), can't.
    /// </summary>
    public bool CanGuard(EntityUid uid)
    {
        return _mobState.IsAlive(uid) && !HasComp<StunnedComponent>(uid) && !HasComp<WGPlantedComponent>(uid)
               && !HasComp<WGOniFeatComponent>(uid) && _combatMode.IsInCombatMode(uid);
    }

    /// <summary>The melee weapon a body holds, or the body itself when it fights with its fists.</summary>
    public EntityUid HeldWeapon(EntityUid uid)
    {
        return _melee.TryGetWeapon(uid, out var weapon, out _) ? weapon : uid;
    }

    /// <summary>Whether <paramref name="other"/> stands inside <paramref name="body"/>'s front cone.</summary>
    public bool Faces(EntityUid body, EntityUid other, float arcDegrees)
    {
        return FacesPoint(body, _transform.GetWorldPosition(other), arcDegrees);
    }

    /// <summary>Whether a world position lies inside <paramref name="body"/>'s front cone, measured from a little behind it.</summary>
    private bool FacesPoint(EntityUid body, Vector2 point, float arcDegrees)
    {
        var (position, rotation) = _transform.GetWorldPositionRotation(body);
        var facing = rotation.ToWorldVec();
        var from = point - (position - facing * ConeSetback);
        if (from.LengthSquared() < 1e-6f)
            return true;

        return Vector2.Dot(facing, Vector2.Normalize(from)) >= MathF.Cos(MathHelper.DegreesToRadians(arcDegrees) / 2f);
    }

    /// <summary>
    /// Stamina a fight takes out of a body: it tires, but never past the edge of collapse. Knockdowns are left to stun
    /// weapons.
    /// </summary>
    private void Wind(EntityUid uid, float amount, EntityUid? source = null, EntityUid? with = null)
    {
        if (TryComp<StaminaComponent>(uid, out var stamina))
            amount = MathF.Min(amount, stamina.CritThreshold - 1f - stamina.StaminaDamage);
        if (amount > 0f)
            _stamina.TakeStaminaDamage(uid, amount, stamina, source: source, with: with, visual: false, immediate: false);
    }

    /// <summary>Marks a fighter as having just spent stamina on a move, which puts off catching its breath.</summary>
    private void Exert(WGMeleeCombatantComponent combatant)
    {
        combatant.LastExertion = _timing.CurTime;
    }

    /// <summary>
    /// Server-side, each hold-drain tick: a fighter in combat mode that has spent no stamina for a moment recovers some,
    /// on top of the usual recovery that any loss at all puts off for seconds.
    /// </summary>
    private void CatchBreath(EntityUid uid, WGMeleeCombatantComponent combatant, TimeSpan now)
    {
        if (!TryComp<StaminaComponent>(uid, out var stamina) || stamina.StaminaDamage <= 0f || stamina.Critical ||
            !_combatMode.IsInCombatMode(uid))
            return;

        var weapon = HeldWeapon(uid);
        if (now - combatant.LastExertion < Seconds(uid, weapon, WGMeleeStat.BreathDelay))
            return;

        var regen = Stat(uid, weapon, WGMeleeStat.BreathRegen) * HoldDrainInterval;
        if (regen > 0f)
            _stamina.TakeStaminaDamage(uid, -MathF.Min(regen, stamina.StaminaDamage), stamina, visual: false);
    }

    /// <summary>Refreshes a fighter's speed whenever its spent stamina crosses a step of the bar.</summary>
    private void UpdateWinded(EntityUid uid, WGMeleeCombatantComponent combatant)
    {
        var step = 0;
        if (TryComp<StaminaComponent>(uid, out var stamina) && stamina.CritThreshold > 0f)
            step = Math.Clamp((int) MathF.Round(stamina.StaminaDamage / stamina.CritThreshold * WindedSteps), 0, WindedSteps);

        if (step == combatant.WindedStep)
            return;

        combatant.WindedStep = step;
        _movementSpeed.RefreshMovementSpeedModifiers(uid);
    }

    /// <summary>
    /// A tired fighter's speed: full until <see cref="WGMeleeStat.WindedFrom"/> of the bar is spent, then down to
    /// <see cref="WGMeleeStat.WindedSpeed"/> at the edge of collapse.
    /// </summary>
    public float WindedSpeed(EntityUid uid, WGMeleeCombatantComponent combatant)
    {
        if (combatant.WindedStep == 0)
            return 1f;

        var weapon = HeldWeapon(uid);
        var from = Stat(uid, weapon, WGMeleeStat.WindedFrom);
        var spent = (float) combatant.WindedStep / WindedSteps;
        if (spent <= from || from >= 1f)
            return 1f;

        var depth = Math.Clamp((spent - from) / (1f - from), 0f, 1f);
        return MathHelper.Lerp(1f, Stat(uid, weapon, WGMeleeStat.WindedSpeed), depth);
    }

    /// <summary>Throws a body along <paramref name="offset"/> as its own step: no spin, sound, recoil or pushback.</summary>
    private void Dash(EntityUid uid, Vector2 offset, float speed)
    {
        _throwing.TryThrow(uid,
            offset,
            speed,
            user: null,
            pushbackRatio: 0,
            friction: null,
            compensateFriction: false,
            recoil: false,
            animated: false,
            playSound: false,
            doSpin: false);
    }

    /// <summary>Whether a body has at least <paramref name="needed"/> stamina left before it collapses.</summary>
    private bool HasStamina(EntityUid uid, float needed)
    {
        return !TryComp<StaminaComponent>(uid, out var stamina) || stamina.CritThreshold - stamina.StaminaDamage >= needed;
    }

    /// <summary>A dodge or parry pressed before it was ready: a soft click for that fighter alone.</summary>
    private void NotReady(EntityUid uid)
    {
        _audio.PlayLocal(NotReadySound, uid, uid);
    }

    /// <summary>Whether a fighter's next blow is a riposte. Only a light blow is: a heavy keeps its own bonus.</summary>
    private bool Riposting(WGMeleeCombatantComponent combatant)
    {
        return !combatant.Releasing && _timing.CurTime < combatant.RiposteUntil;
    }

    #endregion

    private enum MeleeKey : byte
    {
        Guard,
        Dodge,
        CycleMode,
    }

    private sealed class MeleeKeyHandler(WGMeleeCombatSystem system, MeleeKey key) : InputCmdHandler
    {
        public override bool HandleCmdMessage(IEntityManager entManager, ICommonSession? session, IFullInputCmdMessage message)
        {
            if (session?.AttachedEntity is not { } uid || !entManager.HasComponent<WGMeleeCombatantComponent>(uid))
                return false;

            var down = message.State == BoundKeyState.Down;
            switch (key)
            {
                case MeleeKey.Guard:
                    system.GuardKey(uid, down);
                    break;
                case MeleeKey.Dodge when down:
                    system.TryDodge(uid);
                    break;
                case MeleeKey.CycleMode when down:
                    system.CycleMode(uid);
                    break;
            }

            return false;
        }
    }
}
