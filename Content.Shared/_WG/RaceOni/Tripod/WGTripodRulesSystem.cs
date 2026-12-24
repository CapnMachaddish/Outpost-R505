using Content.Shared._WG.RaceOni.Aim;
using Content.Shared.ActionBlocker;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.MouseRotator;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Pulling.Events;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared._WG.RaceOni.Tripod;

/// <summary>What being planted, or resting a gun on someone who is, does to a body. Both sides run it, so the client guesses right.</summary>
public sealed partial class WGTripodRulesSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedGunSystem _gun = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGOniAimSystem _aim = default!;

    /// <summary>Whether each gun prototype met so far is a machine gun.</summary>
    private readonly Dictionary<string, bool> _heavy = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        // Until the turn speed is set here, the rotator tries to turn in one go, is refused and forgets where to.
        UpdatesBefore.Add(typeof(SharedMouseRotatorSystem));
        SubscribeLocalEvent<WGPlantedComponent, ComponentStartup>(OnPlanted);
        SubscribeLocalEvent<WGPlantedComponent, AfterAutoHandleStateEvent>(OnPlantedState);
        SubscribeLocalEvent<WGPlantedComponent, ComponentShutdown>(OnUnplanted);
        SubscribeLocalEvent<WGPlantedComponent, UpdateCanMoveEvent>(OnPlantedMove);
        SubscribeLocalEvent<WGPlantedComponent, AttackAttemptEvent>(OnPlantedAttack);
        SubscribeLocalEvent<WGPlantedComponent, StartPullAttemptEvent>(OnPlantedPull);
        SubscribeLocalEvent<WGPlantedComponent, ShotAttemptedEvent>(OnPlantedShot);
        SubscribeLocalEvent<WGPlantedComponent, ChangeDirectionAttemptEvent>(OnPlantedTurn);
        SubscribeLocalEvent<WGRestedGunComponent, ComponentStartup>(OnRested);
        SubscribeLocalEvent<WGRestedGunComponent, AfterAutoHandleStateEvent>(OnRestedState);
        SubscribeLocalEvent<WGRestedGunComponent, ComponentShutdown>(OnUnrested);
        SubscribeLocalEvent<WGRestedGunComponent, UpdateCanMoveEvent>(OnRestedMove);
        SubscribeLocalEvent<WGRestedGunComponent, GunRefreshModifiersEvent>(OnRestedGun);
        SubscribeLocalEvent<WGHeavyGunnerComponent, RefreshMovementSpeedModifiersEvent>(OnSpeed);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(_ => _heavy.Clear());
    }

    /// <summary>
    /// Turns planted bodies toward the cursor at their own pace. Everything else that turns a body in one go, such as a
    /// click on something behind it, is refused below, so a mount can't be spun round.
    /// </summary>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<WGPlantedComponent, MouseRotatorComponent>();
        while (query.MoveNext(out var uid, out var planted, out var rotator))
        {
            if (!rotator.RotationSpeed.Equals(planted.TurnSpeed))
            {
                rotator.RotationSpeed = planted.TurnSpeed;
                Dirty(uid, rotator);
            }

            if (rotator.GoalRotation is not { } goal)
                continue;

            var facing = _transform.GetWorldRotation(uid);
            var most = MathHelper.DegreesToRadians(planted.TurnSpeed) * frameTime;
            var turn = Math.Clamp(Angle.ShortestDistance(facing, goal).Theta, -most, most);
            if (Math.Abs(turn) > 0.001)
                _transform.SetWorldRotation(uid, facing + new Angle(turn));
        }
    }

    /// <summary>The long gun a body holds in both hands, if any.</summary>
    public EntityUid? LongGun(EntityUid uid)
    {
        foreach (var held in _hands.EnumerateHeld(uid))
        {
            if (HasComp<GunComponent>(held) && TryComp<WieldableComponent>(held, out var grip) && grip.Wielded)
                return held;
        }

        return null;
    }

    #region Planted

    private void OnPlanted(Entity<WGPlantedComponent> ent, ref ComponentStartup args)
    {
        _blocker.UpdateCanMove(ent);
        _aim.Refresh(ent);
        var ev = new WGPlantedChangedEvent(true);
        RaiseLocalEvent(ent, ref ev);
    }

    private void OnPlantedState(Entity<WGPlantedComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        _aim.Refresh(ent);
    }

    private void OnUnplanted(Entity<WGPlantedComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
        {
            _blocker.UpdateCanMove(ent);
            _aim.Refresh(ent);
        }

        var ev = new WGPlantedChangedEvent(false);
        RaiseLocalEvent(ent, ref ev);
    }

    private void OnPlantedMove(Entity<WGPlantedComponent> ent, ref UpdateCanMoveEvent args)
    {
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }

    /// <summary>No swings and no shoves. Firing a gun asks the same question without naming a weapon.</summary>
    private void OnPlantedAttack(Entity<WGPlantedComponent> ent, ref AttackAttemptEvent args)
    {
        if (args.Weapon != null)
            args.Cancel();
    }

    private void OnPlantedPull(Entity<WGPlantedComponent> ent, ref StartPullAttemptEvent args)
    {
        args.Cancel();
    }

    private void OnPlantedTurn(Entity<WGPlantedComponent> ent, ref ChangeDirectionAttemptEvent args)
    {
        args.Cancel();
    }

    /// <summary>A mount fires where it faces, so its slow turn is a real blind side.</summary>
    private void OnPlantedShot(Entity<WGPlantedComponent> ent, ref ShotAttemptedEvent args)
    {
        if (args.Used.Comp.ShootCoordinates is not { } aim || !aim.IsValid(EntityManager))
            return;

        var to = _transform.ToMapCoordinates(aim);
        var from = _transform.GetMapCoordinates(ent);
        var way = to.Position - from.Position;
        if (to.MapId != from.MapId || way.LengthSquared() < 0.01f)
            return;

        var off = Angle.ShortestDistance(_transform.GetWorldRotation(ent), way.ToWorldAngle());
        if (Math.Abs(off.Degrees) <= ent.Comp.FireArc / 2f)
            return;

        args.Cancel();
        if (!_timing.IsFirstTimePredicted || _timing.CurTime < ent.Comp.NextHint)
            return;

        ent.Comp.NextHint = _timing.CurTime + TimeSpan.FromSeconds(2);
        _popup.PopupClient(Loc.GetString("wg-oni-tripod-off-side"), ent, ent);
    }

    #endregion

    #region Resting

    private void OnRested(Entity<WGRestedGunComponent> ent, ref ComponentStartup args)
    {
        RefreshRested(ent);
    }

    private void OnRestedState(Entity<WGRestedGunComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        RefreshRested(ent);
    }

    private void OnUnrested(Entity<WGRestedGunComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            RefreshRested(ent);

        var ev = new WGGunLiftedEvent();
        RaiseLocalEvent(ent, ref ev);
    }

    private void RefreshRested(EntityUid uid)
    {
        _blocker.UpdateCanMove(uid);
        foreach (var held in _hands.EnumerateHeld(uid))
        {
            if (HasComp<GunComponent>(held))
                _gun.RefreshModifiers(held);
        }
    }

    private void OnRestedMove(Entity<WGRestedGunComponent> ent, ref UpdateCanMoveEvent args)
    {
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }

    /// <summary>
    /// The holder is asked before the grip adds its share, so the grip's share is counted in here: what is left after both
    /// is the promised part of the usual kick.
    /// </summary>
    private void OnRestedGun(Entity<WGRestedGunComponent> ent, ref GunRefreshModifiersEvent args)
    {
        if (ent.Comp.LifeStage > ComponentLifeStage.Running || !TryComp<WieldableComponent>(args.Gun, out var grip) || !grip.Wielded)
            return;

        var steadied = TryComp<GunWieldBonusComponent>(args.Gun, out var bonus) ? bonus.AngleIncreaseModified : Angle.Zero;
        args.AngleIncrease = (args.AngleIncrease + steadied) * ent.Comp.Kick - steadied;
        args.CameraRecoilScalar *= ent.Comp.Kick;
    }

    #endregion

    #region Machine guns

    /// <summary>
    /// The gun takes its share of the speed through the hands; this gives back what the body doesn't lose. Two of them
    /// can't be held in both hands at once.
    /// </summary>
    private void OnSpeed(Entity<WGHeavyGunnerComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (LongGun(ent) is not { } gun || !TryComp<SpeedModifiedOnWieldComponent>(gun, out var slow) || !IsMachineGun(ent, gun))
            return;

        args.ModifySpeed(Regained(slow.WalkModifier, ent.Comp.Slowdown), Regained(slow.SprintModifier, ent.Comp.Slowdown));
    }

    private static float Regained(float factor, float kept)
    {
        return factor is <= 0f or >= 1f ? 1f : (1f - (1f - factor) * kept) / factor;
    }

    private bool IsMachineGun(Entity<WGHeavyGunnerComponent> ent, EntityUid gun)
    {
        if (MetaData(gun).EntityPrototype?.ID is not { } id)
            return false;

        if (_heavy.TryGetValue(id, out var known))
            return known;

        var heavy = false;
        foreach (var (parent, _) in _proto.EnumerateAllParents<EntityPrototype>(id, includeSelf: true))
        {
            heavy |= ent.Comp.Guns.Contains(parent);
        }

        _heavy[id] = heavy;
        return heavy;
    }

    #endregion
}
