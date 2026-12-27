using Content.Server._NF.Shipyard.Systems;
using Content.Server.Administration.Logs;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.ShipAccess;
using Content.Shared.Database;
using Content.Shared.Silicons.StationAi;

namespace Content.Server._WG.ShipAi;

/// <summary>
/// Lets an AI that owns its ship rename it from its Ship Systems window, by the rules of a shipyard console's rename: any
/// name up to the deed's length, free, with the ship's number kept.
/// </summary>
public sealed partial class WGAiShipNameSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private SharedStationAiSystem _stationAi = default!;
    [Dependency] private ShipyardSystem _shipyard = default!;
    [Dependency] private WGShipAccessSystem _access = default!;

    /// <summary>The ship an AI sits in and owns, with its deed.</summary>
    public bool TryGetOwnShip(EntityUid ai, out Entity<ShuttleDeedComponent> ship)
    {
        ship = default;
        if (!HasComp<StationAiHeldComponent>(ai)
            || _stationAi.WGLooksFromCore(ai)
            || Transform(ai).GridUid is not { } grid
            || !TryComp<ShuttleDeedComponent>(grid, out var deed)
            || deed.ShuttleUid != grid
            || !_access.IsOwner(ai, grid))
            return false;

        ship = (grid, deed);
        return true;
    }

    /// <summary>Renames the ship an AI owns, on its deeds, the radar, the shuttle records and the station list.</summary>
    /// <param name="answer">What to tell the AI, either way.</param>
    public bool TryRename(EntityUid ai, string name, out string answer)
    {
        name = name.Trim();
        if (!TryGetOwnShip(ai, out var ship))
            answer = Loc.GetString("wg-ai-systems-rename-not-owner");
        else if (name.Length == 0)
            answer = Loc.GetString("wg-ai-systems-rename-empty");
        else if (name.Length > ShuttleDeedComponent.MaxNameLength)
            answer = Loc.GetString("wg-ai-systems-rename-long", ("max", ShuttleDeedComponent.MaxNameLength));
        else
        {
            var before = ShipyardSystem.GetFullName(ship.Comp);
            if (_shipyard.TryRenameVessel(ship, name))
            {
                var after = ShipyardSystem.GetFullName(ship.Comp);
                answer = Loc.GetString("wg-ai-systems-renamed", ("ship", after));
                _adminLog.Add(LogType.ShipYardUsage, LogImpact.Low, $"{ToPrettyString(ai):actor} renamed ship from '{before}' to '{after}' as its AI");
                return true;
            }

            answer = Loc.GetString("wg-ai-systems-rename-failed");
        }

        return false;
    }
}
