# Liquids and the water world

Use one branch, `feature/liquids-water-world`, and one PR against `VanguardControl/Wolfgate:main`.
The implementation, regression tests and [PR draft](PR.md) share this branch. See the
[module overview](../../../Content.Server/_WG/Liquids/README.md) and [measurements](BENCHMARKS.md).
Checks below describe implementation and local verification. Manual playtesting and submission
are tracked separately at the end.

**Performance target** — Generating, visiting and revisiting untouched ocean must create zero water,
solution, puddle or trigger entities per tile. The same applies underwater. Count creations even if the
entities disappear before the next sample. An idle ocean must have no recurring server pass over its area.

## 1. Establish the baseline

- [x] Trace [puddle spread](../../../Content.Server/Fluids/EntitySystems/PuddleSystem.cs),
  [water entities](../../../Resources/Prototypes/Entities/Tiles/water.yml),
  [water terrain](../../../Resources/Prototypes/_Mono/Turf/water.yml) and
  [planet loading](../../../Content.Server/_WG/Planets/README.md).
- [x] Record the base commit, seed, machine, build, server settings and player route. Compare bare ground,
  an existing lake biome and a world with roughly 90% ocean. Use radius 256 and repeat at 384.
- [x] Count spawns and deletions by prototype and component, including contained solutions. Record peak and
  settled live entities, preload time, allocations, working set, p95/p99 tick time and outbound bytes.
  Single-session samples measure one client. Two-session samples combine their traffic.
- [x] Sample preload, idle after stashing, first visit, departure, revisit and simultaneous distant viewers.
  Separate terrain costs from wildlife and POIs. Keep large benchmarks outside the pooled CI suite.

## 2. Make open water terrain

- [x] Define how to query liquid type, depth and surface height. Distinguish an effectively infinite ocean
  from a finite basin. Resolve depth from terrain for unchanged tiles.
- [x] Generate shores, shallows and deep water without water entities, fixtures or per-tile timers.
- [x] Give the landing island and outer islands sandy beaches with a wet edge and animated wash.
  Reuse [tile refills](../../../Content.Shared/_Mono/Tiles/TileReagentSystem.cs) for infinite sources only.
- [x] Extend the [water overlay](../../../Content.Client/_Mono/Water/WaterOverlay.cs) beyond its single
  `FloorWater` ID. Batch visible water and drive submersion, tint, ripples and footsteps from local depth.
  Use the existing water shader and draw wakes locally.
- [x] Query terrain when a character moves or depth changes. Cover slowdown, extinguishing, falls, flying,
  catwalks and dry decks above water. Check water collection and terrain entity counts.

## 3. Migrate lakes and their consumers

- [x] Update [WgIsWater](../../../Content.Server/_WG/Planets/BiomeSystem.WGWater.cs) to recognize water
  from the biome recipe before generation. Use live terrain for interactions after construction or freezing.
- [x] Audit surface and cavern biomes, including blood rivers and plunge pools. Preserve composition,
  environmental effects, fishing, construction restrictions and mapped legacy water where needed.
- [x] Adapt [GroundCover](../../../Content.Server/_WG/GroundCover/README.md) to freeze and thaw by chunk
  without an entity reference per water tile. Test freezing, ice holes, refreezing and lake reloads.
- [x] Retain lake size checks on existing worlds. Replace migrated prototype assertions with checks for
  water behaviour, area, entity counts and unchanged land placement.

## 4. Generate the water world

- [x] Register a planet with island chains, beaches, reefs, deep channels and a seabed. Decide salinity,
  climate, landing rules, spawn points and safe return routes. Check several seeds for reachable land.
- [x] Place land sites on islands and allow designated offshore platforms and wrecks. Keep roads local
  to islands. Avoid building a hash set containing every ocean coordinate in the road planner.
- [x] Connect the planet preview, terrain stashing, fishing, weather and active-area wildlife.
  Test empty ocean and island boundaries separately. Keep the existing landing and pathfinding rules.

## 5. Fill, mix and drain finite pools

- [x] Give recessed tiles a floor height and rim. Group connected tiles into basins and keep one mixture
  per basin. Define capacity, fill height and rounding rules. Budget chemistry entities per active basin.
