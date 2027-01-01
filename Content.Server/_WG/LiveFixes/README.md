# LiveFixes

Small fixes for errors reported from the live server, with their regression tests.

A character save that collides with another one, on `IX_job_one_high_priority`, `IX_trait_profile_id_trait_name` or a
row the other save removed, retries once against the rows that save left. `WGProfileRows` keeps one high priority job
per character. Record console filters and a store's starting map are no longer saved, so a ship
copy doesn't fail or point at something outside the ship.

An admin's change to a player's bank balance that fails to save is taken back out of the player's profile, so running the
command again doesn't apply it twice. If an edit saved meanwhile took the failed balance with it, the corrected profile is
saved after it. Moving the ahelp relay to another webhook drops the old channel's message ids: an
open ahelp is posted again in full to the new one.

Cold damage goes through `WGColdDamage`. A cold threshold at or below 0 K (the "immune to cold" mobs) deals no cold
damage, and a NaN or infinite multiplier deals none either; upstream's curve gave NaN for a mob cooled past a negative
threshold, and `FixedPoint2` threw on it in the spawn-all test.

Polymorphs only try to unbuckle seated riders. A polybolt hitting a malformed render in the spawn-all test used to log a missing buckle component.

Errors from the first day of the v295 live logs (2026-11-29):

- A grappling gun whose hook is deleted without an ungrapple, such as one despawning in flight, kept pointing at it, so
  every state sent for the gun failed to resolve the hook. `WGGrapplingHookCleanupSystem` ungrapples it.
- A ship bought at a console whose station keeps no crew records no longer syncs that station's records.
- A drop sent at coordinates on no entity is ignored instead of converted with an error.
- A melee hit that destroys its target no longer flashes the deleted target.
- An admin alert whose source was deleted goes out without a follow link.
- A stranger hit by a shot whose origin is already deleted no longer throws, and Wolfmed's arrest collapse no longer
  asks a body without hands to drop what it holds.
- An NPC's alt-interact fails at once when its planned target was deleted first, instead of interacting with nothing
  (`AltInteractOperator`).
- A revolver round deleted while in its slot is sent to clients as an empty slot (`SharedGunSystem.WGRevolverState`)
  instead of failing to resolve in every state.
- `WGOrphanSolutionSweepSystem` deletes, once a minute, solution entities whose owner is gone. A solution is deleted
  with its owner while it sits in the owner's container; one taken out of it outlived the owner and failed to resolve it
  in every state.
- A gardener deleted before its fruit no longer leaves them pointing at it (`SharedXenoFruitSystem`), and a sold hull's
  copy starts over when something aboard is deleted mid-copy (`WGHullRetireSystem`).
- A polymorph that transfers the inventory, to or from a body with none (a polybolted shark or slime), and its revert
  no longer log an error (`ServerInventorySystem.TransferEntityInventories`). The spawn-all test caught it at random.
- A chameleon disguise forgets the object it copied as that object is deleted (`WGChameleonSourceCleanupSystem`). It
  kept pointing at it, so every state sent for the disguise afterwards, such as to a player walking up to it, failed to
  resolve it. That player's client draws the disguise from the object's prototype, as it did before. A test of the
  projector's sprite fix caught it (9 Dec); it was not seen in the live logs.

`item-text.ftl` names items that didn't say what they are or what limits them: Mono's 90x630mm shell cases (all a
plain "ammo case" at cargo) and the RGB staff, whose spell runs out after 25 lights.

