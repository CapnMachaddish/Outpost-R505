using Content.Server.Administration.Logs;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.MeleeCombat;
using Content.Shared._WG.RaceOni.OpenHands;
using Content.Shared._WG.RaceOni.TwoPalms;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Database;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Rejuvenate;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceOni.TwoPalms;

/// <summary>
/// Catching a heavy blow at the last moment between two palms, and the pull for the weapon that follows. A feint is over
/// before then: whoever guards too early only guards, and a feint catches that as it always does.
/// </summary>
public sealed partial class WGTwoPalmsSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMeleeWeaponSystem _weapons = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StaminaSystem _stamina = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private WGMeleeCombatSystem _melee = default!;
    [Dependency] private WGMoveRulesSystem _rules = default!;
    [Dependency] private WGOpenHandsSystem _open = default!;

    private static readonly ProtoId<DamageTypePrototype> Heat = "Heat";

    /// <summary>The shortest time between two pulls that count, and how fast one without a player pulls.</summary>
    private static readonly TimeSpan PullGap = TimeSpan.FromSeconds(0.08);
    private static readonly TimeSpan OwnPull = TimeSpan.FromSeconds(0.2);

    /// <summary>How long both need after it before they can strike.</summary>
    private static readonly TimeSpan Recover = TimeSpan.FromSeconds(0.6);

    /// <summary>How far apart the two can be, in tiles.</summary>
    private const float Reach = 2.5f;

    private const float Front = 120f;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGTwoPalmsComponent, WGGuardTapEvent>(OnTap);
        SubscribeLocalEvent<WGTwoPalmsComponent, RejuvenateEvent>(OnRejuvenate);
        SubscribeLocalEvent<WGPalmLockComponent, WolfmedBodyHitEvent>(OnHit);
        SubscribeNetworkEvent<WGOniClickEvent>(OnClick);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var locks = EntityQueryEnumerator<WGPalmLockComponent>();
        while (locks.MoveNext(out var uid, out var comp))
        {
            if (TerminatingOrDeleted(comp.Other) || !TryComp<WGPalmLockComponent>(comp.Other, out var other))
            {
                RemComp<WGPalmLockComponent>(uid);
                continue;
            }

            if (!HasComp<ActorComponent>(uid) && now >= comp.NextPull)
            {
                Pull((uid, comp));
                comp.NextPull = now + OwnPull;
            }

            if (!comp.Palms)
                continue;

            var lead = comp.Pulls - other.Pulls;
            var most = CompOrNull<WGTwoPalmsComponent>(uid)?.Lead ?? 1f;
            if (!Holds(uid, comp.Other, comp.Weapon))
                End((uid, comp), false);
            // Whoever backs out of it has lost it, so no key is a way out.
            else if (GivesUp(uid) || GivesUp(comp.Other))
                End((uid, comp), !GivesUp(uid));
            else if (now >= comp.Until || MathF.Abs(lead) >= most)
                End((uid, comp), lead > 0f);
            else if (MathF.Abs(comp.Lead - lead / most) > 0.02f)
            {
                comp.Lead = lead / most;
                Dirty(uid, comp);
            }
        }
    }

    #region The clap

    private void OnTap(Entity<WGTwoPalmsComponent> ent, ref WGGuardTapEvent args)
    {
        if (!args.Handled)
            args.Handled = HasComp<WGPalmLockComponent>(ent) || TryToss(ent) || TryCatch(ent);
    }

    /// <summary>Catches a heavy blow that is about to land, if one is.</summary>
    public bool TryCatch(Entity<WGTwoPalmsComponent> ent)
    {
        var now = _timing.CurTime;
        if (now < ent.Comp.Ready || !_melee.CanFight(ent) || _melee.IsExposed(ent) || _melee.IsVulnerable(ent) || _melee.IsAttackLocked(ent)
            || _melee.Held(ent) != null || !_open.HasEmptyHands(ent)
            || TryComp<StaminaComponent>(ent, out var stamina) && stamina.StaminaDamage + ent.Comp.Stamina >= stamina.CritThreshold)
            return false;

        foreach (var other in _lookup.GetEntitiesInRange<WGMeleeCombatantComponent>(Transform(ent).Coordinates, Reach))
        {
            if (other.Owner == ent.Owner || other.Comp.WindupWeapon is not { } weapon || weapon == other.Owner
                || _melee.WindupShare(other.Comp) < ent.Comp.From || !CanBeCaught(ent, other, weapon))
                continue;

            Begin(ent, other, weapon);
            return true;
        }

        return false;
    }

    /// <summary>Whether this weapon is one that palms can take, coming at them from the front.</summary>
    private bool CanBeCaught(EntityUid uid, EntityUid attacker, EntityUid weapon)
    {
        if (!TryComp<MeleeWeaponComponent>(weapon, out var melee) || HasComp<GunComponent>(weapon) || HasComp<UnremoveableComponent>(weapon)
            || HasComp<WGPalmLockComponent>(attacker) || !_rules.MayLayHandsOn(uid, attacker))
            return false;

        var range = _melee.SwingRange(attacker, weapon, melee.Range) + 0.3f;
        return _melee.Faces(attacker, uid, MathF.Max((float) _melee.SwingAngle(attacker, weapon, melee.Angle).Degrees, 60f))
               && _melee.Faces(uid, attacker, Front) && _interaction.InRangeUnobstructed(uid, attacker, range);
    }

    private void Begin(Entity<WGTwoPalmsComponent> ent, Entity<WGMeleeCombatantComponent> attacker, EntityUid weapon)
    {
        var now = _timing.CurTime;
        ent.Comp.Ready = now + ent.Comp.Cooldown;
        _stamina.TakeStaminaDamage(ent, ent.Comp.Stamina, visual: false);
        _melee.EndWindup(attacker);
        _melee.LowerGuard(ent);
        BurnPalms(ent, attacker, weapon);
        var until = now + ent.Comp.PullTime;
        AddComp(ent.Owner, new WGPalmLockComponent { Palms = true, Other = attacker, Weapon = weapon, Until = until });
        AddComp(attacker.Owner, new WGPalmLockComponent { Other = ent, Weapon = weapon, Until = until });
        _audio.PlayPvs(ent.Comp.Clap, ent);
        _popup.PopupEntity(Loc.GetString("wg-oni-palms-catch", ("user", Identity.Entity(ent, EntityManager)), ("item", weapon)), ent, PopupType.LargeCaution);
        _popup.PopupEntity(Loc.GetString("wg-oni-palms-pull"), ent, ent, PopupType.Medium);
        _popup.PopupEntity(Loc.GetString("wg-oni-palms-pull"), attacker, attacker, PopupType.Medium);
    }

    /// <summary>An energy blade burns both hands. Before the two are locked, or the burn would part them.</summary>
    private void BurnPalms(Entity<WGTwoPalmsComponent> ent, EntityUid attacker, EntityUid weapon)
    {
        var damage = _weapons.GetDamage(weapon, attacker);
        if (!damage.DamageDict.TryGetValue(Heat, out var heat) || heat <= FixedPoint2.Zero)
            return;

        foreach (var hand in new[] { TargetBodyPart.LeftHand, TargetBodyPart.RightHand })
        {
            _damage.TryChangeDamage(ent.Owner, new DamageSpecifier(_proto.Index(Heat), FixedPoint2.New(ent.Comp.Burn)), interruptsDoAfters: false,
                origin: attacker, targetPart: hand);
        }
    }

    #endregion

    #region The pull

    private void OnClick(WGOniClickEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } uid || !TryComp<WGPalmLockComponent>(uid, out var comp) || _timing.CurTime < comp.NextPull)
            return;

        comp.NextPull = _timing.CurTime + PullGap;
        Pull((uid, comp));
    }

    /// <summary>One pull. It is worth more with more stamina left.</summary>
    private void Pull(Entity<WGPalmLockComponent> ent)
    {
        var left = TryComp<StaminaComponent>(ent, out var stamina) && stamina.CritThreshold > 0f
            ? Math.Clamp(1f - stamina.StaminaDamage / stamina.CritThreshold, 0f, 1f)
            : 0.5f;
        ent.Comp.Pulls += 0.75f + 0.5f * left;
    }

    /// <summary>Whether someone left combat mode or lay down.</summary>
    private bool GivesUp(EntityUid uid)
    {
        return !_combat.IsInCombatMode(uid) || _standing.IsDown(uid);
    }

    /// <summary>Whether both can still pull, with the weapon in either of its owner's hands.</summary>
    private bool Holds(EntityUid palms, EntityUid blade, EntityUid weapon)
    {
        return _mobState.IsAlive(palms) && _mobState.IsAlive(blade) && !HasComp<StunnedComponent>(palms) && !HasComp<StunnedComponent>(blade)
               && !TerminatingOrDeleted(weapon) && _hands.IsHolding(blade, weapon, out _)
               && _interaction.InRangeUnobstructed(palms, blade, Reach + 0.5f);
    }

    /// <summary>Someone else's blow parts them, and the weapon stays where it is.</summary>
    private void OnHit(Entity<WGPalmLockComponent> ent, ref WolfmedBodyHitEvent args)
    {
        var palms = ent.Comp.Palms ? ent.Owner : ent.Comp.Other;
        if (TryComp<WGPalmLockComponent>(palms, out var comp))
            End((palms, comp), false);
    }

    private void End(Entity<WGPalmLockComponent> palms, bool won)
    {
        var (other, weapon) = (palms.Comp.Other, palms.Comp.Weapon);
        RemComp<WGPalmLockComponent>(palms);
        RemComp<WGPalmLockComponent>(other);
        _melee.LockAttacks(palms, Recover);
        if (TerminatingOrDeleted(other))
            return;

        _melee.LockAttacks(other, Recover);
        if (!won || TerminatingOrDeleted(weapon) || !_hands.TryDrop(other, weapon, checkActionBlocker: false))
        {
            _popup.PopupEntity(Loc.GetString("wg-oni-palms-lost", ("target", Identity.Entity(other, EntityManager)), ("item", weapon)), other, PopupType.Medium);
            return;
        }

        _hands.TryForcePickupAnyHand(palms, weapon, checkActionBlocker: false);
        if (TryComp<WGTwoPalmsComponent>(palms, out var comp))
        {
            comp.Won = weapon;
            comp.TossUntil = _timing.CurTime + comp.TossTime;
        }

        _popup.PopupEntity(Loc.GetString("wg-oni-palms-won", ("user", Identity.Entity(palms, EntityManager)), ("item", weapon)), palms, PopupType.LargeCaution);
        _adminLog.Add(LogType.DisarmedAction, LogImpact.Low, $"{ToPrettyString(palms.Owner):player} pulled {ToPrettyString(weapon):item} from {ToPrettyString(other):target}");
    }

    /// <summary>Tosses the weapon they just won over the shoulder.</summary>
    private bool TryToss(Entity<WGTwoPalmsComponent> ent)
    {
        if (ent.Comp.Won is not { } weapon || _timing.CurTime >= ent.Comp.TossUntil)
            return false;

        ent.Comp.Won = null;
        if (TerminatingOrDeleted(weapon) || !_hands.IsHolding(ent.Owner, weapon, out _) || !_hands.TryDrop(ent, weapon, checkActionBlocker: false))
            return false;

        var behind = -_transform.GetWorldRotation(ent).ToWorldVec();
        _throwing.TryThrow(weapon, behind * ent.Comp.TossDistance, 5f, ent, pushbackRatio: 0f);
        return true;
    }

    private void OnRejuvenate(Entity<WGTwoPalmsComponent> ent, ref RejuvenateEvent args)
    {
        ent.Comp.Ready = TimeSpan.Zero;
    }

    #endregion
}
