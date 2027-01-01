using System.Numerics;
using Content.Shared._Mono.Claws.ClawTypes;
using Content.Shared._Mono.Claws.Components;
using Content.Shared._WG.RaceOni.OpenHands;
using Content.Shared._WG.RaceOni.TwoPalms;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Item;
using Content.Shared.MouseRotator;
using Content.Shared.Popups;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.MeleeCombat;

public sealed partial class WGMeleeCombatSystem
{
    /// <summary>The mode of a weapon that offers none, so a blow always has one.</summary>
#pragma warning disable RA0039 // Stands in for "no mode": every field at its default, and never indexed.
    private static readonly WGMeleeModePrototype NoMode = new();
#pragma warning restore RA0039

    #region Windup

    private void OnWindupStart(WGHeavyWindupStartEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is { } user && GetEntity(msg.Weapon) is { Valid: true } weapon)
            TryStartWindup(user, weapon);
    }

    /// <summary>Starts winding up a heavy blow, paying its stamina up front. The blow lands when the windup ends.</summary>
    public bool TryStartWindup(EntityUid user, EntityUid weapon)
    {
        if (!TryComp<WGMeleeCombatantComponent>(user, out var combatant) || combatant.WindupWeapon != null || HasComp<WGPalmLockComponent>(user) ||
            !_melee.TryGetWeapon(user, out var held, out var melee) || held != weapon ||
            !CanFight(user) || IsAttackLocked(user) || melee.NextAttack > _timing.CurTime || KeepsToLightBlows(user))
            return false;

        if (weapon == user && !CanUseSchool(user))
            return false;

        // A blow the weapon would refuse on release, such as an unwielded two-hander's, isn't wound up or paid for.
        var attempt = new AttemptMeleeEvent(user);
        RaiseLocalEvent(weapon, ref attempt);
        if (attempt.Cancelled)
        {
            if (attempt.Message != null)
                _popup.PopupClient(attempt.Message, weapon, user);
            return false;
        }

        var cost = SwingCost(user, weapon, WGMeleeStat.HeavyStaminaCost, heavy: true);
        if (!CanAfford(user, cost))
        {
            TooTired(user);
            return false;
        }

        _stamina.TakeStaminaDamage(user, cost, visual: false, immediate: false);

        var rate = MathF.Max(_melee.GetAttackRate(weapon, user, melee), 0.01f);
        var seconds = Math.Clamp(Stat(user, weapon, WGMeleeStat.WindupTime) / rate,
            Stat(user, weapon, WGMeleeStat.WindupMin),
            MathF.Max(Stat(user, weapon, WGMeleeStat.WindupMax), Stat(user, weapon, WGMeleeStat.WindupMin)));
        seconds *= CurrentMode(user, weapon).WindupMultiplier;

        var now = _timing.CurTime;
        LowerGuard((user, combatant));
        combatant.WindupWeapon = weapon;
        KeepBusy(user);
        combatant.CommitCued = false;
        combatant.WindupStart = now;
        combatant.WindupEnd = now + TimeSpan.FromSeconds(MathF.Max(seconds, 0f));
        Exert(combatant);
        Dirty(user, combatant);
        _movementSpeed.RefreshMovementSpeedModifiers(user);
        SetTurnSpeed(user, Stat(user, weapon, WGMeleeStat.WindupTurnSpeed));

        _audio.PlayPredicted(WindupSound, user, user);
        return true;
    }

    /// <summary>How far through its windup a body is, from 0 to 1.</summary>
    public float WindupShare(WGMeleeCombatantComponent combatant)
    {
        if (combatant.WindupWeapon == null)
            return 0f;

        var length = (combatant.WindupEnd - combatant.WindupStart).TotalSeconds;
        if (length <= 0)
            return 1f;

        return (float) Math.Clamp((_timing.CurTime - combatant.WindupStart).TotalSeconds / length, 0, 1);
    }

    /// <summary>Ends a windup, released or dropped. The stamina it cost stays spent.</summary>
    public void EndWindup(Entity<WGMeleeCombatantComponent> ent)
    {
        if (ent.Comp.WindupWeapon == null)
            return;

        ent.Comp.WindupWeapon = null;
        Exert(ent.Comp);
        Dirty(ent);
        _movementSpeed.RefreshMovementSpeedModifiers(ent);
        SetTurnSpeed(ent, FreeTurnSpeed);
    }

    /// <summary>
    /// Holds a windup's aim: past the commit point the body turns only slowly, so its wedge shows where the blow goes
    /// while it can still follow a sidestep a little.
    /// </summary>
    private void HoldWindupAim(Entity<WGMeleeCombatantComponent> ent)
    {
        if (ent.Comp.WindupWeapon is { } weapon && Committed(ent, ent.Comp, weapon))
            SetTurnSpeed(ent, Stat(ent, weapon, WGMeleeStat.WindupCommitTurnSpeed));
    }

    /// <summary>
    /// Whether a windup is past its commit point: no longer broken by blows, feinted or dodge-cancelled, and a heavy on
    /// it clashes.
    /// </summary>
    public bool Committed(EntityUid uid, WGMeleeCombatantComponent combatant, EntityUid weapon)
    {
        return WindupShare(combatant) >= Stat(uid, weapon, WGMeleeStat.WindupCommitShare);
    }

    /// <summary>
    /// Whether a heavy blow on this windup clashes: once it is committed, or has run <see cref="WGMeleeStat.ClashReadyTime"/>,
    /// so a heavy started in answer to another meets it instead of being broken by it.
    /// </summary>
    public bool ClashReady(EntityUid uid, WGMeleeCombatantComponent combatant, EntityUid weapon)
    {
        return Committed(uid, combatant, weapon) ||
               _timing.CurTime - combatant.WindupStart >= Seconds(uid, weapon, WGMeleeStat.ClashReadyTime);
    }

    /// <summary>Caps how fast a body steered by the mouse turns, in degrees per second.</summary>
    private void SetTurnSpeed(EntityUid uid, double degreesPerSecond)
    {
        if (!TryComp<MouseRotatorComponent>(uid, out var rotator) || rotator.RotationSpeed.Equals(degreesPerSecond))
            return;

        rotator.RotationSpeed = degreesPerSecond;
        Dirty(uid, rotator);
    }

    /// <summary>
    /// Whether a released heavy aims where its body faces. The client aims it along the facing; this refuses one sent
    /// anywhere else.
    /// </summary>
    private bool AimsAhead(EntityUid attacker, AttackEvent attack)
    {
        var target = _transform.ToMapCoordinates(GetCoordinates(attack.Coordinates));
        var origin = _transform.GetMapCoordinates(attacker);
        // Of two wedges only one is real. Turned back by as much, a blow in that one is straight ahead.
        if (TryComp<WGMeleeCombatantComponent>(attacker, out var combatant) && combatant.WindupWeapon is { } weapon
            && SplitOffset(attacker, combatant, weapon) is var offset && offset != Angle.Zero)
        {
            var back = origin.Position + (-offset).RotateVec(target.Position - origin.Position);
            return target.MapId != origin.MapId || FacesPoint(attacker, back, SplitAimArc);
        }

        return target.MapId != origin.MapId || FacesPoint(attacker, target.Position, HeavyAimArc);
    }

    #endregion

    #region Feint

    /// <summary>
    /// Breaks off a windup before its feint cutoff. Anyone in front who raised guard against it is caught: their parry
    /// is spent, they can't attack for a moment, and they're vulnerable for a while.
    /// </summary>
    private void TryFeint(Entity<WGMeleeCombatantComponent> ent)
    {
        var (uid, combatant) = ent;
        if (combatant.WindupWeapon is not { } weapon)
            return;

        var now = _timing.CurTime;
        if (now < combatant.NextFeint)
        {
            _popup.PopupClient(Loc.GetString("wg-melee-feint-cooldown"), uid, uid, PopupType.Small);
            return;
        }

        // The rim says the blow is coming; it can't be taken back.
        if (Committed(uid, combatant, weapon))
        {
            _popup.PopupClient(Loc.GetString("wg-melee-feint-committed"), uid, uid, PopupType.Small);
            return;
        }

        var cost = Stat(uid, weapon, WGMeleeStat.FeintStaminaCost);
        if (!CanAfford(uid, cost))
        {
            TooTired(uid);
            return;
        }

        _stamina.TakeStaminaDamage(uid, cost, visual: false, immediate: false);
        // A little past the blade's reach: a guard raised while stepping back from the windup is still a reaction to it.
        var range = (TryComp<MeleeWeaponComponent>(weapon, out var melee) ? melee.Range : 1.5f) +
                    Stat(uid, weapon, WGMeleeStat.FeintReach);
        var arc = Stat(uid, weapon, WGMeleeStat.GuardArc);
        var vulnerable = Seconds(uid, weapon, WGMeleeStat.FeintVulnerableTime);
        var locked = Seconds(uid, weapon, WGMeleeStat.FeintCatchLock);
        var memory = Seconds(uid, weapon, WGMeleeStat.FeintGuardMemory);
        var caught = false;

        foreach (var other in _lookup.GetEntitiesInRange<WGMeleeCombatantComponent>(Transform(uid).Coordinates, range))
        {
            if (other.Owner == uid || !Faces(uid, other, arc))
                continue;

            // A guard raised or a dodge spent against this windup, still active or only just ended.
            var guarded = other.Comp.GuardRaisedAt >= combatant.WindupStart &&
                          (other.Comp.Guarding || now - other.Comp.GuardLoweredAt <= memory);
            var dodged = other.Comp.DodgeStartedAt >= combatant.WindupStart &&
                         (now < other.Comp.EvadeUntil || now - other.Comp.EvadeUntil <= memory);
            if (!guarded && !dodged)
                continue;

            var status = Status(other);
            if (now + vulnerable > status.VulnerableUntil)
                status.VulnerableUntil = now + vulnerable;
            Dirty(other, status);
            other.Comp.ParryWindowEnd = now;
            other.Comp.ParryReadyAt = now + Seconds(other, HeldWeapon(other), WGMeleeStat.ParryCooldown);
            if (dodged && now < other.Comp.EvadeUntil)
                other.Comp.EvadeUntil = now;
            Dirty(other);
            LockAttacks(other, locked);
            Effect(WGMeleeEffect.FeintCaught, other, uid, weapon, uid, Facing(other));
            _popup.PopupPredicted(Loc.GetString("wg-melee-feinted", ("target", other.Owner), ("user", uid)), other,
                uid, PopupType.MediumCaution);
            caught = true;
        }

        // A feint that pays off gives back part of what the windup cost.
        if (caught)
            _stamina.TakeStaminaDamage(uid, -Stat(uid, weapon, WGMeleeStat.FeintCatchRefund), visual: false);

        combatant.NextFeint = now + Seconds(uid, weapon, WGMeleeStat.FeintCooldown);
        Effect(WGMeleeEffect.Feinted, uid, null, weapon, uid, Facing(uid));
        EndWindup(ent);
        _audio.PlayPredicted(FeintSound, uid, uid);
    }

    #endregion

    #region Dodge

    /// <summary>
    /// Dashes the way the body is moving (or slips in place when weightless) and evades blows for a moment. A body
    /// standing still doesn't dodge.
    /// </summary>
    public bool TryDodge(EntityUid uid)
    {
        if (HasComp<WGPalmLockComponent>(uid))
            return false;

        var direction = _mover.GetWishDir(uid);
        if (direction.LengthSquared() <= 1e-4f && TryFallFlat(uid))
            return true;

        if (direction.LengthSquared() <= 1e-4f || !TryComp<WGMeleeCombatantComponent>(uid, out var combatant) ||
            !CanFight(uid))
            return false;

        // A body reeling from a parry, deflection, clash or feint can't slip away from the punish, and a committed
        // heavy can't be dodge-cancelled.
        var now = _timing.CurTime;
        if (now < combatant.NextDodge || IsAttackLocked(uid) || Stance(uid)?.Rooted == true ||
            combatant.WindupWeapon is { } windup && Committed(uid, combatant, windup))
        {
            NotReady(uid);
            return false;
        }

        var weapon = HeldWeapon(uid);
        if (now >= combatant.DodgeChainResetAt)
            combatant.DodgeChain = 0;

        var cost = Stat(uid, weapon, WGMeleeStat.DodgeStaminaCost) +
                   combatant.DodgeChain * Stat(uid, weapon, WGMeleeStat.DodgeChainCost);
        if (!CanAfford(uid, cost))
        {
            TooTired(uid);
            return false;
        }

        direction = DriftDodge(uid, Vector2.Normalize(direction));

        _stamina.TakeStaminaDamage(uid, cost, visual: false, immediate: false);
        EndWindup((uid, combatant));
        LowerGuard((uid, combatant));
        KataDodge(uid);

        // With gravity, dash in the wish direction; in zero-G, slip in place for the evade window without free thrust.
        if (!_gravity.IsWeightless(uid))
            Dash(uid, direction * Stat(uid, weapon, WGMeleeStat.DodgeDistance), Stat(uid, weapon, WGMeleeStat.DodgeSpeed));

        combatant.DodgeStartedAt = now;
        combatant.EvadeUntil = now + Seconds(uid, weapon, WGMeleeStat.DodgeEvadeTime);
        combatant.EvadeRefund = true;
        Exert(combatant);
        combatant.DodgeChain++;
        combatant.DodgeChainResetAt = now + Seconds(uid, weapon, WGMeleeStat.DodgeChainReset);
        combatant.NextDodge = now + Seconds(uid, weapon, WGMeleeStat.DodgeCooldown);
        Dirty(uid, combatant);

        _audio.PlayPredicted(DodgeSound, uid, uid);
        Effect(WGMeleeEffect.Dodged, uid, null, null, uid, direction);
        return true;
    }

    #endregion

    #region Modes

    /// <summary>
    /// The attack modes a weapon offers: its own list, else the tuning's pick for its main damage type, less any mode
    /// the weapon is too small for.
    /// </summary>
    public IReadOnlyList<ProtoId<WGMeleeModePrototype>> GetModes(EntityUid user, EntityUid weapon)
    {
        if (TryComp<WGMeleeModesComponent>(weapon, out var own) && own.Modes.Count > 0)
            return own.Modes;

        // The schools a pair of empty hands was taught (RaceOni).
        if (weapon == user && TryComp<WGHandSchoolsComponent>(user, out var schools) && schools.Modes.Count > 0)
            return schools.Modes;

        var tuning = TryComp<WGMeleeCombatantComponent>(user, out var combatant) ? combatant.Tuning : DefaultTuning;
        if (!_proto.TryIndex(tuning, out var proto))
            return Array.Empty<ProtoId<WGMeleeModePrototype>>();

        var modes = proto.FallbackModes;
        // Base damage, not GetDamage: the modes themselves change what GetDamage returns.
        if (TryComp<MeleeWeaponComponent>(weapon, out var melee))
        {
            var damage = melee.Damage;
            // Claws grown long enough to swing wide fight with their edge, not the fist.
            if (weapon == user && TryComp<ClawsComponent>(user, out var claws) &&
                _proto.TryIndex(claws.ClawStage, out var stage) &&
                stage.ClawType is SharpClaw { CanWideSwing: true, Damage: { } clawDamage })
                damage += clawDamage;

            ProtoId<DamageTypePrototype>? main = null;
            var most = FixedPoint2.Zero;
            foreach (var (type, amount) in damage.DamageDict)
            {
                if (amount <= most || !proto.AutoModes.ContainsKey(type))
                    continue;

                most = amount;
                main = type;
            }

            if (main is { } found)
                modes = proto.AutoModes[found];
        }

        return FitModes(weapon, modes);
    }

    /// <summary>Drops the modes that need a bigger weapon; allocates only when one is dropped.</summary>
    private IReadOnlyList<ProtoId<WGMeleeModePrototype>> FitModes(EntityUid weapon,
        List<ProtoId<WGMeleeModePrototype>> modes)
    {
        List<ProtoId<WGMeleeModePrototype>>? fitted = null;
        for (var i = 0; i < modes.Count; i++)
        {
            var fits = !_proto.TryIndex(modes[i], out var mode) || mode.MinItemSize is not { } size ||
                       HasComp<WieldableComponent>(weapon) ||
                       TryComp<ItemComponent>(weapon, out var item) &&
                       _item.GetSizePrototype(item.Size).Weight >= _item.GetSizePrototype(size).Weight;

            if (fits)
            {
                fitted?.Add(modes[i]);
                continue;
            }

            if (fitted == null)
            {
                fitted = new List<ProtoId<WGMeleeModePrototype>>(modes.Count);
                for (var j = 0; j < i; j++)
                    fitted.Add(modes[j]);
            }
        }

        return fitted ?? modes;
    }

    /// <summary>The mode a weapon swings in now.</summary>
    public WGMeleeModePrototype CurrentMode(EntityUid user, EntityUid weapon)
    {
        var modes = GetModes(user, weapon);
        if (modes.Count == 0)
            return NoMode;

        var index = TryComp<WGMeleeModesComponent>(weapon, out var own) ? own.Index : 0;
        if (!_proto.TryIndex(modes[Math.Clamp(index, 0, modes.Count - 1)], out var mode))
            return NoMode;

        return mode.BareHanded && (!_openHands.HasEmptyHands(user) || _ring.IsHandicapped(user)) ? OrdinaryMode(modes) : mode;
    }

    /// <summary>Names a weapon's current attack mode and its others on examine.</summary>
    private void OnWeaponExamined(Entity<MeleeWeaponComponent> ent, ref ExaminedEvent args)
    {
        if (!HasComp<ItemComponent>(ent))
            return;

        var modes = GetModes(args.Examiner, ent);
        if (modes.Count == 0)
            return;

        var current = CurrentMode(args.Examiner, ent);
        var others = new List<string>();
        foreach (var id in modes)
        {
            if (id != current.ID && _proto.TryIndex(id, out var other))
                others.Add(Loc.GetString(other.Name));
        }

        args.PushMarkup(Loc.GetString("wg-melee-mode-examine",
            ("mode", Loc.GetString(current.Name)),
            ("description", Loc.GetString(current.Description)),
            ("others", string.Join(", ", others)),
            ("count", others.Count)));
    }

    private void OnCycleModeRequest(WGCycleMeleeModeEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is { } user && HasComp<WGMeleeCombatantComponent>(user))
            CycleMode(user);
    }

    /// <summary>Switches the held weapon, or the fists, to its next attack mode.</summary>
    public void CycleMode(EntityUid uid)
    {
        // A heavy keeps the mode it was wound up in, so its telegraph and its windup tell the truth.
        if (TryComp<WGMeleeCombatantComponent>(uid, out var combatant) && combatant.WindupWeapon != null)
        {
            NotReady(uid);
            _popup.PopupClient(Loc.GetString("wg-melee-mode-mid-windup"), uid, uid, PopupType.Small);
            return;
        }

        var weapon = HeldWeapon(uid);
        var modes = GetModes(uid, weapon);
        if (modes.Count <= 1)
        {
            _popup.PopupClient(Loc.GetString("wg-melee-mode-single"), uid, uid, PopupType.Small);
            return;
        }

        var own = EnsureComp<WGMeleeModesComponent>(weapon);
        own.Index = (own.Index + 1) % modes.Count;
        Dirty(weapon, own);
        if (weapon == uid)
            ChangeStance(uid);

        if (_proto.TryIndex(modes[own.Index], out var mode))
        {
            _popup.PopupClient(Loc.GetString("wg-melee-mode", ("mode", Loc.GetString(mode.Name)),
                ("description", Loc.GetString(mode.Description))), uid, uid, PopupType.Medium);
        }
    }

    #endregion
}