- [x] Route pours, spills, bucket fills, pumps, rain and drains through the same transfer rules. Preserve
  reagent quantities and temperature. Apply reactions once and return only excess to surrounding floors.
- [x] Recompute connected areas after construction, demolition or a breach. Test splitting, merging,
  draining to empty and refilling. Keep empty basins usable and prevent infinite withdrawals.
- [x] Demonstrate a 3×3 pool filled at one corner. Verify equal depth, tint after mixing, withdrawal from
  the opposite corner, overflow at the rim and conservation across all destinations.

## 6. Handle local spills, currents and flooding

- [x] Store deviations from ordinary terrain in sparse grid chunks. Queue changed cells with a per-tick
  work budget, let settled regions sleep and send nearby clients only changed data plus initial snapshots.
- [x] Preserve spill behaviour for mops, drains, evaporation, slipping, footprints and chemical exposure.
  Bound ocean contamination locally and account for dilution, evaporation and other losses.
- [x] Model currents where they affect swimmers or active spills. Test chunk seams, walls and doors.
  Reclaim clean chunks and send fresh snapshots on arrival. Use explicit transitions between levels.
- [x] Flood breached compartments on moving grids, respect sealed bulkheads and let pumps drain them.
  Test sealing, split pool volume and grid deletion. Check cleanup of the changed chunks.
- [x] Cushion splashdowns according to depth. Use deck flooding to sink a single free hull and
  carry riders and loose cargo to the seabed. Allow anchored underwater bases to seal and drain.
- [x] Stop double-counting tile reactions and prevent inland pools from offering a dive.
- [x] Share the flood budget between ships and resume large compartment searches between strokes.
- [x] Build powered bilge pumps at a machine frame. Test power loss and closed bulkheads.
- [x] Match the waterline to breathing rules and charge stamina in full pools.
- [x] Keep flooding through unrelated seal changes and share pump searches across a compartment.
- [x] Batch detached beds, skip full pools during rain and coalesce repeated level updates.
- [x] Advance neighbouring spills once and leave replacement floors intact.
- [x] Skip dry chunks in the surface overlay and invalidate cached terrain on repaint.
- [x] Share repeated liquid columns in each network chunk and exercise all 256 indices.
- [x] Keep diving from restoring stamina, align dive verbs and sample the first flood source.
- [ ] Playtest ship splash effects and the three-second sinking threshold with several crews.
  Check docked ships, multi-level grids, an orbital crash and a rescue over an occupied base.

## 7. Swim and dive

- [x] Add wading, swimming, diving, resurfacing, breath and drowning. Keep movement modifiers shared.
- [x] Sink loose objects on contact with deep water, including after a throw. Keep explicit
  buoyancy, wading, active swimmers and cargo on decks or catwalks separate.
- [x] Add local surf and underwater sound filtering, wet tracks, schooling fish, bubbles,
  disturbed sediment and depth haze. Keep the schools and particles off the server.
- [x] Reuse one contextual swim action across dives and visits. Show depth in the tooltip.
  Tie the waterline to character scale and stamina. Break foam into clusters along the shore.
- [x] Test treading at rest, exhaustion, oxygen loss and recovery
  of surface breathing. Trigger drowning audio on oxygen damage.
- [x] Match sea and seabed tile variants, shade submerged pixels with the local liquid colour
  and reserve a 32-tile landing radius on the central island.
- [x] Let internals supply air before checking for submersion. Use normal lung metabolism and follow pulls
  during rescue. Verify swimming and diving in the real planet network fixture.
- [x] Keep the pontoon and submerged wreck. Retire the two pilotable grids and their controls.
- [x] Draw reef plants, underwater sunlight and nighttime plankton in the client.
- [x] Connect the surface to the underwater CE level. Stream exploration areas, dim the seabed and
  check pressure, dry interiors and a return trip to the surface.
- [x] Derive the seabed from the surface biome and mirror water brush changes on natural floors.
- [x] Add localized interaction text, examination feedback, guidebook instructions and admin inspection of
  depth, mixture, active chunks and queued work.

## 8. Spraying and contact

