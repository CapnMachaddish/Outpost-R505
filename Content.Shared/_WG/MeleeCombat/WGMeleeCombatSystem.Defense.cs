using Content.Shared._WG.RaceOni.Kata;
using Content.Shared._WG.RaceOni.TwoPalms;
using Content.Shared.Damage.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Wieldable.Components;

namespace Content.Shared._WG.MeleeCombat;

public sealed partial class WGMeleeCombatSystem
{
    #region Guard

    /// <summary>The guard key: down raises guard, or feints during a windup; up lowers it.</summary>
    public void GuardKey(EntityUid uid, bool down)
    {
        if (!TryComp<WGMeleeCombatantComponent>(uid, out var combatant))
            return;

        if (!down)
        {
            LowerGuard((uid, combatant));
            return;
        }

        if (combatant.WindupWeapon != null)
        {
            TryFeint((uid, combatant));
            return;
        }

        // Two palms may catch the blow instead (RaceOni).
        var tap = new WGGuardTapEvent();
        RaiseLocalEvent(uid, ref tap);
        if (!tap.Handled)
            TryRaiseGuard((uid, combatant));
    }

    /// <summary>
    /// Raises guard, for a little stamina that a parry or deflection gives back. Raised fresh off cooldown with the
    /// stamina for it, it opens a parry window unless <paramref name="parry"/> is false (an NPC's reflex guard).
    /// </summary>
    public bool TryRaiseGuard(Entity<WGMeleeCombatantComponent> ent, bool parry = true)
    {
        var (uid, combatant) = ent;
        if (combatant.Guarding || combatant.WindupWeapon != null || HasComp<WGPalmLockComponent>(uid) || !CanGuard(uid) || IsExposed(uid))
            return false;

        var now = _timing.CurTime;
        var weapon = HeldWeapon(uid);
        // A gun's stock blocks, but it's no fencing weapon.
        parry &= !HasComp<GunComponent>(weapon);
        combatant.GuardRaisedAt = now;
        Exert(combatant);
        Wind(uid, Stat(uid, weapon, WGMeleeStat.GuardRaiseCost));
        if (parry && (now < combatant.ParryReadyAt || IsVulnerable(uid) ||
                      !HasStamina(uid, Stat(uid, weapon, WGMeleeStat.ParryMinStamina))))
            NotReady(uid);
        else if (parry)
        {
            var window = Stat(uid, weapon, WGMeleeStat.ParryWindow);
            combatant.ParryWindowEnd = now + TimeSpan.FromSeconds(MathF.Max(window, 0f));
            combatant.ParryReadyAt = now + Seconds(uid, weapon, WGMeleeStat.ParryCooldown);
        }

        SetGuarding(ent, true);
        return true;
    }

    public void SetGuarding(Entity<WGMeleeCombatantComponent> ent, bool guarding)
    {
        if (!guarding)
        {
            ent.Comp.ParryWindowEnd = TimeSpan.Zero;
            if (ent.Comp.Guarding)
            {
                ent.Comp.GuardLoweredAt = _timing.CurTime;
                Exert(ent.Comp);
            }
        }

        ent.Comp.Guarding = guarding;
        if (guarding)
            KeepBusy(ent);
        Dirty(ent);
        _movementSpeed.RefreshMovementSpeedModifiers(ent);
    }

    public void LowerGuard(EntityUid uid)
    {
        if (TryComp<WGMeleeCombatantComponent>(uid, out var combatant))
            LowerGuard((uid, combatant));
    }

    private void LowerGuard(Entity<WGMeleeCombatantComponent> ent)
    {
        if (ent.Comp.Guarding)
            SetGuarding(ent, false);
    }

    private void OnCombatantSpeed(Entity<WGMeleeCombatantComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.Guarding)
        {
            var speed = Stat(ent, HeldWeapon(ent), WGMeleeStat.GuardSpeed);
            args.ModifySpeed(speed, speed);
        }

