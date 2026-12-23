using Content.Server.Chat.Systems;
using Content.Server.Power.EntitySystems;
using Content.Server.Shuttles.Components;
using Content.Server._WG.ShipPa;
using Content.Shared._Mono.FireControl;
using Content.Shared._WG.LockOn;
using Content.Shared.ActionBlocker;
using Content.Shared.Buckle.Components;
using Content.Shared.Ghost;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Shuttles.Components;
using System.Numerics;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.LockOn;

/// <summary>
/// One lock per ship, shared by the helm and every gunnery console aboard. A radar click resolves to a contact
/// and the ship's <see cref="WGLockOnComponent"/> carries it to every console aboard, and warns the ship that
/// has been locked.
/// </summary>
public sealed partial class WGLockOnSystem : EntitySystem
{
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private ShipPaSystem _pa = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private AudioSystem _audio = default!;

    /// <summary>How often a held lock is revalidated for a deleted, moved or distant target.</summary>
    public static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(0.5);

    /// <summary>Half-width of the box used to find what sits under a click, matching one tile.</summary>
    private const float ClickRadius = 15f;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ShuttleConsoleComponent, WGLockOnRequestMessage>(OnHelmRequest);
        SubscribeLocalEvent<FireControlConsoleComponent, WGLockOnRequestMessage>(OnGunneryRequest);
    }
    /// <summary>Whether the actor is at the console, or flying it from the cockpit, and it can hold a lock.</summary>
    private bool CanOperate(EntityUid uid, Enum key, EntityUid actor)
    {
        if (TerminatingOrDeleted(uid) || !_power.IsPowered(uid) || !Transform(uid).Anchored)
            return false;
        if (!_ui.IsUiOpen(uid, key, actor))
            return false;
        if (!_blocker.CanInteract(actor, uid))
            return false;
        if (CanReach(uid, key, actor))
            return true;
        return TryComp<BuckleComponent>(actor, out var buckle) && buckle.Buckled &&
               Transform(actor).GridUid is { } grid && Transform(uid).GridUid == grid;
    }
    private bool CanReach(EntityUid uid, Enum key, EntityUid actor) =>
        HasComp<IgnoreUIRangeComponent>(actor) ||
        _interaction.InRangeAndAccessible(actor, uid, _ui.GetUiRange(uid, key));

    private void OnHelmRequest(EntityUid uid, ShuttleConsoleComponent console, WGLockOnRequestMessage args)
    {
        if (CanOperate(uid, ShuttleConsoleUiKey.Key, args.Actor))
            RequestLock(uid, args.Actor, args.Coordinates, args.Radius);
    }

    private void OnGunneryRequest(EntityUid uid, FireControlConsoleComponent console, WGLockOnRequestMessage args)
    {
        if (CanOperate(uid, FireControlConsoleUiKey.Key, args.Actor))
            RequestLock(uid, args.Actor, args.Coordinates, args.Radius);
    }

    /// <summary>Locks the target under a click, or clears the lock when the click found nothing.</summary>
    public bool RequestLock(EntityUid console, EntityUid actor, NetCoordinates coordinates, float radius = 0f)
    {
        if (TerminatingOrDeleted(console) || Transform(console).GridUid is not { } ship)
            return false;
        if (!TryGetMapCoordinates(coordinates, console, out var point))
            return false;
        var lockOn = EnsureComp<WGLockOnComponent>(ship);
        var target = ResolveTarget(console, ship, point, radius);
        if (target is { } found && !InRange(ship, found, lockOn))
        {
            if (CanPopup(actor))
                _popup.PopupEntity(Loc.GetString("wg-lockon-out-of-range"), console, actor);
            return false;
        }
        SetLock(ship, lockOn, console, actor, target, point);
        return true;
    }
    private bool TryGetMapCoordinates(NetCoordinates net, EntityUid console, out MapCoordinates point)
    {
        point = default;
        var coordinates = GetCoordinates(net);
        if (!coordinates.IsValid(EntityManager))
            return false;
        point = _transform.ToMapCoordinates(coordinates);
        return point.MapId != MapId.Nullspace &&
               point.MapId == Transform(console).MapID &&
               float.IsFinite(point.Position.X) &&
               float.IsFinite(point.Position.Y);
    }
    private void SetLock(EntityUid ship, WGLockOnComponent lockOn, EntityUid console, EntityUid actor,
        EntityUid? target, MapCoordinates point)
    {
        if (target == lockOn.Target)
        {
            ClearLock(ship, lockOn);
            return;
        }
        lockOn.Target = target;
        lockOn.LockedBy = console;
        lockOn.Operator = actor.Valid ? actor : null;
        lockOn.LockedAt = _timing.CurTime;
        Dirty(ship, lockOn);
        if (CanPopup(actor))
        {
            var message = target is { } locked && TryComp(locked, out MetaDataComponent? meta)
                ? Loc.GetString("wg-lockon-acquired", ("target", meta.EntityName))
                : Loc.GetString("wg-lockon-released");
            _popup.PopupEntity(message, console, actor);
        }
        if (target is { } acquired && TargetGrid(acquired) is { } targetGrid && targetGrid != ship)
            Alert(targetGrid, ship);
    }
    /// <summary>Clears the ship's lock, if any.</summary>
    public void ClearLock(EntityUid ship, WGLockOnComponent? lockOn = null)
    {
        if (!Resolve(ship, ref lockOn) || lockOn.Target == null)
            return;
        var operatorUid = lockOn.Operator;
        var console = lockOn.LockedBy ?? ship;
        lockOn.Target = null;
        lockOn.LockedBy = null;
        lockOn.Operator = null;
        Dirty(ship, lockOn);
        if (CanPopup(operatorUid))
            _popup.PopupEntity(Loc.GetString("wg-lockon-released"), console, operatorUid!.Value);
    }
    /// <summary>The grid a locked entity belongs to, so locking a wall locks its ship.</summary>
    public EntityUid? TargetGrid(EntityUid? target)
    {
        if (target is not { } uid || TerminatingOrDeleted(uid) || !Exists(uid))
            return null;
        if (!TryComp(uid, out TransformComponent? xform))
            return null;
        return xform.GridUid ?? (HasComp<MapGridComponent>(uid) ? uid : null);
    }
    /// <summary>The ship's current lock target, if it has one.</summary>
    public EntityUid? GetTarget(EntityUid ship)
    {
        return TryComp<WGLockOnComponent>(ship, out var lockOn) ? lockOn.Target : null;
    }
    private bool CanPopup(EntityUid? uid) =>
        uid is { Valid: true } value && HasComp<ActorComponent>(value);
    private bool InRange(EntityUid ship, EntityUid target, WGLockOnComponent lockOn)
    {
        if (!TryComp(target, out TransformComponent? targetXform) || targetXform.MapID != Transform(ship).MapID)
            return false;
        return Vector2.Distance(ShipCenter(ship), TargetCenter(target, targetXform)) <= lockOn.MaxRange;
    }
    private Vector2 ShipCenter(EntityUid ship)
    {
        return TryComp<MapGridComponent>(ship, out var grid)
            ? _transform.ToMapCoordinates(new EntityCoordinates(ship, grid.LocalAABB.Center)).Position
            : _transform.GetWorldPosition(Transform(ship));
    }

    /// <summary>
    /// Returns the world position of an entity's centre: for a grid this is the centre of its AABB,
    /// for anything else it is the transform's world position.
    /// </summary>
    private Vector2 TargetCenter(EntityUid target, TransformComponent? xform = null)
    {
        if (xform == null && !TryComp(target, out xform))
            return Vector2.Zero;

        if (TryComp<MapGridComponent>(target, out var grid))
        {
            return _transform.ToMapCoordinates(new EntityCoordinates(target, grid.LocalAABB.Center)).Position;
        }

        return _transform.GetWorldPosition(xform);
    }
    public override void Update(float frameTime)
    {
        var locks = EntityQueryEnumerator<WGLockOnComponent>();
        while (locks.MoveNext(out var ship, out var lockOn))
        {
            var target = lockOn.Target;
            TransformComponent? targetXform = null;
            var valid = target is { } locked &&
                        !TerminatingOrDeleted(locked) &&
                        Exists(locked) &&
                        TryComp(locked, out targetXform) &&
                        targetXform.MapID == Transform(ship).MapID;
            if (lockOn.NextCheck > _timing.CurTime)
                continue;
            lockOn.NextCheck = _timing.CurTime + CheckInterval;
            if (!valid ||
                (target != null && Vector2.Distance(ShipCenter(ship), TargetCenter(target.Value, targetXform!)) > lockOn.MaxRange * 1.25f))
            {
                lockOn.Target = null;
                lockOn.LockedBy = null;
                lockOn.Operator = null;
                Dirty(ship, lockOn);
            }
        }
    }
}
