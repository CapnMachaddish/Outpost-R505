# Numob

Numob runs the behaviour trees for mobs, ship crews and civilian workers. For a small working example, spawn
`WGMobCivilian` and an anchored `WGCivilianDesk` on the same grid. `MobWorkBoardSystem` assigns desk visits through
the shared job tree. Use `numob <uid>` to inspect the worker's orders, assignment and break status.

Fully cuffed mobs stop work and can take cover. Reavers protest when a player drags them. On release the mob
resumes its usual tree. `MobVendorSystem` limits errands to free, authorized refreshments or useful medicine.
A missed pickup pauses that mob's vending errands for two minutes.

The admin spawn menu includes `WGTimidGoat`, `WGPatternDragon`, `WGPatternKing` and `WGRouteCleaner`. The
[guide](../../../Docs/_WG/Numob/README.md#trying-the-examples) covers their traits, phases, action timing and patrol
routes. Use `numob <uid> why` to inspect the planner, failed routes and encounter timing. Domain-specific families
live in each module's prototype folder.

A mob with `Numob` runs its family's root task, by default
`WGNumobCompound`, and gets its behaviour from that family's traits in `Resources/Prototypes/_WG/Numob`: cover,
flanking, fire in turns, holding fire when an ally is in the line, kits and reloading, morale, packs, herds and barks.
`wg.npc.numob_convert` (on by default, the kill switch) converts simple mobs of a family marked `convert` as they
spawn. `wg.npc.numob` defaults to on and is read at spawn. Families with `always` (including Crew and Traders) run even when it is off. A mob's
family is picked again when its factions change (`NpcFactionsChangedEvent`). Admins read a mob with `numob <uid>`
and the `wg.npc.numob_overlay` client cvar. The guide and glossary are in `Docs/_WG/Numob/README.md`.

Needs (`mob_needs.yml`, `MobNeedSystem`): a need such as opening a dead door, mending, rebuilding, putting out a fire
or refuelling lists its means by what a thing does (components, tool qualities, a reagent the target reacts to), never
by name. `TryMeet` picks the cheapest the mob can have: carried, or fetched from loose items, bags, lockers or a fallen
ally, at its cost plus the walk. Steering and crew jobs ask it directly. A mob with the `SolvesNeeds` trait can post a
need and fetch for it (`WGNumobNeedCompound`).

The `Intelligent` trait bundles the decision framework, and each part is a trait of its own: `SolvesNeeds`,
`KnowsSelf` (`MobSelfSystem`: what its body and gear let it do now, read by `MobCanPrecondition` and by
`IMobJob.Requires`), `KnowsPlaces` (`MobRoomsSystem`: rooms and doors of its home grid, so near means near by the way
it would walk) and `HasDrives` (`MobDrivesComponent`: jobs within a category are weighed by priority, urgency,
confidence, preference and distance, with a margin before it drops the one it is on). Families list it themselves.
All of it is server only.

`MobSensesSystem` holds the one `GunShotEvent` subscription on guns and raises
`MobGunHeardEvent` broadcast, which the Remade director listens to, since only one system may subscribe to it.
`MobAimSystem` counts bursts and paces semi-auto fire on `MobFiredEvent` so a refused shot costs no trigger delay.
The `Aims` trait gives ordinary humanoids 4–7 shots per burst with independently rolled 0.25–0.6 second pauses.
Crew use their effective skill. Only the last ammunition reserve shortens bursts to their minimum.

Fauna projectile abilities, such as a puker's long shot, go through `FaunaShotAttemptEvent` (`Content.Server/_WG/Fauna`),
which numob cancels when an ally is in the line. Animals and humanoids stay off hazard tiles (the `mobHazardSet`
prototype, harmful air, and tiles where a mob was just hurt by its surroundings), walk off one they stand in and roll
out a fire. Their paths go round hazards through the opt-in `PathFlags.AvoidHazards`, which no other NPC sets.
Humanoids with `MobWindowCare` don't shoot, grenade or smash a window with air on one side and vacuum on the other,
unless they are under attack. Suicidal mobs turn it off. Steering asks it through a marked block in
`NPCSteeringSystem.Obstacles.cs`. That block also makes an NPC smash obstacles with the melee weapon it
holds.

Developers edit the trees and family roots in the local editor `Tools/_WG/Numob/editor/serve.py`, which also opens
every other module's HTN trees. The errand nodes (`HTN/PrimitiveTasks/Operators/Errands`, `MobErrandSystem`: find a
thing, pick it up, use it on something, sit, vend, eat, wait) are for any NPC. Ship crews build their breaks and
tidying from them. Directors and other systems command
an HTN mob through `MobCommandSystem` (move, retreat, hold, follow, attack, stand down), each command with an issuer
and an optional time limit, if its root carries the command branches (`TakesCommands`). Roots read it with
`MobCommandPrecondition`. A mob's knowledge of hostiles is its senses' `Known`. Other modules tell it of one only
through `MobSensesSystem.Report`, and judge its candidates through the broadcast `MobJudgeHostileEvent` on a mob with
`MobRules` (Engage, Hold or Ignore, the strictest wins). Families also feud through `hostileTo`, `alliedWith` and
`spares`. Ship crews are numob mobs of the `Crew` family on their own root, fighting through the shared
`WGNumobCombatCompound`, with numob's draw and holster, overwatch, EVA, calm treatment, ally aid and rally retreat.
Killable traders are the `Traders` family, run off by numob's wary and morale states. Aerumna's wild xenonids are
the `WildXenonids` family: with `TakesHosts` (`MobHostSystem`, job `TakeHost`) a xeno drags a downed host to the
nearest grown egg and lets go beside it, and never fights a nested host. Points a mob remembers are stored
relative to the grid under them (`NumobSystem.Anchor`), so they move and turn with a ship without any per-tick update.

Traits add branches to the root's slot compounds (`WGNumobSlotReflex`, `Combat`, `Duty`, `Idle`) through their
`slots`, filled by `MobTraitSlotSystem`, so a module adds behaviour without editing the root. Death keeps a mob's
traits and raises `MobStandDownEvent`. `MobTraitsRemovedEvent` and `MobActivatedEvent` tell modules when a brain is
taken off or woken. Gun questions (has a gun, clear shot, firing band, distance) are `MobCombatSystem`'s. Jobs
(`IMobJob`), claims (`MobErrandSystem`) and the work board's breaks are shared by mobs, crews and civilians.

Distant idle mobs sleep by default. Off-screen chores continue at a reduced rate, and combat and emergencies
keep mobs fully awake. Set `wg.npc.numob_idle_mode` to `lowpower` to keep idle patrols moving. The planner
shares branch checkpoints until a write so looking through nested alternatives costs fewer dictionary copies.

Use `numobcrew board` to try boarding, `numobcrew fight` to watch two crews and `numobcrew clear` to remove
the test ships. These ships use the same `Crew` family, jobs and boarding rules as a regular encounter.
`numob stats` reports planning and combat counts. `numob barks` reports speech and skipped lines.

