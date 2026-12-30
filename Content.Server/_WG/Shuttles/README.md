# Shuttles

Shuttle console additions for ships: a whole-ship view with hull telemetry (structure condition, fires, pressure, dead
power), a collision warning (TCAS) that sweeps a piloted ship's path and warns before a hard impact, hull cameras the
pilot can look through with a low-light feed, and nav map data for ships that were never registered as a station. The
cameras' EXTERNAL view shows the ship from outside with every hull plated over: a right-mouse drag pans it, the scroll
wheel zooms it, and a right click without dragging opens the entity menu on release. The client
`ShuttleExternalCameraSystem` and `ShuttleHullRoofOverlay` run it. It is refused on a planet's surface, and speech
bubbles are taken from the point it looks at rather than from the helm. It draws no mobs, jetpack trails or
do-after bars, so it can't be used to spot people outside a hull.

In every camera view, hull cameras and EXTERNAL alike, positional sound is still heard from the pilot's own body:
the client `ShuttleCameraListenerSystem` takes over the engine's per-sound pass, judges range and occlusion from the
body, and places each sound so the eye-bound engine listener hears it from there. The ship PA picks its nearest
speaker from the same point.

The same system keeps far-off ship sounds out of the lobby. The engine turns a sound up, with no range check, each time
its state reaches the client, and the lobby listens from the map origin, where an unplaced sound sits. So the system
moves every sound that can't be heard far away, and the lobby hears no positional sound at all. Global sounds, such as
announcements, still play there.

The cockpit HULL gauge averages the condition of surveyed hull locations, including missing floors and destroyed
walls, windows (diagonal ones included) and airtight doors; curtains, gates, machinery and furniture do not
contribute to the hull baseline. Piloting or opening the ship view starts the survey; later splits inherit that ship's original footprint,
and rebuilding a lost location restores its condition. Successful construction-graph or RCD removal subtracts
only the removed structure from its surveyed design; cancelled operations and combat destruction remain losses.
Removing the last floor or lattice at a location with the RCD, or by cutting the lattice, drops that location from the survey too; floor lost
to damage or explosions stays a loss until it is laid again.
The separate minimum-integrity readout still describes the
weakest surviving structure. The survey is kept for the current server lifetime and cannot infer sections already
missing before the first survey. Outside the SHP page, cockpit requests collect hull condition and fuel reserves only,
and the windowed Navigation page asks for the same summary-only status while it is showing;
pressure, power and damage overlays are gathered when a detailed ship view is open. The structure survey reads only
the flown grid's own anchored structures; fuel and power are still read with component queries filtered to the grid.

The cockpit fuel gauge reports the mean reserve fraction per anchored generator, antimatter injector or fission
reactor on the flown grid, including stopped machinery. Solid and chemical sources use accepted local fuel fill;
antimatter uses its installed jar. Fission uses the sum of remaining fuel-rod activity divided by fresh activity,
weighted by each rod's fresh capacity. Neutron-active fuel has a factor of 1.5 because it converts into half as
much ordinary active fuel before becoming spent. Empty sources contribute zero; loose fuel and unanchored machines
are excluded. This is average reserves, not a runtime estimate or a sum of incompatible fuel units. The FUEL LOW lamp
is red: steady at 20% or less and flashing once a second below 10% (`ShipFuelSummary.LowThreshold` and
`CriticalThreshold`, timed from real time so it keeps flashing while the game is paused). It lights only when every
installed source is measurable; absent or unsupported sources leave it dark and the gauge at no signal.
The windowed helm's Navigation page shows the same fuel gauge and lamp.
Fuel shares the existing one-second ship-status sweep, including the lightweight cockpit snapshot; the one-off
hull survey taken when a grid gets its first pilot leaves it out.

Every radar screen (helm, cockpit, mass scanner, gunnery console, admin radar) opens with the display choices the
player last made on any of them: contact labels (IFF), their detail lines (D.IFF) and the bearing marks' mode, kept
in the client cvars `wg.radar_show_iff`, `wg.radar_show_iff_detailed` and `wg.radar_azimuth` by
`ShuttleNavControl.Settings.cs`. Docks always show on player radars. The
rotation and anchor modes still start from each console's own defaults.

Docks at loading bays show in amber on radars and docking screens instead of the usual purple. `WGCargoDockSystem` marks an
airlock dock when a conveyor belt lies on any of the eight tiles around it, on map load or when either is built, so a bay
needs no mapping work. A dock whose map sets its own `radarColor` keeps it.

