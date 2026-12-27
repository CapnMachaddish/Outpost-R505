using System.Numerics;
using Robust.Shared.Map.Components;

namespace Content.Server._Mono.NPC.HTN;

public sealed partial class ShipSteeringSystem
{
    /// <summary>
    /// The middle of a ship's tiles on the map. A grid's origin is wherever its mapper laid the first tile, which can be
    /// far from the hull or off it altogether, so anything that measures from the ship's body measures from here.
    /// </summary>
    private Vector2 WgHullCentre(EntityUid ship, MapGridComponent grid)
    {
        return Vector2.Transform(grid.LocalAABB.Center, _transform.GetWorldMatrix(ship));
    }
}
