using Content.Shared.ActionBlocker;
using Content.Shared.Buckle.Components;
using Content.Shared.Climbing.Events;
using Content.Shared.CombatMode;
using Content.Shared.Emag.Components;
using Content.Shared.Examine;
using Content.Shared.Hands.Components;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Pulling.Events;
using Content.Shared.Sticky.Components;
using Robust.Shared.Containers;
using Robust.Shared.Map.Components;

namespace Content.Shared._WG.RaceDiona;

/// <summary>
/// The reach and the stillness of a Diona that is a room. Reach is asked about on every click and for every open window, some
/// of them in parallel, so <see cref="OnInRange"/> changes nothing and only calls what is safe on several threads. It is only
/// raised for a body that has the component.
/// </summary>
public sealed partial class WGRoomReachSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>What neither vines nor hands go through: walls, doors, windows straight and diagonal, and what stands as high.</summary>
    public const CollisionGroup Barrier = CollisionGroup.Impassable | CollisionGroup.InteractImpassable | CollisionGroup.HighImpassable;

    /// <summary>How far vines ever lie from their Diona, corner to corner, in tiles.</summary>
    private const float MaxReach = 8f;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGRoomComponent, InRangeOverrideEvent>(OnInRange);
        SubscribeLocalEvent<WGRoomComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGRoomComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGRoomComponent, UpdateCanMoveEvent>(OnCanMove);
        SubscribeLocalEvent<WGRoomComponent, BuckleAttemptEvent>(OnBuckle);
        SubscribeLocalEvent<WGRoomComponent, SelfBeforeClimbEvent>(OnClimb);
        SubscribeLocalEvent<WGRoomComponent, AttemptMobCollideEvent>(OnMobCollide);
        SubscribeLocalEvent<WGRoomComponent, StartPullAttemptEvent>(OnPull);
        SubscribeLocalEvent<WGRoomComponent, ContainerGettingInsertedAttemptEvent>(OnInserted);
    }

    #region Reach

    private void OnInRange(Entity<WGRoomComponent> ent, ref InRangeOverrideEvent args)
    {
        // What is beside it anyway goes by the usual rules, people included.
        if (args.Handled || !Touches(ent, args.Target) || IsBeside(ent, args.Target) || !MayUse(ent, args.Target))
            return;

        args.InRange = true;
        args.Handled = true;
    }

    /// <summary>Whether something lies on the vines where their Diona can see it.</summary>
    public bool Touches(Entity<WGRoomComponent> ent, EntityUid target)
    {
        var xform = Transform(target);
        if (target == ent.Owner || xform.GridUid != ent.Comp.Grid || !TryComp<MapGridComponent>(ent.Comp.Grid, out var grid)
            || !ent.Comp.Tiles.Contains(_map.TileIndicesFor(ent.Comp.Grid, grid, xform.Coordinates)))
            return false;

        // By place and not by entity: that way round would ask this system again. Glass is seen through and not reached through, and a
        // button on the far face of a wall is on the other side of it.
        var from = _transform.GetMapCoordinates(ent);
        return _examine.InRangeUnOccluded(from, _transform.GetMapCoordinates(target), MaxReach, null)
               && _interaction.InRangeUnobstructed(from, target, MaxReach, Barrier, uid => uid == ent.Owner || !Transform(uid).Anchored);
    }

    private bool IsBeside(EntityUid uid, EntityUid target)
    {
        return _transform.InRange(Transform(uid).Coordinates, Transform(target).Coordinates, SharedInteractionSystem.InteractionRange);
    }

    /// <summary>
    /// Vines handle things and nobody. People, what they wear and carry, a fight, and what is stuck to something or breaks a lock need
    /// the Diona beside them.
    /// </summary>
    private bool MayUse(EntityUid uid, EntityUid target)
    {
        if (_combat.IsInCombatMode(uid))
            return false;

        var holder = target;
        while (holder.IsValid() && holder != Transform(target).GridUid && holder != Transform(target).MapUid)
        {
            if (HasComp<MobStateComponent>(holder))
                return false;

            // Nor whoever is tied to it.
            if (TryComp<StrapComponent>(holder, out var strap) && strap.BuckledEntities.Count > 0)
                return false;

            holder = Transform(holder).ParentUid;
        }

        return !TryComp<HandsComponent>(uid, out var hands) || hands.ActiveHandEntity is not { } held
               || !HasComp<StickyComponent>(held) && !HasComp<EmagComponent>(held);
    }

    #endregion

    #region Standing still

    private void OnStartup(Entity<WGRoomComponent> ent, ref ComponentStartup args)
    {
        _blocker.UpdateCanMove(ent);
    }

    private void OnShutdown(Entity<WGRoomComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _blocker.UpdateCanMove(ent);
    }

    private void OnCanMove(Entity<WGRoomComponent> ent, ref UpdateCanMoveEvent args)
    {
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }

    private void OnBuckle(Entity<WGRoomComponent> ent, ref BuckleAttemptEvent args)
    {
        if (args.User != ent.Owner)
            return;

        args.Cancelled = true;
        if (args.Popup)
            _popup.PopupClient(Loc.GetString("wg-diona-room-held"), ent, ent);
    }

    private void OnClimb(Entity<WGRoomComponent> ent, ref SelfBeforeClimbEvent args)
    {
        if (args.PuttingOnTable != ent.Owner)
            return;

        args.Cancel();
        _popup.PopupClient(Loc.GetString("wg-diona-room-held"), ent, ent);
    }

    private void OnMobCollide(Entity<WGRoomComponent> ent, ref AttemptMobCollideEvent args)
    {
        args.Cancelled = true;
    }

    /// <summary>It has no legs to drag anything with. Others can still drag it.</summary>
    private void OnPull(Entity<WGRoomComponent> ent, ref StartPullAttemptEvent args)
    {
        if (args.Puller == ent.Owner)
            args.Cancel();
    }

    /// <summary>It doesn't climb into a locker across the room.</summary>
    private void OnInserted(Entity<WGRoomComponent> ent, ref ContainerGettingInsertedAttemptEvent args)
    {
        args.Cancel();
    }

    #endregion
}
