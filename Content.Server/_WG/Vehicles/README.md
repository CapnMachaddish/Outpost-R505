# Vehicles

Driveable ground vehicles: RMC-14's vehicle framework with its vans, humvees, APCs and tanks, and Colonial Marines
Universe's vehicles (the PMC and TWE tanks, the AEV, the PMC APC, 17 civilian vehicles and the Bison remote cargo
carrier). A vehicle is a grid-locked body that a driver steers from a walkable interior on a private map; hardpoints
(wheels, treads, armour, turrets and guns) are fitted to it and take the damage. Vehicles are admin-spawned; there is no
supply console, lift or vendor.

To drive between a planet and its caverns, stop in line with the stairs at the lip or foot, leave the engine
running and the brake off, and use **Drive on cavern stairs**. SharedVehicleFallSystem checks the whole landing
for floor, obstacles and occupants. A successful crossing keeps the heading and starts a five-second delay on
the chassis. Driving off a ledge still uses normal fall damage.

Melee NPCs approach the closest face of an occupied vehicle with `MoveToOperator.WgMeleeDestination`.
The attack still checks weapon reach and line of sight. `WGChassisStrikeSystem` lets particular creatures
damage a frame, its wheels or a mech on top of the ordinary hit. Reinforced tank treads halve corrosion wear.

Wolfgate's own ride-on vehicles (`Content.Shared/Vehicle`: hoverbikes, janicarts, wheelchairs) are untouched; RMC's
base layer is renamed `RMCVehicle*` so the two cannot clash.

Players walk up to a vehicle's doorway and use it to go in, sit in a seat to drive or man a gun, steer with the move keys,
and use the horn, spotlight and overcharge button while driving. The driver turns the view outside with the camera keys
(the four-way drive follows the turned view), coming inside turns the view to the interior's north, and the driver's seat
carries the vehicle's mass scanner (`WGVehicleScannerSystem`): a HUD switch opens a radar that looks out from the
vehicle, with its position and the world's map (`PlanetMap`: ground, water, roads and sites). A vehicle with someone alive inside takes their NPC
factions and counts as a live target (`VehicleOccupantFactionSystem`, hooked into NPC target scoring and melee reach), so
mobs hostile to the crew attack it, and an NPC's grudge against someone inside carries to the vehicle; empty, it
belongs to nobody. NPCs with `WGVehicleBoarder` (wreck zombies, strangers) walk to the nearest doorway of an unlocked
vehicle and climb in after the crew (`WGNpcBoardingSystem`), fight in the cabin and climb out again a few seconds after
nobody they'd fight is left inside (a squatter, `leaves: false`, stays put); a locked one they attack from outside. A
player or an NPC in a cabin counts for the NPC pause check as standing where the vehicle is, so a player inside wakes
NPCs round the vehicle and an NPC who climbs in stays awake. Leaving puts you on free floor you can walk to from the
hull, never behind a wall, a closed door or a deck edge; a vehicle walled in on every side keeps you inside. A prying tool
on the vehicle opens the hardpoint window to fit or remove parts; a welder repairs them. A gunner picks a hardpoint in the
seat's integrated weapon selector and aims with the cursor, and the turret turns to follow; rounds aimed at a point stop at
the first wall they meet, and the guns are fed from the interior's ammo loader, which loads boxes of rounds into a gun's
reserve. A vehicle smashes tables, lockers, fences, windows, unpowered doors and the like in its way (a heavier one goes
through more; a ship's reinforced windows and external airlocks only a tank breaks) and runs over people at speed
(`Docs/_WG/Vehicles/crushing.md`).
Driving off the edge of a deck where a z-level lies below drops the vehicle one level, hurting the frame, the wheels
and everyone inside; with nothing below, it stops at the edge (`Docs/_WG/Vehicles/falling.md`).

A chimera (the `Chimera` tag) is refused every driver, weapons and port gun seat with a message, and can still ride as a
passenger (`WGChimeraSeatSystem`). Set `wg.vehicle_refuse_chimeras`, true by default, to false to let chimeras take them.

Admins spawn a vehicle by its prototype id. The roster is 50 vehicles (21 from RMC, 17 CMU civilian, 4 CMU military and 8
armed variants) and the Bison:

- RMC: the vans (`VehicleVan`, `VehicleBoxVan`, `VehiclePizzaVan`, `VehicleCLFVan`, the `VehicleSPPVan*` set), the humvees
  (`VehicleHumvee`, `VehicleHumveeMedical`, `VehicleHumveeTransport`, `VehicleHumveeARC`), the APCs (`VehicleAPC`,
  `VehicleAPCTracked`, `VehicleAPCMed`, `VehicleAPCCommand`, `VehicleSPPAPC`) and the tanks (`VehicleTank`, `VehicleSPPTank`,
  `VehicleSPPTankCommand`). The turrets of the tank and the APC start without guns; the `WGVehicle*Armed` twins
  (`WGVehicleTankArmed`, `WGVehicleAPCArmed`, `WGVehicleHumveeARCArmed` and the rest, `Docs/_WG/Vehicles/armed.md`)
  come with their weapons fitted, and the guns and their `VehicleAmmoBox*` crates can be spawned on their own.
- CMU military: `VehicleTankPMC`, `VehicleTankTWE`, `VehicleAev` (unarmed), `VehicleAPCPMC`, and the armed
  `WGVehicleTankPMCArmed` and `WGVehicleTankTWEArmed` (`Docs/_WG/Vehicles/cmu-military.md`).
- CMU civilian: the sixteen `AU14VehicleCiv*` vehicles and `VehicleCMBPoliceVan` (`Docs/_WG/Vehicles/cmu-civilian.md`).
- The Bison: `CMUCargoCarrier` and its handheld `CMUCargoCarrierController` (`Docs/_WG/Vehicles/bison.md`).

The client has the `rmc_vehicle_debug`, `rmc_vehicle_collision`, `rmc_vehicle_movement`, `rmc_vehicle_hardpoint` and
`rmc_vehicle_entries` overlays (admin only). Not here: flamers, the humvee ARC's deployable turret, riding on a tank's
roof, IFF, CMU's gameplay systems (failures, cook-off, maintenance, plows, wall smashing), and any way to get a vehicle but
admin spawn.

What it contains: the operator layer (`RMCVehicleSystem`, who drives) and the grid mover (`GridVehicleMoverSystem`, with
client prediction), which works in its grid's frame so it drives on decks that are turned, drifting or jumping to another
map, refuses to leave the floor unless a handler of `VehicleOpenTileAttemptEvent` allows the tile, and reads what it may
smash through `TryGetSmashable`; crushing rules for Wolfgate's own tables, lockers and the like (`VehicleSmashRuleSystem`,
`VehicleCrushingSystem`); falling through z-levels (`SharedVehicleFallSystem`, `VehicleFallSystem`); hardpoints, wheels,
integrity and repair (`HardpointSystem`); interiors on private maps with doorways, exit markers, locks and keys, driver and
weapon seats and the outside view (`VehicleInteriorSystem`); the horn, spotlight, overcharge, demolition and crash effect; crash damage (`WGVehicleImpactDamageSystem`: a hit
at top speed costs a light vehicle's frame 18% of its integrity, scaled by speed and weight class, plus its wheels, and
the vehicle it hit too; a ship's hull impact deals a vehicle 3 times what it deals other things there;
`wg.vehicle_impact_frame_fraction`, `wg.vehicle_hull_impact_multiplier`);
turrets and weapon seats with their gun hooks (`VehicleTurretSystem`, `VehicleWeaponsSystem`); hardpoint ammo, bullet
boxes, the ammo loader and port guns (`VehicleHardpointAmmoSystem`, `VehicleAmmoLoaderSystem`, `VehiclePortGunSystem`);
the Bison's remote control, cargo bay and self-destruct (`CMUCargoVehicleSystem`); and `VehicleSafetySystem` (server),
which keeps interiors from cleanup and edits, moves occupants out when a vehicle or its hull is deleted, counts them in a
ship sale and returns strays to the entry point. The new `CollisionGroup.Vehicle` bit (`1 << 30`) is on vehicle fixtures and
on the blockers mappers use to fence areas.

Sound uses RCSM audio (`Resources/Audio/_WG/Vehicles/RCSM`, sound lists in `Vehicles/Audio/rcsm_sounds.yml`).
`WGVehicleAudioSystem` (client) plays each driven vehicle's engine from `WGVehicleEngineAudio`: start and stop, idle,
drive and high-rev loops crossfaded and pitched by revs, a gearbox for wheeled vehicles, pull-away revs, track or tyre
noise and turn-in-place squeals; and a turret's traverse from `WGTurretTraverseAudio`. `WGVehicleCombatAudioSystem`
(server) plays a gun's distant boom and loader cycle (`WGGunExtraSounds`), hull hits and ricochets (`WGVehicleHitSound`),
round ricochets off what they hit (`WGImpactRicochet`) and the blast, cook-off and fire of a destroyed vehicle
(`WGVehicleDestroyedSound`).
In the cabin, `WGVehicleCabinAudioSystem` (client) plays every sound within 24 m of the hull again, 9 dB quieter and dulled
(the `Underwater` reverb), louder the nearer it is; `WGVehicleCabinHearingSystem` (server) keeps the hull in the cabin's
view so those sounds reach the client. Anyone looking out through the hull hears the outside as it is.

`Docs/_WG/Vehicles/design.md` has the decisions behind it, one note per area sits beside it, and
`Docs/_WG/Vehicles/port-manifest.md` records where each file came from and under which licence. The import, namespace,
map conversion and YAML translation scripts are in `Tools/_WG/Vehicles`; namespaces follow the folders (`design.md`).

## Driving, fuel and electrical power

The crew dashboard is two low beveled wings either side of the hotbar (both above it on a narrow screen) in the
cockpit's retro/futurist skins. The left wing has the speed and RPM dials; the right has the fuel and battery bars and
round icon buttons (key, eject, parking brake, headlights, horn, the seat's vehicle actions with their own icons, and
tabs for the condition, weapons, ammunition and equipment panels, which open in a tray above it). Tooltips name each
button. No floating window.
Ignition ON sweeps all gauges to maximum, back to zero and into live readings; OFF parks the needles and hides
readout text while preserving the dial faces and tick marks. FUEL LOW is amber below 20%, red below 10%, and flashes red below 5%. RPM follows the same rev
model as the engine audio, including gear-change drops. Headlights project a forward cone from the front bumper.
Swept driving commits pushes at each clearance step; a vehicle already overlapping another can back out along
a separating path without moving deeper into it.

Ground vehicles start with a full tank and the engine off. A vehicle bought at a purchase terminal comes with its
key; otherwise use an unbound normal or blank vehicle key on an unlocked hull to pair it. The dashboard's key button
does the next step each press: it puts the matching key in from anywhere on the driver (hands, pockets, belt, bag)
and switches the accessories on, then starts the engine, then stops it and switches everything off. The eject button
appears once it is off. The same key locks and unlocks the doors; duplicated keys work for ignition too.
Use a container of welding fuel on the stopped vehicle to refill it. Idle engines consume fuel, with higher
consumption while driving. Fuel exhaustion stops propulsion while the chassis coasts down.

Releasing the throttle coasts; opposing throttle brakes before reversing. The HUD's parking brake applies
stronger braking. Tires lose lateral grip in sharp fast turns, and vehicle impacts transfer momentum and can
spin the struck chassis. Cleanable tread marks expire after three minutes, capped globally at 2,048 marks.
The gunner readout shows vehicle speed, fuel, the selected weapon and reserve ammunition alongside the existing
weapon-selection controls. Diesel tanks shift audibly; the PMC turbine retains continuous revs.

The driver's **Accessories** position powers the cabin, headlights, emergency lights, horn and turret without
starting the engine. **Ignition OFF** shuts down both the engine and its electrical bus. The internal battery
only recharges from the running engine's alternator; idle electronics, cabin power consumers and lights drain it.
Accessories disconnect at the starter reserve so a driver can still restart. A start consumes that reserve;
repeated starts without enough recharge can flatten it. Battery charge is shown on both seat displays.

Use an existing Wolfgate parachute pack on a vehicle to strap it on. It deploys on falling through a z-level,
limits descent speed and protects the hull during landing. The pack returns at touchdown, and the normal
vehicle falling rules resume. A packed chute can also be unstrapped using its existing removal verb.

Ignition OFF keeps dial faces and parked needles visible while hiding their readouts.

