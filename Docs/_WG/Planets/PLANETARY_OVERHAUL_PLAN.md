# Wolfgate Holistic Planetary Content & Operations Overhaul — Implementation Plan

> **Purpose:** Self-contained, implementation-ready engineering plan for turning Wolfgate's planets into cohesive, rewarding 30–90 minute gameplay loops by fixing Planetary Contracts & Planet Expeditions, eliminating forced space round-trips, bringing Custom Bounties (`WGWarrants`) planetside (including Carcinoma endgame), and tying Contracts, Expeditions, Warrants, Comms, Caverns, Roads, and Cargo Hubs together.

---

## 0. Repo Rules & Guardrails (from `AGENTS.md`)

Follow these strictly on every phase:
1. **Git:** Never commit to `main`. Cut a feature branch (e.g. `wg/planetary-overhaul` or one branch per phase) and open PRs against `VanguardControl/Wolfgate` (`gh ... --repo VanguardControl/Wolfgate`).
2. **Modularity:** New features go in `Content.{Server,Shared,Client}/_WG/<Module>/`, `Resources/Prototypes/_WG/<Module>/`, `Resources/Locale/en-US/_WG/<Module>/`, `Content.IntegrationTests/Tests/_WG/<Module>/`. Every new module needs a hand-written `README.md`.
3. **Upstream / Non-Modular Edits:** Prefer subscribing to events or partial classes in `_WG`. Any edit outside `_WG` must carry a `// WOLFGATE(<Module>): reason` or `// WOLFGATE(<Module>) START: reason` / `// WOLFGATE END` marker (or `#` in YAML/FTL). Never delete upstream code outright; branch/comment inside a marked block.
4. **Generated Docs:** After adding/moving/removing `_WG` files or markers, run `python Tools/_WG/Ci/modules.py --write` and verify `python Tools/_WG/Ci/modules.py --check`.
5. **Engine & Sandbox Traps:**
   - Do not edit `RobustToolbox`.
   - Client/Shared code must pass `Robust.Shared/ContentPack/Sandbox.yml` (no `BinaryWriter`, `ConditionalWeakTable`, `Process`, collection expressions assigned to `List<T>`, or `string += char`).
   - Only one system may subscribe a given `(Component, Event)` pair — grep before subscribing to upstream components.
   - Keep existing line endings (no `\r\r\n` in `.ftl`/`.yml`).
6. **Verification:**
   - Build affected projects (`Content.Shared`, `Content.Server`, `Content.Client`).
   - Run `dotnet run --project Content.YAMLLinter -c Release` (never DebugOpt on Windows).
   - Run targeted integration tests via `Tools/_WG/Testing/test.ps1 -Test <Fixture>` (never use `PoolSettings { Destructive = true }`).
   - Start a headless server and grep for `[ERRO]`/`[FATL]`. For Client/Shared changes, start a real client and grep for `Sandbox violation`.

---

## 1. Locked Design Decisions

These product decisions are already confirmed by the owner — do not re-ask:
- **Scope:** Full 4-phase overhaul (bugs & logistics → planetary warrants → expedition unification → new cavern/road/ecology content).
- **Stay-on-Planet Logistics:** **Both** planetside contract boards/drop pads (at Planetside Cargo Hubs, Crocus, and player-built Outposts) **AND** orbital supply drop pods / extraction beacons for remote sites.
- **Carcinoma:** Included for **high-risk Endgame Warrants & Expeditions only (`2.0x`)**. Keep normal civilian contracts excluded (`ExcludedWorlds`).
- **World Hazard Multipliers:**
  - `WGSurfaceAsclepiu` (Verda): `1.0x`
  - `WGSurfaceMerak`: `1.15x`
  - `WGSurfaceFervidus`: `1.4x`
  - `WGSurfaceThrascias`: `1.4x`
  - `WGSurfaceAerumna`: `1.65x`
  - `WGSurfaceCarcinoma`: `2.0x` (Endgame Warrants & Expeditions only)
- **Same-World Streak Bonus:** Completing consecutive planetary contracts or expeditions on the same world without returning to space adds `+10%` per consecutive job, capped at `+30%`.

---

## 2. Codebase Map (Already Audited)

