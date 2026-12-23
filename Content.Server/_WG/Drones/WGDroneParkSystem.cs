using Content.Server._Mono.NPC.HTN;
using Content.Server.NPC.HTN;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Events;
using Content.Server.Shuttles.Systems;
using Content.Shared._Crescent.DroneControl;
using Content.Shared._NF.Shuttles.Events;
using Content.Shared._WG.Drones;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;

namespace Content.Server._WG.Drones;

/// <summary>
/// The Park order of a drone control console: the drone drops what it was doing, stops steering and dodging, and brakes
/// to a halt, so a ship can dock with it. Its next Move or Target order wakes it.
/// </summary>
public sealed partial class WGDroneParkSystem : EntitySystem
{
    [Dependency] private DockingSystem _docking = default!;
    [Dependency] private HTNSystem _htn = default!;
    [Dependency] private ShipSteeringSystem _steering = default!;
    [Dependency] private ShuttleSystem _shuttle = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<DockEvent>(OnDock);
    }

    /// <summary>Parks a drone by its control server.</summary>
    public void Park(Entity<DroneControlComponent> drone)
    {
        if (!TryComp<HTNComponent>(drone, out var htn))
            return;

        _htn.ShutdownPlan(htn);
        htn.Blackboard.SetValue(drone.Comp.OrderKey, WGDroneParkMessage.Command);
        htn.Blackboard.Remove<EntityCoordinates>(drone.Comp.TargetKey);
        _steering.Stop(drone.Owner);

        if (Transform(drone).GridUid is { } grid)
            Brake(grid, _docking.GetDocks(grid).Exists(dock => dock.Comp.Docked) ? InertiaDampeningMode.Dampen : InertiaDampeningMode.Anchor);
    }

    /// <summary>Whether a drone's last order was to park.</summary>
    public bool IsParked(Entity<DroneControlComponent> drone)
    {
        return TryComp<HTNComponent>(drone, out var htn)
               && htn.Blackboard.TryGetValue<string>(drone.Comp.OrderKey, out var order, EntityManager)
               && order == WGDroneParkMessage.Command;
    }

    /// <summary>A parked drone lets its brakes off once docked, or it would drag on the ship carrying it.</summary>
    private void OnDock(DockEvent args)
    {
        var drones = EntityQueryEnumerator<DroneControlComponent, TransformComponent>();
        while (drones.MoveNext(out var uid, out var control, out var xform))
        {
            if (xform.GridUid is { } grid && (grid == args.GridAUid || grid == args.GridBUid) && IsParked((uid, control)))
                Brake(grid, InertiaDampeningMode.Dampen);
        }
    }

    private void Brake(EntityUid grid, InertiaDampeningMode mode)
    {
        if (TryComp<ShuttleComponent>(grid, out var shuttle) && TryComp<PhysicsComponent>(grid, out var body))
            _shuttle.SetInertiaDampening(grid, body, shuttle, Transform(grid), mode);
    }
}