- [x] Route standard sprays, wide swings and impacts through the same grid and dose checks.
- [x] Run tile reactions and collect dry runoff without spawning a projectile per droplet.
- [x] Show the mixture on clothing, bodies and vehicles. Keep Wolfmed decals and timed acid removal.
- [x] Test dose conservation, walls, entity creation, garment swaps and washing.
- [x] Show stained inventory icons, expose nearby stains on examine and support self-sprays.
- [x] Tie acid bubbles and follow-up contact burns to a single washable exposure on each surface.
- [x] Catch directional splashes on solid faces and coat loose items without spawning droplets.
- [x] Tune sustained acid burns, Wolfmed exposure, clothing wear and xenonid corrosion visuals.
- [x] Connect fuels, incendiaries, footwear, blood transfer, irritants and cleaning to surface contact.
- [x] Stain melee weapons and gloves, widen slashes and add close-range gunshot backsplatter.
- [x] Animate combat sprays on nearby clients and store washable blood directly on the struck wall.
- [x] Spray on withdrawal of an embedded melee weapon from a bleeding victim.
- [x] Blot fresh blood with absorbent tools and scrub off dried stains with water, cleaner or soap.
- [x] Draw temporary, liquid-coloured drips on soaked characters without spawning droplets.
- [x] Cap puddle absorption per pair of shoes or bare feet and restore full-strength drag marks.
- [x] Keep tracks with the footwear across changes of wearer and expose sole wetness on examination.
- [x] Age blood on bodies, equipment and decals, and reduce transfer while it dries.
- [x] Wipe fixtures, rinse equipment in clean sinks and pools, and wash outdoor blood in rain.
- [x] Transfer blood during pulling, carrying, surgery and pickup without resetting the stain lifetime.
- [ ] Playtest the coating on different body sizes, a moving mech and a diver with a shield.
      Check droplet placement on a rotating grid and the transition from wet to dry blood.

## 9. Verify and submit together

- [x] Add NUnit coverage under `Content.Tests/_WG/Liquids` and `Content.IntegrationTests/Tests/_WG/Liquids`.
  Run focused fixtures and the full suite with `Tools/_WG/Testing/test.ps1`. Build affected projects.
- [x] Check headless server logs for `[ERRO]` and `[FATL]`, run
  `dotnet run --project Content.YAMLLinter -c Release`, and check a real client for `Sandbox violation`.
- [x] Repeat the baseline and publish before/after numbers. Verify zero per-tile creations during preload
  and revisit, no growth after repeated fill/drain cycles, and no idle ocean updates. Report regressions.
- [x] Move the module overview to the appropriate code folder when C# lands. Regenerate module docs,
  run `--check` and `--pr-check origin/main`, and check attribution for any new assets.
- [x] Fill the [PR template](../../../.github/PULL_REQUEST_TEMPLATE.md) with playtest steps, benchmark
  results, media, compatibility notes and a `:cl:` changelog.

## Liquid polish and Neris

- [x] Phase 1. Repeat chemical exposure while immersed, retain sealed overflow, scale corrosion by
  materials, consolidate drips, suspend dry contained stains and dry small blood traces safely.
- [x] Phase 2. Add pump and floor artwork, wet prints, droplets, varied seabed colonies,
  weather ripples, irregular foam, coloured water opacity, swimming sounds and seeded currents.
- [x] Phase 3. Add flotation gear, fin and armour effects, selective loose-item buoyancy,
  timed crossings, liquid readings, thermal contact, breach spray and crew alerts.
- [x] Place the standard repairable comms outpost outside the landing circle and schedule surface and seabed
  wildlife through the existing population manager.
- [ ] Playtest the new diving time, visibility in rain and alarm cadence with a crew.
  Repeat the live-world measurements with the relay and more encounters.

## Local results

The Neris and liquid polish pass built in Release. The filtered integration run passed 176 of 176
tests across Liquids, BloodTrail, PlanetComms, planet ecology, GroundCover, Warmth, Showers,
Wolfmed and xenonid acid. The generated planet test checked for an anchored powered transceiver,
service on both layers, a bounded underwater encounter and timed dive and ascent actions.
The Release YAML linter reported `No errors found in 140975 ms`. The real client reached
`InGame` on a local headless server with no sandbox violations or error or fatal log entries.
Both new RSIs passed validation. These checks do not measure live-world performance or art quality.