### Planetary Contracts (`_WG/Contracts`)
- `Content.Server/_WG/Contracts/WGContractSystem.Planets.cs` — `PlanetGrounds`, `FreeSite`, `RollPlanet`, `ClaimSite`, `HeldSite`, `HoldSite`, `ReleaseHeld`, `RestoreHeld`, `SpawnNatives`, `PlaceNative`, `ReleaseSite`, `SetDownOnSite`, `PlayerNearPoint`.
- `Content.Server/_WG/Contracts/WGContractSystem.cs` — Offer lifecycle, `Locked` (L245 `SiteOpen`), `TryAccept`, `Begin`, `Complete`, `Fail`, `Void`, `End`, `RefreshOffers`.
- `Content.Server/_WG/Contracts/WGContractSystem.Operations.cs` — `TryRollOperation`, `TryStartOperation`, `StartDevice`, `CheckOperation` (`WGContractConstruct`, `Clear`, `Repair`, `Download`, `Inspect`), `PostFollowUp` (L892–906).
- `Content.Server/_WG/Contracts/WGContractSystem.Objectives.cs` — `TryRoll`, `TryStart`, `LoadWreck`, `Cleanup`, `OnItemExamined` (L806–826), `FreeTile`/`ScanTiles`/`Reachable`/`SiteFocus` (L992–1220).
- `Content.Server/_WG/Contracts/WGContractSystem.Ui.cs` — `BoardFor` (L100–126), `View` (L224–378).
- `Content.Server/_WG/Contracts/WGContractSystem.Markers.cs` — `MarkerPosition` (L54–86), `UpdateMarkers` (L89–119).
- `Content.Shared/_WG/Contracts/WGContractPlanet.cs`, `WGContractObjectives.cs`, `WGContractPrototype.cs`.
- `Resources/Prototypes/_WG/Contracts/`: `world_fauna.yml`, `entities.yml`, `contractors.yml`, `Contracts/*.yml` (40 planetside templates across 11 files).
- `Content.IntegrationTests/Tests/_WG/Contracts/ContractPlanetTest.cs`, `ContractRewardCeilingTest.cs`.

### Planet Expeditions (`_WG/PlanetExpeditions`)
- `Content.Server/_WG/PlanetExpeditions/SalvageSystem.WGPlanetExpeditions.cs` — `WgTryOfferPlanetMissions` (L68–128), `WgTryClaimPlanetMission` (L134–193), `WgArmSite` (L217–294), `WgUpdatePlanetExpeditions`, `WgEnd`, `WgRelease`, `WgGiveRewards`.
- `Content.Server/_WG/PlanetExpeditions/WGPlanetExpeditionComponent.cs`, `WGExpeditionShipSystem.cs`.
- `Content.IntegrationTests/Tests/_WG/PlanetExpeditions/PlanetExpeditionTest.cs`.

### Bounties & Warrants (`_WG/Encounters`, `_NF/BountyContracts`)
- `Content.Server/_WG/Encounters/Systems/BountyContractSystem.Warrants.cs` — `WarrantCollection = "WGWarrants"`, `TryPostSystemContract`, `TrySetContractReward`, `TryRemoveSystemContract`.
- `Content.Server/_WG/Encounters/Systems/WGEncounterBountySystem.cs` — `Deposit` (bank split + company cut + ghost profile payout).

### Planets, POIs, Signals, Cargo Hubs, Comms, Caverns
- `Content.Server/_WG/Planets/` — `WGPlanetNetworkComponent`, `WGPlanetLayerComponent`, `WGOrbitLayerComponent`, `WGFlightSystem`.
- `Content.Server/_WG/PlanetPois/` — `WGPlanetPoiSystem`, `WGPlanetPoiComponent`, `WGPlanetPoiSite` (`ExpeditionClaim`, `ContractClaim`, `Cleared`, `Leftovers`, `Signal`, `Bounds`, `Difficulty`).
- `Content.Server/_WG/PlanetSignals/WGPlanetSignalsSystem.cs` — `AddSites` (L187–205).
- `Content.Server/_WG/PlanetCargoHubs/` — `WGPlanetCargoHubSystem`, `Resources/Maps/_WG/PlanetCargoHubs/cargo_hub_{triple,twin}.yml`, `Tools/_WG/PlanetCargoHubs/hubs.py`.
- `Content.Server/_WG/PlanetComms/` — `WGPlanetCommsSystem.cs`, `WGMassTransceiverComponent.cs`.
- `Content.Server/_WG/Caverns/` — `WGCavernSystem` (Depth -1 per planet).
- `Resources/Prototypes/_WG/PlanetPois/tables.yml` — POI tables, camps (`WGCampReavers`, `WGCampAds`, `WGCampCrazies`), road patrols (`WGVehicleCrewReaverRoadPatrol`), roamers (`WGMerakSandMaw`, `WGAerumnaLeviathan`).