The seat HUD also hosts hull and component health, vehicle switches, weapon selection, stabilization and ammunition controls. Vehicle actions remain server-authorized but no longer populate the hotbar. Equipment windows used outside a vehicle remain available for maintenance.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Vehicles/Audio/WGVehicleCabinHearingSystem.cs`](Audio/WGVehicleCabinHearingSystem.cs)
- [`Content.Server/_WG/Vehicles/Audio/WGVehicleCombatAudioSystem.cs`](Audio/WGVehicleCombatAudioSystem.cs)
- [`Content.Server/_WG/Vehicles/Bison/CMUCargoVehicleSystem.Cargo.cs`](Bison/CMUCargoVehicleSystem.Cargo.cs)
- [`Content.Server/_WG/Vehicles/Bison/CMUCargoVehicleSystem.Control.cs`](Bison/CMUCargoVehicleSystem.Control.cs)
- [`Content.Server/_WG/Vehicles/Bison/CMUCargoVehicleSystem.cs`](Bison/CMUCargoVehicleSystem.cs)
- [`Content.Server/_WG/Vehicles/Bison/CMUCargoVehicleSystem.Destruct.cs`](Bison/CMUCargoVehicleSystem.Destruct.cs)
- [`Content.Server/_WG/Vehicles/Bison/CMUCargoVehicleSystem.Interior.cs`](Bison/CMUCargoVehicleSystem.Interior.cs)
- [`Content.Server/_WG/Vehicles/Core/RadioSystem.Vehicle.cs`](Core/RadioSystem.Vehicle.cs)
- [`Content.Server/_WG/Vehicles/Core/ShuttleSystem.VehicleImpact.cs`](Core/ShuttleSystem.VehicleImpact.cs)
- [`Content.Server/_WG/Vehicles/Core/VehicleChatRelaySystem.cs`](Core/VehicleChatRelaySystem.cs)
- [`Content.Server/_WG/Vehicles/Core/VehicleEntranceItemSystem.cs`](Core/VehicleEntranceItemSystem.cs)
- [`Content.Server/_WG/Vehicles/Core/VehicleRunoverScreamSystem.cs`](Core/VehicleRunoverScreamSystem.cs)
- [`Content.Server/_WG/Vehicles/Core/WGVehicleElectricalSystem.cs`](Core/WGVehicleElectricalSystem.cs)
- [`Content.Server/_WG/Vehicles/Core/WGVehicleEngineSystem.cs`](Core/WGVehicleEngineSystem.cs)
- [`Content.Server/_WG/Vehicles/Core/WGVehicleImpactDamageSystem.cs`](Core/WGVehicleImpactDamageSystem.cs)
- [`Content.Server/_WG/Vehicles/Core/WGVehicleTrackSystem.cs`](Core/WGVehicleTrackSystem.cs)
- [`Content.Server/_WG/Vehicles/Core/WGVehicleTreadsEvent.cs`](Core/WGVehicleTreadsEvent.cs)
- [`Content.Server/_WG/Vehicles/Crushing/VehicleCrushingSystem.cs`](Crushing/VehicleCrushingSystem.cs)
- [`Content.Server/_WG/Vehicles/Falling/VehicleFallSystem.cs`](Falling/VehicleFallSystem.cs)
- [`Content.Server/_WG/Vehicles/Hardpoint/VehicleHardpointVisualsSystem.cs`](Hardpoint/VehicleHardpointVisualsSystem.cs)
- [`Content.Server/_WG/Vehicles/Npc/MoveToOperator.Vehicles.cs`](Npc/MoveToOperator.Vehicles.cs)
- [`Content.Server/_WG/Vehicles/Npc/NPCCombatSystem.Vehicles.cs`](Npc/NPCCombatSystem.Vehicles.cs)
- [`Content.Server/_WG/Vehicles/Npc/NPCUtilitySystem.Vehicles.cs`](Npc/NPCUtilitySystem.Vehicles.cs)
- [`Content.Server/_WG/Vehicles/Npc/PathfindingSystem.Vehicles.cs`](Npc/PathfindingSystem.Vehicles.cs)
- [`Content.Server/_WG/Vehicles/Npc/VehicleOccupantFactionSystem.cs`](Npc/VehicleOccupantFactionSystem.cs)
- [`Content.Server/_WG/Vehicles/Npc/WGChassisStrikeSystem.cs`](Npc/WGChassisStrikeSystem.cs)
- [`Content.Server/_WG/Vehicles/Npc/WGNpcBoardingSystem.cs`](Npc/WGNpcBoardingSystem.cs)
- [`Content.Server/_WG/Vehicles/NPCSystem.Vehicles.cs`](NPCSystem.Vehicles.cs)
- [`Content.Server/_WG/Vehicles/Safety/ShipyardOrganicsSearchEvent.cs`](Safety/ShipyardOrganicsSearchEvent.cs)
- [`Content.Server/_WG/Vehicles/Safety/VehicleSafetySystem.cs`](Safety/VehicleSafetySystem.cs)
- [`Content.Server/_WG/Vehicles/Scanner/RadarConsoleSystem.Vehicles.cs`](Scanner/RadarConsoleSystem.Vehicles.cs)
- [`Content.Server/_WG/Vehicles/Viewport/VehicleViewportSystem.cs`](Viewport/VehicleViewportSystem.cs)
- [`Content.Server/_WG/Vehicles/Weapons/VehicleTriggerSystem.cs`](Weapons/VehicleTriggerSystem.cs)
- [`Content.Server/_WG/Vehicles/Weapons/WGTurretStabilizeSystem.cs`](Weapons/WGTurretStabilizeSystem.cs)

### Shared

- [`Content.Shared/_WG/Vehicles/Audio/WGGunExtraSoundsComponent.cs`](../../../Content.Shared/_WG/Vehicles/Audio/WGGunExtraSoundsComponent.cs)
- [`Content.Shared/_WG/Vehicles/Audio/WGTurretTraverseAudioComponent.cs`](../../../Content.Shared/_WG/Vehicles/Audio/WGTurretTraverseAudioComponent.cs)
- [`Content.Shared/_WG/Vehicles/Audio/WGVehicleEngineAudioComponent.cs`](../../../Content.Shared/_WG/Vehicles/Audio/WGVehicleEngineAudioComponent.cs)
- [`Content.Shared/_WG/Vehicles/Base/RMCVehicleComponent.cs`](../../../Content.Shared/_WG/Vehicles/Base/RMCVehicleComponent.cs)
- [`Content.Shared/_WG/Vehicles/Base/RMCVehicleOperatorComponent.cs`](../../../Content.Shared/_WG/Vehicles/Base/RMCVehicleOperatorComponent.cs)
- [`Content.Shared/_WG/Vehicles/Base/RMCVehicleSystem.cs`](../../../Content.Shared/_WG/Vehicles/Base/RMCVehicleSystem.cs)
- [`Content.Shared/_WG/Vehicles/Base/VehicleWatchingComponent.cs`](../../../Content.Shared/_WG/Vehicles/Base/VehicleWatchingComponent.cs)
- [`Content.Shared/_WG/Vehicles/Bison/CMUCargoOnBedComponent.cs`](../../../Content.Shared/_WG/Vehicles/Bison/CMUCargoOnBedComponent.cs)
- [`Content.Shared/_WG/Vehicles/Bison/CMUCargoVehicleComponents.cs`](../../../Content.Shared/_WG/Vehicles/Bison/CMUCargoVehicleComponents.cs)
- [`Content.Shared/_WG/Vehicles/Bison/CMUCargoVehicleEvents.cs`](../../../Content.Shared/_WG/Vehicles/Bison/CMUCargoVehicleEvents.cs)
- [`Content.Shared/_WG/Vehicles/Bison/SharedCMUCargoVehicleSystem.cs`](../../../Content.Shared/_WG/Vehicles/Bison/SharedCMUCargoVehicleSystem.cs)
- [`Content.Shared/_WG/Vehicles/Compat/InteractionTransparencyComponent.cs`](../../../Content.Shared/_WG/Vehicles/Compat/InteractionTransparencyComponent.cs)
- [`Content.Shared/_WG/Vehicles/Compat/IRefreshableBui.cs`](../../../Content.Shared/_WG/Vehicles/Compat/IRefreshableBui.cs)
- [`Content.Shared/_WG/Vehicles/Compat/VehicleHardCollision.cs`](../../../Content.Shared/_WG/Vehicles/Compat/VehicleHardCollision.cs)
- [`Content.Shared/_WG/Vehicles/Compat/VehiclePullingSystem.cs`](../../../Content.Shared/_WG/Vehicles/Compat/VehiclePullingSystem.cs)
- [`Content.Shared/_WG/Vehicles/Compat/VehicleUserInterfaceSystem.cs`](../../../Content.Shared/_WG/Vehicles/Compat/VehicleUserInterfaceSystem.cs)
- [`Content.Shared/_WG/Vehicles/Core/CMUEmergencyLightsComponent.cs`](../../../Content.Shared/_WG/Vehicles/Core/CMUEmergencyLightsComponent.cs)
- [`Content.Shared/_WG/Vehicles/Core/CMUEmergencyLightsSystem.cs`](../../../Content.Shared/_WG/Vehicles/Core/CMUEmergencyLightsSystem.cs)
- [`Content.Shared/_WG/Vehicles/Core/VehicleDemolitionChargeComponent.cs`](../../../Content.Shared/_WG/Vehicles/Core/VehicleDemolitionChargeComponent.cs)
- [`Content.Shared/_WG/Vehicles/Core/VehicleDemolitionComponent.cs`](../../../Content.Shared/_WG/Vehicles/Core/VehicleDemolitionComponent.cs)
- [`Content.Shared/_WG/Vehicles/Core/VehicleEnterComponent.cs`](../../../Content.Shared/_WG/Vehicles/Core/VehicleEnterComponent.cs)
- [`Content.Shared/_WG/Vehicles/Core/VehicleExitSpotSystem.cs`](../../../Content.Shared/_WG/Vehicles/Core/VehicleExitSpotSystem.cs)
- [`Content.Shared/_WG/Vehicles/Core/VehicleFrameDamageVisuals.cs`](../../../Content.Shared/_WG/Vehicles/Core/VehicleFrameDamageVisuals.cs)
- [`Content.Shared/_WG/Vehicles/Core/VehicleHornSystem.cs`](../../../Content.Shared/_WG/Vehicles/Core/VehicleHornSystem.cs)
- [`Content.Shared/_WG/Vehicles/Core/VehicleImpactCVars.cs`](../../../Content.Shared/_WG/Vehicles/Core/VehicleImpactCVars.cs)
- [`Content.Shared/_WG/Vehicles/Core/VehicleInteriorComponents.cs`](../../../Content.Shared/_WG/Vehicles/Core/VehicleInteriorComponents.cs)
- [`Content.Shared/_WG/Vehicles/Core/VehicleInteriorEvents.cs`](../../../Content.Shared/_WG/Vehicles/Core/VehicleInteriorEvents.cs)
- [`Content.Shared/_WG/Vehicles/Core/VehicleInteriorRoofComponent.cs`](../../../Content.Shared/_WG/Vehicles/Core/VehicleInteriorRoofComponent.cs)
- [`Content.Shared/_WG/Vehicles/Core/VehicleInteriorSystem.Crash.cs`](../../../Content.Shared/_WG/Vehicles/Core/VehicleInteriorSystem.Crash.cs)
- [`Content.Shared/_WG/Vehicles/Core/VehicleInteriorSystem.cs`](../../../Content.Shared/_WG/Vehicles/Core/VehicleInteriorSystem.cs)
- [`Content.Shared/_WG/Vehicles/Core/VehicleInteriorSystem.Demolition.cs`](../../../Content.Shared/_WG/Vehicles/Core/VehicleInteriorSystem.Demolition.cs)
- [`Content.Shared/_WG/Vehicles/Core/VehicleInteriorSystem.Eject.cs`](../../../Content.Shared/_WG/Vehicles/Core/VehicleInteriorSystem.Eject.cs)
- [`Content.Shared/_WG/Vehicles/Core/VehicleInteriorSystem.Npc.cs`](../../../Content.Shared/_WG/Vehicles/Core/VehicleInteriorSystem.Npc.cs)
- [`Content.Shared/_WG/Vehicles/Core/VehicleLockComponents.cs`](../../../Content.Shared/_WG/Vehicles/Core/VehicleLockComponents.cs)
- [`Content.Shared/_WG/Vehicles/Core/VehicleLockSystem.cs`](../../../Content.Shared/_WG/Vehicles/Core/VehicleLockSystem.cs)
- [`Content.Shared/_WG/Vehicles/Core/VehicleOverchargeComponent.cs`](../../../Content.Shared/_WG/Vehicles/Core/VehicleOverchargeComponent.cs)
- [`Content.Shared/_WG/Vehicles/Core/VehicleOverchargeSystem.cs`](../../../Content.Shared/_WG/Vehicles/Core/VehicleOverchargeSystem.cs)
- [`Content.Shared/_WG/Vehicles/Core/VehiclePlowComponents.cs`](../../../Content.Shared/_WG/Vehicles/Core/VehiclePlowComponents.cs)
- [`Content.Shared/_WG/Vehicles/Core/VehicleRunoverComponent.cs`](../../../Content.Shared/_WG/Vehicles/Core/VehicleRunoverComponent.cs)
- [`Content.Shared/_WG/Vehicles/Core/VehicleRunoverSystem.cs`](../../../Content.Shared/_WG/Vehicles/Core/VehicleRunoverSystem.cs)
- [`Content.Shared/_WG/Vehicles/Core/VehicleSmashableComponent.cs`](../../../Content.Shared/_WG/Vehicles/Core/VehicleSmashableComponent.cs)
- [`Content.Shared/_WG/Vehicles/Core/VehicleSoundComponent.cs`](../../../Content.Shared/_WG/Vehicles/Core/VehicleSoundComponent.cs)
- [`Content.Shared/_WG/Vehicles/Core/VehicleSpotlightComponent.cs`](../../../Content.Shared/_WG/Vehicles/Core/VehicleSpotlightComponent.cs)
- [`Content.Shared/_WG/Vehicles/Core/VehicleSpotlightModifierComponent.cs`](../../../Content.Shared/_WG/Vehicles/Core/VehicleSpotlightModifierComponent.cs)
- [`Content.Shared/_WG/Vehicles/Core/VehicleSpotlightSystem.cs`](../../../Content.Shared/_WG/Vehicles/Core/VehicleSpotlightSystem.cs)
- [`Content.Shared/_WG/Vehicles/Core/VehicleTopologySystem.cs`](../../../Content.Shared/_WG/Vehicles/Core/VehicleTopologySystem.cs)
- [`Content.Shared/_WG/Vehicles/Core/VehicleViewToggleComponents.cs`](../../../Content.Shared/_WG/Vehicles/Core/VehicleViewToggleComponents.cs)
- [`Content.Shared/_WG/Vehicles/Core/VehicleViewToggleSystem.cs`](../../../Content.Shared/_WG/Vehicles/Core/VehicleViewToggleSystem.cs)
- [`Content.Shared/_WG/Vehicles/Core/VehicleWheelSlotsComponent.cs`](../../../Content.Shared/_WG/Vehicles/Core/VehicleWheelSlotsComponent.cs)
- [`Content.Shared/_WG/Vehicles/Core/VehicleWheelSystem.cs`](../../../Content.Shared/_WG/Vehicles/Core/VehicleWheelSystem.cs)
- [`Content.Shared/_WG/Vehicles/Core/WGChimeraSeatSystem.cs`](../../../Content.Shared/_WG/Vehicles/Core/WGChimeraSeatSystem.cs)
- [`Content.Shared/_WG/Vehicles/Core/WGVehicleEngineComponent.cs`](../../../Content.Shared/_WG/Vehicles/Core/WGVehicleEngineComponent.cs)
- [`Content.Shared/_WG/Vehicles/Core/WGVehicleSeatCVars.cs`](../../../Content.Shared/_WG/Vehicles/Core/WGVehicleSeatCVars.cs)
- [`Content.Shared/_WG/Vehicles/Crushing/VehicleCrushingEvents.cs`](../../../Content.Shared/_WG/Vehicles/Crushing/VehicleCrushingEvents.cs)
- [`Content.Shared/_WG/Vehicles/Crushing/VehicleSmashRulePrototype.cs`](../../../Content.Shared/_WG/Vehicles/Crushing/VehicleSmashRulePrototype.cs)
- [`Content.Shared/_WG/Vehicles/Crushing/VehicleSmashRuleSystem.cs`](../../../Content.Shared/_WG/Vehicles/Crushing/VehicleSmashRuleSystem.cs)
- [`Content.Shared/_WG/Vehicles/Falling/SharedVehicleFallSystem.cs`](../../../Content.Shared/_WG/Vehicles/Falling/SharedVehicleFallSystem.cs)
- [`Content.Shared/_WG/Vehicles/Falling/SharedVehicleFallSystem.Landing.cs`](../../../Content.Shared/_WG/Vehicles/Falling/SharedVehicleFallSystem.Landing.cs)
- [`Content.Shared/_WG/Vehicles/Falling/SharedVehicleFallSystem.Stairs.cs`](../../../Content.Shared/_WG/Vehicles/Falling/SharedVehicleFallSystem.Stairs.cs)
- [`Content.Shared/_WG/Vehicles/Falling/VehicleFallComponent.cs`](../../../Content.Shared/_WG/Vehicles/Falling/VehicleFallComponent.cs)
- [`Content.Shared/_WG/Vehicles/Falling/VehicleFellEvent.cs`](../../../Content.Shared/_WG/Vehicles/Falling/VehicleFellEvent.cs)
- [`Content.Shared/_WG/Vehicles/Falling/WGVehicleParachuteSystem.cs`](../../../Content.Shared/_WG/Vehicles/Falling/WGVehicleParachuteSystem.cs)
- [`Content.Shared/_WG/Vehicles/Grid/Components/GridVehicleMoverComponent.cs`](../../../Content.Shared/_WG/Vehicles/Grid/Components/GridVehicleMoverComponent.cs)
- [`Content.Shared/_WG/Vehicles/Grid/Components/GridVehicleOperatorComponent.cs`](../../../Content.Shared/_WG/Vehicles/Grid/Components/GridVehicleOperatorComponent.cs)
- [`Content.Shared/_WG/Vehicles/Grid/GridVehicleGeometry.cs`](../../../Content.Shared/_WG/Vehicles/Grid/GridVehicleGeometry.cs)
- [`Content.Shared/_WG/Vehicles/Grid/GridVehicleMotionSimulator.cs`](../../../Content.Shared/_WG/Vehicles/Grid/GridVehicleMotionSimulator.cs)
- [`Content.Shared/_WG/Vehicles/Grid/GridVehicleMoveSystem.Collision.cs`](../../../Content.Shared/_WG/Vehicles/Grid/GridVehicleMoveSystem.Collision.cs)
- [`Content.Shared/_WG/Vehicles/Grid/GridVehicleMoveSystem.cs`](../../../Content.Shared/_WG/Vehicles/Grid/GridVehicleMoveSystem.cs)
- [`Content.Shared/_WG/Vehicles/Grid/GridVehicleMoveSystem.Floor.cs`](../../../Content.Shared/_WG/Vehicles/Grid/GridVehicleMoveSystem.Floor.cs)
- [`Content.Shared/_WG/Vehicles/Grid/GridVehicleMoveSystem.Input.cs`](../../../Content.Shared/_WG/Vehicles/Grid/GridVehicleMoveSystem.Input.cs)
- [`Content.Shared/_WG/Vehicles/Grid/GridVehicleMoveSystem.Movement.cs`](../../../Content.Shared/_WG/Vehicles/Grid/GridVehicleMoveSystem.Movement.cs)
- [`Content.Shared/_WG/Vehicles/Grid/GridVehicleMoveSystem.Plow.cs`](../../../Content.Shared/_WG/Vehicles/Grid/GridVehicleMoveSystem.Plow.cs)
- [`Content.Shared/_WG/Vehicles/Grid/GridVehicleMoveSystem.SteeringMode.cs`](../../../Content.Shared/_WG/Vehicles/Grid/GridVehicleMoveSystem.SteeringMode.cs)
- [`Content.Shared/_WG/Vehicles/Grid/VehicleCollisionEvent.cs`](../../../Content.Shared/_WG/Vehicles/Grid/VehicleCollisionEvent.cs)
- [`Content.Shared/_WG/Vehicles/Grid/VehicleOpenTileAttemptEvent.cs`](../../../Content.Shared/_WG/Vehicles/Grid/VehicleOpenTileAttemptEvent.cs)
- [`Content.Shared/_WG/Vehicles/Grid/VehicleSmashSettings.cs`](../../../Content.Shared/_WG/Vehicles/Grid/VehicleSmashSettings.cs)
- [`Content.Shared/_WG/Vehicles/Hardpoint/HardpointCompatibilityPrototype.cs`](../../../Content.Shared/_WG/Vehicles/Hardpoint/HardpointCompatibilityPrototype.cs)
- [`Content.Shared/_WG/Vehicles/Hardpoint/HardpointComponents.cs`](../../../Content.Shared/_WG/Vehicles/Hardpoint/HardpointComponents.cs)
- [`Content.Shared/_WG/Vehicles/Hardpoint/HardpointSlotSystem.cs`](../../../Content.Shared/_WG/Vehicles/Hardpoint/HardpointSlotSystem.cs)
- [`Content.Shared/_WG/Vehicles/Hardpoint/HardpointSlotTypePrototype.cs`](../../../Content.Shared/_WG/Vehicles/Hardpoint/HardpointSlotTypePrototype.cs)
- [`Content.Shared/_WG/Vehicles/Hardpoint/HardpointSystem.cs`](../../../Content.Shared/_WG/Vehicles/Hardpoint/HardpointSystem.cs)
- [`Content.Shared/_WG/Vehicles/Hardpoint/HardpointSystem.Restore.cs`](../../../Content.Shared/_WG/Vehicles/Hardpoint/HardpointSystem.Restore.cs)
- [`Content.Shared/_WG/Vehicles/Hardpoint/HardpointSystem.Slots.cs`](../../../Content.Shared/_WG/Vehicles/Hardpoint/HardpointSystem.Slots.cs)
- [`Content.Shared/_WG/Vehicles/Hardpoint/HardpointTypePrototype.cs`](../../../Content.Shared/_WG/Vehicles/Hardpoint/HardpointTypePrototype.cs)
- [`Content.Shared/_WG/Vehicles/Hardpoint/HardpointUi.cs`](../../../Content.Shared/_WG/Vehicles/Hardpoint/HardpointUi.cs)
- [`Content.Shared/_WG/Vehicles/Hardpoint/HardpointVehicleFamilyPrototype.cs`](../../../Content.Shared/_WG/Vehicles/Hardpoint/HardpointVehicleFamilyPrototype.cs)
- [`Content.Shared/_WG/Vehicles/Hardpoint/HardpointVisualComponent.cs`](../../../Content.Shared/_WG/Vehicles/Hardpoint/HardpointVisualComponent.cs)
- [`Content.Shared/_WG/Vehicles/Hardpoint/VehicleArmorHardpointComponent.cs`](../../../Content.Shared/_WG/Vehicles/Hardpoint/VehicleArmorHardpointComponent.cs)
- [`Content.Shared/_WG/Vehicles/Hardpoint/VehicleDamageMultiplierComponent.cs`](../../../Content.Shared/_WG/Vehicles/Hardpoint/VehicleDamageMultiplierComponent.cs)
- [`Content.Shared/_WG/Vehicles/Hardpoint/VehicleGunnerViewSystem.cs`](../../../Content.Shared/_WG/Vehicles/Hardpoint/VehicleGunnerViewSystem.cs)
- [`Content.Shared/_WG/Vehicles/Hardpoint/VehicleHardpointAmmoComponent.cs`](../../../Content.Shared/_WG/Vehicles/Hardpoint/VehicleHardpointAmmoComponent.cs)
- [`Content.Shared/_WG/Vehicles/Hardpoint/VehicleHardpointAmmoSystem.cs`](../../../Content.Shared/_WG/Vehicles/Hardpoint/VehicleHardpointAmmoSystem.cs)
- [`Content.Shared/_WG/Vehicles/Hardpoint/VehicleHardpointVisualsComponent.cs`](../../../Content.Shared/_WG/Vehicles/Hardpoint/VehicleHardpointVisualsComponent.cs)
- [`Content.Shared/_WG/Vehicles/Hardpoint/VehicleSupportModifierComponents.cs`](../../../Content.Shared/_WG/Vehicles/Hardpoint/VehicleSupportModifierComponents.cs)
- [`Content.Shared/_WG/Vehicles/Hardpoint/VehicleTurretSlotIds.cs`](../../../Content.Shared/_WG/Vehicles/Hardpoint/VehicleTurretSlotIds.cs)
- [`Content.Shared/_WG/Vehicles/Hardpoint/VehicleWeaponSupportSystem.cs`](../../../Content.Shared/_WG/Vehicles/Hardpoint/VehicleWeaponSupportSystem.cs)
- [`Content.Shared/_WG/Vehicles/Scanner/WGVehicleScannerComponent.cs`](../../../Content.Shared/_WG/Vehicles/Scanner/WGVehicleScannerComponent.cs)
- [`Content.Shared/_WG/Vehicles/Scanner/WGVehicleScannerSystem.cs`](../../../Content.Shared/_WG/Vehicles/Scanner/WGVehicleScannerSystem.cs)
- [`Content.Shared/_WG/Vehicles/Turret/VehicleTurretAttachmentComponent.cs`](../../../Content.Shared/_WG/Vehicles/Turret/VehicleTurretAttachmentComponent.cs)
- [`Content.Shared/_WG/Vehicles/Turret/VehicleTurretComponent.cs`](../../../Content.Shared/_WG/Vehicles/Turret/VehicleTurretComponent.cs)
- [`Content.Shared/_WG/Vehicles/Turret/VehicleTurretDirectionHelpers.cs`](../../../Content.Shared/_WG/Vehicles/Turret/VehicleTurretDirectionHelpers.cs)
- [`Content.Shared/_WG/Vehicles/Turret/VehicleTurretMuzzleComponent.cs`](../../../Content.Shared/_WG/Vehicles/Turret/VehicleTurretMuzzleComponent.cs)
- [`Content.Shared/_WG/Vehicles/Turret/VehicleTurretMuzzleSystem.cs`](../../../Content.Shared/_WG/Vehicles/Turret/VehicleTurretMuzzleSystem.cs)
- [`Content.Shared/_WG/Vehicles/Turret/VehicleTurretSystem.cs`](../../../Content.Shared/_WG/Vehicles/Turret/VehicleTurretSystem.cs)
- [`Content.Shared/_WG/Vehicles/Turret/VehicleTurretVisualComponent.cs`](../../../Content.Shared/_WG/Vehicles/Turret/VehicleTurretVisualComponent.cs)
- [`Content.Shared/_WG/Vehicles/Viewport/VehicleViewportComponent.cs`](../../../Content.Shared/_WG/Vehicles/Viewport/VehicleViewportComponent.cs)
- [`Content.Shared/_WG/Vehicles/Weapons/BulletBox/BulletBoxComponent.cs`](../../../Content.Shared/_WG/Vehicles/Weapons/BulletBox/BulletBoxComponent.cs)
- [`Content.Shared/_WG/Vehicles/Weapons/BulletBox/BulletBoxSystem.cs`](../../../Content.Shared/_WG/Vehicles/Weapons/BulletBox/BulletBoxSystem.cs)
- [`Content.Shared/_WG/Vehicles/Weapons/BulletBox/BulletBoxTransferDoAfterEvent.cs`](../../../Content.Shared/_WG/Vehicles/Weapons/BulletBox/BulletBoxTransferDoAfterEvent.cs)
- [`Content.Shared/_WG/Vehicles/Weapons/BulletBox/BulletBoxVisuals.cs`](../../../Content.Shared/_WG/Vehicles/Weapons/BulletBox/BulletBoxVisuals.cs)
- [`Content.Shared/_WG/Vehicles/Weapons/BulletBox/RefillableByBulletBoxComponent.cs`](../../../Content.Shared/_WG/Vehicles/Weapons/BulletBox/RefillableByBulletBoxComponent.cs)
- [`Content.Shared/_WG/Vehicles/Weapons/GunAimGuardSystem.cs`](../../../Content.Shared/_WG/Vehicles/Weapons/GunAimGuardSystem.cs)
- [`Content.Shared/_WG/Vehicles/Weapons/GunFireArcComponent.cs`](../../../Content.Shared/_WG/Vehicles/Weapons/GunFireArcComponent.cs)
- [`Content.Shared/_WG/Vehicles/Weapons/GunFireArcSystem.cs`](../../../Content.Shared/_WG/Vehicles/Weapons/GunFireArcSystem.cs)
- [`Content.Shared/_WG/Vehicles/Weapons/GunIgnoreContainerOwnerCollisionComponent.cs`](../../../Content.Shared/_WG/Vehicles/Weapons/GunIgnoreContainerOwnerCollisionComponent.cs)
- [`Content.Shared/_WG/Vehicles/Weapons/GunIgnoreContainerOwnerCollisionSystem.cs`](../../../Content.Shared/_WG/Vehicles/Weapons/GunIgnoreContainerOwnerCollisionSystem.cs)
- [`Content.Shared/_WG/Vehicles/Weapons/GunMuzzleOffsetComponent.cs`](../../../Content.Shared/_WG/Vehicles/Weapons/GunMuzzleOffsetComponent.cs)
- [`Content.Shared/_WG/Vehicles/Weapons/GunMuzzleOffsetSystem.cs`](../../../Content.Shared/_WG/Vehicles/Weapons/GunMuzzleOffsetSystem.cs)
- [`Content.Shared/_WG/Vehicles/Weapons/GunSpinupComponent.cs`](../../../Content.Shared/_WG/Vehicles/Weapons/GunSpinupComponent.cs)
- [`Content.Shared/_WG/Vehicles/Weapons/GunSpinupSystem.cs`](../../../Content.Shared/_WG/Vehicles/Weapons/GunSpinupSystem.cs)
- [`Content.Shared/_WG/Vehicles/Weapons/GunUseGunOriginComponent.cs`](../../../Content.Shared/_WG/Vehicles/Weapons/GunUseGunOriginComponent.cs)
- [`Content.Shared/_WG/Vehicles/Weapons/ProjectileFixedDistanceComponent.cs`](../../../Content.Shared/_WG/Vehicles/Weapons/ProjectileFixedDistanceComponent.cs)
- [`Content.Shared/_WG/Vehicles/Weapons/ShootAtFixedPointComponent.cs`](../../../Content.Shared/_WG/Vehicles/Weapons/ShootAtFixedPointComponent.cs)
- [`Content.Shared/_WG/Vehicles/Weapons/ShootAtFixedPointSystem.cs`](../../../Content.Shared/_WG/Vehicles/Weapons/ShootAtFixedPointSystem.cs)
- [`Content.Shared/_WG/Vehicles/Weapons/ShootAtFixedPointSystem.Sweep.cs`](../../../Content.Shared/_WG/Vehicles/Weapons/ShootAtFixedPointSystem.Sweep.cs)
- [`Content.Shared/_WG/Vehicles/Weapons/VehicleAmmoLoaderComponent.cs`](../../../Content.Shared/_WG/Vehicles/Weapons/VehicleAmmoLoaderComponent.cs)
- [`Content.Shared/_WG/Vehicles/Weapons/VehicleAmmoLoaderSystem.cs`](../../../Content.Shared/_WG/Vehicles/Weapons/VehicleAmmoLoaderSystem.cs)
- [`Content.Shared/_WG/Vehicles/Weapons/VehicleAmmoLoaderUi.cs`](../../../Content.Shared/_WG/Vehicles/Weapons/VehicleAmmoLoaderUi.cs)
- [`Content.Shared/_WG/Vehicles/Weapons/VehiclePortGunComponents.cs`](../../../Content.Shared/_WG/Vehicles/Weapons/VehiclePortGunComponents.cs)
- [`Content.Shared/_WG/Vehicles/Weapons/VehiclePortGunSystem.cs`](../../../Content.Shared/_WG/Vehicles/Weapons/VehiclePortGunSystem.cs)
- [`Content.Shared/_WG/Vehicles/Weapons/VehicleTriggerComponents.cs`](../../../Content.Shared/_WG/Vehicles/Weapons/VehicleTriggerComponents.cs)
- [`Content.Shared/_WG/Vehicles/Weapons/VehicleWeaponsActions.cs`](../../../Content.Shared/_WG/Vehicles/Weapons/VehicleWeaponsActions.cs)
- [`Content.Shared/_WG/Vehicles/Weapons/VehicleWeaponsComponents.cs`](../../../Content.Shared/_WG/Vehicles/Weapons/VehicleWeaponsComponents.cs)
- [`Content.Shared/_WG/Vehicles/Weapons/VehicleWeaponsSystem.Actions.cs`](../../../Content.Shared/_WG/Vehicles/Weapons/VehicleWeaponsSystem.Actions.cs)
- [`Content.Shared/_WG/Vehicles/Weapons/VehicleWeaponsSystem.cs`](../../../Content.Shared/_WG/Vehicles/Weapons/VehicleWeaponsSystem.cs)
- [`Content.Shared/_WG/Vehicles/Weapons/VehicleWeaponsSystem.Ui.cs`](../../../Content.Shared/_WG/Vehicles/Weapons/VehicleWeaponsSystem.Ui.cs)
- [`Content.Shared/_WG/Vehicles/Weapons/VehicleWeaponsUi.cs`](../../../Content.Shared/_WG/Vehicles/Weapons/VehicleWeaponsUi.cs)
- [`Content.Shared/_WG/Vehicles/Weapons/WGTurretStabilizeRequestEvent.cs`](../../../Content.Shared/_WG/Vehicles/Weapons/WGTurretStabilizeRequestEvent.cs)

### Client

- [`Content.Client/_WG/Vehicles/Audio/WGVehicleAudioSystem.cs`](../../../Content.Client/_WG/Vehicles/Audio/WGVehicleAudioSystem.cs)
- [`Content.Client/_WG/Vehicles/Audio/WGVehicleCabinAudioSystem.cs`](../../../Content.Client/_WG/Vehicles/Audio/WGVehicleCabinAudioSystem.cs)
- [`Content.Client/_WG/Vehicles/Bison/CMUCargoOnBedSystem.cs`](../../../Content.Client/_WG/Vehicles/Bison/CMUCargoOnBedSystem.cs)
- [`Content.Client/_WG/Vehicles/Falling/VehicleFallSystem.cs`](../../../Content.Client/_WG/Vehicles/Falling/VehicleFallSystem.cs)
- [`Content.Client/_WG/Vehicles/Grid/GridVehicleMoverOverlay.cs`](../../../Content.Client/_WG/Vehicles/Grid/GridVehicleMoverOverlay.cs)
- [`Content.Client/_WG/Vehicles/Grid/GridVehicleMoverSystem.cs`](../../../Content.Client/_WG/Vehicles/Grid/GridVehicleMoverSystem.cs)
- [`Content.Client/_WG/Vehicles/Interaction/InteractionTransparencySystem.cs`](../../../Content.Client/_WG/Vehicles/Interaction/InteractionTransparencySystem.cs)
- [`Content.Client/_WG/Vehicles/Overlays/VehicleEntryPointsCommand.cs`](../../../Content.Client/_WG/Vehicles/Overlays/VehicleEntryPointsCommand.cs)
- [`Content.Client/_WG/Vehicles/Overlays/VehicleEntryPointsOverlay.cs`](../../../Content.Client/_WG/Vehicles/Overlays/VehicleEntryPointsOverlay.cs)
- [`Content.Client/_WG/Vehicles/Overlays/VehicleHardpointDebugOverlay.cs`](../../../Content.Client/_WG/Vehicles/Overlays/VehicleHardpointDebugOverlay.cs)
- [`Content.Client/_WG/Vehicles/Overlays/VehicleOverlayCommands.cs`](../../../Content.Client/_WG/Vehicles/Overlays/VehicleOverlayCommands.cs)
- [`Content.Client/_WG/Vehicles/Turret/GunSystem.AimOrigin.cs`](../../../Content.Client/_WG/Vehicles/Turret/GunSystem.AimOrigin.cs)
- [`Content.Client/_WG/Vehicles/Turret/VehicleGunnerCursorOffsetSystem.cs`](../../../Content.Client/_WG/Vehicles/Turret/VehicleGunnerCursorOffsetSystem.cs)
- [`Content.Client/_WG/Vehicles/Turret/VehicleTurretInputSystem.cs`](../../../Content.Client/_WG/Vehicles/Turret/VehicleTurretInputSystem.cs)
- [`Content.Client/_WG/Vehicles/Turret/VehicleTurretMuzzleOffsetSystem.cs`](../../../Content.Client/_WG/Vehicles/Turret/VehicleTurretMuzzleOffsetSystem.cs)
- [`Content.Client/_WG/Vehicles/Turret/VehicleTurretVisualSystem.cs`](../../../Content.Client/_WG/Vehicles/Turret/VehicleTurretVisualSystem.cs)
- [`Content.Client/_WG/Vehicles/Ui/HardpointBoundUserInterface.cs`](../../../Content.Client/_WG/Vehicles/Ui/HardpointBoundUserInterface.cs)
- [`Content.Client/_WG/Vehicles/Ui/HardpointMenu.cs`](../../../Content.Client/_WG/Vehicles/Ui/HardpointMenu.cs)
- [`Content.Client/_WG/Vehicles/Ui/HardpointMenu.xaml`](../../../Content.Client/_WG/Vehicles/Ui/HardpointMenu.xaml)
- [`Content.Client/_WG/Vehicles/Ui/ShuttleNavControl.VehicleScanner.cs`](../../../Content.Client/_WG/Vehicles/Ui/ShuttleNavControl.VehicleScanner.cs)
- [`Content.Client/_WG/Vehicles/Ui/VehicleAmmoLoaderBoundUserInterface.cs`](../../../Content.Client/_WG/Vehicles/Ui/VehicleAmmoLoaderBoundUserInterface.cs)
- [`Content.Client/_WG/Vehicles/Ui/VehicleAmmoLoaderMenu.cs`](../../../Content.Client/_WG/Vehicles/Ui/VehicleAmmoLoaderMenu.cs)
- [`Content.Client/_WG/Vehicles/Ui/VehicleAmmoLoaderMenu.xaml`](../../../Content.Client/_WG/Vehicles/Ui/VehicleAmmoLoaderMenu.xaml)
- [`Content.Client/_WG/Vehicles/Ui/VehicleBoundUiRefreshSystem.cs`](../../../Content.Client/_WG/Vehicles/Ui/VehicleBoundUiRefreshSystem.cs)
- [`Content.Client/_WG/Vehicles/Ui/VehicleWeaponsBoundUserInterface.cs`](../../../Content.Client/_WG/Vehicles/Ui/VehicleWeaponsBoundUserInterface.cs)
- [`Content.Client/_WG/Vehicles/Ui/VehicleWeaponsMenu.cs`](../../../Content.Client/_WG/Vehicles/Ui/VehicleWeaponsMenu.cs)
- [`Content.Client/_WG/Vehicles/Ui/VehicleWeaponsMenu.xaml`](../../../Content.Client/_WG/Vehicles/Ui/VehicleWeaponsMenu.xaml)
- [`Content.Client/_WG/Vehicles/Ui/WGVehicleDashboard.cs`](../../../Content.Client/_WG/Vehicles/Ui/WGVehicleDashboard.cs)
- [`Content.Client/_WG/Vehicles/Ui/WGVehicleHudSystem.Controls.cs`](../../../Content.Client/_WG/Vehicles/Ui/WGVehicleHudSystem.Controls.cs)
- [`Content.Client/_WG/Vehicles/Ui/WGVehicleHudSystem.cs`](../../../Content.Client/_WG/Vehicles/Ui/WGVehicleHudSystem.cs)
- [`Content.Client/_WG/Vehicles/Ui/WGVehicleInstrumentStartup.cs`](../../../Content.Client/_WG/Vehicles/Ui/WGVehicleInstrumentStartup.cs)
- [`Content.Client/_WG/Vehicles/Ui/WGVehicleLamp.cs`](../../../Content.Client/_WG/Vehicles/Ui/WGVehicleLamp.cs)
- [`Content.Client/_WG/Vehicles/Ui/WGVehicleRadarBoundUserInterface.cs`](../../../Content.Client/_WG/Vehicles/Ui/WGVehicleRadarBoundUserInterface.cs)
- [`Content.Client/_WG/Vehicles/Ui/WGVehicleRoundButton.cs`](../../../Content.Client/_WG/Vehicles/Ui/WGVehicleRoundButton.cs)
- [`Content.Client/_WG/Vehicles/Visuals/VehicleEyeRotationSystem.cs`](../../../Content.Client/_WG/Vehicles/Visuals/VehicleEyeRotationSystem.cs)
- [`Content.Client/_WG/Vehicles/Visuals/VehicleFrameDamageVisualizerSystem.cs`](../../../Content.Client/_WG/Vehicles/Visuals/VehicleFrameDamageVisualizerSystem.cs)
- [`Content.Client/_WG/Vehicles/Visuals/VehicleHardpointVisualizerSystem.cs`](../../../Content.Client/_WG/Vehicles/Visuals/VehicleHardpointVisualizerSystem.cs)
- [`Content.Client/_WG/Vehicles/Visuals/VehicleInteriorRoofSystem.cs`](../../../Content.Client/_WG/Vehicles/Visuals/VehicleInteriorRoofSystem.cs)
- [`Content.Client/_WG/Vehicles/Visuals/VehicleSteeredSpriteSystem.cs`](../../../Content.Client/_WG/Vehicles/Visuals/VehicleSteeredSpriteSystem.cs)
- [`Content.Client/_WG/Vehicles/Visuals/VehicleViewportSystem.cs`](../../../Content.Client/_WG/Vehicles/Visuals/VehicleViewportSystem.cs)
- [`Content.Client/_WG/Vehicles/Visuals/VehicleWheelVisualizerSystem.cs`](../../../Content.Client/_WG/Vehicles/Visuals/VehicleWheelVisualizerSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Vehicles/ChimeraSeatTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/ChimeraSeatTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/CMUCargoVehicleTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/CMUCargoVehicleTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/CMUCargoWarheadTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/CMUCargoWarheadTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/CMUEmergencyLightsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/CMUEmergencyLightsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/CreatureHullTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/CreatureHullTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/FoldedVehicleBuckleTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/FoldedVehicleBuckleTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/GridVehicleFloorTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/GridVehicleFloorTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/GridVehicleHardeningTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/GridVehicleHardeningTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/GridVehicleMoverTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/GridVehicleMoverTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/GridVehicleMovingShipTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/GridVehicleMovingShipTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/GridVehiclePlowTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/GridVehiclePlowTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/GridVehicleSteeringTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/GridVehicleSteeringTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/HardpointPrototypeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/HardpointPrototypeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/HardpointTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/HardpointTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/NpcBoardingTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/NpcBoardingTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/VehicleAmmoTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/VehicleAmmoTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/VehicleArmedDataTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/VehicleArmedDataTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/VehicleArmedWeaponsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/VehicleArmedWeaponsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/VehicleArmedWeaponsTest.Rounds.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/VehicleArmedWeaponsTest.Rounds.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/VehicleCabinHearingTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/VehicleCabinHearingTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/VehicleChatRelayTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/VehicleChatRelayTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/VehicleClientTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/VehicleClientTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/VehicleCompatTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/VehicleCompatTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/VehicleCoreFeaturesTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/VehicleCoreFeaturesTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/VehicleCrushingTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/VehicleCrushingTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/VehicleDraggedCrateTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/VehicleDraggedCrateTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/VehicleEnhancementsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/VehicleEnhancementsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/VehicleEventProbeSystem.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/VehicleEventProbeSystem.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/VehicleFallBodyTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/VehicleFallBodyTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/VehicleFallRigs.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/VehicleFallRigs.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/VehicleFallTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/VehicleFallTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/VehicleGunHookTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/VehicleGunHookTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/VehicleGunSpinupTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/VehicleGunSpinupTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/VehicleHeadlightTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/VehicleHeadlightTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/VehicleIgnitionTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/VehicleIgnitionTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/VehicleInteriorTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/VehicleInteriorTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/VehicleNpcAttackTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/VehicleNpcAttackTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/VehiclePathfindingTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/VehiclePathfindingTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/VehicleRadioTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/VehicleRadioTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/VehicleRigs.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/VehicleRigs.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/VehicleRosterTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/VehicleRosterTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/VehicleRunoverTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/VehicleRunoverTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/VehicleSafetyTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/VehicleSafetyTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/VehicleSeatPrototypeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/VehicleSeatPrototypeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/VehicleSmashRuleTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/VehicleSmashRuleTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/VehicleSpawnDefaultsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/VehicleSpawnDefaultsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/VehicleSpawnerTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/VehicleSpawnerTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/VehicleSpriteTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/VehicleSpriteTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/VehicleTrackMarkTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/VehicleTrackMarkTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/VehicleTurretLockTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/VehicleTurretLockTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Vehicles/VehicleWeaponsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Vehicles/VehicleWeaponsTest.cs)

### Unit tests

- [`Content.Tests/_WG/Vehicles/GridVehicleGeometryTest.cs`](../../../Content.Tests/_WG/Vehicles/GridVehicleGeometryTest.cs)
- [`Content.Tests/_WG/Vehicles/GridVehicleMotionSimulatorTest.cs`](../../../Content.Tests/_WG/Vehicles/GridVehicleMotionSimulatorTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Vehicles/Actions/overcharge.yml`](../../../Resources/Prototypes/_WG/Vehicles/Actions/overcharge.yml)
- [`Resources/Prototypes/_WG/Vehicles/Actions/vehicle_actions.yml`](../../../Resources/Prototypes/_WG/Vehicles/Actions/vehicle_actions.yml)
- [`Resources/Prototypes/_WG/Vehicles/Actions/weapon_actions.yml`](../../../Resources/Prototypes/_WG/Vehicles/Actions/weapon_actions.yml)
- [`Resources/Prototypes/_WG/Vehicles/APC/apc_interiors.yml`](../../../Resources/Prototypes/_WG/Vehicles/APC/apc_interiors.yml)
- [`Resources/Prototypes/_WG/Vehicles/APC/armed.yml`](../../../Resources/Prototypes/_WG/Vehicles/APC/armed.yml)
- [`Resources/Prototypes/_WG/Vehicles/APC/spp_apc_interiors.yml`](../../../Resources/Prototypes/_WG/Vehicles/APC/spp_apc_interiors.yml)
- [`Resources/Prototypes/_WG/Vehicles/APC/vehicles.yml`](../../../Resources/Prototypes/_WG/Vehicles/APC/vehicles.yml)
- [`Resources/Prototypes/_WG/Vehicles/Audio/rcsm_sounds.yml`](../../../Resources/Prototypes/_WG/Vehicles/Audio/rcsm_sounds.yml)
- [`Resources/Prototypes/_WG/Vehicles/Base/base_vehicle.yml`](../../../Resources/Prototypes/_WG/Vehicles/Base/base_vehicle.yml)
- [`Resources/Prototypes/_WG/Vehicles/Base/test_chassis.yml`](../../../Resources/Prototypes/_WG/Vehicles/Base/test_chassis.yml)
- [`Resources/Prototypes/_WG/Vehicles/Base/track_marks.yml`](../../../Resources/Prototypes/_WG/Vehicles/Base/track_marks.yml)
- [`Resources/Prototypes/_WG/Vehicles/Bison/cargo_vehicle.yml`](../../../Resources/Prototypes/_WG/Vehicles/Bison/cargo_vehicle.yml)
- [`Resources/Prototypes/_WG/Vehicles/Bison/cargo_vehicle_actions.yml`](../../../Resources/Prototypes/_WG/Vehicles/Bison/cargo_vehicle_actions.yml)
- [`Resources/Prototypes/_WG/Vehicles/categories.yml`](../../../Resources/Prototypes/_WG/Vehicles/categories.yml)
- [`Resources/Prototypes/_WG/Vehicles/CMU/civilian_interiors.yml`](../../../Resources/Prototypes/_WG/Vehicles/CMU/civilian_interiors.yml)
- [`Resources/Prototypes/_WG/Vehicles/CMU/civilian_vehicles.yml`](../../../Resources/Prototypes/_WG/Vehicles/CMU/civilian_vehicles.yml)
- [`Resources/Prototypes/_WG/Vehicles/CMU/emergency_lights.yml`](../../../Resources/Prototypes/_WG/Vehicles/CMU/emergency_lights.yml)
- [`Resources/Prototypes/_WG/Vehicles/CMU/military_armed.yml`](../../../Resources/Prototypes/_WG/Vehicles/CMU/military_armed.yml)
- [`Resources/Prototypes/_WG/Vehicles/CMU/military_hardpoints.yml`](../../../Resources/Prototypes/_WG/Vehicles/CMU/military_hardpoints.yml)
- [`Resources/Prototypes/_WG/Vehicles/CMU/military_vehicles.yml`](../../../Resources/Prototypes/_WG/Vehicles/CMU/military_vehicles.yml)
- [`Resources/Prototypes/_WG/Vehicles/CMU/military_weapons.yml`](../../../Resources/Prototypes/_WG/Vehicles/CMU/military_weapons.yml)
- [`Resources/Prototypes/_WG/Vehicles/Crushing/smash_rules.yml`](../../../Resources/Prototypes/_WG/Vehicles/Crushing/smash_rules.yml)
- [`Resources/Prototypes/_WG/Vehicles/Damage/vehicle_modifier_sets.yml`](../../../Resources/Prototypes/_WG/Vehicles/Damage/vehicle_modifier_sets.yml)
- [`Resources/Prototypes/_WG/Vehicles/Demolition/demolition.yml`](../../../Resources/Prototypes/_WG/Vehicles/Demolition/demolition.yml)
- [`Resources/Prototypes/_WG/Vehicles/Hardpoints/apc_weapons.yml`](../../../Resources/Prototypes/_WG/Vehicles/Hardpoints/apc_weapons.yml)
- [`Resources/Prototypes/_WG/Vehicles/Hardpoints/armor.yml`](../../../Resources/Prototypes/_WG/Vehicles/Hardpoints/armor.yml)
- [`Resources/Prototypes/_WG/Vehicles/Hardpoints/bases.yml`](../../../Resources/Prototypes/_WG/Vehicles/Hardpoints/bases.yml)
- [`Resources/Prototypes/_WG/Vehicles/Hardpoints/hardpoint_types.yml`](../../../Resources/Prototypes/_WG/Vehicles/Hardpoints/hardpoint_types.yml)
- [`Resources/Prototypes/_WG/Vehicles/Hardpoints/humvee_weapons.yml`](../../../Resources/Prototypes/_WG/Vehicles/Hardpoints/humvee_weapons.yml)
- [`Resources/Prototypes/_WG/Vehicles/Hardpoints/overlight.yml`](../../../Resources/Prototypes/_WG/Vehicles/Hardpoints/overlight.yml)
- [`Resources/Prototypes/_WG/Vehicles/Hardpoints/port_guns.yml`](../../../Resources/Prototypes/_WG/Vehicles/Hardpoints/port_guns.yml)
- [`Resources/Prototypes/_WG/Vehicles/Hardpoints/spp_hardpoints.yml`](../../../Resources/Prototypes/_WG/Vehicles/Hardpoints/spp_hardpoints.yml)
- [`Resources/Prototypes/_WG/Vehicles/Hardpoints/spp_weapons.yml`](../../../Resources/Prototypes/_WG/Vehicles/Hardpoints/spp_weapons.yml)
- [`Resources/Prototypes/_WG/Vehicles/Hardpoints/support.yml`](../../../Resources/Prototypes/_WG/Vehicles/Hardpoints/support.yml)
- [`Resources/Prototypes/_WG/Vehicles/Hardpoints/tank_weapons.yml`](../../../Resources/Prototypes/_WG/Vehicles/Hardpoints/tank_weapons.yml)
- [`Resources/Prototypes/_WG/Vehicles/Hardpoints/turrets.yml`](../../../Resources/Prototypes/_WG/Vehicles/Hardpoints/turrets.yml)
- [`Resources/Prototypes/_WG/Vehicles/Hardpoints/wheels.yml`](../../../Resources/Prototypes/_WG/Vehicles/Hardpoints/wheels.yml)
- [`Resources/Prototypes/_WG/Vehicles/Humvee/armed.yml`](../../../Resources/Prototypes/_WG/Vehicles/Humvee/armed.yml)
- [`Resources/Prototypes/_WG/Vehicles/Humvee/humvee_interiors.yml`](../../../Resources/Prototypes/_WG/Vehicles/Humvee/humvee_interiors.yml)
- [`Resources/Prototypes/_WG/Vehicles/Humvee/vehicles.yml`](../../../Resources/Prototypes/_WG/Vehicles/Humvee/vehicles.yml)
- [`Resources/Prototypes/_WG/Vehicles/Interiors/common_interiors.yml`](../../../Resources/Prototypes/_WG/Vehicles/Interiors/common_interiors.yml)
- [`Resources/Prototypes/_WG/Vehicles/Interiors/markers.yml`](../../../Resources/Prototypes/_WG/Vehicles/Interiors/markers.yml)
- [`Resources/Prototypes/_WG/Vehicles/Interiors/vehicle_keys.yml`](../../../Resources/Prototypes/_WG/Vehicles/Interiors/vehicle_keys.yml)
- [`Resources/Prototypes/_WG/Vehicles/Interiors/viewports.yml`](../../../Resources/Prototypes/_WG/Vehicles/Interiors/viewports.yml)
- [`Resources/Prototypes/_WG/Vehicles/Props/military_wrecks.yml`](../../../Resources/Prototypes/_WG/Vehicles/Props/military_wrecks.yml)
- [`Resources/Prototypes/_WG/Vehicles/Props/prop_vehicles.yml`](../../../Resources/Prototypes/_WG/Vehicles/Props/prop_vehicles.yml)
- [`Resources/Prototypes/_WG/Vehicles/Props/prop_vehicles2.yml`](../../../Resources/Prototypes/_WG/Vehicles/Props/prop_vehicles2.yml)
- [`Resources/Prototypes/_WG/Vehicles/Props/prop_vehicles3.yml`](../../../Resources/Prototypes/_WG/Vehicles/Props/prop_vehicles3.yml)
- [`Resources/Prototypes/_WG/Vehicles/Props/tyrargo.yml`](../../../Resources/Prototypes/_WG/Vehicles/Props/tyrargo.yml)
- [`Resources/Prototypes/_WG/Vehicles/Seats/armored_seats.yml`](../../../Resources/Prototypes/_WG/Vehicles/Seats/armored_seats.yml)
- [`Resources/Prototypes/_WG/Vehicles/Seats/seats.yml`](../../../Resources/Prototypes/_WG/Vehicles/Seats/seats.yml)
- [`Resources/Prototypes/_WG/Vehicles/Spawners/vehicle_spawners.yml`](../../../Resources/Prototypes/_WG/Vehicles/Spawners/vehicle_spawners.yml)
- [`Resources/Prototypes/_WG/Vehicles/Tank/armed.yml`](../../../Resources/Prototypes/_WG/Vehicles/Tank/armed.yml)
- [`Resources/Prototypes/_WG/Vehicles/Tank/spp_tank_interiors.yml`](../../../Resources/Prototypes/_WG/Vehicles/Tank/spp_tank_interiors.yml)
- [`Resources/Prototypes/_WG/Vehicles/Tank/tank_interiors.yml`](../../../Resources/Prototypes/_WG/Vehicles/Tank/tank_interiors.yml)
- [`Resources/Prototypes/_WG/Vehicles/Tank/vehicles.yml`](../../../Resources/Prototypes/_WG/Vehicles/Tank/vehicles.yml)
- [`Resources/Prototypes/_WG/Vehicles/Tiles/vehicle_interior.yml`](../../../Resources/Prototypes/_WG/Vehicles/Tiles/vehicle_interior.yml)
- [`Resources/Prototypes/_WG/Vehicles/Van/box_van_interiors.yml`](../../../Resources/Prototypes/_WG/Vehicles/Van/box_van_interiors.yml)
- [`Resources/Prototypes/_WG/Vehicles/Van/pizza_van_interiors.yml`](../../../Resources/Prototypes/_WG/Vehicles/Van/pizza_van_interiors.yml)
- [`Resources/Prototypes/_WG/Vehicles/Van/spp_van_interiors.yml`](../../../Resources/Prototypes/_WG/Vehicles/Van/spp_van_interiors.yml)
- [`Resources/Prototypes/_WG/Vehicles/Van/van_interiors.yml`](../../../Resources/Prototypes/_WG/Vehicles/Van/van_interiors.yml)
- [`Resources/Prototypes/_WG/Vehicles/Van/vehicles.yml`](../../../Resources/Prototypes/_WG/Vehicles/Van/vehicles.yml)
- [`Resources/Prototypes/_WG/Vehicles/Weapons/ammo.yml`](../../../Resources/Prototypes/_WG/Vehicles/Weapons/ammo.yml)
- [`Resources/Prototypes/_WG/Vehicles/Weapons/explosions.yml`](../../../Resources/Prototypes/_WG/Vehicles/Weapons/explosions.yml)
- [`Resources/Prototypes/_WG/Vehicles/Weapons/projectiles.yml`](../../../Resources/Prototypes/_WG/Vehicles/Weapons/projectiles.yml)
- [`Resources/Prototypes/_WG/Vehicles/Weapons/turret_visual.yml`](../../../Resources/Prototypes/_WG/Vehicles/Weapons/turret_visual.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Vehicles/ammo.ftl`](../../../Resources/Locale/en-US/_WG/Vehicles/ammo.ftl)
- [`Resources/Locale/en-US/_WG/Vehicles/armed.ftl`](../../../Resources/Locale/en-US/_WG/Vehicles/armed.ftl)
- [`Resources/Locale/en-US/_WG/Vehicles/bison.ftl`](../../../Resources/Locale/en-US/_WG/Vehicles/bison.ftl)
- [`Resources/Locale/en-US/_WG/Vehicles/cmu-civilian.ftl`](../../../Resources/Locale/en-US/_WG/Vehicles/cmu-civilian.ftl)
- [`Resources/Locale/en-US/_WG/Vehicles/cmu-military.ftl`](../../../Resources/Locale/en-US/_WG/Vehicles/cmu-military.ftl)
- [`Resources/Locale/en-US/_WG/Vehicles/core.ftl`](../../../Resources/Locale/en-US/_WG/Vehicles/core.ftl)
- [`Resources/Locale/en-US/_WG/Vehicles/crushing.ftl`](../../../Resources/Locale/en-US/_WG/Vehicles/crushing.ftl)
- [`Resources/Locale/en-US/_WG/Vehicles/enhancements.ftl`](../../../Resources/Locale/en-US/_WG/Vehicles/enhancements.ftl)
- [`Resources/Locale/en-US/_WG/Vehicles/falling.ftl`](../../../Resources/Locale/en-US/_WG/Vehicles/falling.ftl)
- [`Resources/Locale/en-US/_WG/Vehicles/hardpoints.ftl`](../../../Resources/Locale/en-US/_WG/Vehicles/hardpoints.ftl)
- [`Resources/Locale/en-US/_WG/Vehicles/interiors.ftl`](../../../Resources/Locale/en-US/_WG/Vehicles/interiors.ftl)
- [`Resources/Locale/en-US/_WG/Vehicles/safety.ftl`](../../../Resources/Locale/en-US/_WG/Vehicles/safety.ftl)
- [`Resources/Locale/en-US/_WG/Vehicles/tiles.ftl`](../../../Resources/Locale/en-US/_WG/Vehicles/tiles.ftl)
- [`Resources/Locale/en-US/_WG/Vehicles/vehicles.ftl`](../../../Resources/Locale/en-US/_WG/Vehicles/vehicles.ftl)
- [`Resources/Locale/en-US/_WG/Vehicles/weapon-seats.ftl`](../../../Resources/Locale/en-US/_WG/Vehicles/weapon-seats.ftl)
- [`Resources/Locale/en-US/_WG/Vehicles/weapons.ftl`](../../../Resources/Locale/en-US/_WG/Vehicles/weapons.ftl)

### Textures

- [`Resources/Textures/_WG/Vehicles/Actions/id_lock_actions.rsi/`](../../../Resources/Textures/_WG/Vehicles/Actions/id_lock_actions.rsi/)
- [`Resources/Textures/_WG/Vehicles/ammo/vehicles.rsi/`](../../../Resources/Textures/_WG/Vehicles/ammo/vehicles.rsi/)
- [`Resources/Textures/_WG/Vehicles/apc.rsi/`](../../../Resources/Textures/_WG/Vehicles/apc.rsi/)
- [`Resources/Textures/_WG/Vehicles/apc_pmc.rsi/`](../../../Resources/Textures/_WG/Vehicles/apc_pmc.rsi/)
- [`Resources/Textures/_WG/Vehicles/box_van.rsi/`](../../../Resources/Textures/_WG/Vehicles/box_van.rsi/)
- [`Resources/Textures/_WG/Vehicles/CLF_van.rsi/`](../../../Resources/Textures/_WG/Vehicles/CLF_van.rsi/)
- [`Resources/Textures/_WG/Vehicles/CMU/cargo_carrier.rsi/`](../../../Resources/Textures/_WG/Vehicles/CMU/cargo_carrier.rsi/)
- [`Resources/Textures/_WG/Vehicles/CMU/fv150/exterior.rsi/`](../../../Resources/Textures/_WG/Vehicles/CMU/fv150/exterior.rsi/)
- [`Resources/Textures/_WG/Vehicles/CMU/fv150/icons.rsi/`](../../../Resources/Textures/_WG/Vehicles/CMU/fv150/icons.rsi/)
- [`Resources/Textures/_WG/Vehicles/CMU/hybrisa/ambulance.rsi/`](../../../Resources/Textures/_WG/Vehicles/CMU/hybrisa/ambulance.rsi/)
- [`Resources/Textures/_WG/Vehicles/CMU/hybrisa/civtruck.rsi/`](../../../Resources/Textures/_WG/Vehicles/CMU/hybrisa/civtruck.rsi/)
- [`Resources/Textures/_WG/Vehicles/CMU/hybrisa/civvan.rsi/`](../../../Resources/Textures/_WG/Vehicles/CMU/hybrisa/civvan.rsi/)
- [`Resources/Textures/_WG/Vehicles/CMU/hybrisa/cop_car.rsi/`](../../../Resources/Textures/_WG/Vehicles/CMU/hybrisa/cop_car.rsi/)
- [`Resources/Textures/_WG/Vehicles/CMU/hybrisa/small_truck_blue.rsi/`](../../../Resources/Textures/_WG/Vehicles/CMU/hybrisa/small_truck_blue.rsi/)
- [`Resources/Textures/_WG/Vehicles/CMU/hybrisa/small_truck_blue_cargo.rsi/`](../../../Resources/Textures/_WG/Vehicles/CMU/hybrisa/small_truck_blue_cargo.rsi/)
- [`Resources/Textures/_WG/Vehicles/CMU/hybrisa/small_truck_brown_cargo.rsi/`](../../../Resources/Textures/_WG/Vehicles/CMU/hybrisa/small_truck_brown_cargo.rsi/)
- [`Resources/Textures/_WG/Vehicles/CMU/hybrisa/small_truck_brown_cargobarrels.rsi/`](../../../Resources/Textures/_WG/Vehicles/CMU/hybrisa/small_truck_brown_cargobarrels.rsi/)
- [`Resources/Textures/_WG/Vehicles/CMU/hybrisa/small_truck_garbage.rsi/`](../../../Resources/Textures/_WG/Vehicles/CMU/hybrisa/small_truck_garbage.rsi/)
- [`Resources/Textures/_WG/Vehicles/CMU/hybrisa/small_truck_medical.rsi/`](../../../Resources/Textures/_WG/Vehicles/CMU/hybrisa/small_truck_medical.rsi/)
- [`Resources/Textures/_WG/Vehicles/CMU/hybrisa/small_truck_turquoise_cargo.rsi/`](../../../Resources/Textures/_WG/Vehicles/CMU/hybrisa/small_truck_turquoise_cargo.rsi/)
- [`Resources/Textures/_WG/Vehicles/CMU/hybrisa/van.rsi/`](../../../Resources/Textures/_WG/Vehicles/CMU/hybrisa/van.rsi/)
- [`Resources/Textures/_WG/Vehicles/CMU/marshalpaddywagon.rsi/`](../../../Resources/Textures/_WG/Vehicles/CMU/marshalpaddywagon.rsi/)
- [`Resources/Textures/_WG/Vehicles/Furniture/chairs.rsi/`](../../../Resources/Textures/_WG/Vehicles/Furniture/chairs.rsi/)
- [`Resources/Textures/_WG/Vehicles/Furniture/hotseat.rsi/`](../../../Resources/Textures/_WG/Vehicles/Furniture/hotseat.rsi/)
- [`Resources/Textures/_WG/Vehicles/Furniture/vehicle_seats.rsi/`](../../../Resources/Textures/_WG/Vehicles/Furniture/vehicle_seats.rsi/)
- [`Resources/Textures/_WG/Vehicles/hardpoints/apc.rsi/`](../../../Resources/Textures/_WG/Vehicles/hardpoints/apc.rsi/)
- [`Resources/Textures/_WG/Vehicles/hardpoints/humvee.rsi/`](../../../Resources/Textures/_WG/Vehicles/hardpoints/humvee.rsi/)
- [`Resources/Textures/_WG/Vehicles/hardpoints/sppapc.rsi/`](../../../Resources/Textures/_WG/Vehicles/hardpoints/sppapc.rsi/)
- [`Resources/Textures/_WG/Vehicles/hardpoints/spptank.rsi/`](../../../Resources/Textures/_WG/Vehicles/hardpoints/spptank.rsi/)
- [`Resources/Textures/_WG/Vehicles/hardpoints/sppvan.rsi/`](../../../Resources/Textures/_WG/Vehicles/hardpoints/sppvan.rsi/)
- [`Resources/Textures/_WG/Vehicles/hardpoints/tank.rsi/`](../../../Resources/Textures/_WG/Vehicles/hardpoints/tank.rsi/)
- [`Resources/Textures/_WG/Vehicles/hardpoints/van.rsi/`](../../../Resources/Textures/_WG/Vehicles/hardpoints/van.rsi/)
- [`Resources/Textures/_WG/Vehicles/humvee.rsi/`](../../../Resources/Textures/_WG/Vehicles/humvee.rsi/)
- [`Resources/Textures/_WG/Vehicles/humvee_medical.rsi/`](../../../Resources/Textures/_WG/Vehicles/humvee_medical.rsi/)
- [`Resources/Textures/_WG/Vehicles/humvee_transport.rsi/`](../../../Resources/Textures/_WG/Vehicles/humvee_transport.rsi/)
- [`Resources/Textures/_WG/Vehicles/Interiors/apc.rsi/`](../../../Resources/Textures/_WG/Vehicles/Interiors/apc.rsi/)
- [`Resources/Textures/_WG/Vehicles/Interiors/box_van_interior.rsi/`](../../../Resources/Textures/_WG/Vehicles/Interiors/box_van_interior.rsi/)
- [`Resources/Textures/_WG/Vehicles/Interiors/general.rsi/`](../../../Resources/Textures/_WG/Vehicles/Interiors/general.rsi/)
- [`Resources/Textures/_WG/Vehicles/Interiors/general_humvee.rsi/`](../../../Resources/Textures/_WG/Vehicles/Interiors/general_humvee.rsi/)
- [`Resources/Textures/_WG/Vehicles/Interiors/humvee_chassis.rsi/`](../../../Resources/Textures/_WG/Vehicles/Interiors/humvee_chassis.rsi/)
- [`Resources/Textures/_WG/Vehicles/Interiors/pizza_van_interior.rsi/`](../../../Resources/Textures/_WG/Vehicles/Interiors/pizza_van_interior.rsi/)
- [`Resources/Textures/_WG/Vehicles/Interiors/sppapc.rsi/`](../../../Resources/Textures/_WG/Vehicles/Interiors/sppapc.rsi/)
- [`Resources/Textures/_WG/Vehicles/Interiors/sppapc_chassis.rsi/`](../../../Resources/Textures/_WG/Vehicles/Interiors/sppapc_chassis.rsi/)
- [`Resources/Textures/_WG/Vehicles/Interiors/spptank.rsi/`](../../../Resources/Textures/_WG/Vehicles/Interiors/spptank.rsi/)
- [`Resources/Textures/_WG/Vehicles/Interiors/spptank_chassis.rsi/`](../../../Resources/Textures/_WG/Vehicles/Interiors/spptank_chassis.rsi/)
- [`Resources/Textures/_WG/Vehicles/Interiors/sppvan.rsi/`](../../../Resources/Textures/_WG/Vehicles/Interiors/sppvan.rsi/)
- [`Resources/Textures/_WG/Vehicles/Interiors/sppvan_chassis.rsi/`](../../../Resources/Textures/_WG/Vehicles/Interiors/sppvan_chassis.rsi/)
- [`Resources/Textures/_WG/Vehicles/Interiors/tank.rsi/`](../../../Resources/Textures/_WG/Vehicles/Interiors/tank.rsi/)
- [`Resources/Textures/_WG/Vehicles/Interiors/van.rsi/`](../../../Resources/Textures/_WG/Vehicles/Interiors/van.rsi/)
- [`Resources/Textures/_WG/Vehicles/Markers/landmarks.rsi/`](../../../Resources/Textures/_WG/Vehicles/Markers/landmarks.rsi/)
- [`Resources/Textures/_WG/Vehicles/Objects/command_tablet.rsi/`](../../../Resources/Textures/_WG/Vehicles/Objects/command_tablet.rsi/)
- [`Resources/Textures/_WG/Vehicles/Objects/vehicle_key.rsi/`](../../../Resources/Textures/_WG/Vehicles/Objects/vehicle_key.rsi/)
- [`Resources/Textures/_WG/Vehicles/pizza_van.rsi/`](../../../Resources/Textures/_WG/Vehicles/pizza_van.rsi/)
- [`Resources/Textures/_WG/Vehicles/Projectiles/bullet_projectiles.rsi/`](../../../Resources/Textures/_WG/Vehicles/Projectiles/bullet_projectiles.rsi/)
- [`Resources/Textures/_WG/Vehicles/Projectiles/firesentry_projectile.rsi/`](../../../Resources/Textures/_WG/Vehicles/Projectiles/firesentry_projectile.rsi/)
- [`Resources/Textures/_WG/Vehicles/Projectiles/m5spec_projectiles.rsi/`](../../../Resources/Textures/_WG/Vehicles/Projectiles/m5spec_projectiles.rsi/)
- [`Resources/Textures/_WG/Vehicles/Projectiles/projectiles.rsi/`](../../../Resources/Textures/_WG/Vehicles/Projectiles/projectiles.rsi/)
- [`Resources/Textures/_WG/Vehicles/Props/digger.rsi/`](../../../Resources/Textures/_WG/Vehicles/Props/digger.rsi/)
- [`Resources/Textures/_WG/Vehicles/Props/Tyrargo/tyrargo_apc.rsi/`](../../../Resources/Textures/_WG/Vehicles/Props/Tyrargo/tyrargo_apc.rsi/)
- [`Resources/Textures/_WG/Vehicles/Props/Tyrargo/tyrargo_bison.rsi/`](../../../Resources/Textures/_WG/Vehicles/Props/Tyrargo/tyrargo_bison.rsi/)
- [`Resources/Textures/_WG/Vehicles/Props/Tyrargo/tyrargo_evac.rsi/`](../../../Resources/Textures/_WG/Vehicles/Props/Tyrargo/tyrargo_evac.rsi/)
- [`Resources/Textures/_WG/Vehicles/Props/Tyrargo/tyrargo_halftrack.rsi/`](../../../Resources/Textures/_WG/Vehicles/Props/Tyrargo/tyrargo_halftrack.rsi/)
- [`Resources/Textures/_WG/Vehicles/Props/Tyrargo/tyrargo_humvee.rsi/`](../../../Resources/Textures/_WG/Vehicles/Props/Tyrargo/tyrargo_humvee.rsi/)
- [`Resources/Textures/_WG/Vehicles/Props/Tyrargo/tyrargo_ifv.rsi/`](../../../Resources/Textures/_WG/Vehicles/Props/Tyrargo/tyrargo_ifv.rsi/)
- [`Resources/Textures/_WG/Vehicles/Props/Tyrargo/tyrargo_tank.rsi/`](../../../Resources/Textures/_WG/Vehicles/Props/Tyrargo/tyrargo_tank.rsi/)
- [`Resources/Textures/_WG/Vehicles/Props/Tyrargo/tyrargo_truck.rsi/`](../../../Resources/Textures/_WG/Vehicles/Props/Tyrargo/tyrargo_truck.rsi/)
- [`Resources/Textures/_WG/Vehicles/Props/Tyrargo/tyrargo_vtol.rsi/`](../../../Resources/Textures/_WG/Vehicles/Props/Tyrargo/tyrargo_vtol.rsi/)
- [`Resources/Textures/_WG/Vehicles/Props/vehicle_pileup.rsi/`](../../../Resources/Textures/_WG/Vehicles/Props/vehicle_pileup.rsi/)
- [`Resources/Textures/_WG/Vehicles/Props/vehicles.rsi/`](../../../Resources/Textures/_WG/Vehicles/Props/vehicles.rsi/)
- [`Resources/Textures/_WG/Vehicles/Props/vehicles2.rsi/`](../../../Resources/Textures/_WG/Vehicles/Props/vehicles2.rsi/)
- [`Resources/Textures/_WG/Vehicles/Props/vehicles3.rsi/`](../../../Resources/Textures/_WG/Vehicles/Props/vehicles3.rsi/)
- [`Resources/Textures/_WG/Vehicles/sppapc.rsi/`](../../../Resources/Textures/_WG/Vehicles/sppapc.rsi/)
- [`Resources/Textures/_WG/Vehicles/spptank.rsi/`](../../../Resources/Textures/_WG/Vehicles/spptank.rsi/)
- [`Resources/Textures/_WG/Vehicles/sppvan.rsi/`](../../../Resources/Textures/_WG/Vehicles/sppvan.rsi/)
- [`Resources/Textures/_WG/Vehicles/sppvan_logistics.rsi/`](../../../Resources/Textures/_WG/Vehicles/sppvan_logistics.rsi/)
- [`Resources/Textures/_WG/Vehicles/tank.rsi/`](../../../Resources/Textures/_WG/Vehicles/tank.rsi/)
- [`Resources/Textures/_WG/Vehicles/Tiles/attributions.yml`](../../../Resources/Textures/_WG/Vehicles/Tiles/attributions.yml)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/dark_sterile.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/dark_sterile.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/dark_sterile_green_1.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/dark_sterile_green_1.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/dark_sterile_green_10.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/dark_sterile_green_10.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/dark_sterile_green_11.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/dark_sterile_green_11.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/dark_sterile_green_12.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/dark_sterile_green_12.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/dark_sterile_green_13.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/dark_sterile_green_13.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/dark_sterile_green_14.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/dark_sterile_green_14.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/dark_sterile_green_2.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/dark_sterile_green_2.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/dark_sterile_green_3.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/dark_sterile_green_3.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/dark_sterile_green_4.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/dark_sterile_green_4.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/dark_sterile_green_5.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/dark_sterile_green_5.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/dark_sterile_green_6.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/dark_sterile_green_6.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/dark_sterile_green_7.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/dark_sterile_green_7.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/dark_sterile_green_8.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/dark_sterile_green_8.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/dark_sterile_green_9.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/dark_sterile_green_9.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/dark_type.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/dark_type.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/dark_type_with_bars.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/dark_type_with_bars.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_0.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_0.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_0_1.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_0_1.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_0_10.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_0_10.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_0_11.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_0_11.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_0_12.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_0_12.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_0_13.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_0_13.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_0_14.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_0_14.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_0_1_15.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_0_1_15.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_0_2.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_0_2.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_0_3.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_0_3.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_0_4.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_0_4.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_0_5.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_0_5.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_0_6.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_0_6.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_0_7.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_0_7.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_0_8.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_0_8.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_0_9.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_0_9.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_1.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_1.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_10.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_10.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_10_1.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_10_1.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_11.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_11.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_12.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_12.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_13.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_13.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_14.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_14.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_1_1.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_1_1.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_1_2.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_1_2.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_1_3.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_1_3.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_2.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_2.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_2_1.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_2_1.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_2_2.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_2_2.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_2_3.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_2_3.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_3.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_3.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_3_1.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_3_1.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_3_2.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_3_2.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_3_3.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_3_3.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_4.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_4.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_4_1.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_4_1.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_4_2.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_4_2.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_4_3.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_4_3.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_5.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_5.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_6.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_6.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_7.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_7.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_7_1.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_7_1.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_8.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_8.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_8_1.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_8_1.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_9.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_9.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_9_1.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_1_9_1.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_2.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_2.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_2_1.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_2_1.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_2_10.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_2_10.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_2_11.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_2_11.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_2_12.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_2_12.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_2_13.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_2_13.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_2_14.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_2_14.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_2_15.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_2_15.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_2_2.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_2_2.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_2_3.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_2_3.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_2_4.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_2_4.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_2_5.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_2_5.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_2_6.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_2_6.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_2_7.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_2_7.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_2_8.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_2_8.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_2_9.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_2_9.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_1.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_1.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_10.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_10.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_10_1.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_10_1.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_11.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_11.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_12.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_12.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_13.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_13.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_14.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_14.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_1_1.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_1_1.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_1_2.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_1_2.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_1_3.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_1_3.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_2.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_2.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_2_1.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_2_1.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_2_2.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_2_2.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_2_3.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_2_3.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_3.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_3.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_3_1.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_3_1.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_3_2.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_3_2.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_3_3.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_3_3.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_4.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_4.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_4_1.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_4_1.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_4_2.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_4_2.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_4_3.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_4_3.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_5.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_5.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_6.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_6.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_7.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_7.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_7_1.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_7_1.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_8.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_8.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_8_1.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_8_1.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_9.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_9.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_9_1.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/floor_3_9_1.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/med_type.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/med_type.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/sterile_green.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/sterile_green.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/with_bars.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/vehicle_interior/with_bars.png)
- [`Resources/Textures/_WG/Vehicles/Tiles/void.png`](../../../Resources/Textures/_WG/Vehicles/Tiles/void.png)
- [`Resources/Textures/_WG/Vehicles/Tracks/attributions.yml`](../../../Resources/Textures/_WG/Vehicles/Tracks/attributions.yml)
- [`Resources/Textures/_WG/Vehicles/Tracks/tread.rsi/`](../../../Resources/Textures/_WG/Vehicles/Tracks/tread.rsi/)
- [`Resources/Textures/_WG/Vehicles/van.rsi/`](../../../Resources/Textures/_WG/Vehicles/van.rsi/)
- [`Resources/Textures/_WG/Vehicles/Wallmounts/camera.rsi/`](../../../Resources/Textures/_WG/Vehicles/Wallmounts/camera.rsi/)
- [`Resources/Textures/_WG/Vehicles/wytank.rsi/`](../../../Resources/Textures/_WG/Vehicles/wytank.rsi/)

### Audio

- [`Resources/Audio/_WG/Vehicles/attributions.yml`](../../../Resources/Audio/_WG/Vehicles/attributions.yml)
- [`Resources/Audio/_WG/Vehicles/box_van_driving.ogg`](../../../Resources/Audio/_WG/Vehicles/box_van_driving.ogg)
- [`Resources/Audio/_WG/Vehicles/box_van_horn.ogg`](../../../Resources/Audio/_WG/Vehicles/box_van_horn.ogg)
- [`Resources/Audio/_WG/Vehicles/box_van_overdrive.ogg`](../../../Resources/Audio/_WG/Vehicles/box_van_overdrive.ogg)
- [`Resources/Audio/_WG/Vehicles/effects/alien_claw_block.ogg`](../../../Resources/Audio/_WG/Vehicles/effects/alien_claw_block.ogg)
- [`Resources/Audio/_WG/Vehicles/effects/hydraulics_1.ogg`](../../../Resources/Audio/_WG/Vehicles/effects/hydraulics_1.ogg)
- [`Resources/Audio/_WG/Vehicles/effects/metal_crash.ogg`](../../../Resources/Audio/_WG/Vehicles/effects/metal_crash.ogg)
- [`Resources/Audio/_WG/Vehicles/effects/metalhit.ogg`](../../../Resources/Audio/_WG/Vehicles/effects/metalhit.ogg)
- [`Resources/Audio/_WG/Vehicles/effects/reset_key_shortbeep.ogg`](../../../Resources/Audio/_WG/Vehicles/effects/reset_key_shortbeep.ogg)
- [`Resources/Audio/_WG/Vehicles/guns/gun_flamethrower2.ogg`](../../../Resources/Audio/_WG/Vehicles/guns/gun_flamethrower2.ogg)
- [`Resources/Audio/_WG/Vehicles/guns/gun_ml66a_2.ogg`](../../../Resources/Audio/_WG/Vehicles/guns/gun_ml66a_2.ogg)
- [`Resources/Audio/_WG/Vehicles/guns/gun_sg_reload.ogg`](../../../Resources/Audio/_WG/Vehicles/guns/gun_sg_reload.ogg)
- [`Resources/Audio/_WG/Vehicles/guns/gun_sg_unload.ogg`](../../../Resources/Audio/_WG/Vehicles/guns/gun_sg_unload.ogg)
- [`Resources/Audio/_WG/Vehicles/guns/m5_shoot.ogg`](../../../Resources/Audio/_WG/Vehicles/guns/m5_shoot.ogg)
- [`Resources/Audio/_WG/Vehicles/honk_1_truck.ogg`](../../../Resources/Audio/_WG/Vehicles/honk_1_truck.ogg)
- [`Resources/Audio/_WG/Vehicles/honk_2_truck.ogg`](../../../Resources/Audio/_WG/Vehicles/honk_2_truck.ogg)
- [`Resources/Audio/_WG/Vehicles/honk_3_ambulence.ogg`](../../../Resources/Audio/_WG/Vehicles/honk_3_ambulence.ogg)
- [`Resources/Audio/_WG/Vehicles/honk_4_light.ogg`](../../../Resources/Audio/_WG/Vehicles/honk_4_light.ogg)
- [`Resources/Audio/_WG/Vehicles/overdrive_activate.ogg`](../../../Resources/Audio/_WG/Vehicles/overdrive_activate.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/attributions.yml`](../../../Resources/Audio/_WG/Vehicles/RCSM/attributions.yml)
- [`Resources/Audio/_WG/Vehicles/RCSM/destroyed/blast1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/destroyed/blast1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/destroyed/blast2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/destroyed/blast2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/destroyed/blast3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/destroyed/blast3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/destroyed/blast_ammo.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/destroyed/blast_ammo.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/destroyed/burn1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/destroyed/burn1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/destroyed/burn2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/destroyed/burn2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/destroyed/cookoff1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/destroyed/cookoff1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/destroyed/cookoff2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/destroyed/cookoff2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/destroyed/cookoff3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/destroyed/cookoff3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/destroyed/crackers1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/destroyed/crackers1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/destroyed/crackers2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/destroyed/crackers2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/destroyed/crackers3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/destroyed/crackers3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/destroyed/debris1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/destroyed/debris1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/destroyed/debris2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/destroyed/debris2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/destroyed/debris3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/destroyed/debris3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/destroyed/fire1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/destroyed/fire1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/destroyed/fire2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/destroyed/fire2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/destroyed/layer1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/destroyed/layer1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/destroyed/layer2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/destroyed/layer2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/destroyed/stress1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/destroyed/stress1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/destroyed/stress2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/destroyed/stress2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/destroyed/stress3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/destroyed/stress3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engine/drive_loop.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engine/drive_loop.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engine/high.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engine/high.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engine/idle_loop.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engine/idle_loop.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engine/start.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engine/start.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engine/stop.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engine/stop.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/bradley/drive.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/bradley/drive.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/bradley/idle.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/bradley/idle.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/bradley/start.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/bradley/start.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/bradley/stop.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/bradley/stop.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/bradley/tracks.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/bradley/tracks.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/centauro/drive.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/centauro/drive.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/centauro/high.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/centauro/high.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/centauro/idle.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/centauro/idle.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/centauro/start.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/centauro/start.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/centauro/stop.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/centauro/stop.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/challenger/drive.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/challenger/drive.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/challenger/high.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/challenger/high.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/challenger/idle.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/challenger/idle.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/challenger/start.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/challenger/start.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/challenger/stop.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/challenger/stop.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/challenger/tracks.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/challenger/tracks.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/leopard/drive.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/leopard/drive.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/leopard/high.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/leopard/high.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/leopard/idle.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/leopard/idle.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/leopard/start.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/leopard/start.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/leopard/stop.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/leopard/stop.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/leopard/tracks.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/leopard/tracks.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/m60/drive.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/m60/drive.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/m60/high.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/m60/high.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/m60/idle.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/m60/idle.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/m60/start.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/m60/start.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/m60/stop.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/m60/stop.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/m60/tracks.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/m60/tracks.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/patria/drive.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/patria/drive.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/patria/high.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/patria/high.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/patria/idle.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/patria/idle.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/patria/start.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/patria/start.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/patria/stop.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/patria/stop.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/rev1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/rev1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/rev2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/rev2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/rev3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/rev3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/rev4.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/rev4.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/shift1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/shift1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/shift2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/shift2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/shift3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/shift3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/shift4.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/shift4.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/ural/drive.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/ural/drive.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/ural/high.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/ural/high.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/ural/idle.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/ural/idle.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/ural/start.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/ural/start.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/engines/ural/stop.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/engines/ural/stop.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/horn/horn.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/horn/horn.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/bullet1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/bullet1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/bullet2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/bullet2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/bullet3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/bullet3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/bullet4.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/bullet4.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/bullet5.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/bullet5.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/bullet6.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/bullet6.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/car_crash1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/car_crash1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/car_crash2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/car_crash2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/car_crash3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/car_crash3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/collide1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/collide1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/collide2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/collide2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/collide3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/collide3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/collide4.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/collide4.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/crash1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/crash1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/crash2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/crash2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/crash3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/crash3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/crush1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/crush1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/crush2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/crush2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/crush3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/crush3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/rico1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/rico1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/rico10.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/rico10.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/rico11.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/rico11.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/rico12.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/rico12.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/rico2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/rico2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/rico3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/rico3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/rico4.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/rico4.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/rico5.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/rico5.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/rico6.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/rico6.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/rico7.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/rico7.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/rico8.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/rico8.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/rico9.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/rico9.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/rico_shell1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/rico_shell1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/rico_shell2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/rico_shell2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/rico_shell3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/rico_shell3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/rico_shell4.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/rico_shell4.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/shell1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/shell1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/shell2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/shell2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/shell3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/shell3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/shell4.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/shell4.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/shell_ap1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/shell_ap1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/shell_ap2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/shell_ap2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/shell_ap3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/shell_ap3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/shell_ap4.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/shell_ap4.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/shell_far1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/shell_far1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/shell_far2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/shell_far2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/shell_far3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/shell_far3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/shell_far4.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/shell_far4.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/shell_frag1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/shell_frag1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/shell_frag2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/shell_frag2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/shell_frag3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/shell_frag3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/shell_frag4.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/shell_frag4.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/shell_he1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/shell_he1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/shell_he2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/shell_he2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/impacts/shell_he3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/impacts/shell_he3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/loading/ammo_door1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/loading/ammo_door1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/loading/ammo_door2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/loading/ammo_door2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/loading/ammo_door3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/loading/ammo_door3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/loading/breech_open1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/loading/breech_open1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/loading/breech_open2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/loading/breech_open2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/loading/breech_open3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/loading/breech_open3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/loading/ram1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/loading/ram1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/loading/ram2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/loading/ram2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/loading/ram3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/loading/ram3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/loading/round1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/loading/round1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/loading/round2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/loading/round2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/loading/round3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/loading/round3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/loading/round4.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/loading/round4.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/loading/stub1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/loading/stub1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/loading/stub2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/loading/stub2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/loading/stub3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/loading/stub3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/tracks/pivot_creak_loop.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/tracks/pivot_creak_loop.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/tracks/rattle1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/tracks/rattle1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/tracks/rattle2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/tracks/rattle2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/tracks/rattle3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/tracks/rattle3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/tracks/screech1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/tracks/screech1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/tracks/screech2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/tracks/screech2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/tracks/screech3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/tracks/screech3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/tracks/screech4.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/tracks/screech4.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/tracks/screech5.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/tracks/screech5.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/tracks/tracks_loop.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/tracks/tracks_loop.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/tracks/tracks_stop1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/tracks/tracks_stop1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/tracks/tracks_stop2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/tracks/tracks_stop2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/tracks/tracks_stop3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/tracks/tracks_stop3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/tracks/tracks_stop4.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/tracks/tracks_stop4.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/turret/electric_loop.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/turret/electric_loop.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/turret/electric_start1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/turret/electric_start1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/turret/electric_start2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/turret/electric_start2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/turret/electric_stop1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/turret/electric_stop1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/turret/electric_stop2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/turret/electric_stop2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/turret/hydraulic_loop.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/turret/hydraulic_loop.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/turret/hydraulic_start1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/turret/hydraulic_start1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/turret/hydraulic_start2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/turret/hydraulic_start2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/turret/hydraulic_stop1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/turret/hydraulic_stop1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/turret/hydraulic_stop2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/turret/hydraulic_stop2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/turret/loop.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/turret/loop.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/turret/start1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/turret/start1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/turret/start2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/turret/start2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/turret/start3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/turret/start3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/turret/stop1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/turret/stop1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/turret/stop2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/turret/stop2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/turret/stop3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/turret/stop3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/cannon1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/cannon1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/cannon2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/cannon2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/cannon3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/cannon3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/cannon4.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/cannon4.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/cannon5.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/cannon5.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/cannon_far1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/cannon_far1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/cannon_far2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/cannon_far2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/cannon_far3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/cannon_far3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/cannon_far4.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/cannon_far4.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/heavy_cannon1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/heavy_cannon1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/heavy_cannon2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/heavy_cannon2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/heavy_cannon3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/heavy_cannon3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/heavy_cannon4.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/heavy_cannon4.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/heavy_cannon5.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/heavy_cannon5.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/heavy_cannon_far1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/heavy_cannon_far1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/heavy_cannon_far2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/heavy_cannon_far2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/heavy_cannon_far3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/heavy_cannon_far3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/mg1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/mg1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/mg2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/mg2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/mg3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/mg3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/mg4.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/mg4.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/mg5.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/mg5.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/reload1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/reload1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/reload2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/reload2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/reload3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/reload3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/reload4.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/reload4.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/reload5.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/reload5.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/smoke1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/smoke1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/smoke2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/smoke2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/smoke3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/smoke3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/tank_fire_122mm.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/tank_fire_122mm.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/ww2_cannon1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/ww2_cannon1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/ww2_cannon2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/ww2_cannon2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/ww2_cannon3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/ww2_cannon3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/ww2_cannon4.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/ww2_cannon4.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/ww2_cannon_far1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/ww2_cannon_far1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/ww2_cannon_far2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/ww2_cannon_far2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/ww2_cannon_far3.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/ww2_cannon_far3.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/ww2_cannon_far4.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/ww2_cannon_far4.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/ww2_mech1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/ww2_mech1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/weapons/ww2_mech2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/weapons/ww2_mech2.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/wheels/brake.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/wheels/brake.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/wheels/road.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/wheels/road.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/wheels/skid.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/wheels/skid.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/wheels/suspension1.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/wheels/suspension1.ogg)
- [`Resources/Audio/_WG/Vehicles/RCSM/wheels/suspension2.ogg`](../../../Resources/Audio/_WG/Vehicles/RCSM/wheels/suspension2.ogg)
- [`Resources/Audio/_WG/Vehicles/sound_vehicles_humvee_driving.ogg`](../../../Resources/Audio/_WG/Vehicles/sound_vehicles_humvee_driving.ogg)
- [`Resources/Audio/_WG/Vehicles/sound_vehicles_humvee_horn.ogg`](../../../Resources/Audio/_WG/Vehicles/sound_vehicles_humvee_horn.ogg)
- [`Resources/Audio/_WG/Vehicles/tank_driving.ogg`](../../../Resources/Audio/_WG/Vehicles/tank_driving.ogg)
- [`Resources/Audio/_WG/Vehicles/weapons/autocannon_fire.ogg`](../../../Resources/Audio/_WG/Vehicles/weapons/autocannon_fire.ogg)
- [`Resources/Audio/_WG/Vehicles/weapons/autocannon_fire_old.ogg`](../../../Resources/Audio/_WG/Vehicles/weapons/autocannon_fire_old.ogg)
- [`Resources/Audio/_WG/Vehicles/weapons/cannon_distant1.ogg`](../../../Resources/Audio/_WG/Vehicles/weapons/cannon_distant1.ogg)
- [`Resources/Audio/_WG/Vehicles/weapons/cannon_distant2.ogg`](../../../Resources/Audio/_WG/Vehicles/weapons/cannon_distant2.ogg)
- [`Resources/Audio/_WG/Vehicles/weapons/cannon_fire1.ogg`](../../../Resources/Audio/_WG/Vehicles/weapons/cannon_fire1.ogg)
- [`Resources/Audio/_WG/Vehicles/weapons/cannon_fire2.ogg`](../../../Resources/Audio/_WG/Vehicles/weapons/cannon_fire2.ogg)
- [`Resources/Audio/_WG/Vehicles/weapons/dual_autocannon_fire.ogg`](../../../Resources/Audio/_WG/Vehicles/weapons/dual_autocannon_fire.ogg)
- [`Resources/Audio/_WG/Vehicles/weapons/minigun_loop.ogg`](../../../Resources/Audio/_WG/Vehicles/weapons/minigun_loop.ogg)
- [`Resources/Audio/_WG/Vehicles/weapons/minigun_select.ogg`](../../../Resources/Audio/_WG/Vehicles/weapons/minigun_select.ogg)
- [`Resources/Audio/_WG/Vehicles/weapons/minigun_start.ogg`](../../../Resources/Audio/_WG/Vehicles/weapons/minigun_start.ogg)
- [`Resources/Audio/_WG/Vehicles/weapons/minigun_stop.ogg`](../../../Resources/Audio/_WG/Vehicles/weapons/minigun_stop.ogg)
- [`Resources/Audio/_WG/Vehicles/weapons/smokelauncher_fire.ogg`](../../../Resources/Audio/_WG/Vehicles/weapons/smokelauncher_fire.ogg)
- [`Resources/Audio/_WG/Vehicles/weapons/sound_weapons_humvee_cannon.ogg`](../../../Resources/Audio/_WG/Vehicles/weapons/sound_weapons_humvee_cannon.ogg)

### Maps

- [`Resources/Maps/_WG/Vehicles/Interiors/apc_command_interior.yml`](../../../Resources/Maps/_WG/Vehicles/Interiors/apc_command_interior.yml)
- [`Resources/Maps/_WG/Vehicles/Interiors/apc_medical_interior.yml`](../../../Resources/Maps/_WG/Vehicles/Interiors/apc_medical_interior.yml)
- [`Resources/Maps/_WG/Vehicles/Interiors/apc_transport_interior.yml`](../../../Resources/Maps/_WG/Vehicles/Interiors/apc_transport_interior.yml)
- [`Resources/Maps/_WG/Vehicles/Interiors/box_van_interior.yml`](../../../Resources/Maps/_WG/Vehicles/Interiors/box_van_interior.yml)
- [`Resources/Maps/_WG/Vehicles/Interiors/cmu_ambulance.yml`](../../../Resources/Maps/_WG/Vehicles/Interiors/cmu_ambulance.yml)
- [`Resources/Maps/_WG/Vehicles/Interiors/cmu_arv.yml`](../../../Resources/Maps/_WG/Vehicles/Interiors/cmu_arv.yml)
- [`Resources/Maps/_WG/Vehicles/Interiors/cmu_copmonosupron.yml`](../../../Resources/Maps/_WG/Vehicles/Interiors/cmu_copmonosupron.yml)
- [`Resources/Maps/_WG/Vehicles/Interiors/cmu_paddywagonvanempty.yml`](../../../Resources/Maps/_WG/Vehicles/Interiors/cmu_paddywagonvanempty.yml)
- [`Resources/Maps/_WG/Vehicles/Interiors/cmu_truck_interior.yml`](../../../Resources/Maps/_WG/Vehicles/Interiors/cmu_truck_interior.yml)
- [`Resources/Maps/_WG/Vehicles/Interiors/cmu_van_interior.yml`](../../../Resources/Maps/_WG/Vehicles/Interiors/cmu_van_interior.yml)
- [`Resources/Maps/_WG/Vehicles/Interiors/humvee_arc_interior.yml`](../../../Resources/Maps/_WG/Vehicles/Interiors/humvee_arc_interior.yml)
- [`Resources/Maps/_WG/Vehicles/Interiors/humvee_interior.yml`](../../../Resources/Maps/_WG/Vehicles/Interiors/humvee_interior.yml)
- [`Resources/Maps/_WG/Vehicles/Interiors/humvee_medical_interior.yml`](../../../Resources/Maps/_WG/Vehicles/Interiors/humvee_medical_interior.yml)
- [`Resources/Maps/_WG/Vehicles/Interiors/humvee_transport_interior.yml`](../../../Resources/Maps/_WG/Vehicles/Interiors/humvee_transport_interior.yml)
- [`Resources/Maps/_WG/Vehicles/Interiors/pizza_van_interior.yml`](../../../Resources/Maps/_WG/Vehicles/Interiors/pizza_van_interior.yml)
- [`Resources/Maps/_WG/Vehicles/Interiors/spp_apc_interior.yml`](../../../Resources/Maps/_WG/Vehicles/Interiors/spp_apc_interior.yml)
- [`Resources/Maps/_WG/Vehicles/Interiors/spp_tank_command_interior.yml`](../../../Resources/Maps/_WG/Vehicles/Interiors/spp_tank_command_interior.yml)
- [`Resources/Maps/_WG/Vehicles/Interiors/spp_tank_interior.yml`](../../../Resources/Maps/_WG/Vehicles/Interiors/spp_tank_interior.yml)
- [`Resources/Maps/_WG/Vehicles/Interiors/spp_van_armed_interior.yml`](../../../Resources/Maps/_WG/Vehicles/Interiors/spp_van_armed_interior.yml)
- [`Resources/Maps/_WG/Vehicles/Interiors/spp_van_interior.yml`](../../../Resources/Maps/_WG/Vehicles/Interiors/spp_van_interior.yml)
- [`Resources/Maps/_WG/Vehicles/Interiors/spp_van_logistics_interior.yml`](../../../Resources/Maps/_WG/Vehicles/Interiors/spp_van_logistics_interior.yml)
- [`Resources/Maps/_WG/Vehicles/Interiors/spp_van_medical_interior.yml`](../../../Resources/Maps/_WG/Vehicles/Interiors/spp_van_medical_interior.yml)
- [`Resources/Maps/_WG/Vehicles/Interiors/spp_van_prisoner_interior.yml`](../../../Resources/Maps/_WG/Vehicles/Interiors/spp_van_prisoner_interior.yml)
- [`Resources/Maps/_WG/Vehicles/Interiors/tank_interior.yml`](../../../Resources/Maps/_WG/Vehicles/Interiors/tank_interior.yml)
- [`Resources/Maps/_WG/Vehicles/Interiors/van_interior.yml`](../../../Resources/Maps/_WG/Vehicles/Interiors/van_interior.yml)
- [`Resources/Maps/_WG/Vehicles/Interiors/wg_test_interior.yml`](../../../Resources/Maps/_WG/Vehicles/Interiors/wg_test_interior.yml)

### Tools

- [`Tools/_WG/Vehicles/asset_files.yml`](../../../Tools/_WG/Vehicles/asset_files.yml)
- [`Tools/_WG/Vehicles/copy_assets.py`](../../../Tools/_WG/Vehicles/copy_assets.py)
- [`Tools/_WG/Vehicles/import_files.yml`](../../../Tools/_WG/Vehicles/import_files.yml)
- [`Tools/_WG/Vehicles/interior_map_mapping.yml`](../../../Tools/_WG/Vehicles/interior_map_mapping.yml)
- [`Tools/_WG/Vehicles/source_paths.py`](../../../Tools/_WG/Vehicles/source_paths.py)
- [`Tools/_WG/Vehicles/test_copy_assets.py`](../../../Tools/_WG/Vehicles/test_copy_assets.py)
- [`Tools/_WG/Vehicles/test_source_paths.py`](../../../Tools/_WG/Vehicles/test_source_paths.py)

### Docs

- [`Docs/_WG/Vehicles/ammo.md`](../../../Docs/_WG/Vehicles/ammo.md)
- [`Docs/_WG/Vehicles/armed.md`](../../../Docs/_WG/Vehicles/armed.md)
- [`Docs/_WG/Vehicles/assets.md`](../../../Docs/_WG/Vehicles/assets.md)
- [`Docs/_WG/Vehicles/bison.md`](../../../Docs/_WG/Vehicles/bison.md)
- [`Docs/_WG/Vehicles/cmu-civilian.md`](../../../Docs/_WG/Vehicles/cmu-civilian.md)
- [`Docs/_WG/Vehicles/cmu-military.md`](../../../Docs/_WG/Vehicles/cmu-military.md)
- [`Docs/_WG/Vehicles/core-features.md`](../../../Docs/_WG/Vehicles/core-features.md)
- [`Docs/_WG/Vehicles/crushing.md`](../../../Docs/_WG/Vehicles/crushing.md)
- [`Docs/_WG/Vehicles/design.md`](../../../Docs/_WG/Vehicles/design.md)
- [`Docs/_WG/Vehicles/falling.md`](../../../Docs/_WG/Vehicles/falling.md)
- [`Docs/_WG/Vehicles/hardpoints.md`](../../../Docs/_WG/Vehicles/hardpoints.md)
- [`Docs/_WG/Vehicles/interiors.md`](../../../Docs/_WG/Vehicles/interiors.md)
- [`Docs/_WG/Vehicles/port-manifest.md`](../../../Docs/_WG/Vehicles/port-manifest.md)
- [`Docs/_WG/Vehicles/rosters.md`](../../../Docs/_WG/Vehicles/rosters.md)
- [`Docs/_WG/Vehicles/safety.md`](../../../Docs/_WG/Vehicles/safety.md)
- [`Docs/_WG/Vehicles/weapons.md`](../../../Docs/_WG/Vehicles/weapons.md)

## Non-modular edits

- [`Content.Client/Eye/EyeLerpingSystem.cs`](../../../Content.Client/Eye/EyeLerpingSystem.cs): an eye watching something on another map turns with the grid under what it watches
- [`Content.Client/Gameplay/GameplayStateBase.cs`](../../../Content.Client/Gameplay/GameplayStateBase.cs)
  - the sprite fade system can ask for clickables without the click-through rule, so it still sees cabin roofs
  - passes the flag on
  - takes the click-through flag of the overload above
  - a click passes through the cabin roof or wall the player stands inside
- [`Content.Client/Shuttles/UI/ShuttleNavControl.xaml.cs`](../../../Content.Client/Shuttles/UI/ShuttleNavControl.xaml.cs): a vehicle scanner marks the vehicle and its position.
- [`Content.Client/Sprite/SpriteFadeSystem.cs`](../../../Content.Client/Sprite/SpriteFadeSystem.cs): roofs the player stands under still fade
- [`Content.Client/UserInterface/Systems/Actions/ActionUIController.cs`](../../../Content.Client/UserInterface/Systems/Actions/ActionUIController.cs): Keep panel-only vehicle controls out of the action hotbar.
- [`Content.Client/Vehicle/VehicleSystem.cs`](../../../Content.Client/Vehicle/VehicleSystem.cs)
  - the shared buckle handlers set the rider's view; client-only changes leaked into the
  - the shared buckle handlers set the rider's view
- [`Content.Client/Weapons/Ranged/Systems/GunSystem.cs`](../../../Content.Client/Weapons/Ranged/Systems/GunSystem.cs)
  - an operator on another map aims relative to the grid under the gun, which is on the map the cursor is over
  - a mounted gun's flash follows the gun at its muzzle, not an operator on another map
  - at the muzzle of a mounted gun
- [`Content.IntegrationTests/Pair/TestPair.cs`](../../../Content.IntegrationTests/Pair/TestPair.cs): records the events the vehicle mover raises
- [`Content.Server/_NF/Shipyard/Systems/ShipyardSystem.Consoles.cs`](../../_NF/Shipyard/Systems/ShipyardSystem.Consoles.cs): people inside a parked vehicle stand on its interior map, not under the hull.
- [`Content.Server/Chat/Systems/ChatSystem.cs`](../../Chat/Systems/ChatSystem.cs)
  - a listener may see the speech bubble on another entity
  - bubbleSource in place of source
  - BubbleSource, the entity this listener sees the bubble on
- [`Content.Server/NPC/HTN/PrimitiveTasks/Operators/MoveToOperator.cs`](../../NPC/HTN/PrimitiveTasks/Operators/MoveToOperator.cs)
  - melee movement stops at the hull while the plan keeps the entity as its target.
  - compare the actual approach point.
  - paths to a vehicle end at its surface.
  - follow the moving hull.
- [`Content.Server/NPC/Pathfinding/PathfindingSystem.Grid.cs`](../../NPC/Pathfinding/PathfindingSystem.Grid.cs)
  - a vehicle leaving a chunk frees the tiles its hull blocked there
  - a vehicle blocks every tile under its hull
- [`Content.Server/NPC/Systems/NPCCombatSystem.Melee.cs`](../../NPC/Systems/NPCCombatSystem.Melee.cs): a vehicle is in reach once its hull is.
- [`Content.Server/NPC/Systems/NPCUtilitySystem.cs`](../../NPC/Systems/NPCUtilitySystem.cs): an occupied vehicle is a live target.
- [`Content.Server/Radio/EntitySystems/RadioSystem.cs`](../../Radio/EntitySystems/RadioSystem.cs)
  - a vehicle's cabin is a map of its own, so its radios work from where the hull is
  - range is measured from the hull for radios in a cabin
- [`Content.Server/Shuttles/Systems/RadarConsoleSystem.cs`](../../Shuttles/Systems/RadarConsoleSystem.cs)
  - carried in or out of a vehicle.
  - needed for MapUidChangedEvent.
  - a vehicle's scanner looks out from the vehicle, not from the seat inside it.
- [`Content.Server/Shuttles/Systems/ShuttleSystem.Impact.cs`](../../Shuttles/Systems/ShuttleSystem.Impact.cs): a hull hitting a vehicle hurts it more
- [`Content.Shared/Physics/CollisionGroup.cs`](../../../Content.Shared/Physics/CollisionGroup.cs): ground vehicle fixtures and vehicle blockers
- [`Content.Shared/Vehicle/SharedVehicleSystem.cs`](../../../Content.Shared/Vehicle/SharedVehicleSystem.cs)
  - the rider's view is set here, not by the client
  - the rider's view leaves the vehicle with them
  - only check for a free hand; a later attempt handler (folded) can still cancel
  - take the hand once the buckle has gone through
  - center the rider's view on the vehicle in networked state, not client-side only
- [`Content.Shared/Weapons/Ranged/Systems/SharedGunSystem.cs`](../../../Content.Shared/Weapons/Ranged/Systems/SharedGunSystem.cs)
  - the origin is settled before the event so handlers can move it and the target
  - a refused vehicle shot leaves no cooldown
  - shoot from and at what the handlers settled on
  - handlers can rewrite the shot's origin and target, or refuse it without a cooldown
- [`Resources/Prototypes/_Mono/Entities/Clothing/AmmoLoader/ammo_loader.yml`](../../../Resources/Prototypes/_Mono/Entities/Clothing/AmmoLoader/ammo_loader.yml): full name, the bare one suffix-matches VehicleAmmoLoaderBoundUserInterface
- [`Resources/Prototypes/_NF/Entities/Clothing/Wallet/base_wallet.yml`](../../../Resources/Prototypes/_NF/Entities/Clothing/Wallet/base_wallet.yml): driving liscences go in wallets

<!-- WOLFGATE-GENERATED END -->