The helm takes a turn rate limit beside its speed limit, in degrees a second. It sits on the grid
(`WGTurnLimitComponent`), so every helm aboard shows it, and `MoverController.TurnLimit.cs` cuts the turning torque of any
input to it: a pilot, several pilots, the facing key or the autopilot. A ship knocked past the limit slows to it with its own
thrust when it next turns. The limit is not saved with the ship.

A ship nobody may pilot (`PreventPilotComponent`: the bus, the arrivals shuttle, a capital still being built) keeps its docks
at its own helm, which says so when asked to undock, and its helm takes no autopilot. A ship docked to it can still undock
from its own helm. Gas ports and drydocks (`WGVisitorDocks`) are let off, as they are for docking
(`DockingSystem.PreventPilot.cs`).

Autopilot arrival, cancellation and manual takeover use the supplied disengagement cue credited to gandalf.
The mono import supports positional audio and plays at -7 dB; other console and navigation cues retain their sounds.

A helm's autopilot that can't get past what is in its way brakes, switches off and says why
(`ShipSteeringSystem.NoPath.cs`). That is either every way blocked for 1.5 s, as deep in a rock field, or 25 s without
coming 5 m closer while it spent at least 5 s of them dodging, as with a station straight between it and its destination:
backing off one thing is always safe, so the first never happens there and it used to go back and forth for good. A slow
ship with a clear way, or one working its way round, flies on. Ships docked to the helm's own are not dodged. NPC pilots
steer as before, and "Dock at" is left out: it has its own tries and messages. `AutopilotNoPathTest` covers it.
The hull a destination is on is never dodged, so a helm sent to a point on another ship or a station stops 20 to 40 m
short of that hull instead (`ShipSteeringSystem.Standoff.cs`, `AutopilotStandoffTest`).
Every pilot dodges as a circle round the middle of its ship's tiles (`ShipSteeringSystem.HullCentre.cs`). It used to be
round the grid's origin, which is wherever the mapper laid the first tile and can be off the hull altogether, so a ship
such as the Tetsu-kuzu, built 42 m from its origin, flew into hulls it thought it was clearing (`AutopilotHullCentreTest`).

Entry points: the server `ShipStatusSystem`, `CollisionWarningSystem`, `ShuttleCameraSystem` and
`ShuttleNavMapSystem`; the client `ShipScreen`, `ShipViewControl`, `CollisionWarningBanner` and `ShuttleCameraBar`,
hooked into the upstream console by the `ShuttleConsoleWindow.Wolfgate` and
`ShuttleConsoleBoundUserInterface.Wolfgate` partials. Crews can switch the warning off per ship
(`CollisionWarningDisabledComponent`); tuning is in `CollisionWarningCVars`.

It also fixes Mono's docked-ship IFF hosts (the PDV Helios hides every ship docked to it): either grid of a dock or
undock can be the host, and a ship gets its label back once no host it is docked to still hides it, keeping flags it
had before. The logic is in the `ApplyIFFFlagsToDockedShipsSystem.Wolfgate` partial, which records what hosts added
in `DockedHostIffFlagsComponent` on the ship.

`FTLToDockTest` covers docking jumps (the bus, arrivals and evac): a full FTL through every state that ends docked,
even with a grid parked nearby. The fix it guards is a standalone edit listed in `Docs/_WG/NONMODULAR.md`.

The helm's FTL page, and the cockpit's strategic map page, say when the ship cannot jump. The server reports the drive
in `ShuttleMapInterfaceState.FtlDrive` (`WGFtlDriveStatus`: missing, unpowered or ready), worked out by
`SharedShuttleSystem.GetFtlDriveStatus` from the two checks `GetFTLRange` makes, and `ConsoleFTL` refuses a jump
unless the status is ready, with a popup to the sender only. Open helms are checked four times a second and rebuilt when a drive is built, removed,
powered or unpowered, and a helm that opens never shows an older snapshot. Without a working drive the page shows a
notice in the skin's danger colour (`WGFtlDriveNotice`, using the existing "No FTL drive detected" and "FTL drive
detected but not powered" wording): above the plot and outside the scrolling details in the cockpit, at the top of
the drive panel in the windowed helm. The FTL button is off and gives the reason as its tooltip, a running FTL preview
is released, and the readout says Offline. Scan, the destination list and autopilot targeting do not need a drive
and are left alone. The cockpit's FTL lamp lights red instead of green. `WGFtlDriveTest`, `WGFtlDriveWindowTest`
and `WGCockpitFtlDriveTest` cover it.