`migration.yml` no longer maps `ClothingHeadHatHoodRad` and `ClothingHeadHelmetVoidParamed` to null. Both exist again,
and the stale entries deleted them from every loaded ship and save, leaving radiation suits without a hood. A suit
loaded without a part it should have gets it back (`ToggleableClothingSystem.Repair.cs`, a tick after startup, once map
init has spawned a new suit's parts), with its toggle action.

Errors from the 8-9 Dec live logs, each thrown every tick or every hit until its cause went away:

- A guided missile whose ship was deleted threw in `FireControlSystem` every tick (894 times in one burst).
- An encounter ship answering fire from a shooter cleanup had just deleted (`WGEncounterZoneSystem.AnswerFire`).
- A thrown item that destroys what it hits no longer flashes, sounds or kicks the camera of the deleted target
  (`DamageOtherOnHitSystem`).
- A cockpit's mining page whose gunnery console was deleted (`WGMiningBeamSystem.GunneryGrid`).

Using the CPR verb again to stop CPR cancelled the do-after and was refused as a duplicate, but `CPRSystem` still
started a new looping CPR sound that nothing stopped. It played on for everyone nearby, through reconnects (reported
13 Dec). The sound now starts only with a do-after, and a rescuer keeps one loop at most.

A mob deleted while standing on something that slips whoever steps off it was knocked down mid-deletion, which threw and
left the deletion half done. `SlipperySystem.TrySlip` ignores it now. The spawn-all test caught it at random (18 Dec).

The `PendingAcks` race and transfer socket fixes that used to sit here as a patch file are now the first commit of the
Lupine engine fork; see `Docs/_WG/Engine/README.md`.

Errors from the 20-22 Dec live logs:

- A saved ship or deposit box keeps no reference to something outside it: `TargetingSnapshotComponent` and
  `StoreRefundComponent` aren't saved, and neither are the grid a vended item came from or an access reader's record
  keys. Saves that hold them still load.
- `WGRevolverRoundCleanupSystem` empties a revolver's chamber when its round is deleted, so the slot isn't saved
  pointing at nothing.
- A reaction always uses up at least 0.01u of each reactant. Bruizine and Fresium use less than a whole unit of some,
  and the last trace rounded to no use at all, so they reacted until the loop limit. Salt at 370 K or more isn't split by
  electrolysis, as it formed again at once.
- A surveillance camera remembers the session behind each viewer (`WGViewerSessions`), so the view ends even when the
  player has left the viewer's body.
- A thirsty body's threshold and decay rate reach its client when they change.
- `WGLoopExceptionTest` and `WGLoggedErrorTest` cover the smaller ones.

Two bodies put into a biomass reclaimer at once: the second do-after started a machine that was already running, which
threw and dropped the other do-afters of that tick (26 Dec, round 558). `BiomassReclaimerSystem.OnDoAfter` checks the
machine and the body again when the do-after ends, and the second one stays in the player's hand with a message.
Upstream does the same since its refactor (space-station-14#46239 by AndrewFenriz, MIT), where the message comes from.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/LiveFixes/ServerPreferencesManager.BankUndo.cs`](ServerPreferencesManager.BankUndo.cs)
- [`Content.Server/_WG/LiveFixes/WGChameleonSourceCleanupSystem.cs`](WGChameleonSourceCleanupSystem.cs)
- [`Content.Server/_WG/LiveFixes/WGColdDamage.cs`](WGColdDamage.cs)
- [`Content.Server/_WG/LiveFixes/WGGrapplingHookCleanupSystem.cs`](WGGrapplingHookCleanupSystem.cs)
- [`Content.Server/_WG/LiveFixes/WGOrphanSolutionSweepSystem.cs`](WGOrphanSolutionSweepSystem.cs)
- [`Content.Server/_WG/LiveFixes/WGProfileRows.cs`](WGProfileRows.cs)
- [`Content.Server/_WG/LiveFixes/WGRevolverRoundCleanupSystem.cs`](WGRevolverRoundCleanupSystem.cs)

### Shared

- [`Content.Shared/_WG/LiveFixes/SharedChameleonProjectorSystem.WGSource.cs`](../../../Content.Shared/_WG/LiveFixes/SharedChameleonProjectorSystem.WGSource.cs)
- [`Content.Shared/_WG/LiveFixes/SharedGunSystem.WGRevolverState.cs`](../../../Content.Shared/_WG/LiveFixes/SharedGunSystem.WGRevolverState.cs)
- [`Content.Shared/_WG/LiveFixes/ToggleableClothingSystem.Repair.cs`](../../../Content.Shared/_WG/LiveFixes/ToggleableClothingSystem.Repair.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/LiveFixes/BankSaveFailureTest.cs`](../../../Content.IntegrationTests/Tests/_WG/LiveFixes/BankSaveFailureTest.cs)
- [`Content.IntegrationTests/Tests/_WG/LiveFixes/BiomassReclaimerBusyTest.cs`](../../../Content.IntegrationTests/Tests/_WG/LiveFixes/BiomassReclaimerBusyTest.cs)
- [`Content.IntegrationTests/Tests/_WG/LiveFixes/CharacterSaveTest.cs`](../../../Content.IntegrationTests/Tests/_WG/LiveFixes/CharacterSaveTest.cs)
- [`Content.IntegrationTests/Tests/_WG/LiveFixes/CprSoundLoopTest.cs`](../../../Content.IntegrationTests/Tests/_WG/LiveFixes/CprSoundLoopTest.cs)
- [`Content.IntegrationTests/Tests/_WG/LiveFixes/PlantAnalyzerFailedScanTest.cs`](../../../Content.IntegrationTests/Tests/_WG/LiveFixes/PlantAnalyzerFailedScanTest.cs)
- [`Content.IntegrationTests/Tests/_WG/LiveFixes/ShipCopySaveTest.cs`](../../../Content.IntegrationTests/Tests/_WG/LiveFixes/ShipCopySaveTest.cs)
- [`Content.IntegrationTests/Tests/_WG/LiveFixes/ToggleableClothingRepairTest.cs`](../../../Content.IntegrationTests/Tests/_WG/LiveFixes/ToggleableClothingRepairTest.cs)
- [`Content.IntegrationTests/Tests/_WG/LiveFixes/WGChameleonSourceCleanupTest.cs`](../../../Content.IntegrationTests/Tests/_WG/LiveFixes/WGChameleonSourceCleanupTest.cs)
- [`Content.IntegrationTests/Tests/_WG/LiveFixes/WGGrapplingHookCleanupTest.cs`](../../../Content.IntegrationTests/Tests/_WG/LiveFixes/WGGrapplingHookCleanupTest.cs)
- [`Content.IntegrationTests/Tests/_WG/LiveFixes/WGHalcyonDisposalsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/LiveFixes/WGHalcyonDisposalsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/LiveFixes/WGLoggedErrorTest.cs`](../../../Content.IntegrationTests/Tests/_WG/LiveFixes/WGLoggedErrorTest.cs)
- [`Content.IntegrationTests/Tests/_WG/LiveFixes/WGLoopExceptionTest.cs`](../../../Content.IntegrationTests/Tests/_WG/LiveFixes/WGLoopExceptionTest.cs)
- [`Content.IntegrationTests/Tests/_WG/LiveFixes/WGOrphanSolutionSweepTest.cs`](../../../Content.IntegrationTests/Tests/_WG/LiveFixes/WGOrphanSolutionSweepTest.cs)
- [`Content.IntegrationTests/Tests/_WG/LiveFixes/WGPolymorphInventoryTest.cs`](../../../Content.IntegrationTests/Tests/_WG/LiveFixes/WGPolymorphInventoryTest.cs)
- [`Content.IntegrationTests/Tests/_WG/LiveFixes/WGPortalLandingTest.cs`](../../../Content.IntegrationTests/Tests/_WG/LiveFixes/WGPortalLandingTest.cs)
- [`Content.IntegrationTests/Tests/_WG/LiveFixes/WGRadioRigTest.cs`](../../../Content.IntegrationTests/Tests/_WG/LiveFixes/WGRadioRigTest.cs)
- [`Content.IntegrationTests/Tests/_WG/LiveFixes/WGReactionLoopTest.cs`](../../../Content.IntegrationTests/Tests/_WG/LiveFixes/WGReactionLoopTest.cs)
- [`Content.IntegrationTests/Tests/_WG/LiveFixes/WGSavedReferenceTest.cs`](../../../Content.IntegrationTests/Tests/_WG/LiveFixes/WGSavedReferenceTest.cs)
- [`Content.IntegrationTests/Tests/_WG/LiveFixes/WGSlipCleanupTest.cs`](../../../Content.IntegrationTests/Tests/_WG/LiveFixes/WGSlipCleanupTest.cs)
- [`Content.IntegrationTests/Tests/_WG/LiveFixes/WGThirstStateTest.cs`](../../../Content.IntegrationTests/Tests/_WG/LiveFixes/WGThirstStateTest.cs)
- [`Content.IntegrationTests/Tests/_WG/LiveFixes/WGWarningAuditTest.cs`](../../../Content.IntegrationTests/Tests/_WG/LiveFixes/WGWarningAuditTest.cs)

### Unit tests

- [`Content.Tests/_WG/LiveFixes/WGColdDamageTest.cs`](../../../Content.Tests/_WG/LiveFixes/WGColdDamageTest.cs)

### Localization

- [`Resources/Locale/en-US/_WG/LiveFixes/item-text.ftl`](../../../Resources/Locale/en-US/_WG/LiveFixes/item-text.ftl)
- [`Resources/Locale/en-US/_WG/LiveFixes/live-fixes.ftl`](../../../Resources/Locale/en-US/_WG/LiveFixes/live-fixes.ftl)

## Non-modular edits

- [`Content.Client/TurretController/TurretControllerBoundUserInterface.cs`](../../../Content.Client/TurretController/TurretControllerBoundUserInterface.cs): without this the window drops the states sent to it, and closing it never reaches the server
- [`Content.Server/_CE/ZLevels/Chat/CEZLevelsSpeakingSystem.cs`](../../_CE/ZLevels/Chat/CEZLevelsSpeakingSystem.cs): the speaker can be deleted with its map before this fires
- [`Content.Server/_EinsteinEngines/Medical/CPR/CPRSystem.cs`](../../_EinsteinEngines/Medical/CPR/CPRSystem.cs): the CPR loop plays only for a do-after that started
- [`Content.Server/_Mono/Botany/PlantAnalyzer/PlantAnalyzerSystem.cs`](../../_Mono/Botany/PlantAnalyzer/PlantAnalyzerSystem.cs)
  - growth stages can't be extracted, so say so instead of failing silently
  - a failed start can still hand out an id, and the analyzer then ignored every later click
- [`Content.Server/_Mono/FireControl/FireControlSystem.TargetGuided.cs`](../../_Mono/FireControl/FireControlSystem.TargetGuided.cs): a deleted shooter threw every tick; was Transform(shooter)
- [`Content.Server/_Mono/Shuttles/Systems/ShuttleConsoleSystem.Autopilot.cs`](../../_Mono/Shuttles/Systems/ShuttleConsoleSystem.Autopilot.cs): the client can still show a map that was just deleted
- [`Content.Server/_Mono/StationEvents/AutoExtendRuleComponent.cs`](../../_Mono/StationEvents/AutoExtendRuleComponent.cs): guards near a vault kept it from ever leaving after its departure warning
- [`Content.Server/_Mono/StationEvents/AutoExtendRuleSystem.cs`](../../_Mono/StationEvents/AutoExtendRuleSystem.cs)
  - extensions are capped
  - a watched grid can be deleted before the rule ends
  - count each extension against the cap
- [`Content.Server/_NF/Commands/BankCommand.cs`](../../_NF/Commands/BankCommand.cs): a save that fails is told to whoever ran the command
- [`Content.Server/_NF/Construction/Components/PartExchangerSystem.cs`](../../_NF/Construction/Components/PartExchangerSystem.cs): into the exchanger; the frame has no storage, so the parts fell on the floor
- [`Content.Server/_NF/Shipyard/Systems/ShipyardSystem.Consoles.cs`](../../_NF/Shipyard/Systems/ShipyardSystem.Consoles.cs): a ship console can stand on a station that keeps no crew records
- [`Content.Server/_NF/StationEvents/Components/BluespaceErrorRuleComponent.cs`](../../_NF/StationEvents/Components/BluespaceErrorRuleComponent.cs): a vault guarded from nearby never left
- [`Content.Server/_NF/StationEvents/Events/BluespaceCargoRule.cs`](../../_NF/StationEvents/Events/BluespaceCargoRule.cs)
  - with no free tile, the grid's own coordinates were on the map and could anchor to another grid
  - pass the map, since terrain with no tracked air reads its mixture from there
  - check every tile before skipping the crate, since random picks can miss a sparse grid
  - the random search's tile checks, for the search of every tile
- [`Content.Server/_NF/StationEvents/Events/BluespaceErrorRule.cs`](../../_NF/StationEvents/Events/BluespaceErrorRule.cs)
  - capped events
  - a grid destroyed in play is normal and must not stop the rest of the cleanup
- [`Content.Server/_NF/StationEvents/EventSystems/LinkedLifecycleGridSystem.cs`](../../_NF/StationEvents/EventSystems/LinkedLifecycleGridSystem.cs): observers and other mobs that can't pull have no puller
- [`Content.Server/Administration/Commands/PlayTimeCommands.cs`](../../Administration/Commands/PlayTimeCommands.cs): this async void command threw unobserved while the player's times were loading
- [`Content.Server/Administration/Systems/BwoinkSystem.cs`](../../Administration/Systems/BwoinkSystem.cs)
  - tells an answer to an earlier webhook setting from the current one's
  - the old webhook's channel and message ids aren't the new one's
  - kept, as the links to an ahelp's embed are built from it
  - an id only counts for the webhook that gave it
  - an id from a webhook that was changed meanwhile isn't kept
- [`Content.Server/Atmos/EntitySystems/AtmosphereSystem.API.cs`](../../Atmos/EntitySystems/AtmosphereSystem.API.cs): a space map has no atmosphere component, and gets space gas below
- [`Content.Server/Chat/Systems/ChatSystem.Emote.cs`](../../Chat/Systems/ChatSystem.Emote.cs): several emotes may share a word, and each body gets the one it can do
- [`Content.Server/Damage/Systems/DamageOtherOnHitSystem.cs`](../../Damage/Systems/DamageOtherOnHitSystem.cs): the hit can destroy the target, and the effects below threw on it
- [`Content.Server/Damage/Systems/ExaminableDamageSystem.cs`](../../Damage/Systems/ExaminableDamageSystem.cs): indestructible scenery has no damage level
- [`Content.Server/Database/ServerDbBase.cs`](../../Database/ServerDbBase.cs)
  - a save that collided with another one retries once on the rows that save left
  - the unique index allows one high priority job, so extra ones save as medium
  - the unique index allows each trait once
- [`Content.Server/Database/UserDbDataManager.cs`](../../Database/UserDbDataManager.cs): a repeat disconnect has nothing left to clean up and shouldn't throw
- [`Content.Server/Explosion/EntitySystems/ExplosionSystem.cs`](../../Explosion/EntitySystems/ExplosionSystem.cs): overrides the shared stub, which did nothing when shared code called it
- [`Content.Server/Explosion/EntitySystems/ExplosionSystem.GridMap.cs`](../../Explosion/EntitySystems/ExplosionSystem.GridMap.cs): a neighbour's change in the same batch may have added this tile already
- [`Content.Server/Explosion/EntitySystems/TriggerSystem.TimedCollide.cs`](../../Explosion/EntitySystems/TriggerSystem.TimedCollide.cs): a trigger can end the contact, such as by moving the collider, which threw here
- [`Content.Server/Inventory/ServerInventorySystem.cs`](../../Inventory/ServerInventorySystem.cs): a polymorph to or from a body with no inventory has nothing to transfer, not an error
- [`Content.Server/Medical/BiomassReclaimer/BiomassReclaimerSystem.cs`](../../Medical/BiomassReclaimer/BiomassReclaimerSystem.cs): another body can have gone in since the do-after began, and a second start threw
- [`Content.Server/NPC/HTN/PrimitiveTasks/Operators/Interactions/AltInteractOperator.cs`](../../NPC/HTN/PrimitiveTasks/Operators/Interactions/AltInteractOperator.cs): the planned target can be eaten or deleted before the NPC reaches it
- [`Content.Server/Nyanotrasen/Abilities/Felinid/FelinidSystem.cs`](../../Nyanotrasen/Abilities/Felinid/FelinidSystem.cs): forgotten first, or losing it from the hand removes the action that is removed below
- [`Content.Server/Polymorph/Systems/PolymorphSystem.cs`](../../Polymorph/Systems/PolymorphSystem.cs): a polybolt can hit a mob without a buckle component
- [`Content.Server/Preferences/Managers/ServerPreferencesManager.cs`](../../Preferences/Managers/ServerPreferencesManager.cs)
  - a failed bank change is no longer in what was read
  - how often the cache was read from the database again
- [`Content.Server/Procedural/DungeonSystem.Rooms.cs`](../../Procedural/DungeonSystem.Rooms.cs): a wall or grille over a tile the room leaves out has nothing to anchor to when the grid has none there
- [`Content.Server/Shuttles/Systems/ShuttleSystem.FasterThanLight.cs`](../../Shuttles/Systems/ShuttleSystem.FasterThanLight.cs): the destination can be deleted during the trip; the arrival then picks another place
- [`Content.Server/Shuttles/Systems/SpaceGarbageSystem.cs`](../../Shuttles/Systems/SpaceGarbageSystem.cs): an earlier handler of the same collision may have deleted either one
- [`Content.Server/StationRecords/Components/GeneralStationRecordConsoleComponent.cs`](../../StationRecords/Components/GeneralStationRecordConsoleComponent.cs): not saved; a set filter has no serializer and failed the ship copy
- [`Content.Server/Store/StoreRefundComponent.cs`](../../Store/StoreRefundComponent.cs): not saved; the store isn't in the save with the item, so there is nothing left to refund to
- [`Content.Server/SurveillanceCamera/Systems/SurveillanceCameraSystem.cs`](../../SurveillanceCamera/Systems/SurveillanceCameraSystem.cs): a player who left the viewer's body took its actor along, and kept the camera's view
- [`Content.Server/Temperature/Systems/TemperatureSystem.cs`](../../Temperature/Systems/TemperatureSystem.cs)
  - a cold threshold at or below 0 K means no cold damage; the curve gave NaN there
  - a NaN or infinite multiplier made FixedPoint2 throw, so it deals no damage
- [`Content.Server/Weapons/Melee/MeleeWeaponSystem.cs`](../../Weapons/Melee/MeleeWeaponSystem.cs): a hit that destroyed its target leaves no entity to flash and no coordinates to send from
- [`Content.Shared/_Mono/VendingMachine/VendingMachinePurchaseComponent.cs`](../../../Content.Shared/_Mono/VendingMachine/VendingMachinePurchaseComponent.cs): not saved, the grid is never in the save with the item; the price below still is
- [`Content.Shared/_Onyx/Targeting/TargetingSnapshotComponent.cs`](../../../Content.Shared/_Onyx/Targeting/TargetingSnapshotComponent.cs): not saved; it belongs to one shot or throw, and its shooter is never in the save
- [`Content.Shared/Access/Components/AccessReaderComponent.cs`](../../../Content.Shared/Access/Components/AccessReaderComponent.cs): not saved; a key names a station of the current round, which is never in the save
- [`Content.Shared/Chemistry/Reaction/ChemicalReactionSystem.cs`](../../../Content.Shared/Chemistry/Reaction/ChemicalReactionSystem.cs)
  - a trace of a reactant that rounded to no use at all reacted again and again
  - name the entity and reagents, since the old message can't identify the reaction loop
- [`Content.Shared/Clothing/EntitySystems/ToggleableClothingSystem.cs`](../../../Content.Shared/Clothing/EntitySystems/ToggleableClothingSystem.cs): restore the hood or helmet a loaded suit lost
- [`Content.Shared/Damage/Components/DamageOnInteractComponent.cs`](../../../Content.Shared/Damage/Components/DamageOnInteractComponent.cs): reactor parts add this in code, and null failed the ship copy
- [`Content.Shared/Disposal/Unit/SharedDisposalUnitSystem.cs`](../../../Content.Shared/Disposal/Unit/SharedDisposalUnitSystem.cs): not every disposal unit has signal ports
- [`Content.Shared/DoAfter/SharedDoAfterSystem.cs`](../../../Content.Shared/DoAfter/SharedDoAfterSystem.cs): a user that can't do this just fails, which isn't an error
- [`Content.Shared/Hands/EntitySystems/SharedHandsSystem.Interactions.cs`](../../../Content.Shared/Hands/EntitySystems/SharedHandsSystem.Interactions.cs): a client can send a drop at coordinates on no entity
- [`Content.Shared/MouseRotator/SharedMouseRotatorSystem.cs`](../../../Content.Shared/MouseRotator/SharedMouseRotatorSystem.cs): a request sent just before the player changed bodies arrives late, which isn't an error
- [`Content.Shared/Nutrition/EntitySystems/ThirstSystem.cs`](../../../Content.Shared/Nutrition/EntitySystems/ThirstSystem.cs): only the thirst itself was marked changed, so the client never got the threshold
- [`Content.Shared/Slippery/SlipperySystem.cs`](../../../Content.Shared/Slippery/SlipperySystem.cs): ending a collision during deletion can no longer add a knockdown to the mob
- [`Content.Shared/Species/Systems/GibActionSystem.cs`](../../../Content.Shared/Species/Systems/GibActionSystem.cs): a later state change tried to remove the old action again
- [`Content.Shared/Station/SharedStationSpawningSystem.cs`](../../../Content.Shared/Station/SharedStationSpawningSystem.cs): a mob deleted during spawn can't take gear
- [`Content.Shared/Store/Components/StoreComponent.cs`](../../../Content.Shared/Store/Components/StoreComponent.cs): not saved; a ship copy can't reference the map it left, and a loaded copy has no refund map
- [`Content.Shared/SurveillanceCamera/Components/SurveillanceCameraComponent.cs`](../../../Content.Shared/SurveillanceCamera/Components/SurveillanceCameraComponent.cs): the player each viewer was seen through, who may have left its body before the view ends
- [`Content.Shared/Teleportation/Systems/SharedPortalSystem.cs`](../../../Content.Shared/Teleportation/Systems/SharedPortalSystem.cs): a spot off the grid belongs to the map, or nothing can find what lands there
- [`Content.Shared/Weapons/Melee/SharedMeleeWeaponSystem.cs`](../../../Content.Shared/Weapons/Melee/SharedMeleeWeaponSystem.cs): a target the blow destroyed has no transform left, and nothing to flash
- [`Content.Shared/Weapons/Misc/SharedGrapplingGunSystem.cs`](../../../Content.Shared/Weapons/Misc/SharedGrapplingGunSystem.cs): the gun can be on another map when its hook lands, as on a ship that has gone to FTL, and no rope spans maps
- [`Content.Shared/Weapons/Ranged/Systems/SharedGunSystem.cs`](../../../Content.Shared/Weapons/Ranged/Systems/SharedGunSystem.cs): what the gun was aimed at can be deleted mid-burst, which ends the burst
- [`Content.Shared/Weapons/Ranged/Systems/SharedGunSystem.Revolver.cs`](../../../Content.Shared/Weapons/Ranged/Systems/SharedGunSystem.Revolver.cs)
  - a round deleted in its slot goes out as empty instead of failing to resolve
  - a round that was gone when the gun was saved loads as an invalid entity
- [`Resources/Maps/_Mono/POI/pdvhelios.yml`](../../../Resources/Maps/_Mono/POI/pdvhelios.yml): Removed saved configurator lists that held invalid entity references.
- [`Resources/migration.yml`](../../../Resources/migration.yml)
  - the radiation hood exists again; this deleted it from every loaded ship and save
  - the paramedic void helmet exists again; this deleted it from every loaded ship and save
- [`Resources/Prototypes/_Mono/Entities/Mobs/NPCs/monolithic.yml`](../../../Resources/Prototypes/_Mono/Entities/Mobs/NPCs/monolithic.yml): Pierce isn't a damage type, so it did nothing
- [`Resources/Prototypes/_Mono/Entities/SpaceArtillery/SpaceArtillery/Missile/mpssm.yml`](../../../Resources/Prototypes/_Mono/Entities/SpaceArtillery/SpaceArtillery/Missile/mpssm.yml): Pierce isn't a damage type, and examining the rocket threw on it
- [`Resources/Prototypes/_NF/Events/nf_bluespace_grids_events.yml`](../../../Resources/Prototypes/_NF/Events/nf_bluespace_grids_events.yml): guards always nearby kept the vault from ever leaving
- [`Resources/Prototypes/_NF/Procedural/dungeon_configs.yml`](../../../Resources/Prototypes/_NF/Procedural/dungeon_configs.yml): NFPlanetBase needs this key, and its junction step was skipped with an error
- [`Resources/Prototypes/Entities/Mobs/Player/guardian.yml`](../../../Resources/Prototypes/Entities/Mobs/Player/guardian.yml): the holoclown has hands and tried actions it couldn't start
- [`Resources/Prototypes/GameRules/variation.yml`](../../../Resources/Prototypes/GameRules/variation.yml): mopping near it set off an explosion nobody had planned
- [`Resources/Prototypes/Nyanotrasen/Entities/Structures/Machines/deep_fryer.yml`](../../../Resources/Prototypes/Nyanotrasen/Entities/Structures/Machines/deep_fryer.yml)
  - the component; SpaceCash is an entity
  - what marks the WebCocoon entity, which is no component
- [`Resources/Prototypes/Recipes/Reactions/chemicals.yml`](../../../Resources/Prototypes/Recipes/Reactions/chemicals.yml)
  - was 100 and 100; one tile of it took limbs off and breached the hull
  - from 370 K sodium and chlorine turn back into salt, so the two never stopped

<!-- WOLFGATE-GENERATED END -->
