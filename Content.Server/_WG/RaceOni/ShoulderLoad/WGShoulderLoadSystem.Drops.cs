using Content.Server._NF.CryoSleep;
using Content.Server.Body.Components;
using Content.Server.Hands.Systems;
using Content.Shared._CE.ZLevels.Core.EntitySystems;
using Content.Shared._WG.RaceOni.ShoulderLoad;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Buckle.Components;
using Content.Shared.CombatMode;
using Content.Shared.FixedPoint;
using Content.Shared.Hands;
using Content.Shared.Mobs;
using Content.Shared.Polymorph;
using Content.Shared.Standing;
using Content.Shared.Storage.Components;
using Robust.Shared.Containers;
using Robust.Shared.Player;

namespace Content.Server._WG.RaceOni.ShoulderLoad;

/// <summary>Everything that takes a crate off a shoulder without being asked to. The crate always ends up in the world.</summary>
public sealed partial class WGShoulderLoadSystem
{
    /// <summary>
    /// The furthest a carrier can get in one tick on their own, in tiles. Anything more was a portal, a hatch or a
    /// teleporter, which breaks a drag, so the crate stays behind.
    /// </summary>
    private const float MaxStep = 4f;

    /// <summary>Carriers whose surroundings changed this tick, some of them onto a paused map.</summary>
    private readonly List<EntityUid> _moved = new();

    private void InitializeDrops()
    {
        SubscribeLocalEvent<WGShoulderingComponent, VirtualItemDeletedEvent>(OnLetGo);
        SubscribeLocalEvent<WGShoulderingComponent, EntRemovedFromContainerMessage>(OnLoadRemoved);
        // Ahead of the hands, so the crate is what a shove knocks loose.
        SubscribeLocalEvent<WGShoulderingComponent, DisarmedEvent>(OnShoved, before: new[] { typeof(HandsSystem) });
        SubscribeLocalEvent<WGShoulderingComponent, WolfmedBodyHitEvent>(OnHit);
        SubscribeLocalEvent<WGShoulderingComponent, DownedEvent>(OnDowned);
        SubscribeLocalEvent<WGShoulderingComponent, MobStateChangedEvent>(OnMobState);
        SubscribeLocalEvent<WGShoulderingComponent, BuckledEvent>(OnBuckled);
        SubscribeLocalEvent<WGShoulderingComponent, PlayerDetachedEvent>(OnDetached);
        SubscribeLocalEvent<WGShoulderingComponent, EntGotInsertedIntoContainerMessage>(OnPutAway);
        SubscribeLocalEvent<WGShoulderingComponent, CryosleepBeforeMindRemovedEvent>(OnCryo);
        SubscribeLocalEvent<WGShoulderingComponent, BeforeGibbedEvent>(OnGibbed);
        SubscribeLocalEvent<WGShoulderingComponent, PolymorphedEvent>(OnPolymorphed);
        SubscribeLocalEvent<WGShoulderingComponent, EntityTerminatingEvent>(OnTerminating);
        SubscribeLocalEvent<WGShoulderingComponent, EntParentChangedMessage>(OnParentChanged);
        SubscribeLocalEvent<WGShoulderingComponent, CEZLevelMapMoveEvent>(OnLevelChanged);
        SubscribeLocalEvent<WGShoulderingComponent, WGLeavingThroughPortalEvent>(OnPortal);
        SubscribeLocalEvent<WGShoulderedComponent, StorageBeforeOpenEvent>(OnBeforeOpen);
    }

    /// <summary>The crate slips off where the carrier stands, for all to see.</summary>
    private void Slip(Entity<WGShoulderingComponent> ent, string reason = "wg-oni-shoulder-slipped")
    {
        var load = ent.Comp.Load;
        if (SetDown(ent))
            _popup.PopupEntity(Loc.GetString(reason, ("crate", load)), load);
    }

    /// <summary>Tidies up once the crate is off the shoulder, however it came off.</summary>
    private void End(Entity<WGShoulderingComponent> ent, EntityUid load)
    {
        if (!TerminatingOrDeleted(load))
            RemComp<WGShoulderedComponent>(load);

        if (TerminatingOrDeleted(ent))
            return;

        // This goes first, so the empty hands don't come back here.
        RemComp<WGShoulderingComponent>(ent);
        _virtual.DeleteInHandsMatching(ent, load);
        _movement.RefreshMovementSpeedModifiers(ent);
    }

