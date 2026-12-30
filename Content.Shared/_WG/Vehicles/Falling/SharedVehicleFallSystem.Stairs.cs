using System.Numerics;
using Content.Shared._CE.ZLevels.Core.Components;
using Content.Shared._WG.Vehicles.Base;
using Content.Shared._WG.Vehicles.Core;
using Content.Shared._WG.Vehicles.Grid;
using Content.Shared._WG.Vehicles.Grid.Components;
using Content.Shared.Actions;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using PhysicsTransform = Robust.Shared.Physics.Transform;

namespace Content.Shared._WG.Vehicles.Falling;

/// <summary>The driver's request to cross an open cavern stairway.</summary>
public sealed partial class WGVehicleStairsActionEvent : InstantActionEvent;

public abstract partial class SharedVehicleFallSystem
{
    [Dependency] private SharedActionsSystem _actions = default!;

    private void InitializeStairs()
    {
        if (_net.IsClient)
            return;

        SubscribeLocalEvent<VehicleFallComponent, VehicleOperatorSetEvent>(OnStairsOperator);
        SubscribeLocalEvent<RMCVehicleOperatorComponent, WGVehicleStairsActionEvent>(OnStairsAction);
    }

    private void OnStairsOperator(Entity<VehicleFallComponent> ent, ref VehicleOperatorSetEvent args)
    {
        RemoveStairsAction(ent.Comp);
        if (args.NewOperator is { } driver && !TerminatingOrDeleted(driver) && HasComp<GridVehicleMoverComponent>(ent))
            _actions.AddAction(driver, ref ent.Comp.StairsAction, "WGActionVehicleStairs");
    }

    private void RemoveStairsAction(VehicleFallComponent fall)
    {
        if (fall.StairsAction is not { } action)
            return;

        fall.StairsAction = null;
        if (TerminatingOrDeleted(action))
            return;

        _actions.RemoveAction(action);
        QueueDel(action);
    }

    private void OnStairsAction(Entity<RMCVehicleOperatorComponent> ent, ref WGVehicleStairsActionEvent args)
    {
        if (args.Handled || args.Performer != ent.Owner || ent.Comp.Vehicle is not { } vehicle ||
            !TryComp<RMCVehicleComponent>(vehicle, out var chassis) || chassis.Operator != ent.Owner ||
            !TryComp<VehicleFallComponent>(vehicle, out var fall))
            return;

        if (fall.NextStairs > _timing.CurTime)
            return;

        var canRun = new VehicleCanRunEvent((vehicle, chassis));
        RaiseLocalEvent(vehicle, ref canRun);
        if (!canRun.CanRun || !fall.Enabled || HasComp<CEZPhysicsComponent>(vehicle) ||
            !TryComp<GridVehicleMoverComponent>(vehicle, out var mover) || mover.IsMoving ||
            MathF.Abs(mover.CurrentSpeed) > 0.05f || MathF.Abs(mover.AngularVelocityDegrees) > 0.05f ||
            TryComp<WGVehicleEngineComponent>(vehicle, out var engine) && (!engine.Running || engine.ParkingBrake))
        {
            _popup.PopupEntity(Loc.GetString("wg-vehicle-stairs-stop"), ent.Owner, ent.Owner);
            return;
        }

        if (!TryDriveStairs(vehicle, mover, out var message))
        {
            _popup.PopupEntity(Loc.GetString(message), ent.Owner, ent.Owner);
            return;
        }

        fall.NextStairs = _timing.CurTime + TimeSpan.FromSeconds(5);
        args.Handled = true;
    }

    /// <summary>The server resolves the staircase and prepares the terrain on the far side.</summary>
    protected virtual bool FindStairs(EntityUid map, Vector2 position, out EntityUid destination,
        out Vector2 centre, out Vector2 direction)
    {
        destination = default;
        centre = direction = default;
        return false;
    }

    /// <summary>Place the near edge of the hull at the far landing, without searching past blockers or crushing occupants.</summary>
    private bool TryDriveStairs(EntityUid vehicle, GridVehicleMoverComponent mover, out string message)
    {
        message = "wg-vehicle-stairs-approach";
        var xform = Transform(vehicle);
        if (xform.MapUid is not { } map || xform.ParentUid != map || xform.Anchored ||
            !TryComp<FixturesComponent>(vehicle, out var fixtures) || !TryComp<PhysicsComponent>(vehicle, out var body) ||
            !GridVehicleMoverSystem.TryGetFixtureAabb(fixtures, PhysicsTransform.Empty, out var local) ||
            !GridVehicleMoverSystem.TryGetFixtureAabb(fixtures, new PhysicsTransform(Vector2.Zero, xform.LocalRotation), out var hull) ||
            !FindStairs(map, xform.LocalPosition, out var target, out var centre, out var direction) ||
            !TryComp<MapComponent>(target, out var destination))
            return false;

        var extent = Vector2.Dot(Vector2.Abs(direction), hull.Size) * 0.5f;
        var gap = Vector2.Dot(centre - xform.LocalPosition - hull.Center, direction) - extent;
        if (gap > 1f)
            return false;

        message = "wg-vehicle-stairs-blocked";
        var position = centre + direction * (extent + 0.55f) - hull.Center;
        BuildSamples(local, _landingSamples);
        _landedMobs.Clear();
        _landedSmashables.Clear();
        if (!IsLandingClear(vehicle, fixtures, body, mover.WeightClass, destination.MapId, PhysicsTransform.Empty,
                position, xform.LocalRotation, _landedMobs, _landedSmashables, target) ||
            _landedMobs.Count != 0 || _landedSmashables.Count != 0)
            return false;

        mover.TravelVelocity = mover.ImpactVelocity = Vector2.Zero;
        mover.CurrentSpeed = mover.AngularVelocityDegrees = 0f;
        _transform.SetCoordinates(vehicle, xform, new EntityCoordinates(target, position), xform.LocalRotation);
        _pending.Remove(vehicle);
        _retryAt.Remove(vehicle);
        _supportedPoses.Remove(vehicle);
        var changed = new VehicleFellEvent(map, target);
        RaiseLocalEvent(vehicle, ref changed);
        return true;
    }
}
