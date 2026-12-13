using Content.Server._CE.ZLevels.Core;
using Content.Server.Shuttles.Components;
using Content.Shared.Doors;
using Content.Shared.Doors.Components;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;

namespace Content.Server._WG.Planets.Flight;

/// <summary>
/// Warns people about to get off a ship that holds just above a planet's ground: at the helm when its pilot leaves it,
/// and at an outer door when it opens. Without it a hovering ship is easily taken for a landed one.
/// </summary>
public sealed partial class WGHoverWarningSystem : EntitySystem
{
    [Dependency] private CEZLevelsSystem _levels = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private static readonly Vector2i[] Sides = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DoorComponent, DoorStateChangedEvent>(OnDoorStateChanged);
    }

    /// <summary>Tells a pilot who lets go of the helm of a hovering ship that it hasn't landed.</summary>
    public void OnHelmLeft(EntityUid pilot, EntityUid console)
    {
        if (TerminatingOrDeleted(pilot) || TerminatingOrDeleted(console)
            || Transform(console).GridUid is not { } grid || !_levels.WgHoversOverGround(grid))
            return;

        _popup.PopupEntity(Loc.GetString("wg-flight-hover-helm"), console, pilot, PopupType.LargeCaution);
    }

    private void OnDoorStateChanged(Entity<DoorComponent> ent, ref DoorStateChangedEvent args)
    {
        if (args.State == DoorState.Opening && OpensOntoDrop(ent))
            _popup.PopupEntity(Loc.GetString("wg-flight-hover-door"), ent, PopupType.LargeCaution);
    }

    /// <summary>Whether a door leads off the hull of a hovering ship, and not into a ship docked to it or onto a window, as a shutter does.</summary>
    public bool OpensOntoDrop(EntityUid door)
    {
        var xform = Transform(door);
        if (xform.GridUid is not { } grid || !xform.Anchored || !_levels.WgHoversOverGround(grid)
            || !TryComp<MapGridComponent>(grid, out var mapGrid)
            || TryComp<DockingComponent>(door, out var dock) && dock.Docked)
            return false;

        var index = _map.TileIndicesFor(grid, mapGrid, xform.Coordinates);
        var anchored = _map.GetAnchoredEntities(grid, mapGrid, index);
        while (anchored.MoveNext(out var uid))
        {
            if (uid.Value != door && !HasComp<DoorComponent>(uid.Value)
                && TryComp<PhysicsComponent>(uid.Value, out var body) && body.CanCollide && body.Hard
                && (body.CollisionLayer & (int) CollisionGroup.Impassable) != 0)
                return false;
        }

        foreach (var side in Sides)
        {
            if (_map.GetTileRef(grid, mapGrid, index + side).Tile.IsEmpty)
                return true;
        }

        return false;
    }
}