A jump's mass-scaled startup, travel and cooldown times use the mass of every grid that jumps together
(`ShuttleSystem.GetFtlGroupMass`), so a light drive pod docked to a heavy ship can't jump it on the pod's own mass.
`FtlGroupMassTest` covers it.

A powered helm within range stops a jump, since that is mostly a chase. Ships docked at a station
(`ShuttleConsoleSystem.WgParkedAtStation`) don't count, straight on or through another docked ship.
`WGFtlParkedShipTest` covers it.

A shortband call from a player aboard a player ship whose IFF shows reads `[Ship Name] Speaker` (#521). One marked hook
in `RadioSystem` calls `RadioSystem.ShipName.cs`, which leaves out NPCs and anyone on a station, a POI or a ship running
dark.

`WGHeldInputReleaseSystem` lets go of the walking and helm keys of a player whose client has acknowledged no game state
for 2 seconds, and of a pilot whose player disconnects or leaves the body. The server is only told when a key goes down
and comes up, and the helm stays open for a body nobody is in, so a dropped connection used to leave a ship accelerating.
A player whose client comes back presses the key again. `WGHeldInputReleaseTest` covers it.
`WGDockDeletionSystem` undocks a port that is destroyed, or whose ship is deleted, so the port at the other end is free again.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Shuttles/ApplyIFFFlagsToDockedShipsSystem.Wolfgate.cs`](ApplyIFFFlagsToDockedShipsSystem.Wolfgate.cs)
- [`Content.Server/_WG/Shuttles/DockedHostIffFlagsComponent.cs`](DockedHostIffFlagsComponent.cs)
- [`Content.Server/_WG/Shuttles/DockingSystem.Deletion.cs`](DockingSystem.Deletion.cs)
- [`Content.Server/_WG/Shuttles/DockingSystem.PreventPilot.cs`](DockingSystem.PreventPilot.cs)
- [`Content.Server/_WG/Shuttles/FTLAntiCollisionSystem.DockedGroup.cs`](FTLAntiCollisionSystem.DockedGroup.cs)
- [`Content.Server/_WG/Shuttles/MoverController.HeldInput.cs`](MoverController.HeldInput.cs)
- [`Content.Server/_WG/Shuttles/MoverController.TurnLimit.cs`](MoverController.TurnLimit.cs)
- [`Content.Server/_WG/Shuttles/NavMapSystem.Wolfgate.cs`](NavMapSystem.Wolfgate.cs)
- [`Content.Server/_WG/Shuttles/RadioSystem.ShipName.cs`](RadioSystem.ShipName.cs)
- [`Content.Server/_WG/Shuttles/ShipSteeringSystem.HullCentre.cs`](ShipSteeringSystem.HullCentre.cs)
- [`Content.Server/_WG/Shuttles/ShipSteeringSystem.NoPath.cs`](ShipSteeringSystem.NoPath.cs)
- [`Content.Server/_WG/Shuttles/ShipSteeringSystem.Standoff.cs`](ShipSteeringSystem.Standoff.cs)
- [`Content.Server/_WG/Shuttles/ShuttleConsoleAutopilotSystem.NoPath.cs`](ShuttleConsoleAutopilotSystem.NoPath.cs)
- [`Content.Server/_WG/Shuttles/ShuttleConsoleSystem.FtlDrive.cs`](ShuttleConsoleSystem.FtlDrive.cs)
- [`Content.Server/_WG/Shuttles/ShuttleConsoleSystem.FtlParked.cs`](ShuttleConsoleSystem.FtlParked.cs)
- [`Content.Server/_WG/Shuttles/ShuttleSystem.FtlMass.cs`](ShuttleSystem.FtlMass.cs)
- [`Content.Server/_WG/Shuttles/Systems/CollisionWarningSystem.cs`](Systems/CollisionWarningSystem.cs)
- [`Content.Server/_WG/Shuttles/Systems/ShipStatusSystem.cs`](Systems/ShipStatusSystem.cs)
- [`Content.Server/_WG/Shuttles/Systems/ShipStatusSystem.Fuel.cs`](Systems/ShipStatusSystem.Fuel.cs)
- [`Content.Server/_WG/Shuttles/Systems/ShipStatusSystem.Hull.cs`](Systems/ShipStatusSystem.Hull.cs)
- [`Content.Server/_WG/Shuttles/Systems/ShipStatusSystem.Parts.cs`](Systems/ShipStatusSystem.Parts.cs)
- [`Content.Server/_WG/Shuttles/Systems/ShuttleCameraSystem.cs`](Systems/ShuttleCameraSystem.cs)
- [`Content.Server/_WG/Shuttles/Systems/ShuttleNavMapSystem.cs`](Systems/ShuttleNavMapSystem.cs)
- [`Content.Server/_WG/Shuttles/Systems/WGCargoDockSystem.cs`](Systems/WGCargoDockSystem.cs)
- [`Content.Server/_WG/Shuttles/Systems/WGDockDeletionSystem.cs`](Systems/WGDockDeletionSystem.cs)
- [`Content.Server/_WG/Shuttles/Systems/WGHeldInputReleaseSystem.cs`](Systems/WGHeldInputReleaseSystem.cs)
- [`Content.Server/_WG/Shuttles/Systems/WGTurnLimitSystem.cs`](Systems/WGTurnLimitSystem.cs)

### Shared

- [`Content.Shared/_WG/Shuttles/CollisionWarningComponent.cs`](../../../Content.Shared/_WG/Shuttles/CollisionWarningComponent.cs)
- [`Content.Shared/_WG/Shuttles/CollisionWarningDisabledComponent.cs`](../../../Content.Shared/_WG/Shuttles/CollisionWarningDisabledComponent.cs)
- [`Content.Shared/_WG/Shuttles/RCDSystem.Hull.cs`](../../../Content.Shared/_WG/Shuttles/RCDSystem.Hull.cs)
- [`Content.Shared/_WG/Shuttles/SharedShuttleSystem.FtlDrive.cs`](../../../Content.Shared/_WG/Shuttles/SharedShuttleSystem.FtlDrive.cs)
- [`Content.Shared/_WG/Shuttles/ShipFuelSummary.cs`](../../../Content.Shared/_WG/Shuttles/ShipFuelSummary.cs)
- [`Content.Shared/_WG/Shuttles/ShipStatus.cs`](../../../Content.Shared/_WG/Shuttles/ShipStatus.cs)
- [`Content.Shared/_WG/Shuttles/ShuttleCameraComponent.cs`](../../../Content.Shared/_WG/Shuttles/ShuttleCameraComponent.cs)
- [`Content.Shared/_WG/Shuttles/TileSystem.Hull.cs`](../../../Content.Shared/_WG/Shuttles/TileSystem.Hull.cs)
- [`Content.Shared/_WG/Shuttles/WGFtlDriveStatus.cs`](../../../Content.Shared/_WG/Shuttles/WGFtlDriveStatus.cs)
- [`Content.Shared/_WG/Shuttles/WGHullDeconstructedEvent.cs`](../../../Content.Shared/_WG/Shuttles/WGHullDeconstructedEvent.cs)
- [`Content.Shared/_WG/Shuttles/WGHullTileDeconstructedEvent.cs`](../../../Content.Shared/_WG/Shuttles/WGHullTileDeconstructedEvent.cs)
- [`Content.Shared/_WG/Shuttles/WGTurnLimitComponent.cs`](../../../Content.Shared/_WG/Shuttles/WGTurnLimitComponent.cs)

### Client

- [`Content.Client/_WG/Shuttles/BUI/ShuttleConsoleBoundUserInterface.Wolfgate.cs`](../../../Content.Client/_WG/Shuttles/BUI/ShuttleConsoleBoundUserInterface.Wolfgate.cs)
- [`Content.Client/_WG/Shuttles/ScalingViewport.ShuttleCamera.cs`](../../../Content.Client/_WG/Shuttles/ScalingViewport.ShuttleCamera.cs)
- [`Content.Client/_WG/Shuttles/Systems/ShuttleCameraListenerSystem.cs`](../../../Content.Client/_WG/Shuttles/Systems/ShuttleCameraListenerSystem.cs)
- [`Content.Client/_WG/Shuttles/Systems/ShuttleCameraSystem.cs`](../../../Content.Client/_WG/Shuttles/Systems/ShuttleCameraSystem.cs)
- [`Content.Client/_WG/Shuttles/Systems/ShuttleCameraZoomPredictionSystem.cs`](../../../Content.Client/_WG/Shuttles/Systems/ShuttleCameraZoomPredictionSystem.cs)
- [`Content.Client/_WG/Shuttles/Systems/ShuttleExternalCameraSystem.cs`](../../../Content.Client/_WG/Shuttles/Systems/ShuttleExternalCameraSystem.cs)
- [`Content.Client/_WG/Shuttles/Systems/ShuttleExternalCameraSystem.Hidden.cs`](../../../Content.Client/_WG/Shuttles/Systems/ShuttleExternalCameraSystem.Hidden.cs)
- [`Content.Client/_WG/Shuttles/UI/CollisionWarningBanner.xaml`](../../../Content.Client/_WG/Shuttles/UI/CollisionWarningBanner.xaml)
- [`Content.Client/_WG/Shuttles/UI/CollisionWarningBanner.xaml.cs`](../../../Content.Client/_WG/Shuttles/UI/CollisionWarningBanner.xaml.cs)
- [`Content.Client/_WG/Shuttles/UI/MapScreen.DestinationSearch.cs`](../../../Content.Client/_WG/Shuttles/UI/MapScreen.DestinationSearch.cs)
- [`Content.Client/_WG/Shuttles/UI/MapScreen.FtlDrive.cs`](../../../Content.Client/_WG/Shuttles/UI/MapScreen.FtlDrive.cs)
- [`Content.Client/_WG/Shuttles/UI/NavScreen.TurnLimit.cs`](../../../Content.Client/_WG/Shuttles/UI/NavScreen.TurnLimit.cs)
- [`Content.Client/_WG/Shuttles/UI/ShipScreen.xaml`](../../../Content.Client/_WG/Shuttles/UI/ShipScreen.xaml)
- [`Content.Client/_WG/Shuttles/UI/ShipScreen.xaml.cs`](../../../Content.Client/_WG/Shuttles/UI/ShipScreen.xaml.cs)
- [`Content.Client/_WG/Shuttles/UI/ShipViewControl.cs`](../../../Content.Client/_WG/Shuttles/UI/ShipViewControl.cs)
- [`Content.Client/_WG/Shuttles/UI/ShuttleCameraBar.xaml`](../../../Content.Client/_WG/Shuttles/UI/ShuttleCameraBar.xaml)
- [`Content.Client/_WG/Shuttles/UI/ShuttleCameraBar.xaml.cs`](../../../Content.Client/_WG/Shuttles/UI/ShuttleCameraBar.xaml.cs)
- [`Content.Client/_WG/Shuttles/UI/ShuttleConsoleWindow.Wolfgate.cs`](../../../Content.Client/_WG/Shuttles/UI/ShuttleConsoleWindow.Wolfgate.cs)
- [`Content.Client/_WG/Shuttles/UI/ShuttleFlightHudOverlay.cs`](../../../Content.Client/_WG/Shuttles/UI/ShuttleFlightHudOverlay.cs)
- [`Content.Client/_WG/Shuttles/UI/ShuttleHullRoofOverlay.cs`](../../../Content.Client/_WG/Shuttles/UI/ShuttleHullRoofOverlay.cs)
- [`Content.Client/_WG/Shuttles/UI/ShuttleLowLightOverlay.cs`](../../../Content.Client/_WG/Shuttles/UI/ShuttleLowLightOverlay.cs)
- [`Content.Client/_WG/Shuttles/UI/ShuttleNavControl.Docks.cs`](../../../Content.Client/_WG/Shuttles/UI/ShuttleNavControl.Docks.cs)
- [`Content.Client/_WG/Shuttles/UI/ShuttleNavControl.Settings.cs`](../../../Content.Client/_WG/Shuttles/UI/ShuttleNavControl.Settings.cs)
- [`Content.Client/_WG/Shuttles/UI/ShuttleNavControl.ZoomToMouse.cs`](../../../Content.Client/_WG/Shuttles/UI/ShuttleNavControl.ZoomToMouse.cs)
- [`Content.Client/_WG/Shuttles/UI/ShuttlePoiPointerOverlay.cs`](../../../Content.Client/_WG/Shuttles/UI/ShuttlePoiPointerOverlay.cs)
- [`Content.Client/_WG/Shuttles/UI/WGFtlDriveNotice.cs`](../../../Content.Client/_WG/Shuttles/UI/WGFtlDriveNotice.cs)
- [`Content.Client/_WG/Shuttles/UI/WGTurnLimitBox.cs`](../../../Content.Client/_WG/Shuttles/UI/WGTurnLimitBox.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Shuttles/AutopilotDoneFlagTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Shuttles/AutopilotDoneFlagTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Shuttles/AutopilotHullCentreTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Shuttles/AutopilotHullCentreTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Shuttles/AutopilotNoPathTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Shuttles/AutopilotNoPathTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Shuttles/AutopilotStandoffTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Shuttles/AutopilotStandoffTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Shuttles/CargoDockColorTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Shuttles/CargoDockColorTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Shuttles/CollisionWarningTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Shuttles/CollisionWarningTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Shuttles/DockedShipIffTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Shuttles/DockedShipIffTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Shuttles/DockRefusedPopupTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Shuttles/DockRefusedPopupTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Shuttles/FTLDockedGroupArrivalTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Shuttles/FTLDockedGroupArrivalTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Shuttles/FtlGroupMassTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Shuttles/FtlGroupMassTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Shuttles/FTLToDockTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Shuttles/FTLToDockTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Shuttles/PreventPilotHelmTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Shuttles/PreventPilotHelmTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Shuttles/RadarDisplaySettingsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Shuttles/RadarDisplaySettingsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Shuttles/ShipFuelTelemetryTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Shuttles/ShipFuelTelemetryTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Shuttles/ShipHullConstructionTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Shuttles/ShipHullConstructionTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Shuttles/ShipStatusSweepTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Shuttles/ShipStatusSweepTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Shuttles/ShipStatusTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Shuttles/ShipStatusTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Shuttles/ShuttleCameraTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Shuttles/ShuttleCameraTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Shuttles/ShuttleConsoleClearPilotsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Shuttles/ShuttleConsoleClearPilotsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Shuttles/ShuttleExternalCameraTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Shuttles/ShuttleExternalCameraTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Shuttles/ShuttleNavMapTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Shuttles/ShuttleNavMapTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Shuttles/ShuttleSoundPlacementTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Shuttles/ShuttleSoundPlacementTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Shuttles/TurnLimitTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Shuttles/TurnLimitTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Shuttles/WGDockDeletionTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Shuttles/WGDockDeletionTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Shuttles/WGFtlDriveTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Shuttles/WGFtlDriveTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Shuttles/WGFtlDriveWindowTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Shuttles/WGFtlDriveWindowTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Shuttles/WGFtlParkedShipTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Shuttles/WGFtlParkedShipTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Shuttles/WGHeldInputReleaseTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Shuttles/WGHeldInputReleaseTest.cs)

### Unit tests

- [`Content.Tests/_WG/Shuttles/ShuttleCameraListenerTest.cs`](../../../Content.Tests/_WG/Shuttles/ShuttleCameraListenerTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Shuttles/Entities/Markers/shuttle_camera.yml`](../../../Resources/Prototypes/_WG/Shuttles/Entities/Markers/shuttle_camera.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Shuttles/autopilot.ftl`](../../../Resources/Locale/en-US/_WG/Shuttles/autopilot.ftl)
- [`Resources/Locale/en-US/_WG/Shuttles/collision-warning.ftl`](../../../Resources/Locale/en-US/_WG/Shuttles/collision-warning.ftl)
- [`Resources/Locale/en-US/_WG/Shuttles/destination-search.ftl`](../../../Resources/Locale/en-US/_WG/Shuttles/destination-search.ftl)
- [`Resources/Locale/en-US/_WG/Shuttles/ftl-drive.ftl`](../../../Resources/Locale/en-US/_WG/Shuttles/ftl-drive.ftl)
- [`Resources/Locale/en-US/_WG/Shuttles/radar-zoom.ftl`](../../../Resources/Locale/en-US/_WG/Shuttles/radar-zoom.ftl)
- [`Resources/Locale/en-US/_WG/Shuttles/radio-ship-name.ftl`](../../../Resources/Locale/en-US/_WG/Shuttles/radio-ship-name.ftl)
- [`Resources/Locale/en-US/_WG/Shuttles/ship-view.ftl`](../../../Resources/Locale/en-US/_WG/Shuttles/ship-view.ftl)
- [`Resources/Locale/en-US/_WG/Shuttles/shuttle-camera.ftl`](../../../Resources/Locale/en-US/_WG/Shuttles/shuttle-camera.ftl)
- [`Resources/Locale/en-US/_WG/Shuttles/turn-limit.ftl`](../../../Resources/Locale/en-US/_WG/Shuttles/turn-limit.ftl)
- [`Resources/Locale/en-US/_WG/Shuttles/undocking.ftl`](../../../Resources/Locale/en-US/_WG/Shuttles/undocking.ftl)

### Audio

- [`Resources/Audio/_WG/Shuttles/Autopilot/attributions.yml`](../../../Resources/Audio/_WG/Shuttles/Autopilot/attributions.yml)
- [`Resources/Audio/_WG/Shuttles/Autopilot/autopilot_disengaged.ogg`](../../../Resources/Audio/_WG/Shuttles/Autopilot/autopilot_disengaged.ogg)
- [`Resources/Audio/_WG/Shuttles/Tcas/attributions.yml`](../../../Resources/Audio/_WG/Shuttles/Tcas/attributions.yml)
- [`Resources/Audio/_WG/Shuttles/Tcas/collision_alarm.ogg`](../../../Resources/Audio/_WG/Shuttles/Tcas/collision_alarm.ogg)
- [`Resources/Audio/_WG/Shuttles/Tcas/collision_warning.ogg`](../../../Resources/Audio/_WG/Shuttles/Tcas/collision_warning.ogg)
- [`Resources/Audio/_WG/Shuttles/Tcas/traffic.ogg`](../../../Resources/Audio/_WG/Shuttles/Tcas/traffic.ogg)
- [`Resources/Audio/_WG/Shuttles/Tcas/traffic_alarm.ogg`](../../../Resources/Audio/_WG/Shuttles/Tcas/traffic_alarm.ogg)

## Non-modular edits

- [`Content.Client/DoAfter/DoAfterOverlay.cs`](../../../Content.Client/DoAfter/DoAfterOverlay.cs): a progress bar would give away a mob the external pilot view hides
- [`Content.Client/Parallax/ParallaxOverlay.cs`](../../../Content.Client/Parallax/ParallaxOverlay.cs): the external view pans away from where its eye sits
- [`Content.Client/Shuttles/BUI/ShuttleConsoleBoundUserInterface.cs`](../../../Content.Client/Shuttles/BUI/ShuttleConsoleBoundUserInterface.cs)
- [`Content.Client/Shuttles/UI/MapScreen.xaml`](../../../Content.Client/Shuttles/UI/MapScreen.xaml)
  - destination search; the list scrolls instead of stretching the window
  - closes the search column
- [`Content.Client/Shuttles/UI/MapScreen.xaml.cs`](../../../Content.Client/Shuttles/UI/MapScreen.xaml.cs)
  - search box for the destination register
  - the drive status decides whether the FTL button can be used
  - without a powered drive the FTL button stays off and its preview is released
  - reapply the destination search to the new list
  - long names clip instead of running out of the register
- [`Content.Client/Shuttles/UI/RadarConsoleWindow.xaml.cs`](../../../Content.Client/Shuttles/UI/RadarConsoleWindow.xaml.cs): the toggles show the player's saved radar display choices.
- [`Content.Client/Shuttles/UI/ShuttleConsoleWindow.xaml`](../../../Content.Client/Shuttles/UI/ShuttleConsoleWindow.xaml)
  - xmlns:wg for _WG shuttle controls
  - collision warning, across every mode
  - ship mode button
  - hull camera views
- [`Content.Client/Shuttles/UI/ShuttleConsoleWindow.xaml.cs`](../../../Content.Client/Shuttles/UI/ShuttleConsoleWindow.xaml.cs)
  - ship mode
  - ship screen and collision state
- [`Content.Client/Shuttles/UI/ShuttleNavControl.xaml.cs`](../../../Content.Client/Shuttles/UI/ShuttleNavControl.xaml.cs)
  - start with the player's saved radar display choices.
  - zoom toward the cursor toggle.
  - keep a changed radar display choice for the next radar.
  - a dock marker keeps a small minimum size on screen, and hides when zoomed far out
  - dock names only up close, so they don't crowd the contacts
- [`Content.Server/_Mono/Detection/ApplyIFFFlagsToDockedShipsSystem.cs`](../../_Mono/Detection/ApplyIFFFlagsToDockedShipsSystem.cs)
  - the host can be grid B, since docking orders the pair by entity id.
  - the host can be grid B, since grid A is the side that undocked, usually the ship.
  - a ship loses only flags hosts added, once no host it is still docked to provides them.
- [`Content.Server/_Mono/NPC/HTN/Operators/ShipMoveToOperator.cs`](../../_Mono/NPC/HTN/Operators/ShipMoveToOperator.cs)
  - per-ship done flag on the blackboard
  - the done flag is per ship, not on the shared operator
  - every ship shares this operator, so its flag let one ship's stop silence another's arrival
- [`Content.Server/_Mono/NPC/HTN/ShipSteeringSystem.cs`](../../_Mono/NPC/HTN/ShipSteeringSystem.cs)
  - a ship nobody may pilot takes no steering, whoever set it
  - a helm sent to a point on another ship stops beside it instead of ramming it
  - keep off the hull aimed at
  - a helm's autopilot that can't get past what's in its way brakes and switches off; NPC pilots fly on
  - a helm's autopilot doesn't dodge what is docked to its own ship
  - the circle sits on the middle of the hull, not on a grid origin that can lie well off it
- [`Content.Server/_Mono/Shuttles/Systems/ShuttleConsoleSystem.Autopilot.cs`](../../_Mono/Shuttles/Systems/ShuttleConsoleSystem.Autopilot.cs): a ship nobody may pilot, such as the bus, takes no autopilot either
- [`Content.Server/Physics/Controllers/MoverController.cs`](../../Physics/Controllers/MoverController.cs): the helm's turn rate limit holds for every pilot and the autopilot
- [`Content.Server/Radio/EntitySystems/RadioSystem.cs`](../../Radio/EntitySystems/RadioSystem.cs): shortband calls from a player ship carry its name
- [`Content.Server/Shuttles/Components/ShuttleConsoleComponent.cs`](../../Shuttles/Components/ShuttleConsoleComponent.cs): use the supplied quiet autopilot disengagement cue.
- [`Content.Server/Shuttles/Systems/DockingSystem.cs`](../../Shuttles/Systems/DockingSystem.cs)
  - a ship nobody may pilot won't undock from its own helm, and says why
  - shown to whoever pressed Dock
  - a port was refused because nobody may pilot this ship
  - a ship nobody may pilot won't undock from its own helm
  - say once why ports stayed docked
- [`Content.Server/Shuttles/Systems/FTLAntiCollisionSystem.cs`](../../Shuttles/Systems/FTLAntiCollisionSystem.cs)
  - the docked grids arrive too, so check their hulls as well as the pilot's
  - a docked grid may reach another hull
  - clear room for the whole docked group
  - the docked grids move with it
- [`Content.Server/Shuttles/Systems/ShuttleConsoleSystem.cs`](../../Shuttles/Systems/ShuttleConsoleSystem.cs)
  - a console off any grid has no drive
  - keep the FTL page current when a drive is built, removed or loses power
  - capture hull condition before piloting can damage it.
  - restore the console's camera view
  - report the drive so the FTL page can warn
- [`Content.Server/Shuttles/Systems/ShuttleConsoleSystem.FTL.cs`](../../Shuttles/Systems/ShuttleConsoleSystem.FTL.cs)
  - the no-drive refusal goes only to the sender
  - a jump needs a powered drive; this is the test the helm's FTL page reports
  - from the jumping ship; it was from the other ship to its own helm, so small ships blocked at full range
  - a ship docked at a station isn't in the fight the check is there for
  - docked grids that jump along count toward the mass
  - takes the jumping group's mass
- [`Content.Server/Shuttles/Systems/ShuttleSystem.FasterThanLight.cs`](../../Shuttles/Systems/ShuttleSystem.FasterThanLight.cs)
  - takes the jumping group's mass
  - docked grids that jumped along count toward the mass
- [`Content.Shared/_Crescent/Hardpoints/SharedHardpointSystem.cs`](../../../Content.Shared/_Crescent/Hardpoints/SharedHardpointSystem.cs): a gun destroyed in the same impact is already gone; unanchoring it threw mid-crash
- [`Content.Shared/Maps/TileSystem.cs`](../../../Content.Shared/Maps/TileSystem.cs): cutting the last lattice leaves the hull survey before any split copies it.
- [`Content.Shared/RCD/Systems/RCDSystem.cs`](../../../Content.Shared/RCD/Systems/RCDSystem.cs)
  - removing the last lattice leaves the hull survey before any split copies it.
  - Successful RCD removal updates the hull design without erasing combat losses.
- [`Content.Shared/Shuttles/BUIStates/ShuttleMapInterfaceState.cs`](../../../Content.Shared/Shuttles/BUIStates/ShuttleMapInterfaceState.cs)
  - the FTL page warns before a jump is tried
  - the drive status is a required argument

<!-- WOLFGATE-GENERATED END -->