        if (ent.Comp.WindupWeapon is { } weapon)
        {
            var speed = Stat(ent, weapon, WGMeleeStat.WindupSpeed);
            args.ModifySpeed(speed, speed);
        }

        var winded = WindedSpeed(ent, ent.Comp);
        if (winded < 1f)
            args.ModifySpeed(winded, winded);
    }

    #endregion

    #region Defense

    /// <summary>
    /// Called by the melee system for each body a blow is about to land on. Returns true when the blow is stopped by an
    /// evasion, a guard, a parry, a deflection or a clash; false when it lands, after breaking whatever it broke on the
    /// way.
    /// </summary>
    public bool TryDefend(EntityUid attacker, EntityUid target, EntityUid weapon, MeleeWeaponComponent melee, bool heavy)
    {
        var damage = BodyDamage(weapon, attacker, melee);
        var mode = CurrentMode(attacker, weapon);
        RememberBlow(attacker, target);

        if (!TryComp<WGMeleeCombatantComponent>(target, out var defender))
        {
            if (NoGrip(attacker, target, mode, heavy) || TryCover(attacker, target, weapon, mode, damage, heavy)
                || KataTakesBlow(attacker, target, weapon, heavy))
                return true;

            Land(attacker, target, weapon, null, mode, damage, heavy);
            return false;
        }

        var now = _timing.CurTime;
        var defense = HeldWeapon(target);

        if (now < defender.EvadeUntil)
        {
            if (defender.EvadeRefund)
            {
                defender.EvadeRefund = false;
                Dirty(target, defender);
                _stamina.TakeStaminaDamage(target, -Stat(target, defense, WGMeleeStat.DodgeEvadeRefund), visual: false);
            }

            _kata.Clear(attacker);
            // An evasion shows as the dodge's afterimage, so it strikes no sparks.
            _popup.PopupPredicted(Loc.GetString("wg-melee-evaded", ("target", target)), target, attacker,
                PopupType.Small);
            return true;
        }

        // Brief all-around auto-defend after a parry or deflection against other attackers in 1vX fights.
        if (now < defender.AutoDefendUntil && attacker != defender.AutoDefendSource)
        {
            _audio.PlayPredicted(GuardSound, target, attacker);
            Effect(WGMeleeEffect.Guarded, target, attacker, weapon, attacker);
            return true;
        }

        var arc = Stat(target, defense, WGMeleeStat.GuardArc);

        // A heavy blow meeting a heavy under way crosses it.
        if (heavy && defender.WindupWeapon is { } windup && Faces(target, attacker, Stat(target, windup, WGMeleeStat.GuardArc)) &&
            ClashReady(target, defender, windup))
        {
            Clash(attacker, weapon, (target, defender), windup);
            return true;
        }

        if (!defender.Guarding || IsExposed(target) || !Faces(target, attacker, arc))
        {
            if (NoGrip(attacker, target, mode, heavy) || TryCover(attacker, target, weapon, mode, damage, heavy)
                || KataTakesBlow(attacker, target, weapon, heavy))
                return true;

            Land(attacker, target, weapon, defender, mode, damage, heavy);
            return false;
        }

        var riposte = TryComp<WGMeleeCombatantComponent>(attacker, out var striker) && Riposting(striker);
        var deflect = false;
        if (!IsVulnerable(target) && !riposte && now < defender.ParryWindowEnd)
        {
            if (!heavy)
            {
                Parry(attacker, weapon, (target, defender), defense);
                return true;
            }

            // A heavy blow is too much to throw back; a fresh guard turns it aside instead, unless it's a guard breaker.
            deflect = mode.Deflectable;
        }

        var cost = GuardCost(attacker, weapon, target, defense, mode, damage, heavy, deflect);

        // The same swing already took its price for someone this guard covers (RaceOni).
        if (!deflect && AlreadyPaid(target, attacker))
            cost = 0f;

        // A timed deflection always holds; its cost only winds the defender.
        if (deflect)
        {
            Wind(target, cost, attacker, weapon);
            Deflect(attacker, weapon, (target, defender), defense);
            return true;
        }

        if (HoldGuard(attacker, weapon, (target, defender), defense, cost))
        {
            var guarded = new WGMeleeGuardedEvent(attacker, weapon, heavy, mode);
            RaiseLocalEvent(target, ref guarded);
            return true;
        }

        // The guard gave way: the blow lands and leaves the body open.
        Land(attacker, target, weapon, defender, mode, damage, heavy);
        return false;
    }

    /// <summary>
    /// What stopping a blow costs a guard. A fighter's light blow costs it a share of what it cost to swing, before any
    /// chain surcharge, so holding guard outlasts mashing and a parry wins outright. Heavy blows, and blows from bodies
    /// that pay nothing to swing, cost by damage.
    /// </summary>
    private float GuardCost(EntityUid attacker, EntityUid weapon, EntityUid defender, EntityUid defense,
        WGMeleeModePrototype mode, float damage, bool heavy, bool deflect)
    {
        var cost = heavy || !HasComp<WGMeleeCombatantComponent>(attacker)
            ? damage * Stat(defender, defense, WGMeleeStat.GuardStaminaRatio)
            : LightCost(attacker, weapon) * Stat(defender, defense, WGMeleeStat.LightGuardShare);
        // Light punches are the same in every school (RaceOni).
        if (heavy || !mode.BareHanded)
            cost *= mode.GuardDrainMultiplier;
        if (defense == defender || HasComp<GunComponent>(defense))
            cost *= Stat(defender, defense, WGMeleeStat.UnarmedGuardMultiplier);
        if (IsVulnerable(defender))
            cost *= 2f;
        if (deflect)
            cost *= Stat(defender, defense, WGMeleeStat.DeflectGuardCost);
        else if (heavy)
            cost *= Stat(defender, defense, WGMeleeStat.HeavyGuardDrain);

        return cost;
    }

    /// <summary>Has a held guard pay for a blow. Returns false when it can't: the guard breaks and its holder is left open.</summary>
    private bool HoldGuard(EntityUid attacker, EntityUid weapon, Entity<WGMeleeCombatantComponent> defender, EntityUid defense, float cost)
    {
        if (cost <= 0f || !TryComp<StaminaComponent>(defender, out var stamina) ||
            _stamina.TryTakeStamina(defender, cost, stamina, attacker, weapon))
        {
            MarkPaid(defender, attacker);
            _audio.PlayPredicted(GuardSound, defender, attacker);
            Effect(WGMeleeEffect.Guarded, defender, attacker, weapon, attacker);
            return true;
        }

        Effect(WGMeleeEffect.GuardBroken, defender, attacker, weapon, attacker, Facing(defender));
        SetGuarding(defender, false);
        Expose(defender, defense, Seconds(defender, defense, WGMeleeStat.GuardBreakTime));
        _popup.PopupPredicted(Loc.GetString("wg-melee-guard-broken-self"),
            Loc.GetString("wg-melee-guard-broken", ("target", defender.Owner)), defender, attacker, PopupType.MediumCaution);
        return false;
    }

    /// <summary>Whether a throwing blow finds nothing to hold: its target isn't in the attacker's grip. Such a blow does nothing.</summary>
    private bool NoGrip(EntityUid attacker, EntityUid target, WGMeleeModePrototype mode, bool heavy)
    {
        return heavy && mode.ThrowDistance > 0f && HasComp<MobStateComponent>(target) && Held(attacker) != target;
    }

    /// <summary>
    /// A shove into the front of a raised guard only winds its target, as a guarded blow would, so a shove can't knock a
    /// guarding fighter down. Returns false when the guard doesn't meet it. Server-side, as disarms are.
    /// </summary>
    public bool TryGuardShove(EntityUid target, EntityUid shover, float stamina)
    {
        if (!TryComp<WGMeleeCombatantComponent>(target, out var defender) || !defender.Guarding || IsExposed(target) ||
            !Faces(target, shover, Stat(target, HeldWeapon(target), WGMeleeStat.GuardArc)))
            return false;

        Wind(target, stamina, shover);
        _audio.PlayPvs(GuardSound, target);
        Effect(WGMeleeEffect.Guarded, target, shover, null, null);
        return true;
    }

    /// <summary>
    /// Stamina a landed blunt blow knocks out of a body. A fighter in combat mode is only winded by it, so clubbing
    /// wears a fighter down but only puts one down once exposed; anyone else takes it in full.
    /// </summary>
    public void BluntStamina(EntityUid target, float amount, EntityUid source, EntityUid? with)
    {
        if (HasComp<WGMeleeCombatantComponent>(target) && _combatMode.IsInCombatMode(target) && !IsExposed(target))
        {
            Wind(target, amount, source, with);
            return;
        }

        _stamina.TakeStaminaDamage(target, amount, visual: false, source: source, with: with);
    }

    /// <summary>
    /// Holds a gunner's fire for a moment after a melee blow. Called with the damage it dealt through armour: a blow
    /// under <see cref="WGMeleeStat.GunFlinchMinDamage"/> is too weak to, so a crowd's punches can't keep a gun silent.
    /// </summary>
    public void StaggerGunner(EntityUid attacker, EntityUid target, EntityUid weapon, bool heavy, float dealt)
    {
        if (attacker == target || dealt < Stat(attacker, weapon, WGMeleeStat.GunFlinchMinDamage))
            return;

        var held = HeldWeapon(target);
        if (held == target || !HasComp<GunComponent>(held))
            return;

        var flinch = Stat(attacker, weapon, heavy ? WGMeleeStat.GunHeavyFlinchTime : WGMeleeStat.GunLightFlinchTime);
        if (CurrentMode(attacker, weapon).StaggerStamina > 0f)
            flinch *= 1.35f;
        if (!HasComp<WieldableComponent>(held))
            flinch *= 0.5f;

        if (flinch <= 0f)
            return;

        var status = Status(target);
        var until = _timing.CurTime + TimeSpan.FromSeconds(flinch);
        if (until <= status.ShootStaggerUntil)
            return;

        status.ShootStaggerUntil = until;
        Dirty(target, status);
    }

    /// <summary>A blow that lands breaks an early windup, staggers by its mode and kicks a gunner's aim.</summary>
    private void Land(EntityUid attacker, EntityUid target, EntityUid weapon, WGMeleeCombatantComponent? defender,
        WGMeleeModePrototype mode, float damage, bool heavy)
    {
        if (!heavy && TryComp<WGMeleeCombatantComponent>(attacker, out var striker))
            striker.LightLanded = true;

        var landed = new WGMeleeLandedEvent(attacker, weapon, heavy, mode);
        RaiseLocalEvent(target, ref landed);
        KataBlow(attacker, target, weapon, heavy);

        // Past the commit point the heavy keeps coming: the blow still hurts, but only an early read stops it.
        // So does one with a breath behind it (RaceOni).
        if (defender is { WindupWeapon: { } windup } && !Committed(target, defender, windup) && !_breath.IsSteady(target))
        {
            EndWindup((target, defender));
            Wind(target, Stat(target, windup, WGMeleeStat.InterruptStamina), attacker, weapon);
            _popup.PopupPredicted(Loc.GetString("wg-melee-interrupted-self"),
                Loc.GetString("wg-melee-interrupted", ("target", target)), target, attacker, PopupType.SmallCaution);
        }

        if (mode.StaggerStamina > 0f && damage > 0f)
        {
            Wind(target, mode.StaggerStamina * damage, attacker, weapon);
        }

        // Landing a melee blow on someone holding a gun kicks their aim. StaggerGunner holds their fire, once it's known
        // what the blow dealt.
        if (attacker != target && HeldWeapon(target) is { } held && held != target &&
            TryComp<GunComponent>(held, out var gun))
        {
            var kick = heavy ? 18f : 8f;
            gun.CurrentAngle = Angle.FromDegrees(Math.Min(gun.CurrentAngle.Degrees + kick, gun.MaxAngleModified.Degrees));
            DirtyField(held, gun, nameof(GunComponent.CurrentAngle));
        }
    }

    /// <summary>
    /// A light blow met fresh: the attacker is thrown open, the defender catches its breath, and the defender's next
    /// light blow is a riposte.
    /// </summary>
    private void Parry(EntityUid attacker, EntityUid weapon, Entity<WGMeleeCombatantComponent> defender, EntityUid defense)
    {
        Expose(attacker, weapon, Seconds(attacker, weapon, WGMeleeStat.ExposedTime));
        LockAttacks(attacker, Seconds(defender, defense, WGMeleeStat.ParryAttackLock));
        Wind(attacker, Stat(defender, defense, WGMeleeStat.ParryAttackerStamina), defender, defense);
        _stamina.TakeStaminaDamage(defender, -(Stat(defender, defense, WGMeleeStat.ParryStaminaRefund) +
                                               Stat(defender, defense, WGMeleeStat.GuardRaiseCost)), visual: false);
        TurnAside(attacker, weapon, defender, defense, WGMeleeEffect.Parried, "wg-melee-parried");
        _kata.Clear(attacker);
        _kata.Step(defender, WGKataStep.Parry, attacker);
        var parried = new WGMeleeParriedEvent(attacker, weapon);
        RaiseLocalEvent(defender, ref parried);
    }

    /// <summary>
    /// A heavy blow turned aside by a fresh guard: the attacker staggers, the guard holds cheaply and gets back what
    /// raising it cost, and the defender's next light blow is a riposte.
    /// </summary>
    private void Deflect(EntityUid attacker, EntityUid weapon, Entity<WGMeleeCombatantComponent> defender, EntityUid defense)
    {
        _stamina.TakeStaminaDamage(defender, -Stat(defender, defense, WGMeleeStat.GuardRaiseCost), visual: false);
        LockAttacks(attacker, Seconds(defender, defense, WGMeleeStat.DeflectAttackLock));
        Wind(attacker, Stat(defender, defense, WGMeleeStat.DeflectAttackerStamina), defender, defense);
        TurnAside(attacker, weapon, defender, defense, WGMeleeEffect.Deflected, "wg-melee-deflected");
    }

    /// <summary>What a parry and a deflection share: the parry is spent, and a riposte and auto-defend open.</summary>
    private void TurnAside(EntityUid attacker, EntityUid weapon, Entity<WGMeleeCombatantComponent> defender,
        EntityUid defense, WGMeleeEffect kind, LocId popup)
    {
        var now = _timing.CurTime;
        defender.Comp.ParryWindowEnd = now;
        defender.Comp.ParryReadyAt = now + Seconds(defender, defense, WGMeleeStat.ParryRecovery);
        defender.Comp.RiposteUntil = now + Seconds(defender, defense, WGMeleeStat.RiposteTime);
        defender.Comp.AutoDefendUntil = now + Seconds(defender, defense, WGMeleeStat.ParryAutoDefendTime);
        defender.Comp.AutoDefendSource = attacker;
        Dirty(defender);

        _audio.PlayPredicted(ParrySound, defender, attacker);
        _popup.PopupPredicted(Loc.GetString(popup, ("target", defender.Owner), ("attacker", attacker)),
            defender, attacker, PopupType.Medium);
        Effect(kind, defender, attacker, weapon, attacker);
    }

    /// <summary>
    /// A heavy blow meets a committed heavy and goes no further. The stronger by a clear margin knocks the other's
    /// weapon away; otherwise both reel.
    /// </summary>
    private void Clash(EntityUid attacker, EntityUid weapon, Entity<WGMeleeCombatantComponent> defending, EntityUid defense)
    {
        var defender = defending.Owner;
        StopSwing(attacker);
        EndWindup(defending);

        var attack = ClashPower(attacker, weapon);
        var guard = ClashPower(defender, defense);
        _audio.PlayPredicted(ClashSound, defender, attacker);
        Effect(WGMeleeEffect.Clashed, defender, attacker, weapon, attacker);

        // Each side has to beat the other by its own margin to disarm it.
        if (attack >= guard * Stat(attacker, weapon, WGMeleeStat.ClashMargin))
        {
            Disarm(defender, defense, attacker);
            return;
        }

        if (guard >= attack * Stat(defender, defense, WGMeleeStat.ClashMargin))
        {
            Disarm(attacker, weapon, defender);
            return;
        }

        foreach (var (body, held) in new[] { (attacker, weapon), (defender, defense) })
        {
            Wind(body, Stat(body, held, WGMeleeStat.ClashDrawStamina));
            LockAttacks(body, Seconds(body, held, WGMeleeStat.ClashAttackLock));
        }

        _popup.PopupPredicted(Loc.GetString("wg-melee-clash", ("target", defender), ("attacker", attacker)),
            defender, attacker, PopupType.Medium);
    }

    private float ClashPower(EntityUid body, EntityUid weapon)
    {
        if (!TryComp<MeleeWeaponComponent>(weapon, out var melee))
            return 0f;

        var power = HeavyDamage(body, weapon, melee) * CurrentMode(body, weapon).ClashMultiplier;
        if (TryComp<WieldableComponent>(weapon, out var wieldable) && wieldable.Wielded)
            power *= Stat(body, weapon, WGMeleeStat.ClashWieldedBonus);
        if (TryComp<StaminaComponent>(body, out var stamina) && stamina.CritThreshold > 0f)
            power *= 1f - 0.5f * Math.Clamp(stamina.StaminaDamage / stamina.CritThreshold, 0f, 1f);
        return power;
    }

    /// <summary>
    /// A weapon's damage as a heavy blow, whether or not its body is releasing one, so both sides of a clash weigh
    /// alike and the swinging side gets no free edge.
    /// </summary>
    private float HeavyDamage(EntityUid body, EntityUid weapon, MeleeWeaponComponent melee)
    {
        if (!TryComp<WGMeleeCombatantComponent>(body, out var combatant))
            return BodyDamage(weapon, body, melee);

        var releasing = combatant.Releasing;
        combatant.Releasing = true;
        var damage = BodyDamage(weapon, body, melee);
        combatant.Releasing = releasing;
        return damage;
    }

    /// <summary>The loser of a clash: its weapon drops at its feet and it's left open.</summary>
    private void Disarm(EntityUid loser, EntityUid weapon, EntityUid winner)
    {
        Expose(loser, weapon, Seconds(loser, weapon, WGMeleeStat.ExposedTime));
        _popup.PopupPredicted(Loc.GetString("wg-melee-clash-won", ("winner", winner), ("loser", loser)),
            loser, winner, PopupType.MediumCaution);

        // Moving an item out of someone else's hand doesn't predict cleanly; the server does it.
        if (weapon != loser && _net.IsServer)
            _hands.TryDrop(loser, weapon, checkActionBlocker: false);
    }

    private void StopSwing(EntityUid attacker)
    {
        if (TryComp<WGMeleeCombatantComponent>(attacker, out var striker))
            striker.SwingStopped = true;
    }

    /// <summary>
    /// Whether a clash stopped this fighter's swing since it began. Called by the melee system between the
    /// bodies a heavy blow sweeps, so a stopped blow hits none of the rest.
    /// </summary>
    public bool SwingStopped(EntityUid attacker)
    {
        return TryComp<WGMeleeCombatantComponent>(attacker, out var striker) && striker.SwingStopped;
    }

    #endregion
}