---

## 3. Phase 1: Bug Fixes, Site Hygiene & Stay-on-Planet Logistics

### 1.1 Confirmed Code-Audit Bugs to Fix

1. **T4 Planetside Downloads spawn a Boss on EVERY wave (8 bosses in 5 min)**
   - **Where:** `WGContractSystem.Planets.cs:174–189` (`SpawnNatives`), `WGContractSystem.Operations.cs:526–527` (`CheckOperation` for `WGContractDownload`), `WGContractSystem.Planets.cs:123` (`ClaimSite`).
   - **Fix:** Add `bool allowBoss = true` to `SpawnNatives(...)`. Pass `allowBoss: false` for download waves (L527) and for `WGContractConstruct` initial site spawns (so `WGContractOutpostFab` doesn't spawn a boss just to drop 3 kits).

2. **Permanent site entity/anomaly/boss leaks on completion**
   - **Where:** `WGContractSystem.Planets.cs:217–244` (`ReleaseSite`), `L293–303` (`PlayerNearPoint`).
   - **Problem:** `watched = PlayerNearPoint(site, 64f)` is *always* true on on-site completion (`Download`, `Repair`, `Inspect`, `Clear`, `Survey`), so `Spawned`, `Targets`, and `Anomalies` are skipped and immediately cleared from the lists, leaking live anomalies, terminals, and bosses onto the POI forever. `PlayerNearPoint` also counts ghosts.
   - **Fix:**
     - Exclude `GhostComponent` in `PlayerNearPoint`.
     - On `ReleaseSite`: always dissolve/delete `Anomalies` (or schedule deferred cleanup when players leave 64m via a tracked cleanup list, never dropping references).
     - Record surviving `Spawned` hostiles into `site.Leftovers` (sharing the existing list on `WGPlanetPoiSite`), and **delete `site.Leftovers`** inside `ClaimSite` (and `WgTryClaimPlanetMission`) before spawning new mobs so expedition survivors and contract wildlife never stack.

3. **`PlanetExpeditions` does not hold ground chunks**
   - **Where:** `SalvageSystem.WGPlanetExpeditions.cs:217–294` (`WgArmSite`), `L479–506` (`WgRelease`).
   - **Problem:** Claiming an expedition on an unloaded site can see empty tiles (causing `objectives.Count == 0` and permanently setting `site.Expeditions = false`) or let biome rock generate over spawned objectives.
   - **Fix:** Inject `BiomeSystem`, call `_biome.WgHoldArea((ground, biome, grid), site.Bounds)` in `WgArmSite` / `WgTryClaimPlanetMission`, store `HeldChunks` on `WGPlanetExpeditionActive`, and release unshared chunks in `WgRelease` (matching `WGContractSystem.Planets.cs`).

4. **Planet Signals & Cross-Map Waypoints**
   - **Where:** `WGPlanetSignalsSystem.cs:187–205` (`AddSites`), `WGContractSystem.Markers.cs:54–119` (`MarkerPosition`, `UpdateMarkers`).
   - **Fix:**
     - Expose `ContractClaim` (or a claimed flag/label) on `WGPlanetSignal` so active planetary contracts highlight on the orbital/planet map just like expeditions.
     - In `UpdateMarkers`, check the ship's current `MapId`: if the ship is on the sector map while `contract.PlanetGround` is set, point the waypoint at that planet's sector-map disc entity/coords; once the ship is in the planet's orbit/air/ground network, point at `contract.Site`.

5. **`WGContractClear` shows `0/1` before acceptance**
   - **Where:** `WGContractSystem.Operations.cs:117–118` (`TryRollOperation`), `L224` (`TryStartOperation`).
   - **Fix:** Roll `contract.Count = _random.Next(clear.Targets.Count.X, Math.Max(clear.Targets.Count.X, clear.Targets.Count.Y) + 1)` during `TryRollOperation`, and spawn `contract.Count` targets in `TryStartOperation`.

6. **Construction Kit Examine & Tile Clearance**
   - **Where:** `WGContractSystem.Objectives.cs:813–814` (`OnItemExamined`), `WGContractSystem.Planets.cs:268–280` (`SetDownOnSite`).
   - **Fix:**
     - In `OnItemExamined`, for `WGContractConstruct` (or any contract with `PlanetGround != null` and `Destination == null`), display the target planet & site name instead of `"Deliver to an unknown station."`
     - In `SetDownOnSite` / unfolding (`Operations.cs:455–476`), verify the tile is clear (`!_turf.IsTileBlocked(..., CargoBlockers)` and no existing anchored structure on that tile) before unfolding, with a helpful popup if blocked.
     - Prevent unwrench-and-sell exploits on unfolded outpost structures (mark unfolded machines or give them a non-deconstructible/no-resale component, or keep them anchored to the outpost).

7. **Follow-up Chain Site Handoff Race**
   - **Where:** `WGContractSystem.cs:364–399` (`Complete`), `WGContractSystem.Operations.cs:892–906` (`PostFollowUp`).
   - **Fix:** Pass the held `(Ground, World, Index)` into `Build` / `TryRoll` so `PostFollowUp` skips random `RollPlanet` when a site is already designated, and preserve `site.ContractClaim` seamlessly across the handoff so another crew cannot steal the site or silently break the chain.

8. **`WGContractCreatureDen` Spawner & CDO 6x Duplicate Offers**
   - **Where:** `Resources/Prototypes/_WG/Contracts/entities.yml:770–808`, `Resources/Prototypes/_WG/Contracts/contractors.yml:149–156`.
   - **Fix:** Add a capped/bounded spawner to `WGContractCreatureDen` (or align its behavior/description). For `WGContractorColonialDevelopment`, either add 3–4 standalone CDO planetary prep/survey templates with `weight > 0` or cap duplicate `WGContractOutpostClaim` offers to 1–2 on Central's board.

### 1.2 Player-Reported Bugs (from `wolfgate-feedback-2026-12-08-13-37-31.json`)

Fix all 7 outstanding planetary/contract/bounty reports:
1. **#1993 (Major) — "the field station data contract doesn't seem to spawn a terminal"**
   - *Report:* ASF field station data contract took player to a Merak site with no terminal.
   - *Investigate & Fix:* Audit `Resources/Prototypes/_WG/Contracts/Contracts/asf.yml`, `StartDevice` (`Operations.cs:301–315`), `FreeTile`/`Reachable` (`Objectives.cs:992–1199`), and `WGContractDataTerminal` (`entities.yml:638–667`). Verify why the terminal was missing or inaccessible (e.g. spawned inside a sealed room, destroyed by hostiles/weather before arrival, or chunk-unloaded before players arrived). Give `WGContractDataTerminal` reasonable durability/weather immunity until arrival and point the ground waypoint directly at the terminal's tile once spawned.
2. **#1975 (Major) — "contract crates didnt spawn when accepting from a PDA"**
   - *Report:* Accepted a T4 hauling contract (`Insured convoy` to `TSF-CIV "Stellar Blessing"`) from PDA; crates couldn't be found / didn't spawn.
   - *Investigate & Fix:* Audit `BoardFor` (`Ui.cs:100–126`), `BoardDrop` (`Stations.cs`), and `WGContractCourier` in `TryStart`. Note: `BoardFor` picks *any* matching board by raw distance—on Caelestinus Central there are 7 boards (plaza + 6 dock arms), and if the player is in space or another map, `BoardFor` picks an arbitrary dock arm or another station's board! Fix `BoardFor` to prefer the primary/plaza board (or the nearest board on the player's current station), fail cleanly with a clear error if `BoardDrop` fails, and include the **exact board/station name & waypoint** in the acceptance message so players always know where crates dropped.
