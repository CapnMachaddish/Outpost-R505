using Content.Server._WG.Fauna;
using Content.Server.NPC.Components;
using Content.Server.NPC.Systems;
using Content.Shared.GameTicking;
using Content.Shared.NPC;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Physics.Components;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>Sets a gun mob's miss chance from focus, fires in bursts and holds fire for allies in the line.</summary>
public sealed partial class MobAimSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private NumobSystem _ai = default!;
    [Dependency] private NPCCombatSystem _npcCombat = default!;

    private const int HitSweepAt = 256;

    /// <summary>When a numob's bullet last struck each mob.</summary>
    private readonly Dictionary<EntityUid, TimeSpan> _lastHit = new();

    [Dependency] private MobMoraleSystem _morale = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private MobInventorySystem _inventory = default!;
    [Dependency] private MobCombatSystem _combat = default!;
    [Dependency] private MobSquadSystem _squad = default!;
    [Dependency] private MobWindowCareSystem _windowCare = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private const float MovingSpeed = 0.5f;

    private static readonly TimeSpan BuiltInHold = TimeSpan.FromSeconds(0.2);

    /// <summary>How long a line found clear of allies is trusted for shots at the same target.</summary>
    private static readonly TimeSpan ClearHold = TimeSpan.FromSeconds(0.15);

    /// <summary>Keep the reposition attempt across burst pauses, but check every ally again.</summary>
    private static readonly TimeSpan PassThroughHold = TimeSpan.FromSeconds(1);

    /// <summary>Projectile speed assumed for an ability shot when checking whether an ally steps into its path.</summary>
    private const float AbilityShotSpeed = 20f;

    private EntityQuery<PhysicsComponent> _physicsQuery;

    public override void Initialize()
    {
        base.Initialize();
        _physicsQuery = GetEntityQuery<PhysicsComponent>();
        SubscribeLocalEvent<MobShotHitEvent>(OnShotHit);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);

        SubscribeLocalEvent<MobAimComponent, ShotAttemptedEvent>(OnShotAttempted);
        SubscribeLocalEvent<MobAimComponent, MobFiredEvent>(OnFired);
        SubscribeLocalEvent<NumobComponent, ShotAttemptedEvent>(OnBuiltInShot);
        SubscribeLocalEvent<NumobComponent, FaunaShotAttemptEvent>(OnAbilityShot);
    }

    /// <summary>Holds a projectile ability, such as a puker's long shot, when an ally is in the line.</summary>
    private void OnAbilityShot(Entity<NumobComponent> ent, ref FaunaShotAttemptEvent args)
    {
        if (!_ai.Running || !ent.Comp.Live)
            return;

        args.Cancelled |= _senses.AllyInFireLine(ent,
            args.From,
            args.To,
            CompOrNull<MobAimComponent>(ent),
            AbilityShotSpeed);
    }

    /// <summary>Holds the fire of a mob with no aim settings, such as a spitter, when an ally is in the line.</summary>
    private void OnBuiltInShot(Entity<NumobComponent> ent, ref ShotAttemptedEvent args)
    {
        if (!_ai.Running || !ent.Comp.Live || HasComp<MobAimComponent>(ent) || !HasComp<ActiveNPCComponent>(ent))
            return;

        var gun = args.Used.Comp;
        var now = _timing.CurTime;
        var held = CompOrNull<MobSensesComponent>(ent);
        if (held != null && IsHeldClear(held.FireLineClearUntil, held.FireLineClearTarget, gun, now))
            return;

        var cone = Math.Min(gun.CurrentAngle.Degrees + gun.AngleIncreaseModified.Degrees, gun.MaxAngleModified.Degrees) / 2;
        if (gun.ShootCoordinates is not { } coordinates || !coordinates.IsValid(EntityManager))
            return;

        if (!_senses.AllyInFireLine(ent,
                _transform.GetMapCoordinates(ent),
                _transform.ToMapCoordinates(coordinates),
                null,
                gun.ProjectileSpeedModified,
                (float) cone))
        {
            if (held != null)
            {
                held.FireLineClearUntil = now + ClearHold;
                held.FireLineClearTarget = gun.Target;
            }

            return;
        }

        if (held != null)
            held.FireLineClearUntil = TimeSpan.Zero;
        HoldFire(args.Used, now + BuiltInHold);
        args.Cancel();
    }

    /// <summary>Whether a clear line found lately to the gun's target still stands, as a blocked one is held.</summary>
    private static bool IsHeldClear(TimeSpan until, EntityUid? target, GunComponent gun, TimeSpan now)
    {
        return now < until && gun.Target != null && gun.Target == target;
    }

    /// <summary>Cancels a shot in a burst pause, in explosive range, or with an ally or venting window ahead.</summary>
    private void OnShotAttempted(Entity<MobAimComponent> ent, ref ShotAttemptedEvent args)
    {
        if (!_ai.Running || !HasComp<ActiveNPCComponent>(ent))
            return;

        var aim = ent.Comp;
        var now = _timing.CurTime;
        if (now < aim.PauseUntil)
        {
            HoldFire(args.Used, aim.PauseUntil);
            args.Cancel();
            return;
        }

        if (now < aim.FireLineBlockedUntil)
        {
            MarkBlocked(aim, now);
            HoldFire(args.Used, aim.FireLineBlockedUntil);
            args.Cancel();
            return;
        }

        var gun = args.Used.Comp;
        if (aim.Focus < aim.LastAmmoFocus
            && _inventory.GetAmmoState(ent) >= MobAmmoState.Last
            && gun.ShootCoordinates is { } far
            && (_transform.ToMapCoordinates(far).Position - _transform.GetMapCoordinates(ent).Position).Length() > aim.CloseRange)
        {
            HoldFire(args.Used, now + aim.UpdateInterval);
            args.Cancel();
            return;
        }

        if (TryComp<MobEngageRangeComponent>(ent, out var engage)
            && gun.ShootCoordinates is { } aimed
            && _combat.GetGunClass(args.Used) == MobGunClass.Explosive
            && (_transform.ToMapCoordinates(aimed).Position - _transform.GetMapCoordinates(ent).Position).Length() < engage.ExplosiveMin)
        {
            HoldFire(args.Used, now + aim.UpdateInterval);
            args.Cancel();
            return;
        }

        if (IsHeldClear(aim.FireLineClearUntil, aim.FireLineClearTarget, gun, now))
            return;

        var cone = Math.Min(gun.CurrentAngle.Degrees + gun.AngleIncreaseModified.Degrees, gun.MaxAngleModified.Degrees) / 2;
        if (gun.ShootCoordinates is not { } coordinates || !coordinates.IsValid(EntityManager))
            return;

        var from = _transform.GetMapCoordinates(ent);
        var to = _transform.ToMapCoordinates(coordinates);
        // Give the shooter time to find another angle before relying on friendly fire protection.
        var checkPassThrough = (now < aim.PassThroughUntil || IsBlocked(ent, aim))
            && gun.Target is { } target && aim.Target == target
            && _senses.Sense(ent) is { HostileVisible: true } senses && senses.Hostile == target
            && _combat.GetGunClass(args.Used) != MobGunClass.Explosive;
        if (!_senses.AllyInFireLine(ent, from, to, aim, gun.ProjectileSpeedModified, (float) cone, checkPassThrough)
            && !(_windowCare.Cares(ent) && _windowCare.VentingWindowOnLine(ent, from, to, (float) cone)))
        {
            if (checkPassThrough)
            {
                aim.PassThroughUntil = now + PassThroughHold;
                return;
            }

            aim.FireLineClearUntil = now + ClearHold;
            aim.FireLineClearTarget = gun.Target;
            return;
        }

        aim.PassThroughUntil = TimeSpan.Zero;
        aim.FireLineClearUntil = TimeSpan.Zero;
        aim.FireLineBlockedUntil = now + aim.UpdateInterval;
        MarkBlocked(aim, now);
        HoldFire(args.Used, aim.FireLineBlockedUntil);
        args.Cancel();
    }

    /// <summary>Delays the gun's next shot to the given time, so the NPC loop does not retry every tick.</summary>
    private void HoldFire(Entity<GunComponent> gun, TimeSpan until)
    {
        if (gun.Comp.NextFire >= until)
            return;

        gun.Comp.NextFire = until;
        // The one field, not the whole gun.
        DirtyField(gun, gun.Comp, nameof(GunComponent.NextFire));
    }

    /// <summary>Records a blocked shot, starting a new run when the last one was long ago.</summary>
    private static void MarkBlocked(MobAimComponent aim, TimeSpan now)
    {
        if ((now - aim.BlockedAt).TotalSeconds > aim.FireLineMoveAfter)
            aim.BlockedSince = now;

        aim.BlockedAt = now;
    }

    /// <summary>Whether allies have kept blocking the mob's shots for at least FireLineMoveAfter seconds.</summary>
    public bool IsBlocked(EntityUid uid, MobAimComponent? aim = null)
    {
        if (!Resolve(uid, ref aim, false) || aim.BlockedAt == TimeSpan.Zero)
            return false;

        var now = _timing.CurTime;
        return (now - aim.BlockedAt).TotalSeconds <= aim.FireLineMoveAfter
               && (now - aim.BlockedSince).TotalSeconds >= aim.FireLineMoveAfter;
    }

    /// <summary>Counts down the burst and starts a pause when it ends.</summary>
    private void OnFired(Entity<MobAimComponent> ent, ref MobFiredEvent args)
    {
        if (!HasComp<ActiveNPCComponent>(ent))
            return;

        var aim = ent.Comp;
        var now = _timing.CurTime;
        aim.BlockedAt = TimeSpan.Zero;

        if (TryComp<NPCRangedCombatComponent>(ent, out var ranged))
            _npcCombat.PaceMobFire(ent, args.Gun, ranged);

        aim.Shots++;
        if (aim.BurstLeft <= 0)
        {
            var longest = _inventory.GetAmmoState(ent) >= MobAmmoState.Last ? aim.BurstMin : aim.BurstMax;
            aim.BurstLeft = _random.Next(aim.BurstMin, longest + 1);
        }

        aim.BurstLeft--;
        if (aim.BurstLeft > 0)
            return;

        aim.PauseUntil = now + TimeSpan.FromSeconds(_random.NextFloat(aim.PauseMin, aim.PauseMax));
        _squad.EndBurst(ent);
    }

    private void OnShotHit(ref MobShotHitEvent args)
    {
        if (_lastHit.Count >= HitSweepAt)
            _lastHit.Clear();

        _lastHit[args.Target] = _timing.CurTime;
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _lastHit.Clear();
    }

    /// <summary>
    /// Whether the mob's next aimed shot misses: by its miss chance, as its first shot at a new target, or because a
    /// numob's bullet struck the target less than the hit gap ago.
    /// </summary>
    public bool RollMiss(Entity<MobAimComponent> ent)
    {
        var aim = ent.Comp;
        if (_random.Prob(aim.MissChance))
            return true;

        if (aim.HitGap <= 0f && !aim.FirstMiss
            || !TryComp<NPCRangedCombatComponent>(ent, out var ranged)
            || !TryComp(ranged.Target, out TransformComponent? targetXform))
            return false;

        var target = ranged.Target;
        if (aim.FirstMiss && aim.FirstShotAt != target)
        {
            aim.FirstShotAt = target;
            return true;
        }

        if (aim.HitGap <= 0f || !_lastHit.TryGetValue(target, out var struck))
            return false;

        var gap = aim.HitGap;
        var own = _transform.GetMapCoordinates(ent);
        var (position, rotation) = _transform.GetWorldPositionRotation(targetXform);
        var toMob = own.Position - position;
        if (toMob.Length() <= aim.CloseRange)
            gap *= aim.HitGapClose;
        else if (Math.Abs(Angle.ShortestDistance(rotation, toMob.ToWorldAngle()).Degrees) > aim.HitGapAwayAngle)
            gap *= aim.HitGapAway;

        return (_timing.CurTime - struck).TotalSeconds < gap;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!_ai.Running)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<NPCRangedCombatComponent, MobAimComponent>();
        while (query.MoveNext(out var uid, out var ranged, out var aim))
        {
            if (now < aim.NextUpdate)
                continue;

            aim.NextUpdate = now + aim.UpdateInterval;
            UpdateAim((uid, aim), ranged, now);
        }
    }

    /// <summary>Builds or decays focus, adds a reaction delay on a new target, and sets the miss chance.</summary>
    private void UpdateAim(Entity<MobAimComponent> ent, NPCRangedCombatComponent ranged, TimeSpan now)
    {
        var aim = ent.Comp;
        var elapsed = (float) (now - aim.FocusAt).TotalSeconds;
        var engaged = elapsed <= aim.UpdateInterval.TotalSeconds * 2.5 && aim.Target == ranged.Target;
        aim.FocusAt = now;

        if (!engaged)
        {
            aim.Focus = MathF.Max(0f, aim.Focus - aim.FocusDecay * elapsed);
            aim.BlockedAt = TimeSpan.Zero;
            aim.PassThroughUntil = TimeSpan.Zero;

            aim.Target = ranged.Target;
            aim.ReactionOffset ??= _random.NextFloat(0f, aim.ReactionSpread);
            var reaction = _random.NextFloat(aim.ReactionMin, aim.ReactionMax) + aim.ReactionOffset.Value;
            ranged.ShootDelay = MathF.Max(ranged.ShootDelay, reaction * (1f - aim.Focus));
        }
        else if (ranged.TargetInLOS && TryComp(ranged.Target, out TransformComponent? targetXform))
        {
            var own = _transform.GetMapCoordinates(ent);
            var target = _transform.GetMapCoordinates(ranged.Target, targetXform);
            var distance = (target.Position - own.Position).Length();
            var closeness = _senses.IsRushed(ent) ? 1f : aim.CloseRange / MathF.Max(distance, aim.CloseRange);
            aim.Focus = MathF.Min(1f, aim.Focus + elapsed / aim.RampTime * (1f + aim.CloseRampBonus * closeness));
        }
        else
        {
            aim.Focus = MathF.Max(0f, aim.Focus - aim.FocusDecay * elapsed);
            aim.PassThroughUntil = TimeSpan.Zero;
            _squad.EndBurst(ent);
        }

        var miss = aim.MissStart + (aim.MissEnd - aim.MissStart) * aim.Focus;
        if (_physicsQuery.TryGetComponent(ranged.Target, out var body))
            miss += aim.SpeedPenalty * body.LinearVelocity.Length();

        if (_physicsQuery.TryGetComponent(ent, out var self) && self.LinearVelocity.Length() > MovingSpeed)
            miss += aim.MovingMiss;

        miss += aim.SuppressedPenalty * _morale.GetSuppression(ent);
        aim.MissChance = Math.Clamp(miss, 0f, 1f);
    }
}