TheSlapper's [Wolfgate #1072 update](https://github.com/VanguardControl/Wolfgate/pull/1072/commits/3b3e223db3d4d83f378a1d59b15a100d9d25b685)
adds the arena revision, specialist families, aid, supply searches, routines, combat changes and diagnostics.
TheSlapper's follow-up commits [08f8004](https://github.com/VanguardControl/Wolfgate/commit/08f8004c4684b3119980133a5437b74dc1403e9f)
and [63c55ce](https://github.com/VanguardControl/Wolfgate/commit/63c55ceb234241876c691e89bd6fbb45e9a203f2)
add crew relief at the shuttle console, mob needs and pathfinding changes. Both updates are AGPL-3.0 and add no art or audio.

Ported from the `numob` branch of Wayfarer (wayfarer-14) by TheSlapper. The branch was never published, so it has no
source commit or PR. Code AGPL-3.0, no assets.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Numob/ActiveMeleeFootworkComponent.cs`](ActiveMeleeFootworkComponent.cs)
- [`Content.Server/_WG/Numob/HTN/IMobStroll.cs`](HTN/IMobStroll.cs)
- [`Content.Server/_WG/Numob/HTN/MobPlan.cs`](HTN/MobPlan.cs)
- [`Content.Server/_WG/Numob/HTN/MobTargetUnclaimedCon.cs`](HTN/MobTargetUnclaimedCon.cs)
- [`Content.Server/_WG/Numob/HTN/NumobBlackboard.cs`](HTN/NumobBlackboard.cs)
- [`Content.Server/_WG/Numob/HTN/NumobKey.cs`](HTN/NumobKey.cs)
- [`Content.Server/_WG/Numob/HTN/NumobRequires.cs`](HTN/NumobRequires.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobAdvanceAllowedPrecondition.cs`](HTN/Preconditions/MobAdvanceAllowedPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobAidPrecondition.cs`](HTN/Preconditions/MobAidPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobAlertLevelPrecondition.cs`](HTN/Preconditions/MobAlertLevelPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobAmmoPrecondition.cs`](HTN/Preconditions/MobAmmoPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobBeingTreatedPrecondition.cs`](HTN/Preconditions/MobBeingTreatedPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobBlockPrecondition.cs`](HTN/Preconditions/MobBlockPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobCanPrecondition.cs`](HTN/Preconditions/MobCanPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobChancePrecondition.cs`](HTN/Preconditions/MobChancePrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobCommandPrecondition.cs`](HTN/Preconditions/MobCommandPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobCrewHuntsPrecondition.cs`](HTN/Preconditions/MobCrewHuntsPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobDormantPrecondition.cs`](HTN/Preconditions/MobDormantPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobDrawnPrecondition.cs`](HTN/Preconditions/MobDrawnPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobEvaGearPrecondition.cs`](HTN/Preconditions/MobEvaGearPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobFireBlockedPrecondition.cs`](HTN/Preconditions/MobFireBlockedPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobGunReadyPrecondition.cs`](HTN/Preconditions/MobGunReadyPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobHasComponentPrecondition.cs`](HTN/Preconditions/MobHasComponentPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobHasGunPrecondition.cs`](HTN/Preconditions/MobHasGunPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobHasSlotPrecondition.cs`](HTN/Preconditions/MobHasSlotPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobHauntPrecondition.cs`](HTN/Preconditions/MobHauntPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobHoldingPrecondition.cs`](HTN/Preconditions/MobHoldingPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobHostileClosePrecondition.cs`](HTN/Preconditions/MobHostileClosePrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobHostilePointBlankPrecondition.cs`](HTN/Preconditions/MobHostilePointBlankPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobHurtPrecondition.cs`](HTN/Preconditions/MobHurtPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobInContactPrecondition.cs`](HTN/Preconditions/MobInContactPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobInHazardPrecondition.cs`](HTN/Preconditions/MobInHazardPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobJobPrecondition.cs`](HTN/Preconditions/MobJobPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobLurkPrecondition.cs`](HTN/Preconditions/MobLurkPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobMayFightPrecondition.cs`](HTN/Preconditions/MobMayFightPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobMayTreatPrecondition.cs`](HTN/Preconditions/MobMayTreatPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobMeleeAllowedPrecondition.cs`](HTN/Preconditions/MobMeleeAllowedPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobMercyPrecondition.cs`](HTN/Preconditions/MobMercyPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobMoralePrecondition.cs`](HTN/Preconditions/MobMoralePrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobNeedPrecondition.cs`](HTN/Preconditions/MobNeedPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobNeedsCoverPrecondition.cs`](HTN/Preconditions/MobNeedsCoverPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobOffDutyPrecondition.cs`](HTN/Preconditions/MobOffDutyPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobOnGuardPrecondition.cs`](HTN/Preconditions/MobOnGuardPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobOriginalRootPrecondition.cs`](HTN/Preconditions/MobOriginalRootPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobPackPrecondition.cs`](HTN/Preconditions/MobPackPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobRallyPrecondition.cs`](HTN/Preconditions/MobRallyPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobRefillPrecondition.cs`](HTN/Preconditions/MobRefillPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobReloadPrecondition.cs`](HTN/Preconditions/MobReloadPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobRoutinePrecondition.cs`](HTN/Preconditions/MobRoutinePrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobSearchPrecondition.cs`](HTN/Preconditions/MobSearchPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobSquadOrderPrecondition.cs`](HTN/Preconditions/MobSquadOrderPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobSquadRolePrecondition.cs`](HTN/Preconditions/MobSquadRolePrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobTargetHiddenPrecondition.cs`](HTN/Preconditions/MobTargetHiddenPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobTargetInReachPrecondition.cs`](HTN/Preconditions/MobTargetInReachPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobTargetVisiblePrecondition.cs`](HTN/Preconditions/MobTargetVisiblePrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobThreatWeaponPrecondition.cs`](HTN/Preconditions/MobThreatWeaponPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobThrowAidPrecondition.cs`](HTN/Preconditions/MobThrowAidPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobTraitPrecondition.cs`](HTN/Preconditions/MobTraitPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobUnarmedPrecondition.cs`](HTN/Preconditions/MobUnarmedPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobUnderFirePrecondition.cs`](HTN/Preconditions/MobUnderFirePrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobUnreachableHostilePrecondition.cs`](HTN/Preconditions/MobUnreachableHostilePrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobWaitingPrecondition.cs`](HTN/Preconditions/MobWaitingPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/MobWaryPrecondition.cs`](HTN/Preconditions/MobWaryPrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/Preconditions/TargetReachablePrecondition.cs`](HTN/Preconditions/TargetReachablePrecondition.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/Errands/MobClaimOperator.cs`](HTN/PrimitiveTasks/Operators/Errands/MobClaimOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/Errands/MobConsumeOperator.cs`](HTN/PrimitiveTasks/Operators/Errands/MobConsumeOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/Errands/MobDisposeMealOperator.cs`](HTN/PrimitiveTasks/Operators/Errands/MobDisposeMealOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/Errands/MobFindEntityOperator.cs`](HTN/PrimitiveTasks/Operators/Errands/MobFindEntityOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/Errands/MobFindOperator.cs`](HTN/PrimitiveTasks/Operators/Errands/MobFindOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/Errands/MobFindSeatOperator.cs`](HTN/PrimitiveTasks/Operators/Errands/MobFindSeatOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/Errands/MobFindVendorOperator.cs`](HTN/PrimitiveTasks/Operators/Errands/MobFindVendorOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/Errands/MobSitOperator.cs`](HTN/PrimitiveTasks/Operators/Errands/MobSitOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/Errands/MobUseOnOperator.cs`](HTN/PrimitiveTasks/Operators/Errands/MobUseOnOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/Errands/MobVendOperator.cs`](HTN/PrimitiveTasks/Operators/Errands/MobVendOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/Errands/MobWaitOperator.cs`](HTN/PrimitiveTasks/Operators/Errands/MobWaitOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MeleeFootworkOperator.cs`](HTN/PrimitiveTasks/Operators/MeleeFootworkOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobClaimAdvanceOperator.cs`](HTN/PrimitiveTasks/Operators/MobClaimAdvanceOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobConjureTreatOperator.cs`](HTN/PrimitiveTasks/Operators/MobConjureTreatOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobCowerOperator.cs`](HTN/PrimitiveTasks/Operators/MobCowerOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobDrawWeaponOperator.cs`](HTN/PrimitiveTasks/Operators/MobDrawWeaponOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobEndBreakOperator.cs`](HTN/PrimitiveTasks/Operators/MobEndBreakOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobEquipOperator.cs`](HTN/PrimitiveTasks/Operators/MobEquipOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobFidgetOperator.cs`](HTN/PrimitiveTasks/Operators/MobFidgetOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobFindAidOperator.cs`](HTN/PrimitiveTasks/Operators/MobFindAidOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobFindAmmoOperator.cs`](HTN/PrimitiveTasks/Operators/MobFindAmmoOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobFindEvaOperator.cs`](HTN/PrimitiveTasks/Operators/MobFindEvaOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobFindForNeedOperator.cs`](HTN/PrimitiveTasks/Operators/MobFindForNeedOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobFindItemBaseOperator.cs`](HTN/PrimitiveTasks/Operators/MobFindItemBaseOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobFindItemOperator.cs`](HTN/PrimitiveTasks/Operators/MobFindItemOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobFindLootOperator.cs`](HTN/PrimitiveTasks/Operators/MobFindLootOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobFindMercyOperator.cs`](HTN/PrimitiveTasks/Operators/MobFindMercyOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobFindPlaceOperator.cs`](HTN/PrimitiveTasks/Operators/MobFindPlaceOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobFindRestockOperator.cs`](HTN/PrimitiveTasks/Operators/MobFindRestockOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobFindThrowAidOperator.cs`](HTN/PrimitiveTasks/Operators/MobFindThrowAidOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobFireMoveOperator.cs`](HTN/PrimitiveTasks/Operators/MobFireMoveOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobFreeOperator.cs`](HTN/PrimitiveTasks/Operators/MobFreeOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobGiveUpOperator.cs`](HTN/PrimitiveTasks/Operators/MobGiveUpOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobGrenadeOperator.cs`](HTN/PrimitiveTasks/Operators/MobGrenadeOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobHoldOnFailOperator.cs`](HTN/PrimitiveTasks/Operators/MobHoldOnFailOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobHolsterWeaponOperator.cs`](HTN/PrimitiveTasks/Operators/MobHolsterWeaponOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobInjectSelfOperator.cs`](HTN/PrimitiveTasks/Operators/MobInjectSelfOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobJobFilterOperator.cs`](HTN/PrimitiveTasks/Operators/MobJobFilterOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobJobStepOperator.cs`](HTN/PrimitiveTasks/Operators/MobJobStepOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobJoinSearchOperator.cs`](HTN/PrimitiveTasks/Operators/MobJoinSearchOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobLootOperator.cs`](HTN/PrimitiveTasks/Operators/MobLootOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobNeedMetOperator.cs`](HTN/PrimitiveTasks/Operators/MobNeedMetOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobOperator.cs`](HTN/PrimitiveTasks/Operators/MobOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobOverwatchOperator.cs`](HTN/PrimitiveTasks/Operators/MobOverwatchOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobPatternOperator.cs`](HTN/PrimitiveTasks/Operators/MobPatternOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobPickTargetOperator.cs`](HTN/PrimitiveTasks/Operators/MobPickTargetOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobRefillOperator.cs`](HTN/PrimitiveTasks/Operators/MobRefillOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobReloadOperator.cs`](HTN/PrimitiveTasks/Operators/MobReloadOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobResistFireOperator.cs`](HTN/PrimitiveTasks/Operators/MobResistFireOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobShadowOperator.cs`](HTN/PrimitiveTasks/Operators/MobShadowOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobStandFireOperator.cs`](HTN/PrimitiveTasks/Operators/MobStandFireOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobStandOperator.cs`](HTN/PrimitiveTasks/Operators/MobStandOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobStashOperator.cs`](HTN/PrimitiveTasks/Operators/MobStashOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobStowGunOperator.cs`](HTN/PrimitiveTasks/Operators/MobStowGunOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobStowSpareOperator.cs`](HTN/PrimitiveTasks/Operators/MobStowSpareOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobSubdueOperator.cs`](HTN/PrimitiveTasks/Operators/MobSubdueOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobSuppressOperator.cs`](HTN/PrimitiveTasks/Operators/MobSuppressOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobTakeItemOperator.cs`](HTN/PrimitiveTasks/Operators/MobTakeItemOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobTakeSlotOperator.cs`](HTN/PrimitiveTasks/Operators/MobTakeSlotOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobThrowAidOperator.cs`](HTN/PrimitiveTasks/Operators/MobThrowAidOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobTreatOperator.cs`](HTN/PrimitiveTasks/Operators/MobTreatOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobUseInHandOperator.cs`](HTN/PrimitiveTasks/Operators/MobUseInHandOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobUseSpotOperator.cs`](HTN/PrimitiveTasks/Operators/MobUseSpotOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/MobWaitSlotOperator.cs`](HTN/PrimitiveTasks/Operators/MobWaitSlotOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/Points/MobArriveOperator.cs`](HTN/PrimitiveTasks/Operators/Points/MobArriveOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/Points/MobCoverPointOperator.cs`](HTN/PrimitiveTasks/Operators/Points/MobCoverPointOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/Points/MobFaceOperator.cs`](HTN/PrimitiveTasks/Operators/Points/MobFaceOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/Points/MobPickAdvanceOperator.cs`](HTN/PrimitiveTasks/Operators/Points/MobPickAdvanceOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/Points/MobPickBlockOperator.cs`](HTN/PrimitiveTasks/Operators/Points/MobPickBlockOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/Points/MobPickBoltOperator.cs`](HTN/PrimitiveTasks/Operators/Points/MobPickBoltOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/Points/MobPickCommandPointOperator.cs`](HTN/PrimitiveTasks/Operators/Points/MobPickCommandPointOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/Points/MobPickCoverExitOperator.cs`](HTN/PrimitiveTasks/Operators/Points/MobPickCoverExitOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/Points/MobPickEscapeOperator.cs`](HTN/PrimitiveTasks/Operators/Points/MobPickEscapeOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/Points/MobPickHauntOperator.cs`](HTN/PrimitiveTasks/Operators/Points/MobPickHauntOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/Points/MobPickHomeOperator.cs`](HTN/PrimitiveTasks/Operators/Points/MobPickHomeOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/Points/MobPickInvestigateOperator.cs`](HTN/PrimitiveTasks/Operators/Points/MobPickInvestigateOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/Points/MobPickJobGoalOperator.cs`](HTN/PrimitiveTasks/Operators/Points/MobPickJobGoalOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/Points/MobPickLurkOperator.cs`](HTN/PrimitiveTasks/Operators/Points/MobPickLurkOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/Points/MobPickPatrolOperator.cs`](HTN/PrimitiveTasks/Operators/Points/MobPickPatrolOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/Points/MobPickRallyPlaceOperator.cs`](HTN/PrimitiveTasks/Operators/Points/MobPickRallyPlaceOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/Points/MobPickRegroupOperator.cs`](HTN/PrimitiveTasks/Operators/Points/MobPickRegroupOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/Points/MobPickSearchOperator.cs`](HTN/PrimitiveTasks/Operators/Points/MobPickSearchOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/Points/MobPickShadowOperator.cs`](HTN/PrimitiveTasks/Operators/Points/MobPickShadowOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/Points/MobPickWanderOperator.cs`](HTN/PrimitiveTasks/Operators/Points/MobPickWanderOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/Points/MobPointOperator.cs`](HTN/PrimitiveTasks/Operators/Points/MobPointOperator.cs)
- [`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/Points/MobRouteOperator.cs`](HTN/PrimitiveTasks/Operators/Points/MobRouteOperator.cs)
- [`Content.Server/_WG/Numob/HTNPlanFailedComponent.cs`](HTNPlanFailedComponent.cs)
- [`Content.Server/_WG/Numob/HTNSystem.PlanFailure.cs`](HTNSystem.PlanFailure.cs)
- [`Content.Server/_WG/Numob/HTNSystem.PlanTrace.cs`](HTNSystem.PlanTrace.cs)
- [`Content.Server/_WG/Numob/MeleeFootworkSystem.cs`](MeleeFootworkSystem.cs)
- [`Content.Server/_WG/Numob/MobAggroComponent.cs`](MobAggroComponent.cs)
- [`Content.Server/_WG/Numob/MobAggroSystem.cs`](MobAggroSystem.cs)
- [`Content.Server/_WG/Numob/MobAidComponent.cs`](MobAidComponent.cs)
- [`Content.Server/_WG/Numob/MobAidSystem.cs`](MobAidSystem.cs)
- [`Content.Server/_WG/Numob/MobAimComponent.cs`](MobAimComponent.cs)
- [`Content.Server/_WG/Numob/MobAimSystem.cs`](MobAimSystem.cs)
- [`Content.Server/_WG/Numob/MobAreaComponent.cs`](MobAreaComponent.cs)
- [`Content.Server/_WG/Numob/MobAreaMarkerComponent.cs`](MobAreaMarkerComponent.cs)
- [`Content.Server/_WG/Numob/MobAreaSystem.cs`](MobAreaSystem.cs)
- [`Content.Server/_WG/Numob/MobArmedGrenadeComponent.cs`](MobArmedGrenadeComponent.cs)
- [`Content.Server/_WG/Numob/MobArmouryComponent.cs`](MobArmouryComponent.cs)
- [`Content.Server/_WG/Numob/MobBarkComponent.cs`](MobBarkComponent.cs)
- [`Content.Server/_WG/Numob/MobBarkSystem.cs`](MobBarkSystem.cs)
- [`Content.Server/_WG/Numob/MobBarkSystem.Lines.cs`](MobBarkSystem.Lines.cs)
- [`Content.Server/_WG/Numob/MobBarkSystem.Stats.cs`](MobBarkSystem.Stats.cs)
- [`Content.Server/_WG/Numob/MobCapabilitiesComponent.cs`](MobCapabilitiesComponent.cs)
- [`Content.Server/_WG/Numob/MobCombatSystem.cs`](MobCombatSystem.cs)
- [`Content.Server/_WG/Numob/MobCommandComponent.cs`](MobCommandComponent.cs)
- [`Content.Server/_WG/Numob/MobCommandSystem.cs`](MobCommandSystem.cs)
- [`Content.Server/_WG/Numob/MobCommsComponent.cs`](MobCommsComponent.cs)
- [`Content.Server/_WG/Numob/MobCommsSystem.cs`](MobCommsSystem.cs)
- [`Content.Server/_WG/Numob/MobCoverComponent.cs`](MobCoverComponent.cs)
- [`Content.Server/_WG/Numob/MobCoverSystem.cs`](MobCoverSystem.cs)
- [`Content.Server/_WG/Numob/MobDifficultyComponent.cs`](MobDifficultyComponent.cs)
- [`Content.Server/_WG/Numob/MobDoorSystem.cs`](MobDoorSystem.cs)
- [`Content.Server/_WG/Numob/MobDoorUseComponent.cs`](MobDoorUseComponent.cs)
- [`Content.Server/_WG/Numob/MobDormantComponent.cs`](MobDormantComponent.cs)
- [`Content.Server/_WG/Numob/MobDormantSystem.cs`](MobDormantSystem.cs)
- [`Content.Server/_WG/Numob/MobDrivesComponent.cs`](MobDrivesComponent.cs)
- [`Content.Server/_WG/Numob/MobEngageRangeComponent.cs`](MobEngageRangeComponent.cs)
- [`Content.Server/_WG/Numob/MobErrandSystem.cs`](MobErrandSystem.cs)
- [`Content.Server/_WG/Numob/MobEvaComponent.cs`](MobEvaComponent.cs)
- [`Content.Server/_WG/Numob/MobEvaGearComponent.cs`](MobEvaGearComponent.cs)
- [`Content.Server/_WG/Numob/MobEvaGearSystem.cs`](MobEvaGearSystem.cs)
- [`Content.Server/_WG/Numob/MobEvaSystem.cs`](MobEvaSystem.cs)
- [`Content.Server/_WG/Numob/MobEvaSystem.Job.cs`](MobEvaSystem.Job.cs)
- [`Content.Server/_WG/Numob/MobFamilyPrototype.cs`](MobFamilyPrototype.cs)
- [`Content.Server/_WG/Numob/MobFamilySystem.cs`](MobFamilySystem.cs)
- [`Content.Server/_WG/Numob/MobFlankComponent.cs`](MobFlankComponent.cs)
- [`Content.Server/_WG/Numob/MobGrenadeComponent.cs`](MobGrenadeComponent.cs)
- [`Content.Server/_WG/Numob/MobGrenadeEvents.cs`](MobGrenadeEvents.cs)
- [`Content.Server/_WG/Numob/MobGrenadeSystem.cs`](MobGrenadeSystem.cs)
- [`Content.Server/_WG/Numob/MobGroupContactEvent.cs`](MobGroupContactEvent.cs)
- [`Content.Server/_WG/Numob/MobGroupState.cs`](MobGroupState.cs)
- [`Content.Server/_WG/Numob/MobGroupSystem.cs`](MobGroupSystem.cs)
- [`Content.Server/_WG/Numob/MobGunHeardEvent.cs`](MobGunHeardEvent.cs)
- [`Content.Server/_WG/Numob/MobHauntComponent.cs`](MobHauntComponent.cs)
- [`Content.Server/_WG/Numob/MobHazardComponent.cs`](MobHazardComponent.cs)
- [`Content.Server/_WG/Numob/MobHazardSetPrototype.cs`](MobHazardSetPrototype.cs)
- [`Content.Server/_WG/Numob/MobHazardSystem.cs`](MobHazardSystem.cs)
- [`Content.Server/_WG/Numob/MobHazardSystem.Explosives.cs`](MobHazardSystem.Explosives.cs)
- [`Content.Server/_WG/Numob/MobHeavyAttackComponent.cs`](MobHeavyAttackComponent.cs)
- [`Content.Server/_WG/Numob/MobHeavyAttackSystem.cs`](MobHeavyAttackSystem.cs)
- [`Content.Server/_WG/Numob/MobHerdComponent.cs`](MobHerdComponent.cs)
- [`Content.Server/_WG/Numob/MobHiveComponent.cs`](MobHiveComponent.cs)
- [`Content.Server/_WG/Numob/MobHiveSystem.cs`](MobHiveSystem.cs)
- [`Content.Server/_WG/Numob/MobHiveWorkComponent.cs`](MobHiveWorkComponent.cs)
- [`Content.Server/_WG/Numob/MobHiveWorkSystem.cs`](MobHiveWorkSystem.cs)
- [`Content.Server/_WG/Numob/MobHostSystem.cs`](MobHostSystem.cs)
- [`Content.Server/_WG/Numob/MobInventoryComponent.cs`](MobInventoryComponent.cs)
- [`Content.Server/_WG/Numob/MobInventorySystem.Ammo.cs`](MobInventorySystem.Ammo.cs)
- [`Content.Server/_WG/Numob/MobInventorySystem.cs`](MobInventorySystem.cs)
- [`Content.Server/_WG/Numob/MobInventorySystem.Draw.cs`](MobInventorySystem.Draw.cs)
- [`Content.Server/_WG/Numob/MobInventorySystem.Guns.cs`](MobInventorySystem.Guns.cs)
- [`Content.Server/_WG/Numob/MobInventorySystem.Hands.cs`](MobInventorySystem.Hands.cs)
- [`Content.Server/_WG/Numob/MobInventorySystem.Kit.cs`](MobInventorySystem.Kit.cs)
- [`Content.Server/_WG/Numob/MobInventorySystem.Reload.cs`](MobInventorySystem.Reload.cs)
- [`Content.Server/_WG/Numob/MobItemUseComponent.cs`](MobItemUseComponent.cs)
- [`Content.Server/_WG/Numob/MobItemUseSystem.cs`](MobItemUseSystem.cs)
- [`Content.Server/_WG/Numob/MobJobSystem.cs`](MobJobSystem.cs)
- [`Content.Server/_WG/Numob/MobKeepDistanceComponent.cs`](MobKeepDistanceComponent.cs)
- [`Content.Server/_WG/Numob/MobLeaderComponent.cs`](MobLeaderComponent.cs)
- [`Content.Server/_WG/Numob/MobLeashComponent.cs`](MobLeashComponent.cs)
- [`Content.Server/_WG/Numob/MobLightsComponent.cs`](MobLightsComponent.cs)
- [`Content.Server/_WG/Numob/MobLightsSystem.cs`](MobLightsSystem.cs)
- [`Content.Server/_WG/Numob/MobLootComponent.cs`](MobLootComponent.cs)
- [`Content.Server/_WG/Numob/MobLootSystem.cs`](MobLootSystem.cs)
- [`Content.Server/_WG/Numob/MobLurkComponent.cs`](MobLurkComponent.cs)
- [`Content.Server/_WG/Numob/MobLurkSystem.cs`](MobLurkSystem.cs)
- [`Content.Server/_WG/Numob/MobMeleeFootworkComponent.cs`](MobMeleeFootworkComponent.cs)
- [`Content.Server/_WG/Numob/MobMeleeReactComponent.cs`](MobMeleeReactComponent.cs)
- [`Content.Server/_WG/Numob/MobMeleeReactSystem.cs`](MobMeleeReactSystem.cs)
- [`Content.Server/_WG/Numob/MobMemoryComponent.cs`](MobMemoryComponent.cs)
- [`Content.Server/_WG/Numob/MobMemorySystem.cs`](MobMemorySystem.cs)
- [`Content.Server/_WG/Numob/MobMercyComponent.cs`](MobMercyComponent.cs)
- [`Content.Server/_WG/Numob/MobMercySystem.cs`](MobMercySystem.cs)
- [`Content.Server/_WG/Numob/MobMoraleComponent.cs`](MobMoraleComponent.cs)
- [`Content.Server/_WG/Numob/MobMoraleSystem.cs`](MobMoraleSystem.cs)
- [`Content.Server/_WG/Numob/MobNavigationSystem.cs`](MobNavigationSystem.cs)
- [`Content.Server/_WG/Numob/MobNeedPrototype.cs`](MobNeedPrototype.cs)
- [`Content.Server/_WG/Numob/MobNeedsComponent.cs`](MobNeedsComponent.cs)
- [`Content.Server/_WG/Numob/MobNeedSystem.cs`](MobNeedSystem.cs)
- [`Content.Server/_WG/Numob/MobOfferSystem.cs`](MobOfferSystem.cs)
- [`Content.Server/_WG/Numob/MobOrdersSystem.cs`](MobOrdersSystem.cs)
- [`Content.Server/_WG/Numob/MobOverwatchComponent.cs`](MobOverwatchComponent.cs)
- [`Content.Server/_WG/Numob/MobOverwatchSystem.cs`](MobOverwatchSystem.cs)
- [`Content.Server/_WG/Numob/MobPackComponent.cs`](MobPackComponent.cs)
- [`Content.Server/_WG/Numob/MobPackSystem.cs`](MobPackSystem.cs)
- [`Content.Server/_WG/Numob/MobPathCostSystem.cs`](MobPathCostSystem.cs)
- [`Content.Server/_WG/Numob/MobPatrolComponent.cs`](MobPatrolComponent.cs)
- [`Content.Server/_WG/Numob/MobPatrolEvents.cs`](MobPatrolEvents.cs)
- [`Content.Server/_WG/Numob/MobPatrolSystem.cs`](MobPatrolSystem.cs)
- [`Content.Server/_WG/Numob/MobPatternComponent.cs`](MobPatternComponent.cs)
- [`Content.Server/_WG/Numob/MobPatternSystem.cs`](MobPatternSystem.cs)
- [`Content.Server/_WG/Numob/MobPlaceComponent.cs`](MobPlaceComponent.cs)
- [`Content.Server/_WG/Numob/MobPlaceKindPrototype.cs`](MobPlaceKindPrototype.cs)
- [`Content.Server/_WG/Numob/MobPlacesSystem.cs`](MobPlacesSystem.cs)
- [`Content.Server/_WG/Numob/MobPlayerActionsComponent.cs`](MobPlayerActionsComponent.cs)
- [`Content.Server/_WG/Numob/MobPlayerActionsSystem.cs`](MobPlayerActionsSystem.cs)
- [`Content.Server/_WG/Numob/MobPullBackComponent.cs`](MobPullBackComponent.cs)
- [`Content.Server/_WG/Numob/MobPullBackSystem.cs`](MobPullBackSystem.cs)
- [`Content.Server/_WG/Numob/MobRescueComponent.cs`](MobRescueComponent.cs)
- [`Content.Server/_WG/Numob/MobRescueSystem.cs`](MobRescueSystem.cs)
- [`Content.Server/_WG/Numob/MobRetaliateEvent.cs`](MobRetaliateEvent.cs)
- [`Content.Server/_WG/Numob/MobRoomSenseComponent.cs`](MobRoomSenseComponent.cs)
- [`Content.Server/_WG/Numob/MobRoomsSystem.cs`](MobRoomsSystem.cs)
- [`Content.Server/_WG/Numob/MobRoutineComponent.cs`](MobRoutineComponent.cs)
- [`Content.Server/_WG/Numob/MobRoutineSystem.cs`](MobRoutineSystem.cs)
- [`Content.Server/_WG/Numob/MobRulesComponent.cs`](MobRulesComponent.cs)
- [`Content.Server/_WG/Numob/MobSearchComponent.cs`](MobSearchComponent.cs)
- [`Content.Server/_WG/Numob/MobSearchSystem.cs`](MobSearchSystem.cs)
- [`Content.Server/_WG/Numob/MobSelfComponent.cs`](MobSelfComponent.cs)
- [`Content.Server/_WG/Numob/MobSelfSystem.cs`](MobSelfSystem.cs)
- [`Content.Server/_WG/Numob/MobSensesComponent.cs`](MobSensesComponent.cs)
- [`Content.Server/_WG/Numob/MobSensesSystem.Alerts.cs`](MobSensesSystem.Alerts.cs)
- [`Content.Server/_WG/Numob/MobSensesSystem.Contacts.cs`](MobSensesSystem.Contacts.cs)
- [`Content.Server/_WG/Numob/MobSensesSystem.cs`](MobSensesSystem.cs)
- [`Content.Server/_WG/Numob/MobSensesSystem.Finds.cs`](MobSensesSystem.Finds.cs)
- [`Content.Server/_WG/Numob/MobSensesSystem.FireLine.cs`](MobSensesSystem.FireLine.cs)
- [`Content.Server/_WG/Numob/MobSensesSystem.Perception.cs`](MobSensesSystem.Perception.cs)
- [`Content.Server/_WG/Numob/MobSensesSystem.Refresh.cs`](MobSensesSystem.Refresh.cs)
- [`Content.Server/_WG/Numob/MobSensesSystem.Stimuli.cs`](MobSensesSystem.Stimuli.cs)
- [`Content.Server/_WG/Numob/MobSpareSystem.cs`](MobSpareSystem.cs)
- [`Content.Server/_WG/Numob/MobSpotSystem.cs`](MobSpotSystem.cs)
- [`Content.Server/_WG/Numob/MobSquadComponent.cs`](MobSquadComponent.cs)
- [`Content.Server/_WG/Numob/MobSquadSystem.cs`](MobSquadSystem.cs)
- [`Content.Server/_WG/Numob/MobSquadSystem.Groups.cs`](MobSquadSystem.Groups.cs)
- [`Content.Server/_WG/Numob/MobSquadSystem.Orders.cs`](MobSquadSystem.Orders.cs)
- [`Content.Server/_WG/Numob/MobSquadSystem.Rally.cs`](MobSquadSystem.Rally.cs)
- [`Content.Server/_WG/Numob/MobStatusEffectsComponent.cs`](MobStatusEffectsComponent.cs)
- [`Content.Server/_WG/Numob/MobStatusEffectsSystem.cs`](MobStatusEffectsSystem.cs)
- [`Content.Server/_WG/Numob/MobSupplySystem.cs`](MobSupplySystem.cs)
- [`Content.Server/_WG/Numob/MobTacticsSystem.Cover.cs`](MobTacticsSystem.Cover.cs)
- [`Content.Server/_WG/Numob/MobTacticsSystem.cs`](MobTacticsSystem.cs)
- [`Content.Server/_WG/Numob/MobTakesHostsComponent.cs`](MobTakesHostsComponent.cs)
- [`Content.Server/_WG/Numob/MobTameComponent.cs`](MobTameComponent.cs)
- [`Content.Server/_WG/Numob/MobTraitPrototype.cs`](MobTraitPrototype.cs)
- [`Content.Server/_WG/Numob/MobTraitSlotSystem.cs`](MobTraitSlotSystem.cs)
- [`Content.Server/_WG/Numob/MobTreatProgress.cs`](MobTreatProgress.cs)
- [`Content.Server/_WG/Numob/MobUtilityConsideration.cs`](MobUtilityConsideration.cs)
- [`Content.Server/_WG/Numob/MobVendorSystem.cs`](MobVendorSystem.cs)
- [`Content.Server/_WG/Numob/MobWaryComponent.cs`](MobWaryComponent.cs)
- [`Content.Server/_WG/Numob/MobWarySystem.cs`](MobWarySystem.cs)
- [`Content.Server/_WG/Numob/MobWeaponKitPrototype.cs`](MobWeaponKitPrototype.cs)
- [`Content.Server/_WG/Numob/MobWindowCareComponent.cs`](MobWindowCareComponent.cs)
- [`Content.Server/_WG/Numob/MobWindowCareSystem.cs`](MobWindowCareSystem.cs)
- [`Content.Server/_WG/Numob/MobWorkBoardSystem.cs`](MobWorkBoardSystem.cs)
- [`Content.Server/_WG/Numob/MobWorkOutputComponent.cs`](MobWorkOutputComponent.cs)
- [`Content.Server/_WG/Numob/MobWorkOutputSystem.cs`](MobWorkOutputSystem.cs)
- [`Content.Server/_WG/Numob/NPCBlackboard.Checkpoint.cs`](NPCBlackboard.Checkpoint.cs)
- [`Content.Server/_WG/Numob/NPCCombatSystem.Numob.cs`](NPCCombatSystem.Numob.cs)
- [`Content.Server/_WG/Numob/NPCRetaliationSystem.Numob.cs`](NPCRetaliationSystem.Numob.cs)
- [`Content.Server/_WG/Numob/NPCStayAwakeEvent.cs`](NPCStayAwakeEvent.cs)
- [`Content.Server/_WG/Numob/NPCSystem.Sleep.cs`](NPCSystem.Sleep.cs)
- [`Content.Server/_WG/Numob/NumobCommand.cs`](NumobCommand.cs)
- [`Content.Server/_WG/Numob/NumobComponent.cs`](NumobComponent.cs)
- [`Content.Server/_WG/Numob/NumobConvertMapComponent.cs`](NumobConvertMapComponent.cs)
- [`Content.Server/_WG/Numob/NumobDebugSystem.cs`](NumobDebugSystem.cs)
- [`Content.Server/_WG/Numob/NumobDemoCommand.cs`](NumobDemoCommand.cs)
- [`Content.Server/_WG/Numob/NumobEvents.cs`](NumobEvents.cs)
- [`Content.Server/_WG/Numob/NumobRequirementsSystem.cs`](NumobRequirementsSystem.cs)
- [`Content.Server/_WG/Numob/NumobRequirementsSystem.Jobs.cs`](NumobRequirementsSystem.Jobs.cs)
- [`Content.Server/_WG/Numob/NumobSystem.Allies.cs`](NumobSystem.Allies.cs)
- [`Content.Server/_WG/Numob/NumobSystem.cs`](NumobSystem.cs)
- [`Content.Server/_WG/Numob/NumobSystem.Difficulty.cs`](NumobSystem.Difficulty.cs)
- [`Content.Server/_WG/Numob/NumobSystem.Hurt.cs`](NumobSystem.Hurt.cs)
- [`Content.Server/_WG/Numob/NumobSystem.Metrics.cs`](NumobSystem.Metrics.cs)
- [`Content.Server/_WG/Numob/NumobSystem.Points.cs`](NumobSystem.Points.cs)
- [`Content.Server/_WG/Numob/NumobSystem.Restraints.cs`](NumobSystem.Restraints.cs)
- [`Content.Server/_WG/Numob/NumobSystem.Sleep.cs`](NumobSystem.Sleep.cs)
- [`Content.Server/_WG/Numob/NumobSystem.Stand.cs`](NumobSystem.Stand.cs)
- [`Content.Server/_WG/Numob/NumobSystem.Trace.cs`](NumobSystem.Trace.cs)
- [`Content.Server/_WG/Numob/NumobSystem.WalkTrace.cs`](NumobSystem.WalkTrace.cs)
- [`Content.Server/_WG/Numob/PathfindingSystem.Hazards.cs`](PathfindingSystem.Hazards.cs)
- [`Content.Server/_WG/Numob/PathfindingSystem.Navmesh.cs`](PathfindingSystem.Navmesh.cs)
- [`Content.Server/_WG/Numob/Ship/MobSpaceMoveSystem.cs`](Ship/MobSpaceMoveSystem.cs)
- [`Content.Server/_WG/Numob/Ship/NumobCrewCommand.cs`](Ship/NumobCrewCommand.cs)
- [`Content.Server/_WG/Numob/Ship/NumobCrewTestComponent.cs`](Ship/NumobCrewTestComponent.cs)
- [`Content.Server/_WG/Numob/Steering/NPCSteeringSystem.Access.cs`](Steering/NPCSteeringSystem.Access.cs)
- [`Content.Server/_WG/Numob/Steering/NPCSteeringSystem.Hazard.cs`](Steering/NPCSteeringSystem.Hazard.cs)
- [`Content.Server/_WG/Numob/Steering/NPCSteeringSystem.Numob.cs`](Steering/NPCSteeringSystem.Numob.cs)
- [`Content.Server/_WG/Numob/Steering/NPCSteeringSystem.Pace.cs`](Steering/NPCSteeringSystem.Pace.cs)
- [`Content.Server/_WG/Numob/Steering/NPCSteeringSystem.Shove.cs`](Steering/NPCSteeringSystem.Shove.cs)
- [`Content.Server/_WG/Numob/Steering/NPCSteeringSystem.Unstick.cs`](Steering/NPCSteeringSystem.Unstick.cs)
- [`Content.Server/_WG/Numob/Steering/NPCSteeringSystem.Walk.cs`](Steering/NPCSteeringSystem.Walk.cs)
- [`Content.Server/_WG/Numob/Steering/PathfindingSystem.Shove.cs`](Steering/PathfindingSystem.Shove.cs)

### Shared

- [`Content.Shared/_WG/Numob/MobFootstepEvent.cs`](../../../Content.Shared/_WG/Numob/MobFootstepEvent.cs)
- [`Content.Shared/_WG/Numob/MobMoraleSignalComponent.cs`](../../../Content.Shared/_WG/Numob/MobMoraleSignalComponent.cs)
- [`Content.Shared/_WG/Numob/NpcFactionsChangedEvent.cs`](../../../Content.Shared/_WG/Numob/NpcFactionsChangedEvent.cs)
- [`Content.Shared/_WG/Numob/NumobDebugEvents.cs`](../../../Content.Shared/_WG/Numob/NumobDebugEvents.cs)

### Client

- [`Content.Client/_WG/Numob/MobMoraleIconSystem.cs`](../../../Content.Client/_WG/Numob/MobMoraleIconSystem.cs)
- [`Content.Client/_WG/Numob/NumobDebugOverlay.cs`](../../../Content.Client/_WG/Numob/NumobDebugOverlay.cs)
- [`Content.Client/_WG/Numob/NumobDebugSystem.cs`](../../../Content.Client/_WG/Numob/NumobDebugSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Numob/MobAggroTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/MobAggroTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/MobCommandTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/MobCommandTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/MobJobGoalTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/MobJobGoalTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/MobJobTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/MobJobTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/NumobAnchorTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/NumobAnchorTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/NumobArbitrationTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/NumobArbitrationTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/NumobBehaviourTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/NumobBehaviourTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/NumobCommsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/NumobCommsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/NumobCoverTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/NumobCoverTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/NumobDryGunTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/NumobDryGunTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/NumobErrandTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/NumobErrandTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/NumobEvaBreathTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/NumobEvaBreathTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/NumobEvaGearTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/NumobEvaGearTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/NumobFamilyTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/NumobFamilyTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/NumobGeneralTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/NumobGeneralTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/NumobGrenadeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/NumobGrenadeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/NumobGroupTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/NumobGroupTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/NumobGrudgeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/NumobGrudgeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/NumobHazardTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/NumobHazardTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/NumobHiveTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/NumobHiveTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/NumobIdleCostTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/NumobIdleCostTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/NumobItemsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/NumobItemsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/NumobJobBoardTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/NumobJobBoardTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/NumobLifecycleTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/NumobLifecycleTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/NumobLiveEditTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/NumobLiveEditTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/NumobLoadProfileTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/NumobLoadProfileTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/NumobMapTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/NumobMapTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/NumobMoraleTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/NumobMoraleTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/NumobPatternTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/NumobPatternTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/NumobReachTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/NumobReachTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/NumobRejoinTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/NumobRejoinTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/NumobSchemaTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/NumobSchemaTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/NumobSensesTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/NumobSensesTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/NumobSingleBrainTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/NumobSingleBrainTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/NumobSquadTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/NumobSquadTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/NumobTestKit.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/NumobTestKit.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/NumobTraitSlotTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/NumobTraitSlotTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/NumobTreeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/NumobTreeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/NumobWindowCareTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/NumobWindowCareTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Numob/NumobWorkTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Numob/NumobWorkTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Numob/civilians.yml`](../../../Resources/Prototypes/_WG/Numob/civilians.yml)
- [`Resources/Prototypes/_WG/Numob/family_roots.yml`](../../../Resources/Prototypes/_WG/Numob/family_roots.yml)
- [`Resources/Prototypes/_WG/Numob/mob_areas.yml`](../../../Resources/Prototypes/_WG/Numob/mob_areas.yml)
- [`Resources/Prototypes/_WG/Numob/mob_difficulty.yml`](../../../Resources/Prototypes/_WG/Numob/mob_difficulty.yml)
- [`Resources/Prototypes/_WG/Numob/mob_families.yml`](../../../Resources/Prototypes/_WG/Numob/mob_families.yml)
- [`Resources/Prototypes/_WG/Numob/mob_hazards.yml`](../../../Resources/Prototypes/_WG/Numob/mob_hazards.yml)
- [`Resources/Prototypes/_WG/Numob/mob_kits.yml`](../../../Resources/Prototypes/_WG/Numob/mob_kits.yml)
- [`Resources/Prototypes/_WG/Numob/mob_needs.yml`](../../../Resources/Prototypes/_WG/Numob/mob_needs.yml)
- [`Resources/Prototypes/_WG/Numob/mob_places.yml`](../../../Resources/Prototypes/_WG/Numob/mob_places.yml)
- [`Resources/Prototypes/_WG/Numob/mob_spawners.yml`](../../../Resources/Prototypes/_WG/Numob/mob_spawners.yml)
- [`Resources/Prototypes/_WG/Numob/mob_traits.yml`](../../../Resources/Prototypes/_WG/Numob/mob_traits.yml)
- [`Resources/Prototypes/_WG/Numob/morale_signals.yml`](../../../Resources/Prototypes/_WG/Numob/morale_signals.yml)
- [`Resources/Prototypes/_WG/Numob/numob.yml`](../../../Resources/Prototypes/_WG/Numob/numob.yml)
- [`Resources/Prototypes/_WG/Numob/patterns.yml`](../../../Resources/Prototypes/_WG/Numob/patterns.yml)
- [`Resources/Prototypes/_WG/Numob/shelter.yml`](../../../Resources/Prototypes/_WG/Numob/shelter.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Numob/barks/punk.ftl`](../../../Resources/Locale/en-US/_WG/Numob/barks/punk.ftl)
- [`Resources/Locale/en-US/_WG/Numob/barks/soldier.ftl`](../../../Resources/Locale/en-US/_WG/Numob/barks/soldier.ftl)
- [`Resources/Locale/en-US/_WG/Numob/numob.ftl`](../../../Resources/Locale/en-US/_WG/Numob/numob.ftl)
- [`Resources/Locale/en-US/_WG/Numob/numob_command.ftl`](../../../Resources/Locale/en-US/_WG/Numob/numob_command.ftl)
- [`Resources/Locale/en-US/_WG/Numob/numob_crew.ftl`](../../../Resources/Locale/en-US/_WG/Numob/numob_crew.ftl)
- [`Resources/Locale/en-US/_WG/Numob/numob_demo.ftl`](../../../Resources/Locale/en-US/_WG/Numob/numob_demo.ftl)
- [`Resources/Locale/en-US/_WG/Numob/numob_orders.ftl`](../../../Resources/Locale/en-US/_WG/Numob/numob_orders.ftl)
- [`Resources/Locale/en-US/_WG/Numob/patterns.ftl`](../../../Resources/Locale/en-US/_WG/Numob/patterns.ftl)
- [`Resources/Locale/en-US/_WG/Numob/work.ftl`](../../../Resources/Locale/en-US/_WG/Numob/work.ftl)

### Textures

- [`Resources/Textures/_WG/Numob/morale_icons.rsi/`](../../../Resources/Textures/_WG/Numob/morale_icons.rsi/)
- [`Resources/Textures/_WG/Numob/surrender_figure.rsi/`](../../../Resources/Textures/_WG/Numob/surrender_figure.rsi/)

### Maps

- [`Resources/Maps/_WG/Numob/numob_arena.yml`](../../../Resources/Maps/_WG/Numob/numob_arena.yml)
- [`Resources/Maps/_WG/Numob/numob_demo.yml`](../../../Resources/Maps/_WG/Numob/numob_demo.yml)

### Tools

- [`Tools/_WG/Numob/editor/app.js`](../../../Tools/_WG/Numob/editor/app.js)
- [`Tools/_WG/Numob/editor/editor.css`](../../../Tools/_WG/Numob/editor/editor.css)
- [`Tools/_WG/Numob/editor/index.html`](../../../Tools/_WG/Numob/editor/index.html)
- [`Tools/_WG/Numob/editor/labels.js`](../../../Tools/_WG/Numob/editor/labels.js)
- [`Tools/_WG/Numob/editor/model.js`](../../../Tools/_WG/Numob/editor/model.js)
- [`Tools/_WG/Numob/editor/model.test.mjs`](../../../Tools/_WG/Numob/editor/model.test.mjs)
- [`Tools/_WG/Numob/editor/numob_yaml.py`](../../../Tools/_WG/Numob/editor/numob_yaml.py)
- [`Tools/_WG/Numob/editor/package.json`](../../../Tools/_WG/Numob/editor/package.json)
- [`Tools/_WG/Numob/editor/serve.py`](../../../Tools/_WG/Numob/editor/serve.py)
- [`Tools/_WG/Numob/editor/validate.mjs`](../../../Tools/_WG/Numob/editor/validate.mjs)
- [`Tools/_WG/Numob/numob_nodes.json`](../../../Tools/_WG/Numob/numob_nodes.json)

### Docs

- [`Docs/_WG/Numob/PR_CHECKLIST.md`](../../../Docs/_WG/Numob/PR_CHECKLIST.md)
- [`Docs/_WG/Numob/README.md`](../../../Docs/_WG/Numob/README.md)

## Non-modular edits

- [`.github/workflows/wg-modules.yml`](../../../.github/workflows/wg-modules.yml): fails on any problem the behaviour editor's Problems tab would list
- [`Content.Client/Entry/EntryPoint.cs`](../../../Content.Client/Entry/EntryPoint.cs): numob prototypes are server-only
- [`Content.IntegrationTests/PoolManager.Cvars.cs`](../../../Content.IntegrationTests/PoolManager.Cvars.cs)
  - tests run with numob on
  - tests read the mobs' decision counts
- [`Content.Server/_Onyx/Wounds/WoundHealingSystem.cs`](../../_Onyx/Wounds/WoundHealingSystem.cs): Let an NPC's treatment, of itself or another, resolve a wound apart from its combat aim.
- [`Content.Server/NPC/HTN/HTNPlanJob.cs`](../../NPC/HTN/HTNPlanJob.cs)
  - retain diagnostics and path failures on the planning attempt
  - allocate diagnostics only when requested
  - share unchanged planner state across nested branches
  - opt-in, stop planning once the plan is the running one again
  - retain the rejected primitive before rolling back its branch
  - reset the diagnostic for this primitive
  - remember the primitive condition without repeating it
  - remember the branch condition without repeating it
  - whether the branches taken so far are exactly the running plan's
- [`Content.Server/NPC/HTN/HTNSystem.cs`](../../NPC/HTN/HTNSystem.cs)
  - the NPCs of this update
  - a task can turn something into an NPC, which breaks a running query, so walk a copy.
  - start at "count", so that NPCs left over from the last update come first.
  - log once and back off instead of rethrowing, which ended the loop for every NPC.
  - sibling branches in different subtrees have unrelated priorities
  - higher priority jobs may share an identical branch
  - publish only accepted diagnostics and assignment failures
  - show the captive's current tree in the planner overlay
  - a numob in low energy steps its plan less often
  - the time since its last step
  - tells plan shutdown a step failed, as opposed to a better plan or a forced replan cutting it off
  - a task whose shutdown ended the plan has none to advance
  - limit a fully restrained mob to movement and waiting
  - collect turned-down branches for the numob trace
- [`Content.Server/NPC/NPCBlackboard.cs`](../../NPC/NPCBlackboard.cs)
  - detach a shared planner checkpoint on its first write
  - leave saved planner states intact
  - allocate once per planner snapshot
- [`Content.Server/NPC/Pathfinding/PathfindingSystem.Common.cs`](../../NPC/Pathfinding/PathfindingSystem.Common.cs)
  - a mob that moves in space crosses open space, dearer than floor
  - opt-in paths pay extra for a hazard, a tile where allies died and crowded ground
  - a shut blast door is a wall to paths that know it
  - access-aware NPCs may plan through readers and check permission at the door.
  - a loose crate costs a shove, so shoving NPCs go round it when they can.
- [`Content.Server/NPC/Pathfinding/PathfindingSystem.cs`](../../NPC/Pathfinding/PathfindingSystem.cs)
  - opt-in NPCs try their access before prying doors.
  - opt-in NPCs shove loose crates off their path.
  - opt-in NPCs route round hazards such as lava.
  - opt-in NPCs that move in space path over open space.
  - opt-in NPCs treat a shut blast door as a wall.
- [`Content.Server/NPC/Pathfinding/PathfindingSystem.Grid.cs`](../../NPC/Pathfinding/PathfindingSystem.Grid.cs)
  - anchored hazards such as lava
  - whether only loose crates block this point
  - one solid thing that is not a loose crate rules out shoving
  - a blast door shut is no way through for anyone
  - mark points held only by loose crates; flags carry over between points, this must not
  - a hazard tile keeps its flag on every point, for opt-in routes
  - per-point flags
- [`Content.Server/NPC/Pathfinding/PathFlags.cs`](../../NPC/Pathfinding/PathFlags.cs)
  - a ninth flag, Space
  - can we shove a loose crate out of the way.
  - opt-in, hazard tiles such as lava cost more so the path goes round them.
  - opt-in, a closed door nobody opens by hand, bump or pry (a blast door) is a wall.
  - opt-in, a mob that moves in space may path over open space beside a grid, at a higher cost.
- [`Content.Server/NPC/Systems/NPCCombatSystem.Melee.cs`](../../NPC/Systems/NPCCombatSystem.Melee.cs): a numob in weapon reach swings even when its path is stale or blocked.
- [`Content.Server/NPC/Systems/NPCCombatSystem.Ranged.cs`](../../NPC/Systems/NPCCombatSystem.Ranged.cs)
  - no shooting while Downed, crit, stunned or asleep
  - a turn within the mob's tolerance is not made or sent
  - numob mobs, crew included, miss by MobAim.
- [`Content.Server/NPC/Systems/NPCRetaliationSystem.cs`](../../NPC/Systems/NPCRetaliationSystem.cs): a module may let an attacker off, such as a ship crew its Boss
- [`Content.Server/NPC/Systems/NPCSteeringSystem.Context.cs`](../../NPC/Systems/NPCSteeringSystem.Context.cs)
  - a loose crate on the node is shoved, not walked into
  - compare both bodies for every NPC; the engine helper reads the first fixtures twice.
  - hazard-aware mobs out of a fight hold short of a tile that would hurt them, or arrive there
  - stop blended input while access-aware NPCs settle at an obstacle.
  - stuck mobs stop short of a held spot or step aside, as a repath runs back into the same body
  - a flying mob starts braking once its stop would carry it to the destination
  - a mob stepping aside reaches that tile before a repath
- [`Content.Server/NPC/Systems/NPCSteeringSystem.cs`](../../NPC/Systems/NPCSteeringSystem.cs)
  - trace a walk that ends with no path before it goes
  - the mob may have been walking past a puddle or on a search
  - a mob with no player near holds its course between steers
  - mobs walk past a slippery puddle and on a quiet search
- [`Content.Server/NPC/Systems/NPCSteeringSystem.Obstacles.cs`](../../NPC/Systems/NPCSteeringSystem.Obstacles.cs)
  - bound hands cannot shove crates, open doors or break obstacles
  - shoving NPCs push a loose crate off their path
  - open authorized doors through normal interaction before considering prying.
  - attack with the weapon the component is on, a held one asserted when attacked as the mob
  - mobs with window care don't smash a window that would vent the room
  - attack with the weapon the component is on
  - between two swings the smash is still going, not failed
- [`Content.Server/NPC/Systems/NPCUseActionOnTargetSystem.cs`](../../NPC/Systems/NPCUseActionOnTargetSystem.cs): a blackboard target can disappear between planning and the action tick
- [`Content.Server/NPC/Systems/NPCUtilitySystem.cs`](../../NPC/Systems/NPCUtilitySystem.cs): a module's own considerations score themselves
- [`Content.Shared/Movement/Systems/SharedMoverController.cs`](../../../Content.Shared/Movement/Systems/SharedMoverController.cs): mobs hear sprinting footsteps
- [`Content.Shared/NPC/PathfindingBreadcrumb.cs`](../../../Content.Shared/NPC/PathfindingBreadcrumb.cs)
  - a hazard tile is still open floor, only numob's routes avoid it
  - nothing blocks it but loose crates that can be shoved aside.
  - an anchored hazard such as lava stands here; it costs more only for paths that ask to avoid it.
  - a closed door nobody opens by hand, bump or pry stands here.
- [`Content.Shared/NPC/Systems/NpcFactionSystem.cs`](../../../Content.Shared/NPC/Systems/NpcFactionSystem.cs): lets numob pick a mob's family again when its factions change
- [`Content.Shared/Projectiles/SharedProjectileSystem.cs`](../../../Content.Shared/Projectiles/SharedProjectileSystem.cs): Embedded weapons go away with a terminating map.
- [`Resources/Prototypes/Entities/Structures/Machines/vending_machines.yml`](../../../Resources/Prototypes/Entities/Structures/Machines/vending_machines.yml): a medical store hurt NPCs fetch healing items from
- [`Resources/Prototypes/Entities/Structures/Storage/Closets/Lockers/lockers.yml`](../../../Resources/Prototypes/Entities/Structures/Storage/Closets/Lockers/lockers.yml): an armory NPCs know on their grid

<!-- WOLFGATE-GENERATED END -->