3. **#1842 (Major) — "Reaver Gunship contracts aggro outside visible warning zone"**
   - *Report:* Reaver gunships spawned by contracts aggro ships outside the visible warning zone.
   - *Investigate & Fix:* Check `_WG/Encounters` AI aggro/engagement range vs. radar warning zone radius (`targets.yml` and NPC crew/encounter combat range). Ensure the visible warning zone radius is `>=` the gunship's aggro/fire radius.
4. **#1974 (Minor) — "Mechanic NPC suffocating in own shop"**
   - *Report:* Verda Mechanic NPC suffocates from CO2 buildup after ~2.5 hours in their closed shop.
   - *Investigate & Fix:* Inspect the Mechanic's Shop POI map (`Resources/Maps/_WG/PlanetPois/`) and either add a scrubber/vent/open-air window or make the shop room atmosphere equalize with Verda's breathable air.
5. **#1924 (Minor) — "Planet slimes can latch onto eachother"**
   - *Report:* Planetary wild slimes (`_WG/WildSlimes`) can latch onto each other.
   - *Investigate & Fix:* Guard the slime latch/feed target check so wild slimes never latch onto other slimes.
6. **#1921 (Minor) — "Infinite Chimera Organ harvest with Medical Bounty NPC's"**
   - *Report:* Infecting a VIP Medical Bounty pod NPC with Chimera produces a full harvestable Chimera corpse while popping the VIP NPC back out alive, repeatable infinitely.
   - *Investigate & Fix:* Check `_WG/Chimera` and `_NF/Medical` (`MedicalBounty` VIP entities); mark Medical Bounty VIP NPCs immune to Chimera infection/conversion (or prevent conversion from respawning/duplicating the VIP).
