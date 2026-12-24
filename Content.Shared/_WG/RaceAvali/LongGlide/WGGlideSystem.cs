using System.Numerics;
using Content.Shared._CE.ZLevels.Core.Components;
using Content.Shared._CE.ZLevels.Core.EntitySystems;
using Content.Shared._CE.ZLevels.Flight;
using Content.Shared._CE.ZLevels.Flight.Components;
using Content.Shared._WG.Liquids;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Planets;
using Content.Shared._WG.Planets.Parachute;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Carrying;
using Content.Shared.Clothing;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage;
using Content.Shared.Hands;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Maps;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Pulling.Events;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Content.Shared.Tag;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceAvali.LongGlide;

/// <summary>
/// Gliding: down a level every six seconds, always forward, steered but never stopped. It works on the z-level physics
/// by itself, beside the flight other races share, and only for a body with <see cref="WGGlideComponent"/>. Shared, so
/// the glider's own client predicts it.
/// </summary>
public sealed partial class WGGlideSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private CESharedZLevelsSystem _zLevels = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedMoverController _mover = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private WGLiquidSystem _liquids = default!;

    private static readonly ProtoId<TagPrototype> Hardsuit = "Hardsuit";

    /// <summary>A fall is one at this speed, this far over the ground. A hop or a kerb is neither.</summary>
    private const float FallingSpeed = 1f;
    private const float FallingHeight = 0.5f;

    private const float LandedHeight = 0.05f;

    /// <summary>The damage a hit does. Bleeding, hunger and bad air don't fold anyone's wings.</summary>
    private static readonly string[] HitTypes = { "Blunt", "Slash", "Piercing", "Heat", "Shock" };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGGlideComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGGlideComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGGlideComponent, WGGlideActionEvent>(OnAction);
        SubscribeLocalEvent<WGGlideComponent, DamageChangedEvent>(OnDamaged);
        SubscribeLocalEvent<WGGlideComponent, CEZLevelFallMapEvent>(OnFallLevel);
        SubscribeLocalEvent<WGGlideComponent, PullAttemptEvent>(OnPullAttempt);
        SubscribeLocalEvent<WGGlideComponent, CECheckGravityEvent>(OnCheckGravity);
        SubscribeLocalEvent<WGGlideComponent, CEStartFlightAttemptEvent>(OnStartFlight);
        SubscribeLocalEvent<WGGlideComponent, UpdateCanMoveEvent>(OnUpdateCanMove);
        SubscribeLocalEvent<WGGlideComponent, InteractionAttemptEvent>(OnInteractionAttempt);
        SubscribeLocalEvent<WGGlideComponent, ShotAttemptedEvent>(OnShotAttempt);
        SubscribeLocalEvent<WGGlideComponent, UseAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<WGGlideComponent, AttackAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<WGGlideComponent, PickupAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<WGGlideComponent, DropAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<WGGlideComponent, ThrowAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<WGGlideComponent, StartPullAttemptEvent>(OnAttempt);
    }

    private void OnMapInit(Entity<WGGlideComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
        Dirty(ent);
    }

    private void OnShutdown(Entity<WGGlideComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _actions.RemoveAction(ent, ent.Comp.ActionEntity);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<WGGlideComponent, CEZPhysicsComponent, PhysicsComponent>();
        while (query.MoveNext(out var uid, out var glide, out var body, out var physics))
        {
            if (!glide.Gliding && !glide.Ready)
                continue;

            // A client only runs what it predicts, which is its own body.
            if (_net.IsClient && !physics.Predict)
                continue;

            if (glide.Gliding)
            {
                Glide((uid, glide), body, physics, frameTime);
            }
            else if (glide.Spent)
            {
                if (IsAloft(uid, body))
                    continue;

                glide.Spent = false;
                Dirty(uid, glide);
            }
            else if (body.Velocity <= -FallingSpeed && _zLevels.DistanceToGround((uid, body)) >= FallingHeight)
            {
                TryOpen((uid, glide));
            }
        }
    }

    /// <summary>In the air with nothing holding it up.</summary>
    private bool IsAloft(EntityUid uid, CEZPhysicsComponent body)
    {
        return !IsFlying(uid) && HasComp<CEZMapComponent>(Transform(uid).MapUid)
               && _zLevels.DistanceToGround((uid, body)) > CESharedZLevelsSystem.AirborneHeightThreshold;
    }

    private bool IsFlying(EntityUid uid) => TryComp<CEZFlyerComponent>(uid, out var flyer) && flyer.Active;

    private void Glide(Entity<WGGlideComponent> ent, CEZPhysicsComponent body, PhysicsComponent physics, float frameTime)
    {
        if (!HasComp<CEZMapComponent>(Transform(ent).MapUid))
        {
            Close(ent);
            return;
        }

        if (_zLevels.DistanceToGround((ent, body)) <= LandedHeight)
        {
            Close(ent);
            _physics.SetLinearVelocity(ent, Vector2.Zero, body: physics);
            Land(ent);
            return;
        }

        if (!IsFree(ent))
        {
            Fold(ent);
            return;
        }

        Steer(ent, frameTime);
        _zLevels.SetZVelocity((ent, body), -ent.Comp.SinkSpeed);
        _physics.SetLinearVelocity(ent, ent.Comp.Heading.ToWorldVec() * ent.Comp.ForwardSpeed, body: physics);
    }

    /// <summary>Turns toward the held direction, as fast as the wings allow.</summary>
    private void Steer(Entity<WGGlideComponent> ent, float frameTime)
    {
        if (!TryComp<InputMoverComponent>(ent, out var mover))
            return;

        var wish = Direction(mover.HeldMoveButtons);
        if (wish == Vector2.Zero)
            return;

        var target = _mover.GetParentGridAngle(mover).RotateVec(wish).ToWorldAngle();
        var limit = Angle.FromDegrees(ent.Comp.TurnSpeed * frameTime).Theta;
        var turn = Math.Clamp(Angle.ShortestDistance(ent.Comp.Heading, target).Theta, -limit, limit);
        if (Math.Abs(turn) < 0.001)
            return;

        ent.Comp.Heading = new Angle(ent.Comp.Heading.Theta + turn).Reduced();
        Dirty(ent);
        _transform.SetWorldRotation(ent, ent.Comp.Heading);
    }

    private static Vector2 Direction(MoveButtons buttons)
    {
        var x = (buttons.HasFlag(MoveButtons.Right) ? 1f : 0f) - (buttons.HasFlag(MoveButtons.Left) ? 1f : 0f);
        var y = (buttons.HasFlag(MoveButtons.Up) ? 1f : 0f) - (buttons.HasFlag(MoveButtons.Down) ? 1f : 0f);
        return new Vector2(x, y);
    }

    private void OnAction(Entity<WGGlideComponent> ent, ref WGGlideActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (ent.Comp.Gliding)
            Fold(ent);
        else
            SetReady(ent, !ent.Comp.Ready);
    }

    /// <summary>Says whether the next fall is to be a glide. Refused in clothes too heavy for it.</summary>
    public void SetReady(Entity<WGGlideComponent> ent, bool ready)
    {
        if (ready && TooHeavy(ent))
        {
            Tell(ent, "wg-long-glide-too-heavy");
            return;
        }

        // Too late for a fall that has begun.
        ent.Comp.Ready = ready;
        ent.Comp.Spent = TryComp<CEZPhysicsComponent>(ent, out var body) && IsAloft(ent, body);
        Dirty(ent);
        _actions.SetToggled(ent.Comp.ActionEntity, ready);
        Tell(ent, ready ? "wg-long-glide-ready" : "wg-long-glide-not-ready");
    }

    /// <summary>Whether someone's wings would open now, or would if they stopped flying.</summary>
    public bool CanOpen(Entity<WGGlideComponent> ent)
    {
        // A jump is a throw, and steers itself until it comes down.
        return ent.Comp.Ready && !ent.Comp.Gliding && !ent.Comp.Spent && !HasComp<ThrownItemComponent>(ent)
               && HasComp<CEZMapComponent>(Transform(ent).MapUid) && IsFree(ent);
    }

    /// <summary>Opens the wings of someone who is falling and ready for it.</summary>
    public bool TryOpen(Entity<WGGlideComponent> ent)
    {
        if (!CanOpen(ent) || IsFlying(ent) || !TryComp<PhysicsComponent>(ent, out var physics))
            return false;

        ent.Comp.Gliding = true;
        ent.Comp.Heading = physics.LinearVelocity.LengthSquared() > 0.25f
            ? physics.LinearVelocity.ToWorldAngle()
            : _transform.GetWorldRotation(ent);
        Dirty(ent);
        _transform.SetWorldRotation(ent, ent.Comp.Heading);
        _zLevels.UpdateGravityState(ent.Owner);
        _blocker.UpdateCanMove(ent);
        Tell(ent, "wg-long-glide-open");
        return true;
    }

    /// <summary>Folds the wings in the air. The rest of the way down is a fall.</summary>
    public void Fold(Entity<WGGlideComponent> ent)
    {
        if (!ent.Comp.Gliding)
            return;

        ent.Comp.Spent = true;
        Close(ent);
        Tell(ent, "wg-long-glide-fold");
    }

    private void Close(Entity<WGGlideComponent> ent)
    {
        ent.Comp.Gliding = false;
        Dirty(ent);
        _zLevels.UpdateGravityState(ent.Owner);
        _blocker.UpdateCanMove(ent);
    }

    /// <summary>On its feet, unless it came down in water or into something solid.</summary>
    private void Land(Entity<WGGlideComponent> ent)
    {
        if (_net.IsClient || !BadGround(ent))
            return;

        _stun.TryKnockdown(ent, ent.Comp.TripTime, true);
        Tell(ent, "wg-long-glide-trip");
    }

    private bool BadGround(EntityUid uid)
    {
        var xform = Transform(uid);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var mapGrid)
            || !_map.TryGetTileRef(grid, mapGrid, xform.Coordinates, out var tile))
            return false;

        var water = _liquids.At(grid, tile.GridIndices, tile.Tile);
        if (water.Depth > 0f && !water.Frozen)
            return true;

        var anchored = _map.GetAnchoredEntities(grid, mapGrid, tile.GridIndices);
        while (anchored.MoveNext(out var other))
        {
            if (TryComp<PhysicsComponent>(other, out var solid) && solid.CanCollide && solid.Hard
                && (solid.CollisionLayer & (int) CollisionGroup.MobMask) != 0)
                return true;
        }

        return false;
    }

    /// <summary>Whether someone's body is free to hold its wings open. Leaves aside other wings of its own.</summary>
    private bool IsFree(EntityUid uid)
    {
        var xform = Transform(uid);
        if (xform.ParentUid != xform.GridUid && xform.ParentUid != xform.MapUid || HasComp<WGOrbitLayerComponent>(xform.MapUid))
            return false;

        if (!_mobs.IsAlive(uid) || !_blocker.CanConsciouslyPerformAction(uid) || _standing.IsDown(uid)
            || HasComp<StunnedComponent>(uid) || HasComp<KnockedDownComponent>(uid)
            || TryComp<CuffableComponent>(uid, out var cuffs) && !cuffs.CanStillInteract)
            return false;

        if (TryComp<PullableComponent>(uid, out var pulled) && pulled.BeingPulled || TryComp<PullerComponent>(uid, out var puller) && puller.Pulling != null)
            return false;

        // A jetpack or a canopy holds it up already.
        if (HasComp<JetpackUserComponent>(uid) || TryComp<WGParachutedComponent>(uid, out var chute) && chute.Deployed)
            return false;

        return !TooHeavy(uid);
    }

    /// <summary>A hardsuit, a modsuit's plating, anything as slow to walk in as heavy armour, or a person in its arms.</summary>
    private bool TooHeavy(EntityUid uid)
    {
        if (HasComp<CarryingSlowdownComponent>(uid))
            return true;

        if (!_inventory.TryGetSlotEntity(uid, "outerClothing", out var suit))
            return false;

        return _tags.HasTag(suit.Value, Hardsuit) || HasComp<ModPartComponent>(suit)
               || TryComp<ClothingSpeedModifierComponent>(suit, out var drag) && TryComp<WGGlideComponent>(uid, out var glide)
               && MathF.Min(drag.WalkModifier, drag.SprintModifier) < glide.LightestDrag;
    }

    /// <summary>A hit in the air folds the wings for the rest of the fall.</summary>
    private void OnDamaged(Entity<WGGlideComponent> ent, ref DamageChangedEvent args)
    {
        if (!args.DamageIncreased || args.DamageDelta is not { } delta || !ent.Comp.Gliding && !ent.Comp.Ready)
            return;

        var hit = 0f;
        foreach (var type in HitTypes)
        {
            if (delta.DamageDict.TryGetValue(type, out var amount) && amount > 0)
                hit += amount.Float();
        }

        if (hit < ent.Comp.FoldDamage)
            return;

        if (ent.Comp.Gliding)
        {
            Fold(ent);
            return;
        }

        if (_zLevels.DistanceToGround(ent.Owner) <= CESharedZLevelsSystem.AirborneHeightThreshold)
            return;

        ent.Comp.Spent = true;
        Dirty(ent);
    }

    /// <summary>Nobody's wings hold through a fall from orbit, so that fall costs an Avali what it costs anyone.</summary>
    private void OnFallLevel(Entity<WGGlideComponent> ent, ref CEZLevelFallMapEvent args)
    {
        if (Transform(ent).MapUid is not { } map || !_zLevels.TryMapUp(map, out var above) || !HasComp<WGOrbitLayerComponent>(above))
            return;

        ent.Comp.Spent = true;
        Dirty(ent);
    }

    /// <summary>A glider can't be dragged about, nor drag anyone.</summary>
    private void OnPullAttempt(Entity<WGGlideComponent> ent, ref PullAttemptEvent args)
    {
        if (ent.Comp.Gliding)
            args.Cancelled = true;
    }

    private void OnCheckGravity(Entity<WGGlideComponent> ent, ref CECheckGravityEvent args)
    {
        if (ent.Comp.Gliding)
            args.Gravity = 0f;
    }

    /// <summary>A glide only goes down: no taking off out of one.</summary>
    private void OnStartFlight(Entity<WGGlideComponent> ent, ref CEStartFlightAttemptEvent args)
    {
        if (!ent.Comp.Gliding)
            return;

        args.Cancel();
        Tell(ent, "wg-long-glide-no-climb");
    }

    private void OnUpdateCanMove(Entity<WGGlideComponent> ent, ref UpdateCanMoveEvent args)
    {
        if (ent.Comp.Gliding && ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }

    private void OnInteractionAttempt(Entity<WGGlideComponent> ent, ref InteractionAttemptEvent args)
    {
        if (ent.Comp.Gliding)
            args.Cancelled = true;
    }

    private void OnShotAttempt(Entity<WGGlideComponent> ent, ref ShotAttemptedEvent args)
    {
        if (ent.Comp.Gliding)
            args.Cancel();
    }

    private void OnAttempt(Entity<WGGlideComponent> ent, ref UseAttemptEvent args)
    {
        if (ent.Comp.Gliding)
            args.Cancel();
    }

    private void OnAttempt(Entity<WGGlideComponent> ent, ref AttackAttemptEvent args)
    {
        if (ent.Comp.Gliding)
            args.Cancel();
    }

    private void OnAttempt(Entity<WGGlideComponent> ent, ref PickupAttemptEvent args)
    {
        if (ent.Comp.Gliding)
            args.Cancel();
    }

    private void OnAttempt(Entity<WGGlideComponent> ent, ref DropAttemptEvent args)
    {
        if (ent.Comp.Gliding)
            args.Cancel();
    }

    private void OnAttempt(Entity<WGGlideComponent> ent, ref ThrowAttemptEvent args)
    {
        if (ent.Comp.Gliding)
            args.Cancel();
    }

    private void OnAttempt(Entity<WGGlideComponent> ent, ref StartPullAttemptEvent args)
    {
        if (ent.Comp.Gliding)
            args.Cancel();
    }

    private void Tell(EntityUid uid, string key)
    {
        if (_net.IsServer)
            _popup.PopupEntity(Loc.GetString(key), uid, uid);
    }
}
