using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Numerics;
using Content.Shared._WG.Barricades; // WOLFGATE(Barricades)
using Content.Shared._WG.MeleeCombat; // WOLFGATE(MeleeCombat)
using Content.Shared._WG.RaceRodentia.UnderTable; // WOLFGATE(RaceRodentia)
using Content.Shared._WG.Perch; // WOLFGATE(Perch)
using Content.Shared._WG.Wolfmed.Sounds; // WOLFGATE(Wolfmed)
using Content.Shared.ActionBlocker;
using Content.Shared.Administration.Logs;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Database;
using Content.Shared.FixedPoint;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Weapons.Melee.Components;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using ItemToggleMeleeWeaponComponent = Content.Shared.Item.ItemToggle.Components.ItemToggleMeleeWeaponComponent;

namespace Content.Shared.Weapons.Melee;

public abstract partial class SharedMeleeWeaponSystem : EntitySystem
{
    [Dependency] protected ISharedAdminLogManager   AdminLogger     = default!;
    [Dependency] protected ActionBlockerSystem      Blocker         = default!;
    [Dependency] protected SharedCombatModeSystem   CombatMode      = default!;
    [Dependency] protected DamageableSystem         Damageable      = default!;
    [Dependency] protected SharedInteractionSystem  Interaction     = default!;
    [Dependency] protected SharedMapSystem MapManager = default!;
    [Dependency] protected SharedPopupSystem        PopupSystem     = default!;
    [Dependency] protected IGameTiming              Timing          = default!;
    [Dependency] protected SharedTransformSystem    TransformSystem = default!;
    [Dependency] private   InventorySystem         _inventory       = default!;
    [Dependency] private   MeleeSoundSystem        _meleeSound      = default!;
    [Dependency] private   SharedPhysicsSystem     _physics         = default!;
    [Dependency] private   IPrototypeManager       _protoManager    = default!;
    [Dependency] private   StaminaSystem           _stamina         = default!;
    [Dependency] private   WolfmedOrganicSoundSystem _wolfmedSounds = default!; // WOLFGATE(Wolfmed): Bob's stab and melee hit sounds on flesh
    [Dependency] private   BarricadeMeleeBlockSystem _barricadeMelee = default!; // WOLFGATE(Barricades): melee hits on barricades in the way
    [Dependency] private   WGMeleeCombatSystem _wgMeleeCombat = default!; // WOLFGATE(MeleeCombat): guard, parry and windups decide each swing
    [Dependency] private   WGUnderTableSystem _wgUnderTable = default!; // WOLFGATE(RaceRodentia): wide swings reach under tables
    [Dependency] private   Content.Shared._WG.Xenonids.XenoSystem _wgXeno = default!; // WOLFGATE(Xenonids): a hive's wide swings spare wild xenos

    private const int AttackMask = (int) (CollisionGroup.MobMask | CollisionGroup.Opaque);

    /// <summary>
    /// Maximum amount of targets allowed for a wide-attack.
    /// </summary>
    public const int MaxTargets = 5;

    /// <summary>
    /// If an attack is released within this buffer it's assumed to be full damage.
    /// </summary>
    public const float GracePeriod = 0.05f;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MeleeWeaponComponent, HandSelectedEvent>(OnMeleeSelected);
        SubscribeLocalEvent<MeleeWeaponComponent, ShotAttemptedEvent>(OnMeleeShotAttempted);
        SubscribeLocalEvent<MeleeWeaponComponent, GunShotEvent>(OnMeleeShot);
        SubscribeLocalEvent<BonusMeleeDamageComponent, GetMeleeDamageEvent>(OnGetBonusMeleeDamage);
        SubscribeLocalEvent<BonusMeleeDamageComponent, GetHeavyDamageModifierEvent>(OnGetBonusHeavyDamageModifier);
        SubscribeLocalEvent<BonusMeleeAttackRateComponent, GetMeleeAttackRateEvent>(OnGetBonusMeleeAttackRate);

        SubscribeLocalEvent<ItemToggleMeleeWeaponComponent, ItemToggledEvent>(OnItemToggle);