    private void OnLoadRemoved(Entity<WGShoulderingComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID == WGShoulderingComponent.ContainerId)
            End(ent, args.Entity);
    }

    private void OnLetGo(Entity<WGShoulderingComponent> ent, ref VirtualItemDeletedEvent args)
    {
        if (args.BlockingEntity == ent.Comp.Load)
            SetDown(ent);
    }

    private void OnShoved(Entity<WGShoulderingComponent> ent, ref DisarmedEvent args)
    {
        if (!args.Handled)
            Slip(ent);
    }

    /// <summary>One blow can land on several parts of a body, so what lands in one tick is added up.</summary>
    private void OnHit(Entity<WGShoulderingComponent> ent, ref WolfmedBodyHitEvent args)
    {
        if (!TryComp<WGShoulderLifterComponent>(ent, out var lifter))
            return;

        if (ent.Comp.HitTick != _timing.CurTick)
            ent.Comp.HitDamage = FixedPoint2.Zero;

        ent.Comp.HitTick = _timing.CurTick;
        ent.Comp.HitDamage += args.Damage;
        if (ent.Comp.HitDamage >= lifter.DropDamage)
            Slip(ent);
    }

    private void OnDowned(Entity<WGShoulderingComponent> ent, ref DownedEvent args)
    {
        Slip(ent);
    }

    private void OnMobState(Entity<WGShoulderingComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive)
            Slip(ent);
    }

    private void OnBuckled(Entity<WGShoulderingComponent> ent, ref BuckledEvent args)
    {
        SetDown(ent, ent.Comp.Stood);
    }

    private void OnDetached(Entity<WGShoulderingComponent> ent, ref PlayerDetachedEvent args)
    {
        SetDown(ent);
    }

    /// <summary>A locker, a cryopod, a mech or anything else the carrier goes into: the crate stays outside.</summary>
    private void OnPutAway(Entity<WGShoulderingComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        SetDown(ent, ent.Comp.Stood);
    }

    private void OnCryo(Entity<WGShoulderingComponent> ent, ref CryosleepBeforeMindRemovedEvent args)
    {
        SetDown(ent, ent.Comp.Stood);
    }

    private void OnGibbed(Entity<WGShoulderingComponent> ent, ref BeforeGibbedEvent args)
    {
        SetDown(ent);
    }

    private void OnPolymorphed(Entity<WGShoulderingComponent> ent, ref PolymorphedEvent args)
    {
        SetDown(ent, ent.Comp.Stood);
    }

    /// <summary>The carrier is being deleted. The crate stays, unless the ground they both stood on is going too.</summary>
    private void OnTerminating(Entity<WGShoulderingComponent> ent, ref EntityTerminatingEvent args)
    {
        if (!TerminatingOrDeleted(Transform(ent).ParentUid))
            SetDown(ent, ent.Comp.Stood);
    }

    private void OnParentChanged(Entity<WGShoulderingComponent> ent, ref EntParentChangedMessage args)
    {
        _moved.Add(ent);
    }

    /// <summary>Stairs, ladders and falls take the crate along, as they do a dragged one.</summary>
    private void OnLevelChanged(Entity<WGShoulderingComponent> ent, ref CEZLevelMapMoveEvent args)
    {
        ent.Comp.Stood = _transform.GetMoverCoordinates(ent);
    }

    /// <summary>A portal takes no crate along, however near its other end is.</summary>
    private void OnPortal(Entity<WGShoulderingComponent> ent, ref WGLeavingThroughPortalEvent args)
    {
        SetDown(ent, ent.Comp.Stood);
    }

    /// <summary>Whatever forces the lid, the crate is on the floor before anything comes out of it.</summary>
    private void OnBeforeOpen(Entity<WGShoulderedComponent> ent, ref StorageBeforeOpenEvent args)
    {
        if (TryComp<WGShoulderingComponent>(ent.Comp.Carrier, out var carrying) && carrying.Load == ent.Owner)
            Slip((ent.Comp.Carrier, carrying));
    }

    /// <summary>Checks those who changed ground, paused or not.</summary>
    private void FollowMoved()
    {
        if (_moved.Count == 0)
            return;

        foreach (var uid in _moved.ToArray())
        {
            if (!TerminatingOrDeleted(uid) && TryComp<WGShoulderingComponent>(uid, out var carrying))
                Follow((uid, carrying));
        }

        _moved.Clear();
    }

    /// <summary>
    /// Remembers where the carrier stands. If they are somewhere they couldn't have walked to, the crate stays where they
    /// were and this returns false.
    /// </summary>
    private bool Follow(Entity<WGShoulderingComponent> ent)
    {
        var xform = Transform(ent);
        var stood = ent.Comp.Stood;
        if (stood.IsValid(EntityManager) && !TerminatingOrDeleted(stood.EntityId))
        {
            var from = _transform.ToMapCoordinates(stood);
            var to = _transform.GetMapCoordinates(ent, xform);
            if (from.MapId != to.MapId || (from.Position - to.Position).Length() > MaxStep)
            {
                SetDown(ent, stood);
                return false;
            }
        }

        ent.Comp.Stood = _transform.GetMoverCoordinates(ent, xform);
        return true;
    }
}
