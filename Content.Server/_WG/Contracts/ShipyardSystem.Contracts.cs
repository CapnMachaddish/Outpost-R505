using Content.Server._WG.Contracts;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Prototypes;

namespace Content.Server._NF.Shipyard.Systems;

public sealed partial class ShipyardSystem
{
    [Dependency] private WGContractSystem _wgContracts = default!;

    /// <summary>True, with a popup and the deny sound, when a hull is sold only to those with more standing with its faction's board.</summary>
    private bool WgHullLocked(EntityUid console, EntityUid buyer, VesselPrototype vessel, ShipyardConsoleComponent component)
    {
        if (_wgContracts.HullLocked(buyer, vessel.ID) is not { } reason)
            return false;

        ConsolePopup(buyer, reason);
        PlayDenySound(buyer, console, component);
        return true;
    }
}