        SubscribeAllEvent<HeavyAttackEvent>(OnHeavyAttack);
        SubscribeAllEvent<LightAttackEvent>(OnLightAttack);
        SubscribeAllEvent<DisarmAttackEvent>(OnDisarmAttack);
        SubscribeAllEvent<StopAttackEvent>(OnStopAttack);

#if DEBUG
        SubscribeLocalEvent<MeleeWeaponComponent,
                            MapInitEvent>                   (OnMapInit);
    }

    private void OnMapInit(EntityUid uid, MeleeWeaponComponent component, MapInitEvent args)
    {
        if (component.NextAttack > Timing.CurTime)
            Log.Warning($"Initializing a map that contains an entity that is on cooldown. Entity: {ToPrettyString(uid)}");
#endif
    }

    private void OnMeleeShotAttempted(EntityUid uid, MeleeWeaponComponent comp, ref ShotAttemptedEvent args)
    {
        if (comp.NextAttack > Timing.CurTime)
            args.Cancel();
    }

    private void OnMeleeShot(EntityUid uid, MeleeWeaponComponent component, ref GunShotEvent args)
    {
        if (!TryComp<GunComponent>(uid, out var gun))
            return;

        if (gun.NextFire > component.NextAttack)
        {
            component.NextAttack = gun.NextFire;
            Dirty(uid, component);
        }
    }

    private void OnMeleeSelected(EntityUid uid, MeleeWeaponComponent component, HandSelectedEvent args)
    {
        var attackRate = GetAttackRate(uid, args.User, component);
        if (attackRate.Equals(0f))
            return;

        if (!component.ResetOnHandSelected)
            return;

        if (Paused(uid))
            return;

        // If someone swaps to this weapon then reset its cd.
        var curTime = Timing.CurTime;
        var minimum = curTime + TimeSpan.FromSeconds(1 / attackRate);

        if (minimum < component.NextAttack)
            return;

        component.NextAttack = minimum;
        Dirty(uid, component);
    }

    private void OnGetBonusMeleeDamage(EntityUid uid, BonusMeleeDamageComponent component, ref GetMeleeDamageEvent args)
    {
        if (args.User == args.Weapon && !component.ApplyIfUser) // Mono edit
            return; // Mono
        if (component.BonusDamage != null)
            args.Damage += component.BonusDamage;
        if (component.DamageModifierSet != null)
            args.Modifiers.Add(component.DamageModifierSet);
    }

    private void OnGetBonusHeavyDamageModifier(EntityUid uid, BonusMeleeDamageComponent component, ref GetHeavyDamageModifierEvent args)
    {
        args.DamageModifier += component.HeavyDamageFlatModifier;
        args.Multipliers *= component.HeavyDamageMultiplier;
    }

    private void OnGetBonusMeleeAttackRate(EntityUid uid, BonusMeleeAttackRateComponent component, ref GetMeleeAttackRateEvent args)
    {
        args.Rate += component.FlatModifier;
        args.Multipliers *= component.Multiplier;
    }

    private void OnStopAttack(StopAttackEvent msg, EntitySessionEventArgs args)
    {
        var user = args.SenderSession.AttachedEntity;

        if (user == null)
            return;

        if (!TryGetWeapon(user.Value, out var weaponUid, out var weapon) ||
            weaponUid != GetEntity(msg.Weapon))
        {
            return;
        }

        if (!weapon.Attacking)
            return;

        weapon.Attacking = false;
        Dirty(weaponUid, weapon);
    }

    private void OnLightAttack(LightAttackEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not {} user)
            return;

        // Validate that the user entity is valid
        if (!user.IsValid())
        {
            Log.Error($"OnLightAttack received invalid user entity: {user} from session {args.SenderSession}");
            return;
        }

        // Mono - also override user
        if (!TryGetWeapon(user, out var weaponUid, out var weapon, out var userOverride) ||
            weaponUid != GetEntity(msg.Weapon))
        {
            return;
        }

        AttemptAttack(user, weaponUid, weapon, msg, args.SenderSession, userOverride);
    }

    private void OnHeavyAttack(HeavyAttackEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not {} user)
            return;

        // Validate that the user entity is valid
        if (!user.IsValid())
        {
            Log.Error($"OnHeavyAttack received invalid user entity: {user} from session {args.SenderSession}");
            return;
        }

        // Mono - also override user
        if (!TryGetWeapon(user, out var weaponUid, out var weapon, out var userOverride) ||
            weaponUid != GetEntity(msg.Weapon) ||
            !weapon.CanWideSwing) // Goobstation Change
        {
            return;
        }

        AttemptAttack(user, weaponUid, weapon, msg, args.SenderSession, userOverride);
    }

    private void OnDisarmAttack(DisarmAttackEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not {} user)
            return;

        // Validate that the user entity is valid
        if (!user.IsValid())
        {
            Log.Error($"OnDisarmAttack received invalid user entity: {user} from session {args.SenderSession}");
            return;
        }

        // Mono - also override user
        if (TryGetWeapon(user, out var weaponUid, out var weapon, out user))
            AttemptAttack(user, weaponUid, weapon, msg, args.SenderSession);
    }

    /// <summary>
    /// Gets the total damage a weapon does, including modifiers like wielding and enablind/disabling
    /// </summary>
    public DamageSpecifier GetDamage(EntityUid uid, EntityUid user, MeleeWeaponComponent? component = null)
    {
        if (!Resolve(uid, ref component, false))
            return new DamageSpecifier();

        var ev = new GetMeleeDamageEvent(uid, new(component.Damage * Damageable.UniversalMeleeDamageModifier), new(), user, component.ResistanceBypass);
        RaiseLocalEvent(uid, ref ev);

        // Begin DeltaV additions
        // Allow users of melee weapons to have bonuses applied
        if (user != uid)
        {
            RaiseLocalEvent(user, ref ev);
        }


        return DamageSpecifier.ApplyModifierSets(ev.Damage, ev.Modifiers);
        // End DeltaV additions
    }

    public float GetAttackRate(EntityUid uid, EntityUid user, MeleeWeaponComponent? component = null)
    {
        if (!Resolve(uid, ref component))
            return 0;

        var ev = new GetMeleeAttackRateEvent(uid, component.AttackRate, 1, user);
        RaiseLocalEvent(uid, ref ev);

        return ev.Rate * ev.Multipliers;
    }

    public FixedPoint2 GetHeavyDamageModifier(EntityUid uid, EntityUid user, MeleeWeaponComponent? component = null)
    {
        if (!Resolve(uid, ref component))
            return FixedPoint2.Zero;

        var ev = new GetHeavyDamageModifierEvent(uid, component.ClickDamageModifier, 1, user);
        RaiseLocalEvent(uid, ref ev);

        return ev.DamageModifier * ev.Multipliers;
    }

    public bool GetResistanceBypass(EntityUid uid, EntityUid user, MeleeWeaponComponent? component = null)
    {
        if (!Resolve(uid, ref component))
            return false;

        var ev = new GetMeleeDamageEvent(uid, new(component.Damage * Damageable.UniversalMeleeDamageModifier), new(), user, component.ResistanceBypass);
        RaiseLocalEvent(uid, ref ev);

        return ev.ResistanceBypass;
    }

    // Mono - also allow user override
    public bool TryGetWeapon(EntityUid entity, out EntityUid weaponUid, [NotNullWhen(true)] out MeleeWeaponComponent? melee, out EntityUid user)
    {
        weaponUid = default;
        melee = null;
        user = entity; // Mono

        var ev = new GetMeleeWeaponEvent();
        RaiseLocalEvent(entity, ev);
        if (ev.Handled)
        {
            // Mono
            if (ev.User != null)
                user = ev.User.Value;

            if (TryComp(ev.Weapon, out melee))
            {
                weaponUid = ev.Weapon.Value;
                return true;
            }

            return false;
        }

        // Use inhands entity if we got one.
        if (EntityManager.TryGetComponent(entity, out HandsComponent? hands) &&
            hands.ActiveHandEntity is { } held)
        {
            // Make sure the entity is a weapon AND it doesn't need
            // to be equipped to be used (E.g boxing gloves).
            if (EntityManager.TryGetComponent(held, out melee) &&
                !melee.MustBeEquippedToUse)
            {
                weaponUid = held;
                return true;
            }

            if (!HasComp<VirtualItemComponent>(held))
                return false;
        }

        // Use hands clothing if applicable.
        if (_inventory.TryGetSlotEntity(entity, "gloves", out var gloves) &&
            TryComp<MeleeWeaponComponent>(gloves, out var glovesMelee))
        {
            weaponUid = gloves.Value;
            melee = glovesMelee;
            return true;
        }

        // Use our own melee
        if (TryComp(entity, out melee))
        {
            weaponUid = entity;
            return true;
        }

        return false;
    }

    // Mono
    public bool TryGetWeapon(EntityUid entity, out EntityUid weaponUid, [NotNullWhen(true)] out MeleeWeaponComponent? melee)
    {
        return TryGetWeapon(entity, out weaponUid, out melee, out _);
    }

    public void AttemptLightAttackMiss(EntityUid user, EntityUid weaponUid, MeleeWeaponComponent weapon, EntityCoordinates coordinates,
        EntityUid? attackerOverride = null) // Mono
    {
        AttemptAttack(user, weaponUid, weapon, new LightAttackEvent(null, GetNetEntity(weaponUid), GetNetCoordinates(coordinates)), null, attackerOverride);
    }

    public bool AttemptLightAttack(EntityUid user, EntityUid weaponUid, MeleeWeaponComponent weapon, EntityUid target,
        EntityUid? attackerOverride = null) // Mono
    {
        if (!TryComp(target, out TransformComponent? targetXform))
            return false;

        return AttemptAttack(user, weaponUid, weapon, new LightAttackEvent(GetNetEntity(target), GetNetEntity(weaponUid), GetNetCoordinates(targetXform.Coordinates)), null, attackerOverride);
    }

    // Goobstation
    public bool AttemptHeavyAttack(EntityUid user, EntityUid weaponUid, MeleeWeaponComponent weapon, List<EntityUid> targets, EntityCoordinates coordinates)
    {
        return AttemptAttack(user,
            weaponUid,
            weapon,
            new HeavyAttackEvent(GetNetEntity(weaponUid), GetNetEntityList(targets), GetNetCoordinates(coordinates)),
            null);
    }

    public bool AttemptDisarmAttack(EntityUid user, EntityUid weaponUid, MeleeWeaponComponent weapon, EntityUid target,
        EntityUid? attackerOverride = null) // Mono
    {
        if (!TryComp(target, out TransformComponent? targetXform))
            return false;

        return AttemptAttack(user, weaponUid, weapon, new DisarmAttackEvent(GetNetEntity(target), GetNetCoordinates(targetXform.Coordinates)), null, attackerOverride);
    }

    /// <summary>
    /// Called when a windup is finished and an attack is tried.
    /// </summary>
    /// <returns>True if attack successful</returns>
    private bool AttemptAttack(EntityUid user, EntityUid weaponUid, MeleeWeaponComponent weapon, AttackEvent attack, ICommonSession? session,
        EntityUid? attackerOverride = null) // Mono
    {
        var curTime = Timing.CurTime;

        if (weapon.NextAttack > curTime)
            return false;

        if (!CombatMode.IsInCombatMode(user))
            return false;

        var attacker = attackerOverride ?? user; // Mono
        EntityUid? target = null;
        switch (attack)
        {
            case LightAttackEvent light:
                if (light.Target != null && !TryGetEntity(light.Target, out target))
                {
                    // Target was lightly attacked & deleted.
                    return false;
                }

                if (!Blocker.CanAttack(attacker, target, (weaponUid, weapon)))
                    return false;

                // Can't self-attack if you're the weapon
                if (weaponUid == target)
                    return false;

                break;
            case DisarmAttackEvent disarm:
                if (disarm.Target != null && !TryGetEntity(disarm.Target, out target))
                {
                    // Target was lightly attacked & deleted.
                    return false;
                }

                if (!Blocker.CanAttack(attacker, target, (weaponUid, weapon), true))
                    return false;
                break;
            default:
                if (!Blocker.CanAttack(attacker, weapon: (weaponUid, weapon)))
                    return false;

                if (weaponUid == target) // Goobstatiom
                    return false;
                break;
        }

        // WOLFGATE(Barricades) START: a barricade facing the attacker can take the hit instead of the target behind it
        if (target != null)
            _barricadeMelee.TryRedirectAttack(attacker, target.Value, weaponUid, ref attack);
        // WOLFGATE END

        // WOLFGATE(MeleeCombat): a player's heavy blow needs a finished windup and a light one the stamina to swing
        if (!_wgMeleeCombat.CanSwing(attacker, weaponUid, attack, session != null))
            return false;

        // Windup time checked elsewhere.
        var fireRate = TimeSpan.FromSeconds(1f / GetAttackRate(weaponUid, attacker, weapon));
        var swings = 0;

        // TODO: If we get autoattacks then probably need a shotcounter like guns so we can do timing properly.
        if (weapon.NextAttack < curTime)
            weapon.NextAttack = curTime;

        while (weapon.NextAttack <= curTime)
        {
            weapon.NextAttack += fireRate;
            swings++;
        }

        Dirty(weaponUid, weapon);

        // Do this AFTER attack so it doesn't spam every tick
        var ev = new AttemptMeleeEvent();
        RaiseLocalEvent(weaponUid, ref ev);

        if (ev.Cancelled)
        {
            if (ev.Message != null)
            {
                PopupSystem.PopupClient(ev.Message, weaponUid, user);
            }

            return false;
        }

        // Attack confirmed
        for (var i = 0; i < swings; i++)
        {
            string? animation;

            switch (attack)
            {
                case LightAttackEvent light:
                    DoLightAttack(attacker, light, weaponUid, weapon, session, user);
                    // WOLFGATE(MeleeCombat): combatant light strikes draw their own pixel-art slash and weapon smear
                    animation = HasComp<WGMeleeCombatantComponent>(attacker) ? null : weapon.Animation.Id;
                    break;
                case DisarmAttackEvent disarm:
                    DoDisarm(user, disarm, weaponUid, weapon, session); // Goob edit

                    animation = weapon.Animation;
                    break;
                case HeavyAttackEvent heavy:
                    if (!DoHeavyAttack(attacker, heavy, weaponUid, weapon, session, user))
                        return false;

                    animation = weapon.WideAnimation;
                    break;
                default:
                    throw new NotImplementedException();
            }

            // Mono - except specifically user
            // WOLFGATE(MeleeCombat) START: attack modes adjust weapon reach and heavy arc
            DoLungeAnimation(attacker, user, weaponUid, _wgMeleeCombat.SwingAngle(attacker, weaponUid, weapon.Angle),
                TransformSystem.ToMapCoordinates(GetCoordinates(attack.Coordinates)),
                _wgMeleeCombat.SwingRange(attacker, weaponUid, weapon.Range), animation);
            // WOLFGATE END
        }

        _wgMeleeCombat.OnSwing(attacker, weaponUid, attack, swings); // WOLFGATE(MeleeCombat): a swing costs stamina and drops the guard

        var attackEv = new MeleeAttackEvent(weaponUid);
        RaiseLocalEvent(attacker, ref attackEv);

        weapon.Attacking = true;
        return true;
    }

    protected abstract bool InRange(EntityUid user, EntityUid target, float range, ICommonSession? session);

    protected virtual void DoLightAttack(EntityUid user, LightAttackEvent ev, EntityUid meleeUid, MeleeWeaponComponent component, ICommonSession? session,
        EntityUid? realUser = null) // Mono
    {
        var playerUid = realUser ?? user; // Mono
        // If I do not come back later to fix Light Attacks being Heavy Attacks you can throw me in the spider pit -Errant
        var damage = GetDamage(meleeUid, user, component) * GetHeavyDamageModifier(meleeUid, user, component);
        var target = GetEntity(ev.Target);
        var resistanceBypass = GetResistanceBypass(meleeUid, user, component);

        // For consistency with wide attacks stuff needs damageable.
        if (Deleted(target) ||
            !HasComp<DamageableComponent>(target) ||
            !TryComp(target, out TransformComponent? targetXform) ||
            // Not in LOS.
            !InRange(user, target.Value, _wgMeleeCombat.SwingRange(user, meleeUid, component.Range), session)) // WOLFGATE(MeleeCombat): attack modes adjust reach
        {
            // Leave IsHit set to true, because the only time it's set to false
            // is when a melee weapon is examined. Misses are inferred from an
            // empty HitEntities.
            // TODO: This needs fixing
            if (meleeUid == user)
            {
                AdminLogger.Add(LogType.MeleeHit,
                    LogImpact.Low,
                    $"{ToPrettyString(playerUid):actor} melee attacked (light) using their hands and missed");
            }
            else
            {
                AdminLogger.Add(LogType.MeleeHit,
                    LogImpact.Low,
                    $"{ToPrettyString(playerUid):actor} melee attacked (light) using {ToPrettyString(meleeUid):tool} and missed");
            }
            var missEvent = new MeleeHitEvent(new List<EntityUid>(), user, meleeUid, damage, null);
            RaiseLocalEvent(meleeUid, missEvent);
            _meleeSound.PlaySwingSound(playerUid, meleeUid, component);
            return;
        }

        // Sawmill.Debug($"Melee damage is {damage.Total} out of {component.Damage.Total}");

        // WOLFGATE(MeleeCombat): an evasion, guard or parry stops the blow before it hits
        if (_wgMeleeCombat.TryDefend(user, target.Value, meleeUid, component, false))
            return;

        if (_wgMeleeCombat.TryBoutBlow(user, target.Value, meleeUid, component, false)) // WOLFGATE(RaceOni): blows in a ring leave no wounds
            return;

        // Raise event before doing damage so we can cancel damage if the event is handled
        var hitEvent = new MeleeHitEvent(new List<EntityUid> { target.Value }, user, meleeUid, damage, null);
        RaiseLocalEvent(meleeUid, hitEvent);

        if (hitEvent.Handled)
            return;

        var targets = new List<EntityUid>(1)
        {
            target.Value
        };

        var weapon = GetEntity(ev.Weapon);

        // We skip weapon -> target interaction, as forensics system applies DNA on hit
        Interaction.DoContactInteraction(user, weapon, null, true, interactionParticles: false); // WOLFGATE(InteractionParticles)

        // If the user is using a long-range weapon, this probably shouldn't be happening? But I'll interpret melee as a
        // somewhat messy scuffle. See also, heavy attacks.
        Interaction.DoContactInteraction(user, target, weapon, true, interactionParticles: false); // WOLFGATE(InteractionParticles)

        // For stuff that cares about it being attacked.
        var attackedEvent = new AttackedEvent(meleeUid, user, targetXform.Coordinates);
        RaiseLocalEvent(target.Value, attackedEvent);

        var modifiedDamage = DamageSpecifier.ApplyModifierSets(damage + hitEvent.BonusDamage + attackedEvent.BonusDamage, hitEvent.ModifiersList);
        // WOLFGATE: apply configured damage after melee modifier sets
        modifiedDamage += hitEvent.PostModifierDamage;
        var damageResult = Damageable.TryChangeDamage(target, modifiedDamage, origin: user, armorPenetration: component.ArmorPenetration, partMultiplier: component.ClickPartDamageMultiplier, tool: meleeUid); // Shitmed Change // WOLFGATE(Wolfmed): W1: tool = the weapon, so Wolfmed's wound rules can tell melee from gunfire.

        if (damageResult is {Empty: false})
        {
            _wgMeleeCombat.StaggerGunner(user, target.Value, meleeUid, false, damageResult.GetTotal().Float()); // WOLFGATE(MeleeCombat): only a hit that hurts holds a gunner's fire

            // If the target has stamina and is taking blunt damage, they should also take stamina damage based on their blunt to stamina factor
            if (damageResult.DamageDict.TryGetValue("Blunt", out var bluntDamage))
            {
                // WOLFGATE(MeleeCombat) START: blunt only winds a fighter on guard; an open one goes down
                // _stamina.TakeStaminaDamage(target.Value, (bluntDamage * component.BluntStaminaDamageFactor).Float(), visual: false, source: user, with: meleeUid == user ? null : meleeUid);
                _wgMeleeCombat.BluntStamina(target.Value, (bluntDamage * component.BluntStaminaDamageFactor).Float(), user, meleeUid == user ? null : meleeUid);
                // WOLFGATE END
            }

            if (meleeUid == user)
            {
                AdminLogger.Add(LogType.MeleeHit,
                    LogImpact.Medium,
                    $"{ToPrettyString(playerUid):actor} melee attacked (light) {ToPrettyString(target.Value):subject} using their hands and dealt {damageResult.GetTotal():damage} damage");
            }
            else
            {
                AdminLogger.Add(LogType.MeleeHit,
                    LogImpact.Medium,
                    $"{ToPrettyString(playerUid):actor} melee attacked (light) {ToPrettyString(target.Value):subject} using {ToPrettyString(meleeUid):tool} and dealt {damageResult.GetTotal():damage} damage");
            }

        }

        _meleeSound.PlayHitSound(target.Value, playerUid, GetHighestDamageSound(modifiedDamage, _protoManager), hitEvent.HitSoundOverride ?? _wolfmedSounds.GetHitSound(target.Value, modifiedDamage, meleeUid, user, component), component); // WOLFGATE(Wolfmed): flesh takes Bob's stab or melee sound
        _wolfmedSounds.PlayHitOverlays(target.Value, playerUid, meleeUid, modifiedDamage); // WOLFGATE(Wolfmed): playtest 4, the crowbar's clang and the heavy chop over the hit sound

        if (damageResult?.GetTotal() > FixedPoint2.Zero)
        {
            DoDamageEffect(targets, playerUid, targetXform);
        }
    }

    protected abstract void DoDamageEffect(List<EntityUid> targets, EntityUid? user,  TransformComponent targetXform);

    private bool DoHeavyAttack(EntityUid user, HeavyAttackEvent ev, EntityUid meleeUid, MeleeWeaponComponent component, ICommonSession? session,
        EntityUid? realUser = null) // Mono
    {
        // TODO: This is copy-paste as fuck with DoPreciseAttack
        var playerUid = realUser ?? user; // Mono

        // Validate that the user entity is valid
        if (!user.IsValid())
        {
            Log.Error($"DoHeavyAttack called with invalid user entity: {playerUid}");
            return false;
        }

        if (!TryComp(user, out TransformComponent? userXform))
            return false;

        var targetMap = TransformSystem.ToMapCoordinates(GetCoordinates(ev.Coordinates));

        if (targetMap.MapId != userXform.MapID)
            return false;

        var userPos = TransformSystem.GetWorldPosition(userXform);
        var direction = targetMap.Position - userPos;
        var distance = Math.Min(_wgMeleeCombat.SwingRange(user, meleeUid, component.Range), direction.Length()); // WOLFGATE(MeleeCombat): attack modes adjust reach

        var damage = GetDamage(meleeUid, user, component);
        var entities = GetEntityList(ev.Entities);
        entities.RemoveAll(target => !Exists(target)); // WOLFGATE(Performance): a target can be deleted before the swing arrives
        var named = new HashSet<EntityUid>();
        entities.RemoveAll(target => !named.Add(target)); // WOLFGATE(MeleeCombat): the client names the targets, and each is hit once a swing

        if (entities.Count == 0)
        {
            if (meleeUid == user)
            {
                AdminLogger.Add(LogType.MeleeHit,
                    LogImpact.Low,
                    $"{ToPrettyString(playerUid):actor} melee attacked (heavy) using their hands and missed");
            }
            else
            {
                AdminLogger.Add(LogType.MeleeHit,
                    LogImpact.Low,
                    $"{ToPrettyString(playerUid):actor} melee attacked (heavy) using {ToPrettyString(meleeUid):tool} and missed");
            }
            var missEvent = new MeleeHitEvent(new List<EntityUid>(), user, meleeUid, damage, direction);
            RaiseLocalEvent(meleeUid, missEvent);

            // immediate audio feedback
            _meleeSound.PlaySwingSound(playerUid, meleeUid, component);

            return true;
        }

        // WOLFGATE(Xenonids): a hive's wide swing passes over wild xenos, which take up none of its targets; a light attack still hits one
        var wgSpared = entities.RemoveAll(hit => _wgXeno.SparesWild(user, hit)) > 0;

        // Naughty input
        if (entities.Count > MaxTargets)
        {
            entities.RemoveRange(MaxTargets, entities.Count - MaxTargets);
        }

        // Validate client
        for (var i = entities.Count - 1; i >= 0; i--)
        {
            if (ArcRaySuccessful(entities[i],
                    userPos,
                    direction.ToWorldAngle(),
                    _wgMeleeCombat.SwingAngle(user, meleeUid, component.Angle), // WOLFGATE(MeleeCombat): attack modes adjust heavy arc
                    distance,
                    userXform.MapID,
                    user,
                    session))
            {
                continue;
            }

            // Bad input
            entities.RemoveAt(i);
        }

        var targets = new List<EntityUid>();
        var damageQuery = GetEntityQuery<DamageableComponent>();

        foreach (var entity in entities)
        {
            if (entity == user ||
                !damageQuery.HasComponent(entity))
                continue;

            targets.Add(entity);
        }

        // Sawmill.Debug($"Melee damage is {damage.Total} out of {component.Damage.Total}");

        // WOLFGATE(MeleeCombat) START: an evasion, guard or deflection stops the blow on that body; a clash stops the whole swing
        for (var i = targets.Count - 1; i >= 0; i--)
        {
            if (Blocker.CanAttack(user, targets[i], (meleeUid, component)) &&
                (_wgMeleeCombat.TryDefend(user, targets[i], meleeUid, component, true) ||
                 _wgMeleeCombat.TryBoutBlow(user, targets[i], meleeUid, component, true))) // WOLFGATE(RaceOni): blows in a ring leave no wounds
                targets.RemoveAt(i);

            if (_wgMeleeCombat.SwingStopped(user))
            {
                targets.Clear();
                break;
            }
        }
        // WOLFGATE END

        // Raise event before doing damage so we can cancel damage if the event is handled
        var hitEvent = new MeleeHitEvent(targets, user, meleeUid, damage, direction);
        RaiseLocalEvent(meleeUid, hitEvent);

        if (hitEvent.Handled)
            return true;

        var weapon = GetEntity(ev.Weapon);

        Interaction.DoContactInteraction(user, weapon, null, true, interactionParticles: false); // WOLFGATE(InteractionParticles)

        // For stuff that cares about it being attacked.
        foreach (var target in targets)
        {
            // We skip weapon -> target interaction, as forensics system applies DNA on hit

            // If the user is using a long-range weapon, this probably shouldn't be happening? But I'll interpret melee as a
            // somewhat messy scuffle. See also, light attacks.
            Interaction.DoContactInteraction(user, target, weapon, true, interactionParticles: false); // WOLFGATE(InteractionParticles)
        }

        var appliedDamage = new DamageSpecifier();

        for (var i = targets.Count - 1; i >= 0; i--)
        {
            var entity = targets[i];
            // We raise an attack attempt here as well,
            // primarily because this was an untargeted wideswing: if a subscriber to that event cared about
            // the potential target (such as for pacifism), they need to be made aware of the target here.
            // In that case, just continue.
            if (!Blocker.CanAttack(user, entity, (weapon, component)))
            {
                targets.RemoveAt(i);
                continue;
            }

            var attackedEvent = new AttackedEvent(meleeUid, user, GetCoordinates(ev.Coordinates));
            RaiseLocalEvent(entity, attackedEvent);
            var modifiedDamage = DamageSpecifier.ApplyModifierSets(damage + hitEvent.BonusDamage + attackedEvent.BonusDamage, hitEvent.ModifiersList);
            // WOLFGATE: apply configured damage after melee modifier sets
            modifiedDamage += hitEvent.PostModifierDamage;

            var damageResult = Damageable.TryChangeDamage(entity, modifiedDamage, origin: user, armorPenetration: component.ArmorPenetration, partMultiplier: component.HeavyPartDamageMultiplier, tool: meleeUid); // Shitmed Change // WOLFGATE(Wolfmed): W1: tool = the weapon, see the light attack above.

            if (damageResult != null && damageResult.GetTotal() > FixedPoint2.Zero)
            {
                _wgMeleeCombat.StaggerGunner(user, entity, meleeUid, true, damageResult.GetTotal().Float()); // WOLFGATE(MeleeCombat): as for a light hit

                // If the target has stamina and is taking blunt damage, they should also take stamina damage based on their blunt to stamina factor
                if (damageResult.DamageDict.TryGetValue("Blunt", out var bluntDamage))
                {
                    // WOLFGATE(MeleeCombat) START: blunt only winds a fighter on guard; an open one goes down
                    // _stamina.TakeStaminaDamage(entity, (bluntDamage * component.BluntStaminaDamageFactor).Float(), visual: false, source: user, with: meleeUid == user ? null : meleeUid);
                    _wgMeleeCombat.BluntStamina(entity, (bluntDamage * component.BluntStaminaDamageFactor).Float(), user, meleeUid == user ? null : meleeUid);
                    // WOLFGATE END
                }

                appliedDamage += damageResult;

                if (meleeUid == user)
                {
                    AdminLogger.Add(LogType.MeleeHit,
                        LogImpact.Medium,
                        $"{ToPrettyString(playerUid):actor} melee attacked (heavy) {ToPrettyString(entity):subject} using their hands and dealt {damageResult.GetTotal():damage} damage");
                }
                else
                {
                    AdminLogger.Add(LogType.MeleeHit,
                        LogImpact.Medium,
                        $"{ToPrettyString(playerUid):actor} melee attacked (heavy) {ToPrettyString(entity):subject} using {ToPrettyString(meleeUid):tool} and dealt {damageResult.GetTotal():damage} damage");
                }
            }
        }

        if (entities.Count != 0)
        {
            var target = entities.First();
            _meleeSound.PlayHitSound(target, playerUid, GetHighestDamageSound(appliedDamage, _protoManager), hitEvent.HitSoundOverride ?? _wolfmedSounds.GetHitSound(target, appliedDamage, meleeUid, user, component), component); // WOLFGATE(Wolfmed): flesh takes Bob's stab or melee sound
            _wolfmedSounds.PlayHitOverlays(target, playerUid, meleeUid, appliedDamage); // WOLFGATE(Wolfmed): playtest 4, as above
        }
        // WOLFGATE(Xenonids) START: a swing that met only wild xenos sounds like a miss
        else if (wgSpared)
        {
            _meleeSound.PlaySwingSound(playerUid, meleeUid, component);
        }
        // WOLFGATE END

        // WOLFGATE(LiveFixes) START: a target the blow destroyed has no transform left, and nothing to flash
        targets.RemoveAll(t => TerminatingOrDeleted(t));
        if (appliedDamage.GetTotal() > FixedPoint2.Zero && targets.Count > 0)
        // WOLFGATE END
        {
            DoDamageEffect(targets, playerUid, Transform(targets[0]));
        }

        // WOLFGATE(MeleeCombat) START: a heavy blow's stamina is paid on its windup; this also refunded it on a whiff
        // // goob edit - stunmeta
        // if (TryComp<StaminaComponent>(user, out var stamina))
        //     // make it not immediate to prevent annoying stamcrits // Mono - scale with targets count
        //     _stamina.TakeStaminaDamage(user, component.HeavyStaminaCost * (targets.Count - 1), stamina, visual: false, immediate: false);
        // WOLFGATE END

        return true;
    }

    public HashSet<EntityUid> ArcRayCast(Vector2 position, Angle angle, Angle arcWidth, float range, MapId mapId, EntityUid ignore) // Goob edit
    {
        // TODO: This is pretty sucky.
        var widthRad = arcWidth;
        var increments = 1 + 35 * (int) Math.Ceiling(widthRad / (2 * Math.PI));
        var increment = widthRad / increments;
        var baseAngle = angle - widthRad / 2;

        var resSet = new HashSet<EntityUid>();

        for (var i = 0; i < increments; i++)
        {
            var castAngle = new Angle(baseAngle + increment * i);
            var res = _physics.IntersectRay(mapId,
                new CollisionRay(position,
                    castAngle.ToWorldVec(),
                    AttackMask),
                range,
                ignore,
                false)
                .Where(hit => !EntityManager.System<Content.Shared._WG.CharacterSize.SharedCharacterSizeSystem>().AreRiding(ignore, hit.HitEntity)) // WOLFGATE(CharacterSize): a swing starts inside whoever rides on the fighter
                .ToList();

            if (res.Count != 0)
            {
                // If there's exact distance overlap, we simply have to deal with all overlapping objects to avoid selecting randomly.
                var resChecked = res.Where(x => x.Distance.Equals(res[0].Distance));
                foreach (var r in resChecked)
                {
                    if (Interaction.InRangeUnobstructed(ignore, r.HitEntity, range + 0.1f, overlapCheck: false))
                        resSet.Add(r.HitEntity);
                    // WOLFGATE(Perch) START: a swing that meets furniture also reaches whoever sits on top of it
                    if (resSet.Contains(r.HitEntity) && HasComp<WGPerchSpotComponent>(r.HitEntity) &&
                        TryComp<WGPerchTakenComponent>(r.HitEntity, out var wgTaken) && wgTaken.Sitter != ignore && Exists(wgTaken.Sitter))
                        resSet.Add(wgTaken.Sitter);
                    // WOLFGATE END
                }

                // WOLFGATE(RaceRodentia) START: a wide swing reaches someone flat under a table
                if (_wgUnderTable.HitUnderTable(res) is { } under
                    && Interaction.InRangeUnobstructed(ignore, under, range + 0.1f, overlapCheck: false))
                    resSet.Add(under);
                // WOLFGATE END
            }
        }

        return resSet;
    }

    protected virtual bool ArcRaySuccessful(EntityUid targetUid,
        Vector2 position,
        Angle angle,
        Angle arcWidth,
        float range,
        MapId mapId,
        EntityUid ignore,
        ICommonSession? session)
    {
        // Only matters for server.
        return true;
    }


    public static string? GetHighestDamageSound(DamageSpecifier modifiedDamage, IPrototypeManager protoManager)
    {
        var groups = modifiedDamage.GetDamagePerGroup(protoManager);

        // Use group if it's exclusive, otherwise fall back to type.
        if (groups.Count == 1)
        {
            return groups.Keys.First();
        }

        var highestDamage = FixedPoint2.Zero;
        string? highestDamageType = null;

        foreach (var (type, damage) in modifiedDamage.DamageDict)
        {
            if (damage <= highestDamage)
                continue;

            highestDamageType = type;
        }

        return highestDamageType;
    }

    protected virtual bool DoDisarm(EntityUid user, DisarmAttackEvent ev, EntityUid meleeUid, MeleeWeaponComponent component, ICommonSession? session)
    {
        var target = GetEntity(ev.Target);

        if (Deleted(target) ||
            user == target)
        {
            return false;
        }

        // Play a sound to give instant feedback; same with playing the animations
        _meleeSound.PlaySwingSound(user, meleeUid, component);
        return true;
    }

    // Mono - separate playerUid
    private void DoLungeAnimation(EntityUid user, EntityUid playerUid, EntityUid weapon, Angle angle, MapCoordinates coordinates, float length, string? animation)
    {
        // TODO: Assert that offset eyes are still okay.
        if (!TryComp(user, out TransformComponent? userXform))
            return;

        var invMatrix = TransformSystem.GetInvWorldMatrix(userXform);
        var localPos = Vector2.Transform(coordinates.Position, invMatrix);

        if (localPos.LengthSquared() <= 0f)
            return;

        localPos = userXform.LocalRotation.RotateVec(localPos);

        // We'll play the effect just short visually so it doesn't look like we should be hitting but actually aren't.
        const float bufferLength = 0.2f;
        var visualLength = length - bufferLength;

        if (localPos.Length() > visualLength)
            localPos = localPos.Normalized() * visualLength;

        DoLunge(user, playerUid, weapon, angle, localPos, animation);
    }

    // Mono - add playerUid
    public abstract void DoLunge(EntityUid user, EntityUid playerUid, EntityUid weapon, Angle angle, Vector2 localPos, string? animation, bool predicted = true);

    // Mono
    public void DoLunge(EntityUid user, EntityUid weapon, Angle angle, Vector2 localPos, string? animation, bool predicted = true)
    {
        DoLunge(user, user, weapon, angle, localPos, animation, predicted);
    }

    /// <summary>
    /// Used to update the MeleeWeapon component on item toggle.
    /// </summary>
    private void OnItemToggle(EntityUid uid, ItemToggleMeleeWeaponComponent itemToggleMelee, ItemToggledEvent args)
    {
        if (!TryComp(uid, out MeleeWeaponComponent? meleeWeapon))
            return;

        if (args.Activated)
        {
            if (itemToggleMelee.ActivatedDamage != null)
            {
                //Setting deactivated damage to the weapon's regular value before changing it.
                itemToggleMelee.DeactivatedDamage ??= meleeWeapon.Damage;
                meleeWeapon.Damage = itemToggleMelee.ActivatedDamage;
            }

            meleeWeapon.HitSound = itemToggleMelee.ActivatedSoundOnHit;

            if (itemToggleMelee.ActivatedSoundOnHitNoDamage != null)
            {
                //Setting the deactivated sound on no damage hit to the weapon's regular value before changing it.
                itemToggleMelee.DeactivatedSoundOnHitNoDamage ??= meleeWeapon.NoDamageSound;
                meleeWeapon.NoDamageSound = itemToggleMelee.ActivatedSoundOnHitNoDamage;
            }

            if (itemToggleMelee.ActivatedSoundOnSwing != null)
            {
                //Setting the deactivated sound on no damage hit to the weapon's regular value before changing it.
                itemToggleMelee.DeactivatedSoundOnSwing ??= meleeWeapon.SwingSound;
                meleeWeapon.SwingSound = itemToggleMelee.ActivatedSoundOnSwing;
            }

            if (itemToggleMelee.DeactivatedSecret)
                meleeWeapon.Hidden = false;
        }
        else
        {
            if (itemToggleMelee.DeactivatedDamage != null)
                meleeWeapon.Damage = itemToggleMelee.DeactivatedDamage;

            meleeWeapon.HitSound = itemToggleMelee.DeactivatedSoundOnHit;

            if (itemToggleMelee.DeactivatedSoundOnHitNoDamage != null)
                meleeWeapon.NoDamageSound = itemToggleMelee.DeactivatedSoundOnHitNoDamage;

            if (itemToggleMelee.DeactivatedSoundOnSwing != null)
                meleeWeapon.SwingSound = itemToggleMelee.DeactivatedSoundOnSwing;

            if (itemToggleMelee.DeactivatedSecret)
                meleeWeapon.Hidden = true;
        }

        Dirty(uid, meleeWeapon);
    }
}
