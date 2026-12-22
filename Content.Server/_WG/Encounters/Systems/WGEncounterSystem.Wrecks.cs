using Content.Server._WG.Encounters.Components;
using Content.Shared._NF.Shipyard.Components;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.Encounters.Systems;

/// <summary>Keeps a wreck while a player's ship is close to it.</summary>
public sealed partial class WGEncounterSystem
{
    private float _wreckRange;
    private List<Entity<MapGridComponent>> _nearWreck = new();

    /// <summary>
    /// Whether a ship is a wreck with a player-owned ship near it, crewed or not. Asked only of a ship about to be
    /// removed, and answered from the grids around it rather than from every ship in the sector.
    /// </summary>
    private bool AwaitsSalvage(WGEncounterShipState ship)
    {
        if (_wreckRange <= 0f || ship.Virtual || !HasComp<MapGridComponent>(ship.Grid))
            return false;

        _nearWreck.Clear();
        _mapSystem.FindGridsIntersecting(Transform(ship.Grid).MapID, _lookup.GetWorldAABB(ship.Grid).Enlarged(_wreckRange),
            ref _nearWreck, approx: true, includeMap: false);
        foreach (var near in _nearWreck)
        {
            // A ship that can still fly leaves as it always did.
            if (near.Owner != ship.Grid && HasComp<ShuttleDeedComponent>(near.Owner))
                return ship.Derelict || !InFight(ship);
        }

        return false;
    }
}
