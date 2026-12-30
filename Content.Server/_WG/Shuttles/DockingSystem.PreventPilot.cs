using Content.Server._WG.Drydock;
using Content.Server.Shuttles.Components;
using Content.Shared.Popups;
using Content.Shared.Shuttles.Components;

namespace Content.Server.Shuttles.Systems;

public sealed partial class DockingSystem
{
    /// <summary>
    /// Whether a helm may not undock a port because its own ship can't be piloted, such as the bus. Allows what such a
    /// ship may dock: gas ports, and visitors at a drydock.
    /// </summary>
    private bool WgPreventPilotHolds(EntityUid console, Entity<DockingComponent> dock)
    {
        // A drone pilot console works the drone it controls, so the ship checked is the drone.
        var ship = Transform(_console.GetDroneConsole(console) ?? console).GridUid;
        return !CanShuttleUndock(ship)
               && !dock.Comp.DockType.HasFlag(DockType.Gas)
               && !HasComp<WGVisitorDocksComponent>(ship);
    }

    /// <summary>Tells a helm's user why its ship stays docked.</summary>
    private void WgTellPreventPilotHeld(EntityUid user)
    {
        _popup.PopupCursor(Loc.GetString("wg-undock-refuse-prevent-pilot"), user, PopupType.SmallCaution);
    }
}