The [pool edit and pump probes](BENCHMARKS.md#local-pool-edits-and-pumping-with-a-changing-seal)
confirmed that an isolated bed edit preserved all 64 pool holders and cycling a
disconnected seal no longer stopped a bilge pump. Regression tests also cover
flooded pools, airtight partitions, exposed seats, blocked dives and live depth edits.

The [four-client run](BENCHMARKS.md#four-client-flood-test) exercised four open decks,
eight pumps on simulated power and four 8 by 8 pools. All 28 Liquids cases passed
with compact snapshots, including a 256-entry round trip.

The flood path, spill and pool changes passed 114 wider regression cases. All
28 focused cases passed after adding tests for a different flood reagent on refill
and repainting dry chunks. See the [split and pump probes](BENCHMARKS.md#regression-probes-after-the-pump-review).

The bilge pump and flooding changes passed 112 integration cases. After adding
the measurement counters and pool preservation fix, the 21 focused cases passed
again. The Release YAML linter reported `No errors found in 159865 ms`. The
[two-client run](BENCHMARKS.md#concurrent-flooding-and-pumping) covered three
simultaneously flooding hulls and one transfer to the seabed.

The ship and underwater base build passed 108 focused integration cases, including flight,
the guidebook and the earlier liquids regressions. On a radius 256 Neris server, an extra
unanchored copy of the pontoon loaded eight tiles west of the harbour. The server and
connected client both logged the same grid moving from the surface to the seabed. Neither
log contained errors, fatal messages or sandbox violations. The client was muted.

The seven level-solver tests passed in the original run. After removing the boats, all
83 focused integration cases passed, including sealing and draining the flooded wreck,
repainting above custom terrain and checking planet and cavern ambience.
The automatic seabed build's Release YAML linter reported `No errors found in 146421 ms`.
The real client and headless server smoke tests are described in
[the measurements](BENCHMARKS.md). The three remaining layouts passed map lint
with warnings about open floors, power and air systems.

The full local suite ran before the final fixes. Its main shard had 8,686 passes, 22
skips and three failures. The separate entity shard had three passes and two skips.

| Failure | Follow-up |
|---|---|
| `OneCavernPerSurface` | Allow one dedicated seabed in place of a cavern. Passed on rerun. |
| `LoadedTerrainCostsAtmosNothing` | Register generated lakes and ice with terrain atmosphere. Passed on rerun. |
| `EditorTracksOnlyTheDeployedSlotAndClearsTemporaryDna` | Expected false for an attached entity without deployment, got true. Passed on rerun without editor changes. |

The full unit run had 2,994 passes, one skip and one failure. In
`WGGcWatchTest.StallCountsOnlyTheGapsPause` the local decimal separator gave
`stalled 2,0 s` where the assertion expects `stalled 2.0 s`. This branch leaves that
unrelated code alone. A full green run remains unverified.

## Before publishing

- [ ] Check the look of shallow water, ripples and the wreck at minimum graphics settings and at wide zoom.
  Walk over bridges and between decks. Check aircraft landings, orbit preview, radar and NPC routes.
- [ ] Listen to the surf, splashes and breathing with headphones. Check gain and transitions
  on the beach, on a dry deck and during repeated dives with internals.
- [ ] Join a winter lake after a season change. Try aquatic species, incapacitation, an assisted ascent
  and a repeatedly breached or split moving hull in multiplayer. Inspect wet and dry compartments.
- [ ] Review free freshwater, diving, landing and the fixed pressure on the lower layer. Vertical
  openings use explicit level transfers. There is no general solver for vertical flow.
- [ ] Check the two viewers' traffic individually with a client profiler if a split of the measured
  server total is needed. The in-game counter reports aggregate outbound traffic.
- [ ] Have a contributor review the code and rewrite player-facing text and submission copy under the
  [AI policy](../Contributing/AI_POLICY.md). Check the devwiki requirements in the draft.
- [ ] Publish the single PR and review its CI results.
