using Content.Server._NF.Station.Components;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.Planets;
using Content.Server.Station.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared.Station.Components;

namespace Content.Server._WG.Encounters.Systems;

/// <summary>
/// Tells the ships players fly from stations, outposts and debris for NPC logic. A round-start faction ship has no
/// deed but belongs to a vessel's station, so it is a ship.
/// </summary>
public sealed partial class WGPlayerShipSystem : EntitySystem
{
    [Dependency] private WGLooseDebrisSystem _debris = default!;

    /// <summary>
    /// Whether a grid is a station or outpost: a station member with no deed whose station isn't a vessel's, or a grid
    /// that becomes one and isn't a member yet.
    /// </summary>
    public bool IsStation(EntityUid grid)
    {
        if (TryComp<StationMemberComponent>(grid, out var member))
            return !HasComp<ShuttleDeedComponent>(grid) && !HasComp<ExtraShuttleInformationComponent>(member.Station);

        return HasComp<BecomesStationComponent>(grid);
    }

    /// <summary>
    /// Whether a grid is a ship people fly: not a station, outpost or unclaimed debris, and not one of an encounter's
    /// own unless boarders have seized it.
    /// </summary>
    public bool IsPlayerShip(EntityUid grid)
    {
        if (HasComp<WGCrewSeizedHullComponent>(grid))
            return true;

        if (HasComp<WGEncounterGridComponent>(grid))
            return false;

        return !IsStation(grid) && !_debris.IsDebris(grid);
    }
}