7. **#1843 (Minor) — `"Ship needs 2kw more": can't liftoff from Aerumna`**
   - *Report:* After toggling engines off/on and relocating an engine on Aerumna (3.0 g), liftoff stayed permanently stuck saying `"Ship needs 2kw more"` even after disconnecting devices.
   - *Investigate & Fix:* Audit `WGFlightSystem` lift/power calculation on thruster power/anchor/toggle events to ensure power demand and available thrust recompute cleanly without stale cached values.

### 1.3 Stay-on-Planet Logistics (Hubs + Orbital Drop Pods) & Hazard Scaling

1. **Planetside Contract Boards & Turn-In Pads:**
   - Add a `WGContractBoardPlanetary` + `WGContractCargoPad` to:
     - Planetside Cargo Hubs (`Tools/_WG/PlanetCargoHubs/hubs.py` + regenerated `cargo_hub_triple.yml` / `cargo_hub_twin.yml`)
     - Crocus city (`PlanetCities`)
     - Player-built Outposts (unfolded `WGContractOutpostBeacon` / `WGContractColonyFabCore` acts as a local drop/turn-in pad for that site's follow-up chain!).
   - Update `BoardFor()` and delivery checks (`OnStation` / `CheckObjective` / `CheckOperation`) so:
     - Accepting a planetary contract while on/orbiting a planet prefers a board/pad **on that same planet**.
     - Planetary `WGContractRecovery` and `WGContractSupply` contracts accept turn-in at **either** the contractor's space station **or** a planetside Cargo Hub / built Outpost on the same world.
     - **Outpost Chain Fix (`caelestinus.yml` & `factions.yml`):** Link 6 (`WGContractOutpostCommission` / `WGContractUSSPOutpostCommission`) delivers materials to the **outpost site itself** (or planet hub) instead of flying back to Central/Camelot! Give Links 3 & 4 sensible timers (35–40m) or deliver their kits directly via Orbital Drop Pod.
2. **Orbital Supply Drop Pods & Extraction Beacons (`Content.Server/_WG/Contracts/WGContractSystem.DropPods.cs`):**
   - When a `WGContractConstruct` (or kit-bearing planetary contract) is accepted via PDA while the player is already on/orbiting the target planet (and no planetside board is within convenient distance, or always for chain follow-ups), spawn a **Contract Supply Drop Pod** (`WGContractDropPod`) landing on a clear tile within 6–14 tiles of the site with a radio notification, flare/strobe, and the contract's kits inside.
   - For planetside `WGContractRecovery` items, allow crews to request/use an **Orbital Extraction Beacon** at the site (loads the recovered item and extracts it to orbit for ~85% payout, vs. 100% if hauled to a planetside Cargo Hub or space station).
3. **World Hazard Scaling & Same-World Streak:**
   - Add a `WorldHazardMultiplier(string surfaceId)` helper (`1.0x` Asclepiu, `1.15x` Merak, `1.4x` Fervidus/Thrascias, `1.65x` Aerumna, `2.0x` Carcinoma) applied when rolling planetary contract rewards (updating `ContractRewardCeilingTest` as needed).
   - Track per-crew/per-holder `(LastPlanetGround, StreakCount)` in `WGContractSystem` (reset when completing a space contract or changing worlds): add `+10%` per consecutive same-world completion, capped at `+30%`, shown in the completion message.

---

## 4. Phase 2: Planetary Warrants (`_WG/PlanetWarrants`)

Create a new modular system `Content.Server/_WG/PlanetWarrants/` (plus `Content.Shared/_WG/PlanetWarrants/`, `Resources/Prototypes/_WG/PlanetWarrants/`, `Resources/Locale/en-US/_WG/PlanetWarrants/`, and `README.md`) that feeds into the existing `WGWarrants` PDA app (`BountyContractSystem.TryPostSystemContract`) and pays via `WGEncounterBountySystem.Deposit`.

### 2.1 Target Categories & Payouts
| Target Type | Source | Worlds | Base Bounty (before hazard mult) |
|---|---|---|---|
| **Faction Camp Leader** | Reaver, ADS, Crazies camps spawned by `WGPlanetPoiSystem` | Asclepiu, Merak, Fervidus, Thrascias, Aerumna | 25k–40k |
| **Reaver APC Road Patrol** | `WGVehicleCrewReaverRoadPatrol` | Asclepiu, Merak | 35k–50k |
| **Apex World Bosses** | Named roamers & world apex fauna (`WGMerakSandMaw`, `WGAerumnaLeviathan`, `WGMobVerdaRatKing`, `VGMobWendigoAlpha`, `WGMobHellspawnFervidus`) | All 5 standard worlds | 45k–75k |
| **Carcinoma Endgame HVTs** | High-threat Carcinoma bio-horrors / deep-Gut apex spawns | **Carcinoma (`2.0x`)** | 100k–180k total |

### 2.2 Mechanics
- `WGPlanetWarrantTargetComponent`: Stores `WarrantId`, `World`, `BaseReward`, `ContractorStanding` (default `WGContractorCaelMarshals`), `DamageContributors` (player `NetUserId`s), and optional `SignalEntity`.
- **Posting:** When `WGPlanetPoiSystem` finishes placing camps/patrols/roamers (or via a lightweight periodic scanner on `WGPlanetNetworkComponent`), tag eligible targets and post a system warrant into `BountyContractSystem.WarrantCollection` (`WGWarrants`) naming the target, world, and approximate area. Cap active planetary warrants per world (e.g. 2–3 per world, 1–2 on Carcinoma) so the PDA board stays readable.
- **Payout:** On target death (`MobStateChangedEvent` -> `Dead` or vehicle destruction for APCs):
  - Collect all living players who damaged the target OR are within `64m` of the kill on the same map.
  - Pay split bank reward via `WGEncounterBountySystem.Deposit` (automatically applying company cuts).
  - Grant `+1` (or `+2` for Apex/Carcinoma) standing with `WGContractorCaelMarshals` via a clean public helper on `WGContractSystem`.
  - Remove the warrant from `WGWarrants` via `TryRemoveSystemContract`.
- **Planet Comms Restoration Synergy (`_WG/PlanetComms`):**
  - When a world's `WGMassTransceiver` is repaired and comes online, raise a `WGPlanetCommsRestoredEvent(EntityUid Ground, EntityUid? Actor)`.
  - `WGPlanetWarrantSystem` subscribes: pays a **Comms Restoration Bounty** (25k–45k scaled by world hazard) + `+2` CDO standing to the repairer's crew, and **reveals exact orbital/ground signals** for all active Planetary Warrants on that world.

---

## 5. Phase 3: Unify Planet Expeditions with Contracts & World Flow

Modify `Content.Server/_WG/PlanetExpeditions/SalvageSystem.WGPlanetExpeditions.cs` (and companion helpers):

1. **Same-Planet Offer Bias:**
   - In `WgTryOfferPlanetMissions`, determine if the claiming station/ship is currently on or orbiting a planet (via `WGPlanetLayerComponent.Network`).
   - If so, partition `free` sites into `sameWorld` and `otherWorlds`, and fill up to **3 of 5** offers from `sameWorld` first so crews can chain expeditions across the planet they're already on.
2. **Rebalanced Payouts & Standing:**
   - Replace/supplement the flat 20k/40k/70k briefcases with **hazard-scaled payouts** (e.g., Asclepiu Moderate 35k, Merak 45k, Fervidus/Thrascias Hazardous 75k, Aerumna Extreme 115k, Carcinoma Extreme 160k) — optionally split to crew bank accounts (or high-value cash + world-themed salvage loot crate) so expeditions compete fairly with contracts.
   - On expedition completion (`WgEnd(..., completed: true)`), award `+1` standing with `WGContractorColonialDevelopment` / `WGContractorCaelMarshals` to living crew members aboard the ship or within 96m of the site, and increment their **Same-World Streak**.
3. **Cross-System Synergy:**
   - When a Planet Expedition completes on a non-Carcinoma world, roll a chance (e.g. 50%) to either:
     - Offer a reserved **follow-up planetary contract** (survey/recovery/construct) on that freshly cleared site, OR
     - Ping/reveal the nearest active **Planetary Warrant** on the same world via radio.
   - Allow an option for planet expeditions to draw from `WGContractWorldFaunaPrototype` (world-native wildlife) on some rolls so expeditions feel native to the biome.

---

## 6. Phase 4: New Stay-on-Planet Content (Caverns, Roads, Ecology & Short Chains)

Add new contract objective types in `Content.Shared/_WG/Contracts/` + `Content.Server/_WG/Contracts/` and new templates in `Resources/Prototypes/_WG/Contracts/Contracts/`:

1. **Cavern Delving Contracts (`WGContractCavernClear`, `WGContractCavernRecovery`):**
   - Locate the planet's Depth -1 cavern map (`WGPlanetNetworkComponent` / `WGCavernSystem`) and pick a walkable cavern chamber near a natural mouth (sinkhole/skylight/rift) so crews can descend via natural mouths or crafted cavern stairs.
   - Spawn underground nests / lost surveyor black boxes / deep-vein relic cores with world cavern fauna.
   - Reward: Tier 2–4, `1.2x` cavern hazard bonus on top of world multiplier.
2. **Road Patrol & Surface Sweep Contracts (`WGContractPlanetSweep`):**
   - Pick 3–4 waypoints along a world's road network (`WGPlanetPoiComponent` road nodes / POIs on Asclepiu, Merak, Fervidus, Thrascias).
   - Designed for ground vehicles (`_WG/Vehicles`): visiting each waypoint logs progress and has a chance to trigger a roadside ambush or reveal a nearby cache/warrant.
3. **Ecology & Wild Slime Supply Contracts:**
   - Add world-specific `WGContractSupply` templates requesting `LivingWorld` flora + `WildSlimes` extracts/cores, turn-in enabled at planetside Cargo Hubs / Outposts as well as space stations.
4. **Short 2–3 Link On-Planet Chains (30–45 min):**
   - Lightweight alternative to the 2-hour Outpost Chain for solo/duo crews, staying on the same world:
     - **Frontier Recon Chain (3 links):** *Surface Sweep → Clear Den → Recover Black Box* (on the same world, kits/extract handled planetside).
     - **Deep Survey Chain (2 links):** *Site Anomaly Survey → Cavern Core Recovery* (on the same world).

---

## 7. Verification Checklist (Run After Each Phase)

- [ ] `dotnet build Content.Shared Content.Server Content.Client` succeeds with 0 errors.
- [ ] `dotnet run --project Content.YAMLLinter -c Release` passes with 0 errors.
- [ ] `python Tools/_WG/Ci/modules.py --write` followed by `python Tools/_WG/Ci/modules.py --check` passes cleanly.
- [ ] Integration tests via `Tools/_WG/Testing/test.ps1 -Test <Fixture>` (no `Destructive = true`):
  - `ContractPlanetTest` (extended: T4 boss cap, cleanup/leftovers, `WGContractClear` pre-accept count, kit clearance, follow-up site retention, drop pod & hub turn-in, hazard scaling, streak bonus)
  - `ContractRewardCeilingTest`
  - `PlanetExpeditionTest` (extended: `WgHoldArea`, same-planet offer bias, hazard payouts, standing gain)
  - `PlanetWarrantTest` (new: camp/patrol/boss/Carcinoma warrants, kill payout split, comms restoration bounty & reveal)
- [ ] Headless server boot check: no `[ERRO]` or `[FATL]` in startup/round-start logs.
- [ ] Real client boot check (for any Shared/Client edits): no `Sandbox violation` in client logs.
