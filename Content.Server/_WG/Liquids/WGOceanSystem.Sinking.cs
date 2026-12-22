using System.Numerics;
using Content.Server.Parallax;
using Content.Shared._CE.ZLevels.Core.Components;
using Content.Shared._WG.Liquids;
using Content.Shared.Buckle.Components;
using Content.Shared.Gravity;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Inventory.Events;
using Content.Shared.Mobs;
using Content.Shared.Movement.Components;
using Content.Shared.Throwing;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;

namespace Content.Server._WG.Liquids;

public sealed partial class WGOceanSystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    private readonly HashSet<Entity<PhysicsComponent>> _nearbyBodies = new();
    private Dictionary<EntityUid, EntityCoordinates> _pendingBodies = new();
    private Dictionary<EntityUid, EntityCoordinates> _checkingBodies = new();

    private void InitializeSinking()
    {
        SubscribeLocalEvent<WGOceanLayerComponent, WGBridgeRemovedEvent>(OnBridgeRemoved);
        SubscribeLocalEvent<WGBuoyantComponent, SolutionContainerChangedEvent>((Entity<WGBuoyantComponent> ent, ref SolutionContainerChangedEvent args) =>
        {
            if (args.SolutionId == ent.Comp.Reservoir && HasComp<WGOceanLayerComponent>(Transform(ent).ParentUid))
                _pendingBodies.TryAdd(ent.Owner, default);
        });
        SubscribeLocalEvent<WGBuoyantComponent, OpenableOpenedEvent>((Entity<WGBuoyantComponent> ent, ref OpenableOpenedEvent args) =>
            _pendingBodies.TryAdd(ent.Owner, default));
        SubscribeLocalEvent<DidUnequipEvent>(ev =>
        {
            if (HasComp<WGSwimGearComponent>(ev.Equipment))
                _pendingBodies.TryAdd(ev.Equipee, default);
        });
        SubscribeLocalEvent<WGBuoyantComponent, ComponentShutdown>(OnBuoyancyLost);
        SubscribeLocalEvent<PhysicsComponent, MoveEvent>(OnBodyMoved);
        SubscribeLocalEvent<PhysicsComponent, MapInitEvent>(OnContactChanged, after: new[] { typeof(BiomeSystem) });
        SubscribeLocalEvent<PhysicsComponent, StopThrowEvent>(OnContactChanged);
        SubscribeLocalEvent<PhysicsComponent, PhysicsBodyStatusChangedEvent>(OnContactChanged);
        SubscribeLocalEvent<PhysicsComponent, PhysicsBodyTypeChangedEvent>(OnContactChanged);
        SubscribeLocalEvent<PhysicsComponent, WeightlessnessChangedEvent>(OnContactChanged);
        SubscribeLocalEvent<PhysicsComponent, MobStateChangedEvent>(OnContactChanged);
    }

    private void OnBridgeRemoved(Entity<WGOceanLayerComponent> ent, ref WGBridgeRemovedEvent args)
    {
        // A layer being deleted takes its bridges along, and has no lookup left to find bodies with.
        if (!ent.Comp.Submerged && !TerminatingOrDeleted(ent.Owner))
            QueueUnsupported(args.Position, ent.Owner);
    }

    private void QueueUnsupported(EntityCoordinates coordinates, EntityUid grid)
    {
        _lookup.GetEntitiesInRange(coordinates, 0.8f, _nearbyBodies, LookupFlags.Uncontained);
        foreach (var body in _nearbyBodies)
            QueueBody(body, grid);
        _nearbyBodies.Clear();
    }

    private void OnBuoyancyLost(Entity<WGBuoyantComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent.Owner))
            _pendingBodies.TryAdd(ent.Owner, default);
    }

    private void OnBodyMoved(Entity<PhysicsComponent> ent, ref MoveEvent args)
    {
        if (args.OldPosition.EntityId != args.NewPosition.EntityId ||
            args.OldPosition.Position.Floored() != args.NewPosition.Position.Floored())
            QueueBody(ent, args.NewPosition.EntityId, args.OldPosition);
    }

    private void OnContactChanged<T>(Entity<PhysicsComponent> ent, ref T args) =>
        QueueBody(ent, Transform(ent).ParentUid);

    private void QueueBody(Entity<PhysicsComponent> ent, EntityUid parent, EntityCoordinates previous = default)
    {
        if (ent.Comp.BodyType is not (BodyType.Dynamic or BodyType.KinematicController) ||
            !TryComp<WGOceanLayerComponent>(parent, out var sea))
            return;

        // Keep the first position on this bed, even if a contact change was queued before the move.
        if (sea.Submerged && previous.EntityId == parent && _pendingBodies.GetValueOrDefault(ent.Owner).EntityId != parent)
            _pendingBodies[ent.Owner] = previous;
        else
            _pendingBodies.TryAdd(ent.Owner, default);
    }

    /// <summary>Stand up in open shallows or undo the step into rock or a covered bank.</summary>
    private void CheckShore(EntityUid uid, PhysicsComponent body, TransformComponent xf,
        WGOceanLayerComponent sea, EntityCoordinates previous)
    {
        if (!_turf.TryGetTileRef(xf.Coordinates, out var tile))
            return;
        var bed = _turf.GetContentTileDefinition(tile.Value);
        if (_water.Hovers(uid) && _water.OpenSea(xf) && CanLand(xf, sea.Other, true, singleTile: true) &&
            CrossLayer(uid, sea))
            return;
        if (CanOccupyBed(bed))
            return;

        if (bed.WGBedDepth > 0f)
        {
            if (HasComp<WGAquaticComponent>(uid) && _mobs.IsAlive(uid))
                return;
            if (CanLand(xf, sea.Other, true, singleTile: true) && CrossWithTow(uid, xf.ParentUid, sea, standing: true))
                return;
        }

        if (previous.EntityId != xf.ParentUid)
            return;
        _transform.SetCoordinates(uid, previous);
        _pendingBodies.Remove(uid); // The correction itself isn't a new step from a safe tile.
        _physics.SetLinearVelocity(uid, Vector2.Zero, body: body);
    }

    /// <summary>Finish throws, pickups and reparenting before testing support. A transfer can itself move other bodies.</summary>
    private void UpdateSinking()
    {
        if (_pendingBodies.Count == 0)
            return;

        (_pendingBodies, _checkingBodies) = (_checkingBodies, _pendingBodies);
        foreach (var (uid, previous) in _checkingBodies)
        {
            if (TerminatingOrDeleted(uid) || !TryComp<PhysicsComponent>(uid, out var body) ||
                body.BodyType is not (BodyType.Dynamic or BodyType.KinematicController) ||
                HasComp<MapGridComponent>(uid) || TryComp<BuckleComponent>(uid, out var buckle) && buckle.Buckled)
                continue;

            var xform = Transform(uid);
            if (xform.Anchored || !TryComp<WGOceanLayerComponent>(xform.ParentUid, out var sea))
                continue;
            if (sea.Submerged)
            {
                CheckShore(uid, body, xform, sea, previous);
                continue;
            }

            if (_water.Floats(uid) || HasComp<ThrownItemComponent>(uid) ||
                HasComp<InputMoverComponent>(uid) && _mobs.IsAlive(uid) ||
                TryComp<CEZPhysicsComponent>(uid, out var z) && !z.Fallable ||
                _water.Contact(uid) is not { Infinite: true, Depth: >= WGSwimming.MinimumDepth } ||
                !CanLand(xform, sea.Other, false, singleTile: true) || !CrossLayer(uid, sea))
                continue;

            _physics.SetLinearVelocity(uid, Vector2.Zero, body: body);
            _physics.SetAngularVelocity(uid, 0f, body: body);
        }
        _checkingBodies.Clear();
    }
}
