using System.Diagnostics.CodeAnalysis;
using Content.Server._WG.BulkCargo;
using Content.Server._WG.CargoLoad;
using Content.Server._WG.Contracts;
using Content.Server._WG.Underground;
using Content.Server.Administration.Logs;
using Content.Server.Storage.Components;
using Content.Shared._WG.CargoLoad;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.RaceOni.ShoulderLoad;
using Content.Shared._WG.RMCCore.Inventory;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Item;
using Content.Shared.Maps;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Content.Shared.Wall;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceOni.ShoulderLoad;

/// <summary>
/// Heaves a closed crate or locker onto the shoulder and sets it down again. The crate sits in a container of its own on
/// the carrier, so it stays one entity with everything in it, and it comes out whatever happens to the carrier.
/// </summary>
public sealed partial class WGShoulderLoadSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MovementSpeedModifierSystem _movement = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedVirtualItemSystem _virtual = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private WGCargoLoadSystem _cargo = default!;
    [Dependency] private WGOniStrengthSystem _strength = default!;

    /// <summary>How far from the carrier a crate can be put down, in tiles.</summary>
    private const float Reach = 1.5f;

    /// <summary>How far in front of the carrier a crate lands when it is simply let go.</summary>
    private const float Ahead = 0.8f;

    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    private static readonly SpriteSpecifier VerbIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/boxes-stacked.svg.192dpi.png"));

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGShoulderLifterComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGShoulderLifterComponent, WGShoulderLiftDoAfterEvent>(OnLifted);
        SubscribeLocalEvent<WGShoulderedComponent, ShouldHandleVirtualItemInteractEvent>(OnShouldPlace);
        SubscribeLocalEvent<WGShoulderedComponent, BeforeRangedInteractEvent>(OnPlace);
        InitializeDrops();
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        FollowMoved();

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGShoulderingComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            var ent = (uid, comp);
            if (!Follow(ent) || now < comp.NextStrain)
                continue;

            comp.NextStrain = now + Second;
            if (!_strength.CanKeep(uid))
                Slip(ent);
            else if (TryComp<WGShoulderLifterComponent>(uid, out var lifter) && !_strength.Strain(uid, lifter.Stamina))
                Slip(ent, "wg-oni-shoulder-spent");
        }
    }

    #region Lifting

    private void OnGetVerbs(Entity<WGShoulderLifterComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        var crate = args.Target;
        if (!args.CanInteract || !args.CanAccess)
            return;

        // Clicks go through a carried crate to whoever is under it, so the carrier can set it down from themselves too.
        if (TryComp<WGShoulderingComponent>(ent, out var carrying) && (carrying.Load == crate || crate == ent.Owner))
        {
            args.Verbs.Add(new InnateVerb
            {
                Act = () => SetDown((ent.Owner, carrying)),
                Text = Loc.GetString("wg-oni-shoulder-verb-down"),
                Icon = VerbIcon,
            });
            return;
        }

        if (!IsCrate(crate))
            return;

        args.Verbs.Add(new InnateVerb
        {
            Act = () => TryStart(ent, crate),
            Text = Loc.GetString("wg-oni-shoulder-verb"),
            Message = Loc.GetString("wg-oni-shoulder-verb-desc"),
            Icon = VerbIcon,
        });
    }

    /// <summary>A crate or locker that stands on the floor and could be dragged.</summary>
    private bool IsCrate(EntityUid uid)
    {
        return HasComp<EntityStorageComponent>(uid) && HasComp<PullableComponent>(uid) && !HasComp<ItemComponent>(uid)
               && !HasComp<WallMountComponent>(uid) && !HasComp<MobStateComponent>(uid);
    }

    /// <summary>
    /// Begins to lift a crate, or tells the lifter why not. Whether somebody is inside only shows once they have put their
    /// back into it, so a look through the verbs finds nobody who is hiding.
    /// </summary>
    public bool TryStart(Entity<WGShoulderLifterComponent> ent, EntityUid crate)
    {
        if (!CanLift(ent, crate, out var reason, weighed: false))
        {
            _popup.PopupEntity(Loc.GetString(reason, ("crate", crate)), ent, ent);
            return false;
        }

        // Letting go of it first frees the hand that dragged it.
        if (TryComp<PullableComponent>(crate, out var pullable) && pullable.Puller == ent.Owner)
            _pulling.TryStopPull(crate, pullable, ent);

        var args = new DoAfterArgs(EntityManager, ent, ent.Comp.LiftTime, new WGShoulderLiftDoAfterEvent(), ent, crate)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            MultiplyDelay = false,
        };

        if (!_doAfter.TryStartDoAfter(args))
            return false;

        _popup.PopupEntity(Loc.GetString("wg-oni-shoulder-start", ("user", Identity.Entity(ent, EntityManager)), ("crate", crate)), ent);
        return true;
    }

    private void OnLifted(Entity<WGShoulderLifterComponent> ent, ref WGShoulderLiftDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } crate)
            return;

        args.Handled = true;
        TryLift(ent, crate);
    }

    /// <summary>Puts a crate on the shoulder at once, checking everything again.</summary>
    public bool TryLift(Entity<WGShoulderLifterComponent> ent, EntityUid crate)
    {
        if (!CanLift(ent, crate, out var reason))
        {
            _popup.PopupEntity(Loc.GetString(reason, ("crate", crate)), ent, ent);
            return false;
        }

        if (TryComp<PullableComponent>(crate, out var pullable) && pullable.Puller != null)
            _pulling.TryStopPull(crate, pullable, ent);

        var slot = _containers.EnsureContainer<ContainerSlot>(ent, WGShoulderingComponent.ContainerId);
        slot.ShowContents = true;
        slot.OccludesLight = false;

        var carrying = EnsureComp<WGShoulderingComponent>(ent);
        carrying.Load = crate;
        carrying.Speed = ent.Comp.Speed;
        carrying.Stood = _transform.GetMoverCoordinates(ent);
        carrying.NextStrain = _timing.CurTime + Second;
        Dirty(ent, carrying);

        var load = EnsureComp<WGShoulderedComponent>(crate);
        load.Carrier = ent;
        Dirty(crate, load);

        if (!_containers.Insert(crate, slot))
        {
            End((ent.Owner, carrying), crate);
            return false;
        }

        if (!_virtual.TrySpawnVirtualItemInHand(crate, ent) || !_virtual.TrySpawnVirtualItemInHand(crate, ent))
        {
            SetDown((ent.Owner, carrying));
            return false;
        }

        _movement.RefreshMovementSpeedModifiers(ent);
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(ent.Owner):player} lifted {ToPrettyString(crate):entity} onto their shoulder");
        return true;
    }

    /// <summary>
    /// Whether someone can lift this crate now, and if not, the line that says why. Leaves out who is inside while it
    /// hasn't been <paramref name="weighed"/>.
    /// </summary>
    public bool CanLift(Entity<WGShoulderLifterComponent> ent, EntityUid crate, [NotNullWhen(false)] out string? reason, bool weighed = true)
    {
        reason = null;
        if (TerminatingOrDeleted(crate) || !IsCrate(crate) || _containers.IsEntityInContainer(crate))
        {
            reason = "wg-oni-shoulder-stuck";
            return false;
        }

        var puller = Comp<PullableComponent>(crate).Puller;
        if (!_strength.CanBegin(ent, ent.Comp.Stamina, out reason, puller == ent.Owner ? 1 : 0))
            return false;

        if (Comp<EntityStorageComponent>(crate).Open)
            reason = "wg-oni-shoulder-refuse-open";
        else if (Transform(crate).Anchored || !TryComp<PhysicsComponent>(crate, out var body) || body.BodyType != BodyType.Dynamic)
            reason = "wg-oni-shoulder-refuse-anchored";
        else if (IsLockedDown(crate))
            reason = "wg-oni-shoulder-refuse-contract";
        else if (IsTooBig(ent, crate))
            reason = "wg-oni-shoulder-refuse-big";
        else if (weighed && HasSomeoneInside(crate))
            reason = "wg-oni-shoulder-refuse-inside";
        else if (puller != null && puller != ent.Owner)
            reason = "wg-oni-shoulder-refuse-dragged";
        // What stops a drag stops this too.
        else if (!_pulling.CanPull(ent, crate))
            reason = "wg-oni-shoulder-stuck";

        return reason == null;
    }

    private bool IsTooBig(Entity<WGShoulderLifterComponent> ent, EntityUid crate)
    {
        var size = _lookup.GetAABBNoContainer(crate, default, Angle.Zero).Size;
        return Math.Max(size.X, size.Y) > ent.Comp.MaxSize
               || TryComp<WGCargoMassComponent>(crate, out var mass) && _cargo.ClassOf(crate, mass) == ent.Comp.TooHeavy;
    }

    /// <summary>Freight of a contract or a bulk order, or a crate with some of a contract's goods in it.</summary>
    private bool IsLockedDown(EntityUid crate)
    {
        return HasComp<WGBulkPurchasedComponent>(crate) || HasComp<WGContractReceivingComponent>(crate)
               || TryComp<WGHaulerCrateComponent>(crate, out var seal) && !seal.Broken
               || HasComp<WGContractItemComponent>(crate) || Holds(crate, uid => HasComp<WGContractItemComponent>(uid));
    }

    /// <summary>Anyone at all, alive or not, however deep in bags and boxes.</summary>
    private bool HasSomeoneInside(EntityUid crate)
    {
        return Holds(crate, uid => HasComp<MobStateComponent>(uid) || TryComp<MindContainerComponent>(uid, out var mind) && mind.HasMind);
    }

    private bool Holds(EntityUid uid, Predicate<EntityUid> match)
    {
        if (!TryComp<ContainerManagerComponent>(uid, out var manager))
            return false;

        foreach (var container in _containers.GetAllContainers(uid, manager))
        {
            foreach (var inside in container.ContainedEntities)
            {
                if (match(inside) || Holds(inside, match))
                    return true;
            }
        }

        return false;
    }

    #endregion

    #region Setting down

    /// <summary>A click on the floor with the load in hand goes to the load.</summary>
    private void OnShouldPlace(Entity<WGShoulderedComponent> ent, ref ShouldHandleVirtualItemInteractEvent args)
    {
        if (args.Event.User == ent.Comp.Carrier && args.Event.Target == null)
            args.Handle = true;
    }

    private void OnPlace(Entity<WGShoulderedComponent> ent, ref BeforeRangedInteractEvent args)
    {
        if (args.Handled || args.User != ent.Comp.Carrier || !args.ClickLocation.IsValid(EntityManager)
            || !TryComp<WGShoulderingComponent>(args.User, out var carrying) || carrying.Load != ent.Owner)
            return;

        args.Handled = true;
        TryPlace((args.User, carrying), args.ClickLocation);
    }

    /// <summary>Puts the load down at a place in reach, if it fits there.</summary>
    public bool TryPlace(Entity<WGShoulderingComponent> ent, EntityCoordinates where)
    {
        var spot = _transform.GetMoverCoordinates(where);
        if (Fits(ent, spot))
            return SetDown(ent, spot);

        _popup.PopupEntity(Loc.GetString("wg-oni-shoulder-no-room"), ent, ent);
        return false;
    }

    /// <summary>Sets the load down: at the given place, else in front of the carrier, else at their feet.</summary>
    public bool SetDown(Entity<WGShoulderingComponent> ent, EntityCoordinates? where = null)
    {
        var load = ent.Comp.Load;
        if (!_containers.TryGetContainer(ent, WGShoulderingComponent.ContainerId, out var slot) || !slot.Contains(load))
        {
            End(ent, load);
            return false;
        }

        var spot = where is { } asked && asked.IsValid(EntityManager) && !TerminatingOrDeleted(asked.EntityId) ? asked : NearestSpot(ent);
        if (!_containers.Remove(load, slot, force: true, destination: spot))
            return false;

        // Out in space it drifts along with whoever let go of it.
        if (Transform(load).GridUid == null && TryComp<PhysicsComponent>(ent, out var body) && spot.EntityId == Transform(ent).ParentUid)
            _physics.SetLinearVelocity(load, body.LinearVelocity);

        return true;
    }

    private EntityCoordinates NearestSpot(EntityUid carrier)
    {
        var feet = _transform.GetMoverCoordinates(carrier);
        if (_containers.IsEntityInContainer(carrier))
            return feet;

        var ahead = feet.Offset(Transform(carrier).LocalRotation.ToWorldVec() * Ahead);
        return Fits(carrier, ahead) ? ahead : feet;
    }

    /// <summary>Whether the carrier can reach a place, with nothing between, and it has room for a crate.</summary>
    private bool Fits(EntityUid carrier, EntityCoordinates spot)
    {
        return _interaction.InRangeUnobstructed(carrier, spot, Reach)
               && (!_turf.TryGetTileRef(spot, out var tile) || !_turf.IsTileBlocked(tile.Value, CollisionGroup.MachineMask));
    }

    #endregion
}
