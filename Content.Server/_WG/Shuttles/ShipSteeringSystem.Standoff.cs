using System.Numerics;
using Content.Server._WG.RadarMenu;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._Mono.NPC.HTN;

public sealed partial class ShipSteererComponent
{
    /// <summary>How far short of its destination a helm's autopilot stops, so it doesn't run into the ship it was sent to.</summary>
    [ViewVariables]
    public float WGStandoff;
}

public sealed partial class ShipSteeringSystem
{
    /// <summary>
    /// How far from its destination a helm's autopilot has to stay to clear the hull that destination is on. Grows as the
    /// ship nears a corner of the hull, and is zero for a destination in open space. The helm sends a point on the map,
    /// which names no ship, so the hull is looked up under that point.
    /// </summary>
    private float WgStandoff(EntityUid pilot, Entity<MapGridComponent> ship, MapCoordinates destination, float distance)
    {
        // On a planet's surface the map itself is the grid under every destination.
        if (!WgIsHelmAutopilot(pilot) || HasComp<WGAutoOrbitComponent>(pilot)
            || !_mapMan.TryFindGridAt(destination, out var target, out var targetComp)
            || target == ship.Owner || HasComp<MapComponent>(target))
        {
            return 0f;
        }

        var ownBox = ship.Comp.LocalAABB;
        var centre = Vector2.Transform(ownBox.Center, _transform.GetWorldMatrix(ship.Owner));
        var local = Vector2.Transform(centre, _transform.GetInvWorldMatrix(target));
        // Within the hull's bounds already, such as a station's bay: there is no side to stop at, so fly to the point.
        if (targetComp.LocalAABB.Contains(local))
            return 0f;

        var gap = (local - targetComp.LocalAABB.ClosestPoint(local)).Length() - ownBox.Size.Length() * 0.5f;
        return MathF.Max(0f, distance - gap);
    }
}
