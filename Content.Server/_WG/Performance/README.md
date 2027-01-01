# Performance

Small fixes for hot spots found in live server profiles, kept as narrow hooks into upstream systems.

- `WGCollectionExtensions.ClearAndTrim` clears a reused scratch set and frees its storage after a crowded query, so
  atmos and mover lookups don't keep paying for one huge pile of items.
- `SharedGravitySystem.WGRefresh` batches weightlessness refreshes for half a second after a grid's gravity changes and
  walks only that grid's entities, instead of every gravity-affected entity on the server per change.
- `PathfindingSystem` skips mining rock grids (`WGAsteroidGridComponent`). Building their nav chunks cost about 2.6 ms
  per new rock grid, nearly all the cost of a field loading in, and no NPC walks on one.
- `PathfindingSystem.WGBuild` marks every chunk of a grid that is its own map for building at map init. Such a grid
  has no bounds, so open floor with nothing anchored on it was never built. Its chunk lookup also notes which tiles
  hold an anchored hazard, which Numob reads for its hazard flag.
- `DockingSystem.WGPlacement` speeds up the dock search a ship purchase or FTL dock runs: pairs of docks that would put
  the ship somewhere else are ruled out before the tile check rather than after it, and the tile check skips the
  station's empty chunks. It picks the same dock as before; a six-dock ship at a 77-dock station went from seconds to
  about 60 ms.
- Worldgen churn: a space chunk stays loaded for `wg.worldgen.unload_grace` seconds (60) after nothing needs it
  (`WorldControllerSystem.WGUnloadGrace`), and a GC queue's `minAge` holds entities that long before deleting them
  (`GCQueueSystem.WGMinAge`; `WGAsteroids` waits 60 s). A ship that comes back within the grace keeps the asteroid
  fields around it instead of unloading and respawning them.
- Lit lights are filed by grid and square (`WGLightIndexSystem`), renewed every `wg.perf.light_index_seconds` (1; 0
  looks everything up), at most `wg.perf.light_index_budget_ms` (0.3) a tick. The light on a light-sensitive body or shadekin, and on a mob a numob looks for, walked every
  wall, cable and pocket within ten metres. A light switched on or spawned counts at once.
- NPC walks: the bodies near a walking NPC are kept for `wg.npc.steer_lookup_ticks` (4; 1 looks every tick) or half a
  metre (`NPCSteeringSystem.WGNearby`). How each one lies against the NPC is still worked out every tick.
- Navmesh on idle grids: `PathfindingSystem.WGIdleGrids` walks only the grids with dirty chunks, and leaves one with no
  awake NPC aboard until `wg.pathfinding.idle_build_seconds` (5; 0 rebuilds as upstream does) have passed with no other
  change. An NPC coming aboard or a path asked for to, from or across it has it rebuilt first.
- Navmesh build time: `PathfindingSystem.WGBuildTime` stops building once `wg.pathfinding.build_budget_ms` (8; 0 goes by
  the chunk budgets alone) of a tick are spent, and goes on at another grid the next tick. How many chunks fit is worked
  out from what they lately cost. Paths wait for the ground they cross, as they do for the chunk budgets.
- NPC searches: a search passes over a ship with none of the factions it is after aboard (`NpcFactionSystem.WGIndex`),
  and one for food or puddles that found nothing waits `wg.npc.empty_search_far_scale` (4) times longer with no player
  within 18 metres.
- Light sounds (`WGLightSoundSystem`): upstream spawns, networks and deletes one entity for every sound, about
  270 a second on a full live server and more than anything else it makes. Footsteps, gunshots, casings, projectile
  hits, melee swings, gun recharges, emotes and speech go out as one message to the players in range instead, each
  client plays the sound itself, and one nobody is in range of is not sent at all. A player hears from their body, what
  their eye follows and their cameras, worked out once a tick. `AnyoneNear` tells other code whether a sound would be
  heard (melee hits, high-speed thuds). `wg.audio.light_sounds` off plays them the upstream way.
- Worldgen chunks are freed: upstream keeps one entity in nullspace for every space chunk anyone ever came near
  and never deletes it, 116,000 of them three and a half hours into a live round and the one count that never
  falls. A chunk that has been unloaded for `wg.worldgen.chunk_free_seconds` (30, 0 to keep them all) and owns no
  live debris is deleted. It is made again when someone returns, and lays out its rocks afresh, which an unloaded
  chunk whose debris was collected does anyway.
- `WGAsteroidCullSystem` stops sending every worldgen rock grid to every player. A player is sent a rock grid once one
  of their views comes within `wg.asteroids.send_range` (128 m) and keeps it until the rock is deleted, since the
  client can't detach a grid. Each worldgen chunk with rocks gets a field entity (`WGAsteroidFieldComponent`), sent to
  everyone, listing its rocks' position, rotation and look; on the client `WGAsteroidFieldSystem` reads it so radar
  (`ShuttleNavControl.WGAsteroidFields`) and the far overlay draw rocks whose grids haven't been sent. Rocks no chunk
  owns are sent to everyone as before, `ChunkingSystem` skips rock grids (they hold no decals or gas), and
  `wg.asteroids.cull false` turns it all off live.
- Roofs network as chunk deltas (`SharedRoofSystem.WGDelta`). Maps go to every player, and a cavern map's full roof
  is tens of kilobytes; each tile change on the surface above resent all of it, which emptied clients' state buffers.
  A delta carries only the chunks changed since the client's last ack.
- Radar requests share one walk of the blips every `wg.radar.rebuild_ticks` ticks (4) (`RadarBlipSystem.WGCache`),
  which sorts them into squares so a request skips the squares out of its reach. Between walks a request still
  re-checks each nearby blip and takes its position live, so stale squares can only make a blip late, never wrong.
  Blips bolted to a grid, most of what a radar sees, are held by the client and sent again only when what the radar
  sees of that grid changes (`RadarBlipSystem.WGBolted`, `RadarBlipsSystem.WGBolted`). Which blips a radar may see is
  worked out for each player and console, so nothing is shared between them.
  Console nav states share one walk of the docks for up to half a
  second, or until something docks or undocks (`ShuttleConsoleSystem.WGDocks`). The server answers one player's blip
  requests at most `wg.radar.max_request_hz` times a second (10); lower it under load.
  Bolted blips are looked at once per `wg.radar.bolted_interval` seconds (0.5) for each player, and are filed by grid
  (`RadarBlipSystem.WGFixed`), so they are never sorted and a ship that jumps or changes map has them with it; every
  other answer walks only what moves by itself. A part that is built, lost, switched or newly in range shows up at most
  that much later. One that is bolted down or comes loose is filed anew before the next answer. 0 looks at bolted
  blips for every answer.
- Per-tick costs from the 2026-11-29 v295 peak profile (117-128 players), in ms of main thread a second:
  - Radar blip sort, 11.6: after the first walk, a sort re-checks the filed blips and moves only those that left their
    square; the paused are held back as the query did, and a queue of 4096 new blips with nobody reading forces a walk.
  - `ShipStatusSystem.GatherDamage`, 10.1: each swept grid keeps its tile and structure dictionaries instead of growing
    new ones every second.
  - `WolfmedWoundOverlaySystem.Refresh`, 12.9: one walk of the body's parts (the set `GetBodyChildren` gives) and one
    read of each part's wounds per refresh, into reused lists.
  - `WGOreMagnetSystem.Scan`, 14.7: the storage whitelist turns non-ore away first, and the lookup is approximate with
    the same centre-distance cut the sight check makes.
  - `ShipShieldsSystem.FollowWolfgateShieldGrid`, 13.3: reads a map-parented hull's pose directly. Most of the cost is
    the broadphase refresh of the perimeter's 64+ edges on every hull move, which this leaves.
  - `IgnitionSourceSystem`, 10.2: lit sources expose their tiles once per atmos step (`AtmosTime`), not every tick.
- Z-level wall contacts (`CESharedZLevelsSystem.WGWallRegion`): the anchored entities around a grid with an impassable
  fixture, hard or not, are cached for its bounds plus 4 tiles. They are rescanned when it leaves that region, when one
  is anchored or unanchored inside it, and at least once a second. Whether one blocks is checked at contact time, so a
  barrier hardening counts at once, and contacts are still tested against the grid's current tiles. The
  swept-area rescan ran on every tick a grid moved at all, so the three pieces of one crashed hull, jostling against
  each other, took a live server from about 6 to 106 ms/s, 92 of it in `CacheWalls` (30 Nov, 01:29 CET).
- Jammed bodies sleep (`WGJamSleepSystem`). The solver lets a body sleep only once its overlaps are pushed apart, so
  an item pinched inside walls lies still but awake for the rest of the round, solved every tick, and on a rotated hull
  far from the origin it raises move events every tick too. One that has been at rest for
  `wg.physics.jam_sleep_seconds` (5; 0 turns it off) is put to sleep. 1,000 of them cost about 34 ms a tick in a debug
  build. Space cleanup used to delete most of them until #975 narrowed what it counts as stuck in a wall. Items piled on
  a console without gravity, or driven into a hull, jitter against each other and never come to rest (feedback 2140),
  so an item touching something that hasn't got 0.1 m from where it was in 10 seconds sleeps too.
- Things jammed on a belt sleep (`WGBeltJamSystem`). A belt stops pushing into a wall, but not into a directional
  window on its own tile, so the trash piled there jitters and is never still enough for the above. One a belt hasn't moved 0.25 m in `wg.physics.belt_jam_seconds`
  (10; 0 turns it off) is put to sleep, and tries again a minute later. Switching the belt wakes it at once, as does
  anything else that wakes a body. MMC Hokkaido's disposals held over 200 (feedback 1920).
- Wreckage nobody is near stops (`WGFarItemSleepSystem`). Every 5 s, items drifting in space with no player within
  `wg.physics.far_item_sleep_range` metres (96; 0 turns it off) are put to sleep, and wake when something hits them. Off a
  grid an item slows by 0.05 a second, so each one a ship fight broke loose was solved every tick for well over a minute. Wreckage
  was the largest named group in the physics census at 700 or more moving bodies (10 to 18 Dec), when most of what moved was far from
  every player. Mobs, shots, anything still flying from a throw, held by a joint or tether, or over a planet is left alone.
  `wg_physics_far_items_slept_total` counts them.
- Radar consoles ask for blips at `wg.radar.request_hz` (15 a second) instead of twice a second, so a turning missile
  stops lurching between straight-line guesses, and the console finds each blip's grid from its own coordinates instead
  of a spatial query per blip per frame. `ShuttleNavControl`'s radar interval was zero, which divided by zero and drew
  the sweep line to a NaN point.
- Suit sensors, APCs, sound spammers and
  pickup magnets look for due work every third tick, locality loaders check twice a second, and a dry auto-drain
  searches for puddles every 5 s.
- A drydock break lifts its finished tiles together every 10 s (`WGDrydockJobComponent.Lifting`) instead of one at a
  time, since each lift resends every fixture of the hull (about 9 KB on a derelict, 50 KB on a big ship) to every player.
- The client Z-level sprite passes (`CEClientZLevelsPreAnimSystem`, `CEClientZLevelsPostAnimSystem`) walk only
  entities off the ground or just landed (`CESharedZLevelsSystem.WGRaised`), instead of every entity with Z physics.
  The full walk over about 52,000 entities took 38% of a live client's game thread. A height joins the list from
  server state, prediction or `SetZPosition`, so raise an entity through those rather than writing `LocalPosition`.
- Nav map deltas (`NavMapComponent.WGDelta`) name the chunks removed since the client's ack instead of listing every
  chunk on the grid, which cost about 30 KB per update on a planet map. The history keeps the newest removals
  (`NavMapSystem.WGRemoved`), and a client behind what it dropped gets a full state.
- A ship sale no longer stalls the tick. `WGHullRetireSystem` (in `_WG/Shipyard`) parks the hull on a paused map, then
  serialises and deletes it 4 ms per tick, and writes the YAML text on a worker. All at once, a 2,750-entity hull took
  about 600 ms to serialise and 150 ms to delete. It logs `Retired <hull>: copy ... delete ... longest ...`.
- One-second jobs take a tick each instead of landing together (`WGTickSpread`): radius heaters and drains. Wound
  overlay refreshes take a share per tick, and fixture damage and the atmos alerts console start on their own offsets.
  Radius heaters also look only for loose things to warm, not anchored or stored ones.
- `IgnitionSourceSystem` walks only lit sources (`WGLit`), and a ship's shield follows it with one transform call.
- More one-second jobs stop landing on one tick: Wolfmed body ticks are spread with `WGTickSpread`, and encounter
  zones, ship status, crew ship status and cargo load each start on their own part of the second.
- AI ship steering works every other tick and holds its input between (`ShipSteeringSystem`), and `FlammableSystem`
  looks for what's due every third tick.
- NPC ship crews cost less in a fleet fight. A gunner's costlier post checks and target re-checks run four times a second
  (`WGGunnerDutySystem.HoldsPost`), guns are aimed every other tick (`ShipTargetingSystem.WGAimPeriod`; a shot attempt
  lasts 0.2 s, so firing doesn't stop between), and steering runs its area searches every third turn and skips the
  sector maths when nothing is near. It places a hull by the bounds the grid keeps (`LocalAABB`), not by boxing every
  fixture each turn, which cost about 0.1 ms a tick in a battle and misplaced a hull built far from its grid's origin.
- `WGDeletedRefStateSystem` hand-writes the state of components whose references can outlive what they point at
  (projectiles, deeds, guest access, station grids). A generated state logged an error with a stack trace per deleted
  reference, per send, on the PVS threads. A deleted reference goes out as invalid, and set entries are left out.
- `WGStaleRefSweepSystem` clears deleted references from components that keep their generated state: step triggers,
  portal links and timeouts, vehicle riders, slime tamers and latch targets, and energy shield lockouts (which it also
  removes once they end), leap targets, parasite hosts and hand placeholders, once a second; action icons and holders every five seconds.
- `WGGridDeleteWatchSystem` logs any grid that takes at least 50 ms to delete, by name and entity count.
- The marked upstream edits skip idle-shuttle thruster work, avoid `Enum.GetValues` and nullable boxing on per-tick
  paths, stop `FlammableSystem` from crashing when igniting queues new fire events, and stop networking a thrown
  item's shooter (it outlived the shooter and sent a deleted entity every state).

### Per-tick cuts from a 160-player shift (2026-12-07)

The main thread was full, at about 985 ms of work a second. Figures are ms a second before the change.

- Radar requests, 32 (net dispatch, so no system's own time): what is sent of a blip is worked out once a tick, not once
  per radar that asks (`RadarBlipSystem.WGReport`). One bolted to its ship, as most are, comes straight from its
  transform, with no velocity or rotation sums. Neighbours mostly share a look, so it is compared before it is hashed.
- Artifact triggers, 14: the server checks each node every tenth tick (`BaseQueryUpdateXATSystem.CheckPeriod`). Timers
  still check every tick, since one is reset on the tick it runs out.
- Stomachs, 11: wait in a queue by their next update, as metabolizers do (`StomachSystem.WGDueQueue`).
- Thrusters, 10: four times a second, ships are asked once each whether they are in atmosphere, and only the thrusters of
  those that are, or that have been, are visited. Flames visit only the thrusters with something in them
  (`ThrusterSystem.WGBurn`).
- Health analyzers, 9.5: make no report while nobody has the window open.
- Planet drag, 5 to 15: asks each planet map for its own grids instead of walking every grid in the game.
- Generators, 7: `GetMaterialAmount` copied the whole storage and raised an event to read one number. Only an ore silo's
  client needs either. Lathes and everything else that asks gain too.
- Collision warnings, 6: swept every ship with a helm. Now only one with a player aboard, at its helm, or docked to one
  that has.

### The small costs that add up (same shift)

None is over 5 ms a second alone; together they are estimated at 40 to 50.

- Walks that only look for what is due come less often, while each timer keeps its rate: rotting every tenth tick; suit
  sensors and idle machine sounds every 15th; body heat, hunger, thirst, power cells and regenerating solutions
  every third; and five Wolfmed body systems every fifth (`WGTickSpread.DueSince`).
- Work nobody would notice is skipped: pain at zero, unwounded parts in the wound overlay, healing an unhurt mob, the
  camera recoil the server never has, snow on NPCs between scans, NPC grudges of those who have none, guns still cooling
  down, radiation from other maps, empty drains.
- The slow things are polled more slowly: failed organs once a second (at once for an organ that fails or a body that
  revives), consciousness every 2 s for a body on its feet, concussions and cargo weight every 2 s, open windows'
  range every fifth tick.
- Container IDs are built once a name (`WGContainerIdCache`), not once a lookup.
- Idle players: one asleep on a grid (or a ghost anywhere) with no input and a settled camera is left out of the mover
  walk (`MoverController.WGRest`), which runs twice a tick. It is checked each time, so input or a push counts at once.
- Needless sends: an `InputMover` for each change of direction, which its state doesn't hold, and the gas in each lung
  (`SolutionComponent.WGUnsent`), which no client reads.
- Map-scoped grids are walked when a grid appears, goes or changes map, and otherwise every tenth tick.
- Spikes: ship status goes out in five turns a second, new world chunks load over up to eight ticks, nearest first
  (`WorldControllerSystem.WGLoadSpread`), and gas exposure is spread over its second.

### Client messages, ship sensors and our own counts (164 players, 2026-12-22)

Figures are ms a second before the change.

- Radar requests, 17 from 221 a second: the server no longer sends the blips bolted to a ship again while they are the
  same (`RadarBlipSystem.WGBolted`).
- Collision warnings, 7.7: a hull standing still is looked for only along the ship's own path, and the few hulls that
  move are listed once a sweep.
- The entity census, 7.7: takes its prototype counts from `WGPrototypeFlow` instead of naming every entity it walks.
- Decals, 5.8: players are updated on the ticks decals are sent, every third, and at once when they change map, body or
  camera.
- Map-scoped grids, 5.2: players are matched to systems again only when a view point changes map or the grids were
  walked.
- Ship shields, 4.1: player positions are taken once for all shields, and a cold generator on a cold hull is skipped.
- Dormant planet sites, 3.8: ticks with nothing to pause, wake or sweep do nothing, and loose mobs are listed once for
  every square of open ground.
- Thruster sound, 3.7: ships with no engine firing are skipped.
- Helms, 2.6: only consoles with a window open are looked at, and pilots are checked for being able to act ten times a
  second.

### Physics and atmos tick cuts (2026-11 profile)

From a profile of live traces: physics cost about 82 ms/s of main-thread time and atmos about 52. Each change has a
cvar or gauge so it can be checked on the test server.

- Idle movers park (`MoverController.WGParking`). A mover that is asleep, with no input, player or relay, loses
  `ActiveInputMoverComponent` and gets `WGParkedMoverComponent`, so MoverController stops visiting about 1,150 of them
  each step to skip them. Its body waking, a move input, NPC steering, or a player attaching puts it back before the
  next mover walk. Every 10 ticks, parked movers are rechecked in case code set their input directly. Relay sources
  never park. `wg.movers.park false` returns them all. `wg_physics_idle_mover_skipped` now counts parked plus skipped.
- Idle helms let a hull sleep (`MoverController`, `wg.movers.idle_helm_sleep`). Upstream keeps a piloted hull awake
  whenever any input source answers, even with zero input. That is every NPC ship holding position, since a steerer
  answers with its held input between steering turns, and it keeps awake whatever is docked to it or touching it. A
  hull whose averaged input is all zero may now sleep once it is still. The first thrust wakes it, since `ApplyForce`
  and `ApplyTorque` wake a body before adding to it. A human pilot at zero input already counted as no input. Off
  restores upstream.
- A ship's shield is not moved when its ship has moved under 1 cm and turned under 0.0001 rad since the last move.
  Moving the shield reinserts every perimeter fixture, which was nearly all of the follower's cost. The gap never grows
  past that slack.
- Space wind skips its entity search on a high-pressure tile whose wind can't throw anything:
  `sqrt(difference) × 2.25` below `MovedByPressureComponent.ThrowForce`. Nothing below that pushes, and no prototype
  lowers `MoveResist` under it. `wg.atmos.wind_skip_weak false` searches every tile.
- Atmos keeps its grid atmosphere list (`AtmosphereSystem.WGGridCache`) instead of walking every grid each tick. A grid
  atmosphere's startup or removal marks it stale, and it is rebuilt every 5 s regardless.
- `WGAtmosGaugeSystem` reports atmos load every 5 s as `wg_atmos_load{measure, attended}`. The measures are grids,
  tiles, active tiles, high-pressure tiles, excited groups, hotspots, devices, pipe nets and delta-pressure entities. A
  grid counts as attended with a non-ghost player aboard or within 64 m. Wind searches and skips go to
  `wg_atmos_wind_searches_total` and `wg_atmos_wind_skips_total`. A view the player has
  elsewhere, such as a camera, counts as well.
- Atmos runs `wg.atmos.unattended_slowdown` (4) times slower on a grid that isn't attended (`AtmosphereSystem.WGIdle`).
  Gas and devices slow down together, so nothing overshoots, and a grid is back at full speed within 5 s of someone
  coming near. Grids with a reactor, turbine, TEG, gas extractor, gas sale point or crystallizer never slow down. Tests
  run it at 1.
- A grid's atmos only counts up on most ticks. Whether it is paused, on a map and complete is asked when its step is due,
  a grid where nothing changed skips the revalidate step, and the clock is read every 32 grid steps rather than on each
  revalidate (`AtmosphereSystem.WGStepsPerLagCheck`).
- The air leaves a body alone while it sleeps for want of a player near (`WGDormancySystem.BodySleeps`), as its breath,
  blood and own heat regulation already stood still then. `wg.atmos.sleeping_bodies_keep_heat false` lets the air go on
  cooling and hurting it.
- Body upkeep from the 2026-12-26 live traces (155 players, about 1,590 bodies):
  - `SharedBodySystem.WGKeptOrgans` keeps a body's organ list until a part or organ goes in or out, for the life tick and
    blood regeneration. A handler of a container event should still walk the body.
  - `PainSystem.WGRecovery` files only what hurts, by body. A body's parts recover together and its own pain is worked
    out once a second, not once for each part.
  - `ChemicalReactionSystem.WGPossible` checks only reactions whose reactants are all in the solution. Every change to a
    solution used to sort all reactions of each reagent into a set and ask the container about every one.
- A puddle that went to sleep is not queued again as well as by its waking, which left it in the queue twice and gave it
  two turns a second. Other spreaders keep that: smoke woken in the second it slept has always spread at that pace. A
  puddle over its limit with no free tile and no puddle beside it sleeps, until something opens or floor is laid beside it
  (`PuddleSystem.WGEnclosed`).
- A dry drain searches for puddles only if its part of the grid, or of another grid in reach, holds one
  (`DrainSystem.WGPuddleMap`).
- A vent or scrubber wakes its tile only in a cycle it moves gas (`wg.atmos.idle_devices_rest`). Upstream wakes it every
  cycle, so every powered one keeps atmos working on a room at rest.
- Delta pressure no longer clears its empty damage queue every step. That took a lock each time, where a live trace put
  about 4 ms/s.
- A stomach that digested nothing this second skips its chemistry update (`StomachSystem`), which reached 10 ms/s late
  in a round.
- AI ship steering was already throttled before this profile: a new input every other tick and an obstacle search every
  third turn. An AI ship therefore reacts up to 2 ticks late to steering and up to 6 ticks late to a new obstacle. This
  round adds no further delay.
- Delta-pressure damage runs serially because `atmos.delta_pressure_parallel_batch_size` is 500: 1,000 entities a pass
  is 2 batches, which ParallelManager runs inline. Whether 125 (parallel) is faster needs a live A/B. It is a cvar, so
  no code change is needed.

### Hiccup instruments (2026-11 WUFF batch)

In 200 hiccup reports from 20-21 Nov, most tick drops were spent in the engine's EntityNet stage, which handles
client messages, and 23 were whole-process freezes with no readings at all. These two systems name the cause next time.

- `WGNetDispatchWatchSystem` times every client message by type and exports `wg_net_dispatch_seconds{type}`. A BUI
  message is named by the message inside it (`BUI ShuttleConsoleFTLRequestMessage`), an input by its key function
  (`Input Use`). A message whose handlers take `wg.net.slow_message_ms` (25) or more is logged with its sender and
  target, and `wg.slow_tick_ms` lines name the tick's slowest message. It hooks the engine's
  `ReceivedSystemMessage`, which fires after each message's two raises, so a message is timed from the end of the one
  before it (`WGDispatchClock`). The first message of a tick is charged what the EntityNet stage took less the rest.
  `wg.net.dispatch_watch false` unhooks it.
- `WGGcWatchSystem` logs any gap between ticks of `wg.gc.stall_warn_seconds` (2) or more with how much of it was GC
  pause, and GC pauses of `wg.gc.pause_warn_ms` (500) or more in a second. It exports `wg_gc_heap_bytes{part}`
  (gen0, gen1, gen2, loh, poh, heap, fragmented, committed) every 5 s and `wg_gc_pause_seconds_total`, so heap growth
  can be told apart from native memory.
- `WGTickWatchSystem` (Dormancy) exports the work in every tick as `wg_tick_seconds` and logs each tick past
  `wg.slow_tick_ms` (100; 0 turns it off) with the UTC time, the round, the six systems or engine stages that took the
  most, any GC pause, players and entities. `wg_slow_ticks_total` counts them all; at most one a second is written.
- `WGBuildInfoSystem` exports `wg_build_info`, always 1, labelled with the build, the engine, both commits and the test
  merged pull requests, so stored metrics can be told apart by build. Only a packaged build names its own commit; the
  label is empty in any other.

### Client messages that did too much (same batch)

- Laser-pointer guns (`WGAimThrottle`) sent their aim every tick for every held pointer, wielded or not, and each one
  dirtied the one component that carries every pointer's line to every player. The client now sends a wielded pointer's
  aim when its target changes, it turns 2° or the holder moves 10 cm, at most 10 times a second, and every 0.25 s
  while it holds still (the server falls back to the holder's facing after 0.5 s). The server takes at most 20 a
  second per pointer, and a line that moved under 5 cm isn't sent again.
- The ghost orbit list is built once per `wg.ghost.orbit_share_seconds` (4) for ordinary ghosts and once for admins,
  and each asker gets it without themselves (`GhostOrbitSystem.SharedTargets`). Each build walks every mob in the
  world, and every open menu asks every 5 s. Tests run it at 0.
- A fire-control console's state is rebuilt at most 4 times a second for fire messages, which the cursor sends 10
  times a second; one held back follows when the interval is up (`FireControlSystem.WGFireUi`). Its refresh message,
  which walks every weapon in the world, runs once a second per console.
- Radar hitscan lines go to a radar when any part of the line passes within range (`RadarBlipSystem.WGLineInReach`).
  The upstream test dropped lines that ended in range and sent every line far from it. Missile arcs go only with
  missiles whose blips the radar is sent.
- A shipyard console shows a hull appraisal up to 15 s old (`ShipyardSystem.WGShownAppraisal`) instead of pricing every
  entity aboard on open and on each ID change; the sale itself still appraises afresh.
- `MapMigrationSystem.WGCache` keeps the parsed prototype migration files (`migration.yml` and two more, 330 KB). Every
  grid load parsed them again on the main thread, about 7 ms each (live traces, 2026-12-18). A prototype reload reads
  them again.
- `WGGridLoadSystem` loads a grid file over several ticks: parsed on a worker, then built, started and map-initialised on
  a paused map of its own, all loads together within `wg.perf.grid_load_budget_ms` (4) a tick. Bought ships go first;
  encounter ships, bluespace grids, operations in space and the Coda's sites use it too. With `wholeMap` it takes the one
  grid out of a whole map's file, as the Echo needs of Central's. The engine's `BeginLoadGrid` and `StepLoad` do the
  building. The hull is map-initialised paused, as in a one-call load, so `MapInitEvent` handlers that look for other
  things on their grid need `AllEntityQuery` (`AutoLinkSystem` does now). With `mapInit: false` the grid is left for the
  map it is placed on to initialise (RoundPrebuild), and `Finish` does the rest of a load at once.
  `WGGridFileReader.ReadMapAsync` takes a map file of one grid apart, so that its grid can be loaded this way too. Code that uses `AllEntityQuery` can meet entities of a half-built grid; `EntityQueryEnumerator` skips them.
  A grid given up while it is being built is built to the end and then deleted, since systems trip over half of one.
- `SharedStorageSystem.WGFreeSpot` marks a storage's stored items on a map of its grid once per search for a free spot.
  Pickup magnets stop at `wg.perf.magnet_budget_ms` (4) a tick and go on 3 ticks later.
- A dungeon job places a room an entity at a time within its slice, and logs any step of 15 ms or more with the line it
  ended at.
- `WGGridFileReader` reads and parses a grid file on the thread pool and loads the parsed data on the main thread, as
  planet sites already did. A staged encounter hull now loads this way, waiting a few ticks for the parse instead of
  doing it in one. Contract wrecks still load in one go; round-setup ships are parsed when their leader picks them (see
  the RoundSetup README).
- Buying a ship takes two steps (`wg.shipyard.async_purchase`, on; tests run it off). A shipyard console's purchase
  starts its hull's parse, says the ship is being prepared and returns; once the parse is done
  (`ShipyardSystem.WGFinishPurchases`), the same purchase runs again from the top, so the card, access, funds and voucher
  are checked on the state then, and the hull loads from the parsed data (`WGLoadHull`). A second order at the console
  meanwhile is refused. The used ship lot does the same (`TraderUsedShipsSystem.WGDeferBuy`), unpacking and parsing a
  listing's saved YAML on a worker (`UsedShipListing.ParseAsync`). Nothing is charged until the hull has loaded.

### Single-tick spikes (same batch)

- Wolfmed infection ran every infected wound, part and septic body on the server on one tick every 5 s, which reached
  the top p99 bucket (17 ms or more) in 16 of the 200 reports. It now files the work by body and runs each body on its
  own tick of the window, corpses and loose limbs every 30 s; see the Wolfmed README. Condition emotes check each body
  on its own tick of their 8 s interval.
- Round setup sends a broadcast's viewer snapshots at most 12 a tick instead of all at once (`WGRoundSetupSystem`).
- Bullet-sized explosions (`WGProcessMicroExplosions`) count against the same per-tick explosion budget as full ones;
  they ran before its stopwatch started, so a tick could spend both budgets.
- Pickup magnets reuse one lookup set, and a magnet over a pile of 64 or more things it can take none of looks again in
  5 s instead of 1 (`MagnetPickupSystem`). One that took something keeps its one-second scan.
- Hull fragments shed in a break-up are judged at most 4 ms a tick (`WGFragmentCleanupSystem`); the rest wait.
- The station job list goes to every player at most once a second (`StationJobsSystem`).
- A ship asked about for the first time is read from one survey per tick (`WGCrewShipStatusSystem.SurveyThisTick`),
  not from four walks of every weapon, thruster and crewman each, so a fleet arriving costs one survey. Watched ships
  were already read from the one-second survey.
- Encounter judging indexes the living crew once (`WGEncounterSystem.IndexCrew`) and reads it for every ship's
  `HasLivingCrew` and `HasLivingEngineer`, which judging asks several times a ship. The index is used only inside
  `Judge` and rebuilt after an encounter resolves; everywhere else those still walk the crew as before.

### Memory that grew all round (same batch)

Process memory climbed about 1.4 GB an hour, 23 GB to 51 GB over one 20 h round, with the entity count flat.

- A round keeps at most `wg.admin_logs.cache_max` (250,000) admin logs in memory. Past it the round's cache is dropped
  and its searches go to the database, which has every log (`AdminLogManager.WGCacheCap`); before, every log of the
  round stayed in memory, three rounds deep.
- Built planet navmesh chunks nobody has been near for `wg.pathfinding.evict_idle_seconds` (300) are freed and left to
  build again on demand; see the Planets README. `wg_pathfinding_planet_chunks` counts what is built.
- The photo store keeps about 256 images in memory, letting the oldest go once held two minutes and saved, to be read
  from the database again when asked for (`PhotoStoreSystem.Hold`). It is a soft cap: images younger than that or
  not yet written stay past it.

### Ship purchases and the freeze clock (2026-11-23 batch)

200 hiccup reports from 21 to 23 Nov (180 tick drops, 20 freezes). The restart at 16:37 UTC on 22 Nov brought in the
batch above; 127 reports come from before it and 73 from after.

- The EntityNet spikes were ship purchases. EntityNet grew by 200 ms/s or more in 63 reports before the restart and in
  none after, while ShipyardSystem, where a purchase now runs, was the worst system in 37 of the 73. Parsing the hull on
  a worker didn't make the spikes smaller, and they grow with the world: a median of 286 ms/s under 700k entities and
  620 ms/s over 800k, the worst at 5 ticks a second. So most of the cost is loading the hull and the rest of the
  purchase, not reading the YAML.
- A purchase now loads its hull on one tick and runs on the next (`ShipyardSystem.WGAsyncPurchase`). At most one hull
  loads a tick, never on a tick a purchase runs, and a purchase turned away after the load deletes its hull. Each logs
  `Bought <hull> at <console>: ... load ... purchase ...` with both times, the hull's entity count and the GC pause in
  each, and exports `wg_shipyard_purchase_seconds{step}`, so the next batch shows which half to cut.
  `TryPurchaseShuttle` no longer appraises the hull just to log the price.
- The freezes keep a 10-minute clock that isn't the game's own. Within a run they come 10, 20, 30 or more minutes apart
  to the second, and where they fall in the 10 minutes carries over the restarts on 21 Nov (between 11:40 and 14:00)
  and 22 Nov (16:37): xx:x8:49 to xx:x9:14 on 21 Nov until 23:30, then xx:x0:53, and xx:x4:17 to xx:x4:22 on 22 and 23 Nov. Look
  first at something on a wall-clock schedule outside the game, such as
  the panel, a scheduled task, a backup or the database. `WGGcWatchSystem`'s stall lines say whether the tick loop
  itself stopped and how much of the stop was GC.
- Memory grew about 810 MB an hour after the restart, against 1,500 to 2,000 before it, while entities still climbed
  from 627k to 864k, so the memory caps above hold.

### Queries that walked the wrong table (2026-11-29 peak profile)

A query walks the table of its first component and looks the others up per entity, so putting a common component
first walks far more entities than the query can return. The main-thread profile of 07:39 to 08:05 CET on 29 Nov
showed these.

- `BallisticAmmoSelfRefillerSystem` walked every ballistic ammo provider (every gun, magazine and box) each tick to
  find a few self-refilling guns: 11.9 ms/s, nearly all in its own loop. It starts from the refiller now.
- `MoverController.HandleShuttleMovement` walked every grid's shuttle component each physics step to find the piloted
  ones (within 12.3 ms/s of shuttle movement). It starts from `PilotedShuttleComponent`.
- `XenoborgExtractorSystem` walked every power consumer each tick to find the extractors.
- An NPC janitor's run start walked every tagged entity in the world for rubbish; rubbish lying loose is a child of
  the grid, so it walks the grid's children. An engineer's fuel search starts from stacks rather than from everything
  made of a material.
- `SpawnItemsOnUseSystem` priced a holder by spawning and deleting a sample of each item it can give, every time it
  was priced. Filling storage at map init priced every box this way, which took 23 to 32% of three of the eleven ticks
  over 100 ms in the profile. A sampled price is kept for 5 minutes per prototype (`SpawnItemsOnUseSystem.WGPriceCache`)
  and dropped when entity prototypes reload.

### Metabolizers come off a queue (2026-11-29 peak profile)

- `MetabolizerSystem` walked every metabolizing organ in the world each tick to find the few that were due:
  22.9 ms/s at peak, of which only 3.2 was metabolising. Metabolizers now wait in a queue ordered by
  `NextUpdate` (`MetabolizerSystem.WGDueQueue`), so a tick takes off only the due ones and puts them back at their new
  time. They join at component startup (entities loaded already map-initialised get no map init), map init and
  unpause. A removed, deleted or paused one is dropped when it comes due; unpausing queues it again. One pushed later
  since it was queued goes back at its new time. Each still updates at most once a tick, as before.
### The crew manifest (2026-11-29 traces)

- Live traces of two trader purchases at Caelestinus Central put 589 of 596 ms and 596 of 620 ms of the purchase in
  `CrewManifestSystem.BuildCrewManifest`. The purchase syncs the station's records, the sync raises a record event for
  every record read since the last one, and each event rebuilt the whole manifest (every player's card and job) only
  to throw the result away. Player spawns and record removals did the same.
- The record events now only mark the manifest stale (`CrewManifestSystem.WGTickCache`). It is built when a manifest
  window or PDA asks for it, at most once a tick, and everyone who asks in that tick gets the same build.
  `WGBuilds` counts the builds.
- A build matched each player's job title against every job prototype by localised name, which localised every job
  once per player. `WGJobTitleIndexSystem` keeps a map from localised name to the first matching job, rebuilt when
  job prototypes reload. The manifest and `GetJobFromID` look titles up there. Opening the PDA's crew manifest was
  logged as a 33 to 59 ms slow client message.
- The build found the players with a query that started from `MetaDataComponent`, so it walked every entity in the
  world (about 600k at peak) to find some 140 players. It starts from `ActorComponent` now. The order of the result
  doesn't change, since the entries are sorted afterwards. At peak on 29 Nov, a records sync of these builds held a
  single tick for 2.6 s and another for 2.7 s.
- The freezes above came from the panel. SSymphony builds the guidebook on Node's main thread every 10 minutes, so its
  metrics scrape timed out while the game kept ticking. On 29 Nov the game answered `/status` and sent its watchdog
  ping all through one.

### NPCs, the navmesh and fire (2026-12 traces)

From traces of rounds 462 and 467 (134 to 140 players), in ms of main thread a second: NPC planning 26, NPC steering 8,
the navmesh 12 to 16, and fire up to 15 late in round 467.

- Hostile searches (`NpcFactionSystem.WGIndex`). An NPC looking for hostiles had the engine walk every wall, cable and
  item in its view to find the few mobs. Faction members are now filed by grid and 16 m square, again at most every
  `wg.npc.faction_index_seconds` (0.25; 0 turns it off) when someone searches. Each one found is checked where it stands
  now, so a stale filing can only make a hostile noticed late. A member with no hostile factions searches for nothing.
- Empty searches (`NPCUtilitySystem.WGEmptySearch`). An NPC that looks for food, puddles or the like and finds nothing it
  wants doesn't look again for `wg.npc.empty_search_seconds` (0.9; 0 turns it off), which skips about every second plan's
  search. Searches for hostiles are never put off.
- NPC steering made two lookups of the same spot each turn, for walls and then for friends. It makes one.
- The path search kept entries in its queue after it had found a cheaper way to the same place, walked them again and
  counted them against its limit of 512. It drops them now. It also told polygons apart by hashing eight fields and
  does so by reference. The same routes took half the time in a benchmark of the search on its own.
- Steering worked out twelve cosines where a dot product with a fixed table does, and simplified each new path into a
  list that nothing read.
- Navmesh rebuilds (`PathfindingSystem.WGBuild`). Upstream rebuilds a chunk whenever any body in it starts or stops
  colliding, which every bullet, casing and picked-up item does. Bodies that can't block a path no longer count
  (`wg.pathfinding.skip_loose`). A rebuild makes one entity lookup rather than one for each of 64 tiles
  (`wg.pathfinding.chunk_lookup`), merges no lines on a tile that is the same all over, keeps the polygons of
  unchanged tiles and links only the changed ones again. A single chunk is built without the thread pool.
  `wg_pathfinding_chunks_built_total` counts rebuilds. A blocking body that leaves its grid or is deleted now
  rebuilds the chunk it left, which upstream only did by accident when debris fell there.
- [Fire](../Fire/README.md) tracks burning, wet and resisting entities to avoid walking every flammable entity.
  The `wg_flammable_active` gauge reports the size of that list.

### Heavy load, 150+ players (8-9 Dec)

From 24 h of live readings: at 150-165 players the tick held 30/s up to about 750,000 entities and fell to 23-25 past
800,000, with `PhysicsSystem` rising about 28 ms/s per 100,000 entities. Systems took about 770 ms of every second
and the game state send about 150, so any burst dropped ticks.

- Ship guns (`WGTurretTraverseSystem`): every ship gun has a traverse component and nearly all of them sit idle, but
  the update walked them all every tick. It now walks only the guns with an aim point, and a gun leaves the list when it
  stops following one. About 9 ms/s at 150 players.
- Encounter hulls go over several ticks. A ship that goes back to simulation, ends its encounter or is thrown away
  mid-build was deleted with its whole hull in one tick (`LinkedLifecycleGridSystem.UnparentPlayersFromGrid`, now with
  `wgSpread`). It now leaves its map at once and is emptied under `wg.grid_delete_budget_ms` by
  `WGGridDeleteSystem.TryQueueDel`, as sold and broken ships already were. The encounter spikes in the hiccup reports
  reached 60 ms/s; a big hull could stall one tick for hundreds of ms. Tests run with the budget at 0, which deletes at
  once as before.
- Light exposure (`ShadekinSystem.GetLightExposure`, behind light sensitivity and Shadekin): a light whose radius
  can't reach the body is passed over before its occlusion ray, which the ray's own range test then failed anyway.
  The answer is the same. Light sensitivity cost about 9 ms/s at 155 players.
- Asteroid rocks of an unloaded chunk wait 5 minutes in the `WGAsteroids` collection queue, not 1. A chunk that
  loads again before then keeps its rocks; one whose rocks are all gone lays out a new field. With ships coming and
  going past Caelestinus Central, the live server deleted and respawned up to 17,500 rock grids an hour, nearly all of
  them through this queue (15,639 in 50 minutes on 9 Dec, 10 of them by grid cleanup).
- The entity census keeps its list of entities between counts, instead of a new 800,000-entry array each time.
- The projectile sweep reads the physics speed limit once, not once per round per pass.

### Fewer entities (13 Dec)

At the 12-13 December peak the server held 761,603 entities with 132 players, and its systems' cost follows that count
more than the players: 837 ms/s at 103 players and 815,000 entities, 737 at 142 players and 690,000. The census gives
what they are.

- Atmos fix markers, 18,600 (`WGAtmosFixMarkerSystem`): only `fixgridatmos` reads them. One is deleted as its grid
  enters play and its mode kept in the grid's `WGAtmosFixTilesComponent`, which the command reads as well and which a
  piece that breaks off or is put back takes along. Maps being edited keep theirs.
- Planet edges, 18,000: a rim of rock tiles in place of one wall entity a tile (see the Planets README).
- World chunks, 39,800: an unloaded chunk with no rocks left goes after 30 seconds, not 10 minutes. Since 29 December a
  loaded chunk that laid out no rocks is data as well (`WorldControllerSystem.WGEmptyChunks`, `wg.worldgen.empty_chunks_as_data`,
  on): its entity is made, asked for its rocks and deleted, and the controller remembers who loads it. It gets an entity
  again, still loaded, when a rock has to belong to it (`GetOrCreateChunk`). Ask whether a chunk is loaded with
  `WGTryGetLoaders`, which makes nothing: `controller.Chunks` holds only the chunks that have entities.
- Corruption (`WGCorruptionSystem.Park`): a tile that a ward, scorched ground, a full hull or its Monolith's limit stops
  leaves the spreader and tries again every 10 s. Each of them was looked at every second. A dying tile leaves it for good.
- Walked less often, each with the time since its last walk: generators every fifth tick, the damage buzz every fifth,
  vending machines every third and ore magnets every third. A closed crate machine is no longer redrawn every tick, and
  a personal shield that is off, down and whole is passed over.
- A solution whose container is gone is sent quietly (`WGDeletedRefStateSystem`), not with a logged stack trace a send.
### Ghost loop and station AI windows (12-13 Dec)

- A hull being emptied by `WGGridDeleteSystem` isn't terminating yet, so the mind of a ghost deleted with it put a new
  ghost back on it, which was deleted in turn. Up to 680 ghosts a second were made this way for 48 minutes; the hull
  never went, took the whole budget every tick (60 ms/s) and held up every hull queued behind it, over 40,000 entities.
  Ghosts are now left where they are when a hull goes to the graveyard, `GhostSystem` spawns none there
  (`IsGraveyard`), and a hull that hasn't shrunk for 30 ticks is deleted whole, with a warning in the log. `MobObserver`
  among the census's most spawned is the sign of it.
- Dungeon events (`BluespaceErrorRule`), fragments and operations leave through the same queue. A dungeon of 20,000 to
  30,000 entities stalled the server for 440 to 660 ms as it went.
- A station AI's open windows had their camera vision worked out every tick, because
  `SharedStationAiSystem.OnAiBuiCheck` answers before the every-fifth-tick limit on window range checks. It now keeps to
  the same ticks. One AI player cost 14 to 25 ms/s.
- Costs from the 18 December profile (round 523, about 110 players):
  - `RoboticArmSystem` took a median 71 ms in 462 slow ticks of round 522. Each arm checked its whole pile against its
    filter and destination twice a second; it now looks through 32 items at a time, and an idle arm sends no state.
  - Breathing on internals, bumps, throws and repeated noises are light sounds too.
  - So are doors opening, closing and refusing, and a break nobody could hear plays nothing.
  - `SharedNavMapSystem.OnGetState` was 36% of the time spent building entity states. A tile that looks the same after a
    wall or door changes no longer sends the map, and a delta for a beacon or region skips the chunks.
  - The client tells the server about typing only when the indicator changes, not on every key.
  - `WGEncounterSchedulerSystem.NearHiddenStation` was about 87% of the contract system's time: for every site tried it
    walked every grid on the server, asteroids included. It walks station grids only.
  - `GridSplitEvent` made the power and atmos monitoring consoles map every piece of a broken hull, about 40% of
    `ExplosionSystem` in a ship battle. A piece with no console is left unmapped (`WGDropCableMap`, `WGDropPipeMap`)
    until a console stands on it, which maps it whole.

### One-second work spread over its second (22 Dec)

On the live server at 164 players the main thread was full. Of 1,790 slow ticks since 20 December, Temperature was among
the three slowest systems in 493 and the world controller in 424. These systems did a whole period of work in one tick,
3.3 to 7.5 ms at the 99th percentile, and several landed on the same tick.

- `WGTickBuckets` now gives each entity its own tick of the second in Pain, Barotrauma, thermal signatures, the gravity
  well and the synthetic HUD (half a second there). `WGPassShare` is for a pass that keeps its own timer: shield and
  fixture damage goes over half a second, and the ground cover scans and sends take a share of the players each tick.
- Temperature damage waits in one set per tick of the second (`TemperatureSystem.WGDamageSpread`).
- A grid's thermal total is added up over the second and published whole, so it is up to a second older than before but
  never half counted.
- The world controller's sweep, the cargo sweep and the crew lobby check run their parts on successive ticks. Lobby
  snapshots also stop for the tick once they have taken 2 ms.
- The power net solver needs every net at one moment, so it keeps its pass and starts on a different tick.
- Bloodstreams and respirators come off a queue as they fall due (`WGDueQueue`), as metabolizers do. Consciousness polls
  a list of the bodies being watched, health analyzers a list of the ones scanning somebody, and passive damage looks at
  the rest of a body only when its second is up. Light sensitivity works a body's speed out again only when its light
  level changed.

### Stalls in the middle of a round (2026-12-22)

From two days of slow-tick lines to 22 Dec and a live trace of round 536 at 157 players.

- The longest stalls, up to 5.3 s and charged to `GCQueueSystem` and `SpaceCleanupSystem`, were the main thread waiting
  to write a log line while the console held the log's lock. In the ten minutes traced, seven lines in ten were one per
  grid that moved map or went (`system.map`) or one per piece of space junk deleted. `WGQuietLogSystem` holds
  `system.map` to warnings, and space cleanup logs only its count unless `wg.cleanup.space_log` is on. A line that is
  written can still wait: that needs a change in the engine's console handler.
- A bluespace event loaded and moved all its grids on the tick it started, a median of 235 ms for the three scrap
  hulls every 35 to 40 minutes. `BluespaceErrorRule.WGLoadGrids` reads each file on a worker, loads the hull on a map of
  its own on one tick, moves and sets it up on the next, and only then starts the next grid. An event that ends first
  drops the rest. It logs `Brought in 3 grids for ...: longest load ..., longest move ...`.
- A point of interest arriving mid-shift takes its load, set-up and jump on a tick each (see the PoiArrivals README),
  and the Coda sites are placed one a tick at round start (see the CodaSites README).
- The performance page's heap figure came from `GC.GetTotalMemory`, which held one tick up for 173 ms. It is now what
  the last collection noted.
- Measured, not yet explained: pickup magnets have taken up to 211 ms of a tick. A slow tick in which they took 10 ms
  or more now says how many looked, what they found and took, the time in each, and which was slowest. `Retired <hull>`
  gives the steps of a copy that can't be split, and each cleanup pass says how long its walk of the world took.

### Walks of everything for the few that are busy (2026-12-29)

From rounds 565 and 566, at 27 ms a tick with 150 to 175 players. These systems walked every mob or machine each tick to
find the handful with something to do.

- `ClimbSystem.WGClimbing` keeps the bodies being moved onto something in a list. Clients still walk the few they know.
- Melee combat visits busy fighters each tick and everyone every third (see `WGMeleeCombatSystem.Update`).
- Disposal units and welders are walked every third tick, a welder with the time since the last walk.
- NPC steering runs in a plain loop over a kept list. It was a `Parallel.For` held to one thread, with a new array a tick.
- A shadekin's speed and state are refreshed only when the light on it changes.

Well bodies far from players rest as well (see the Dormancy README).

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Performance/AdminLogManager.WGCacheCap.cs`](AdminLogManager.WGCacheCap.cs)
- [`Content.Server/_WG/Performance/AtmosAlertsComputerSystem.WGBuckets.cs`](AtmosAlertsComputerSystem.WGBuckets.cs)
- [`Content.Server/_WG/Performance/AtmosMonitoringConsoleSystem.WGSplit.cs`](AtmosMonitoringConsoleSystem.WGSplit.cs)
- [`Content.Server/_WG/Performance/AtmosphereSystem.WGExposed.cs`](AtmosphereSystem.WGExposed.cs)
- [`Content.Server/_WG/Performance/AtmosphereSystem.WGGauges.cs`](AtmosphereSystem.WGGauges.cs)
- [`Content.Server/_WG/Performance/AtmosphereSystem.WGGridCache.cs`](AtmosphereSystem.WGGridCache.cs)
- [`Content.Server/_WG/Performance/AtmosphereSystem.WGIdle.cs`](AtmosphereSystem.WGIdle.cs)
- [`Content.Server/_WG/Performance/AtmosphereSystem.WGMonstermosLimit.cs`](AtmosphereSystem.WGMonstermosLimit.cs)
- [`Content.Server/_WG/Performance/AtmosphereSystem.WGWind.cs`](AtmosphereSystem.WGWind.cs)
- [`Content.Server/_WG/Performance/BloodstreamSystem.WGDueQueue.cs`](BloodstreamSystem.WGDueQueue.cs)
- [`Content.Server/_WG/Performance/BluespaceErrorRule.WGLoadGrids.cs`](BluespaceErrorRule.WGLoadGrids.cs)
- [`Content.Server/_WG/Performance/CEZLevelsSystem.WGGroundSample.cs`](CEZLevelsSystem.WGGroundSample.cs)
- [`Content.Server/_WG/Performance/CrewManifestSystem.WGTickCache.cs`](CrewManifestSystem.WGTickCache.cs)
- [`Content.Server/_WG/Performance/DebrisFeaturePlacerSystem.WGEmptyChunks.cs`](DebrisFeaturePlacerSystem.WGEmptyChunks.cs)
- [`Content.Server/_WG/Performance/DockingSystem.WGPlacement.cs`](DockingSystem.WGPlacement.cs)
- [`Content.Server/_WG/Performance/DrainSystem.WGPuddleMap.cs`](DrainSystem.WGPuddleMap.cs)
- [`Content.Server/_WG/Performance/EntityRadiusHeaterSystem.WGSpread.cs`](EntityRadiusHeaterSystem.WGSpread.cs)
- [`Content.Server/_WG/Performance/FireControlSystem.WGFireUi.cs`](FireControlSystem.WGFireUi.cs)
- [`Content.Server/_WG/Performance/GasVentScrubberSystem.WGRest.cs`](GasVentScrubberSystem.WGRest.cs)
- [`Content.Server/_WG/Performance/GCQueuePrototype.WGMinAge.cs`](GCQueuePrototype.WGMinAge.cs)
- [`Content.Server/_WG/Performance/GCQueueSystem.WGMinAge.cs`](GCQueueSystem.WGMinAge.cs)
- [`Content.Server/_WG/Performance/IgnitionSourceSystem.WGExposeRate.cs`](IgnitionSourceSystem.WGExposeRate.cs)
- [`Content.Server/_WG/Performance/IgnitionSourceSystem.WGLit.cs`](IgnitionSourceSystem.WGLit.cs)
- [`Content.Server/_WG/Performance/LocalityLoaderSystem.WGDespawn.cs`](LocalityLoaderSystem.WGDespawn.cs)
- [`Content.Server/_WG/Performance/MapMigrationSystem.WGCache.cs`](MapMigrationSystem.WGCache.cs)
- [`Content.Server/_WG/Performance/MetabolizerSystem.WGDueQueue.cs`](MetabolizerSystem.WGDueQueue.cs)
- [`Content.Server/_WG/Performance/MoverController.WGParking.cs`](MoverController.WGParking.cs)
- [`Content.Server/_WG/Performance/MoverController.WGRest.cs`](MoverController.WGRest.cs)
- [`Content.Server/_WG/Performance/MoverController.WGThrustFactors.cs`](MoverController.WGThrustFactors.cs)
- [`Content.Server/_WG/Performance/NavMapSystem.WGPlanetLayers.cs`](NavMapSystem.WGPlanetLayers.cs)
- [`Content.Server/_WG/Performance/NavMapSystem.WGRemoved.cs`](NavMapSystem.WGRemoved.cs)
- [`Content.Server/_WG/Performance/NPCRetaliationSystem.WGLapse.cs`](NPCRetaliationSystem.WGLapse.cs)
- [`Content.Server/_WG/Performance/NPCSteeringComponent.WGNearby.cs`](NPCSteeringComponent.WGNearby.cs)
- [`Content.Server/_WG/Performance/NPCSteeringSystem.WGNearby.cs`](NPCSteeringSystem.WGNearby.cs)
- [`Content.Server/_WG/Performance/NPCSteeringSystem.WGPath.cs`](NPCSteeringSystem.WGPath.cs)
- [`Content.Server/_WG/Performance/NPCUtilitySystem.WGEmptySearch.cs`](NPCUtilitySystem.WGEmptySearch.cs)
- [`Content.Server/_WG/Performance/PathfindingSystem.WGBuild.cs`](PathfindingSystem.WGBuild.cs)
- [`Content.Server/_WG/Performance/PathfindingSystem.WGBuildTime.cs`](PathfindingSystem.WGBuildTime.cs)
- [`Content.Server/_WG/Performance/PathfindingSystem.WGIdleGrids.cs`](PathfindingSystem.WGIdleGrids.cs)
- [`Content.Server/_WG/Performance/PathfindingSystem.WGSlice.cs`](PathfindingSystem.WGSlice.cs)
- [`Content.Server/_WG/Performance/PowerMonitoringConsoleSystem.WGSplit.cs`](PowerMonitoringConsoleSystem.WGSplit.cs)
- [`Content.Server/_WG/Performance/PuddleSystem.WGEnclosed.cs`](PuddleSystem.WGEnclosed.cs)
- [`Content.Server/_WG/Performance/RadarBlipSystem.WGBolted.cs`](RadarBlipSystem.WGBolted.cs)
- [`Content.Server/_WG/Performance/RadarBlipSystem.WGCache.cs`](RadarBlipSystem.WGCache.cs)
- [`Content.Server/_WG/Performance/RadarBlipSystem.WGFixed.cs`](RadarBlipSystem.WGFixed.cs)
- [`Content.Server/_WG/Performance/RadarBlipSystem.WGReport.cs`](RadarBlipSystem.WGReport.cs)
- [`Content.Server/_WG/Performance/RadiationSystem.WGMaps.cs`](RadiationSystem.WGMaps.cs)
- [`Content.Server/_WG/Performance/RespiratorSystem.WGDueQueue.cs`](RespiratorSystem.WGDueQueue.cs)
- [`Content.Server/_WG/Performance/ShipSteererComponent.WGStagger.cs`](ShipSteererComponent.WGStagger.cs)
- [`Content.Server/_WG/Performance/ShipyardSystem.WGAppraisal.cs`](ShipyardSystem.WGAppraisal.cs)
- [`Content.Server/_WG/Performance/ShipyardSystem.WGAsyncPurchase.cs`](ShipyardSystem.WGAsyncPurchase.cs)
- [`Content.Server/_WG/Performance/ShuttleConsoleSystem.WGDocks.cs`](ShuttleConsoleSystem.WGDocks.cs)
- [`Content.Server/_WG/Performance/SimpleFloorPlanPopulatorSystem.WGBudget.cs`](SimpleFloorPlanPopulatorSystem.WGBudget.cs)
- [`Content.Server/_WG/Performance/SpawnItemsOnUseSystem.WGPriceCache.cs`](SpawnItemsOnUseSystem.WGPriceCache.cs)
- [`Content.Server/_WG/Performance/StomachSystem.WGDueQueue.cs`](StomachSystem.WGDueQueue.cs)
- [`Content.Server/_WG/Performance/TemperatureSystem.WGDamageSpread.cs`](TemperatureSystem.WGDamageSpread.cs)
- [`Content.Server/_WG/Performance/ThrusterSystem.WGBurn.cs`](ThrusterSystem.WGBurn.cs)
- [`Content.Server/_WG/Performance/WGAsteroidCullSystem.cs`](WGAsteroidCullSystem.cs)
- [`Content.Server/_WG/Performance/WGAtmosFixMarkerSystem.cs`](WGAtmosFixMarkerSystem.cs)
- [`Content.Server/_WG/Performance/WGAtmosGaugeSystem.cs`](WGAtmosGaugeSystem.cs)
- [`Content.Server/_WG/Performance/WGBeltJamSystem.cs`](WGBeltJamSystem.cs)
- [`Content.Server/_WG/Performance/WGBluespaceGridLoadComponent.cs`](WGBluespaceGridLoadComponent.cs)
- [`Content.Server/_WG/Performance/WGBuildInfoSystem.cs`](WGBuildInfoSystem.cs)
- [`Content.Server/_WG/Performance/WGCrewManifestInvalidationSystem.cs`](WGCrewManifestInvalidationSystem.cs)
- [`Content.Server/_WG/Performance/WGDispatchClock.cs`](WGDispatchClock.cs)
- [`Content.Server/_WG/Performance/WGDockIndexSystem.cs`](WGDockIndexSystem.cs)
- [`Content.Server/_WG/Performance/WGDueQueue.cs`](WGDueQueue.cs)
- [`Content.Server/_WG/Performance/WGFarItemSleepSystem.cs`](WGFarItemSleepSystem.cs)
- [`Content.Server/_WG/Performance/WGGcClock.cs`](WGGcClock.cs)
- [`Content.Server/_WG/Performance/WGGcWatchSystem.cs`](WGGcWatchSystem.cs)
- [`Content.Server/_WG/Performance/WGGridDeleteSystem.cs`](WGGridDeleteSystem.cs)
- [`Content.Server/_WG/Performance/WGGridDeleteWatchSystem.cs`](WGGridDeleteWatchSystem.cs)
- [`Content.Server/_WG/Performance/WGGridFileReader.cs`](WGGridFileReader.cs)
- [`Content.Server/_WG/Performance/WGGridLoadSystem.cs`](WGGridLoadSystem.cs)
- [`Content.Server/_WG/Performance/WGJamSleepSystem.cs`](WGJamSleepSystem.cs)
- [`Content.Server/_WG/Performance/WGJobTitleIndexSystem.cs`](WGJobTitleIndexSystem.cs)
- [`Content.Server/_WG/Performance/WGLightIndexSystem.cs`](WGLightIndexSystem.cs)
- [`Content.Server/_WG/Performance/WGLightSoundSystem.cs`](WGLightSoundSystem.cs)
- [`Content.Server/_WG/Performance/WGNetDispatchWatchSystem.cs`](WGNetDispatchWatchSystem.cs)
- [`Content.Server/_WG/Performance/WGNpcSearchSystem.cs`](WGNpcSearchSystem.cs)
- [`Content.Server/_WG/Performance/WGParkedMoverComponent.cs`](WGParkedMoverComponent.cs)
- [`Content.Server/_WG/Performance/WGQuietLogSystem.cs`](WGQuietLogSystem.cs)
- [`Content.Server/_WG/Performance/WGRequestCap.cs`](WGRequestCap.cs)
- [`Content.Server/_WG/Performance/WGSerializerWarmupSystem.cs`](WGSerializerWarmupSystem.cs)
- [`Content.Server/_WG/Performance/WorldControllerSystem.WGEmptyChunks.cs`](WorldControllerSystem.WGEmptyChunks.cs)
- [`Content.Server/_WG/Performance/WorldControllerSystem.WGFreeChunks.cs`](WorldControllerSystem.WGFreeChunks.cs)
- [`Content.Server/_WG/Performance/WorldControllerSystem.WGIdleHelms.cs`](WorldControllerSystem.WGIdleHelms.cs)
- [`Content.Server/_WG/Performance/WorldControllerSystem.WGLoadSpread.cs`](WorldControllerSystem.WGLoadSpread.cs)
- [`Content.Server/_WG/Performance/WorldControllerSystem.WGSweepParts.cs`](WorldControllerSystem.WGSweepParts.cs)
- [`Content.Server/_WG/Performance/WorldControllerSystem.WGUnloadGrace.cs`](WorldControllerSystem.WGUnloadGrace.cs)

### Shared

- [`Content.Shared/_WG/Performance/BodyComponent.WGOrgans.cs`](../../../Content.Shared/_WG/Performance/BodyComponent.WGOrgans.cs)
- [`Content.Shared/_WG/Performance/CESharedZLevelsSystem.WGRaised.cs`](../../../Content.Shared/_WG/Performance/CESharedZLevelsSystem.WGRaised.cs)
- [`Content.Shared/_WG/Performance/CESharedZLevelsSystem.WGWallRegion.cs`](../../../Content.Shared/_WG/Performance/CESharedZLevelsSystem.WGWallRegion.cs)
- [`Content.Shared/_WG/Performance/ChemicalReactionSystem.WGPossible.cs`](../../../Content.Shared/_WG/Performance/ChemicalReactionSystem.WGPossible.cs)
- [`Content.Shared/_WG/Performance/ClimbSystem.WGClimbing.cs`](../../../Content.Shared/_WG/Performance/ClimbSystem.WGClimbing.cs)
- [`Content.Shared/_WG/Performance/FixtureDamageDealerSystem.WGPassSpread.cs`](../../../Content.Shared/_WG/Performance/FixtureDamageDealerSystem.WGPassSpread.cs)
- [`Content.Shared/_WG/Performance/NavMapComponent.WGDelta.cs`](../../../Content.Shared/_WG/Performance/NavMapComponent.WGDelta.cs)
- [`Content.Shared/_WG/Performance/NpcFactionMemberComponent.WGIndex.cs`](../../../Content.Shared/_WG/Performance/NpcFactionMemberComponent.WGIndex.cs)
- [`Content.Shared/_WG/Performance/NpcFactionSystem.WGIndex.cs`](../../../Content.Shared/_WG/Performance/NpcFactionSystem.WGIndex.cs)
- [`Content.Shared/_WG/Performance/PainComponent.WGRecovery.cs`](../../../Content.Shared/_WG/Performance/PainComponent.WGRecovery.cs)
- [`Content.Shared/_WG/Performance/PainSystem.WGRecovery.cs`](../../../Content.Shared/_WG/Performance/PainSystem.WGRecovery.cs)
- [`Content.Shared/_WG/Performance/PassiveDamageSystem.WGPace.cs`](../../../Content.Shared/_WG/Performance/PassiveDamageSystem.WGPace.cs)
- [`Content.Shared/_WG/Performance/RoofComponent.WGDelta.cs`](../../../Content.Shared/_WG/Performance/RoofComponent.WGDelta.cs)
- [`Content.Shared/_WG/Performance/SharedBodySystem.WGOrgans.cs`](../../../Content.Shared/_WG/Performance/SharedBodySystem.WGOrgans.cs)
- [`Content.Shared/_WG/Performance/SharedGravitySystem.WGRefresh.cs`](../../../Content.Shared/_WG/Performance/SharedGravitySystem.WGRefresh.cs)
- [`Content.Shared/_WG/Performance/SharedGunSystem.WGLightSound.cs`](../../../Content.Shared/_WG/Performance/SharedGunSystem.WGLightSound.cs)
- [`Content.Shared/_WG/Performance/SharedMoverController.WGAroundCollider.cs`](../../../Content.Shared/_WG/Performance/SharedMoverController.WGAroundCollider.cs)
- [`Content.Shared/_WG/Performance/SharedMoverController.WGLightSound.cs`](../../../Content.Shared/_WG/Performance/SharedMoverController.WGLightSound.cs)
- [`Content.Shared/_WG/Performance/SharedMoverController.WGRest.cs`](../../../Content.Shared/_WG/Performance/SharedMoverController.WGRest.cs)
- [`Content.Shared/_WG/Performance/SharedRoofSystem.WGDelta.cs`](../../../Content.Shared/_WG/Performance/SharedRoofSystem.WGDelta.cs)
- [`Content.Shared/_WG/Performance/SharedStorageSystem.WGFreeSpot.cs`](../../../Content.Shared/_WG/Performance/SharedStorageSystem.WGFreeSpot.cs)
- [`Content.Shared/_WG/Performance/SolutionComponent.WGUnsent.cs`](../../../Content.Shared/_WG/Performance/SolutionComponent.WGUnsent.cs)
- [`Content.Shared/_WG/Performance/WGAimThrottle.cs`](../../../Content.Shared/_WG/Performance/WGAimThrottle.cs)
- [`Content.Shared/_WG/Performance/WGAsteroidFieldComponent.cs`](../../../Content.Shared/_WG/Performance/WGAsteroidFieldComponent.cs)
- [`Content.Shared/_WG/Performance/WGBlipRemovalBatchEvent.cs`](../../../Content.Shared/_WG/Performance/WGBlipRemovalBatchEvent.cs)
- [`Content.Shared/_WG/Performance/WGCollectionExtensions.cs`](../../../Content.Shared/_WG/Performance/WGCollectionExtensions.cs)
- [`Content.Shared/_WG/Performance/WGContainerIdCache.cs`](../../../Content.Shared/_WG/Performance/WGContainerIdCache.cs)
- [`Content.Shared/_WG/Performance/WGDeletedRefStateSystem.cs`](../../../Content.Shared/_WG/Performance/WGDeletedRefStateSystem.cs)
- [`Content.Shared/_WG/Performance/WGLightSound.cs`](../../../Content.Shared/_WG/Performance/WGLightSound.cs)
- [`Content.Shared/_WG/Performance/WGMagnetCost.cs`](../../../Content.Shared/_WG/Performance/WGMagnetCost.cs)
- [`Content.Shared/_WG/Performance/WGPassShare.cs`](../../../Content.Shared/_WG/Performance/WGPassShare.cs)
- [`Content.Shared/_WG/Performance/WGPerformanceCVars.cs`](../../../Content.Shared/_WG/Performance/WGPerformanceCVars.cs)
- [`Content.Shared/_WG/Performance/WGRadarCVars.cs`](../../../Content.Shared/_WG/Performance/WGRadarCVars.cs)
- [`Content.Shared/_WG/Performance/WGStaleRefSweepSystem.cs`](../../../Content.Shared/_WG/Performance/WGStaleRefSweepSystem.cs)
- [`Content.Shared/_WG/Performance/WGTickBuckets.cs`](../../../Content.Shared/_WG/Performance/WGTickBuckets.cs)
- [`Content.Shared/_WG/Performance/WGTickSpread.cs`](../../../Content.Shared/_WG/Performance/WGTickSpread.cs)

### Client

- [`Content.Client/_WG/Performance/LaserPointerSystem.WGAim.cs`](../../../Content.Client/_WG/Performance/LaserPointerSystem.WGAim.cs)
- [`Content.Client/_WG/Performance/RadarBlipsSystem.WGBolted.cs`](../../../Content.Client/_WG/Performance/RadarBlipsSystem.WGBolted.cs)
- [`Content.Client/_WG/Performance/RadarBlipsSystem.WGRemovalBatch.cs`](../../../Content.Client/_WG/Performance/RadarBlipsSystem.WGRemovalBatch.cs)
- [`Content.Client/_WG/Performance/ShuttleNavControl.WGAsteroidFields.cs`](../../../Content.Client/_WG/Performance/ShuttleNavControl.WGAsteroidFields.cs)
- [`Content.Client/_WG/Performance/WGAsteroidFieldSystem.cs`](../../../Content.Client/_WG/Performance/WGAsteroidFieldSystem.cs)
- [`Content.Client/_WG/Performance/WGLightSoundSystem.cs`](../../../Content.Client/_WG/Performance/WGLightSoundSystem.cs)
- [`Content.Client/_WG/Performance/WGNetBufferSystem.cs`](../../../Content.Client/_WG/Performance/WGNetBufferSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Performance/GridDeleteTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/GridDeleteTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/NavMapPlanetLayerTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/NavMapPlanetLayerTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/ParallelSightTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/ParallelSightTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGAdminLogCacheCapTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGAdminLogCacheCapTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGAngularThrustIdleTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGAngularThrustIdleTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGAroundColliderTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGAroundColliderTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGAsteroidCullTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGAsteroidCullTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGAtmosFixMarkerTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGAtmosFixMarkerTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGAtmosIdleTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGAtmosIdleTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGAtmosWorkCutTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGAtmosWorkCutTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGBeltJamTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGBeltJamTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGBluespaceGridSpreadTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGBluespaceGridSpreadTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGBodyQueueTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGBodyQueueTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGBodyUpkeepTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGBodyUpkeepTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGBottomlessRegenTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGBottomlessRegenTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGChunkLoadSpreadTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGChunkLoadSpreadTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGCrewManifestBuildTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGCrewManifestBuildTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGDeletedRefStateTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGDeletedRefStateTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGEmptyChunkTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGEmptyChunkTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGFarItemSleepTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGFarItemSleepTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGGravityRefreshTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGGravityRefreshTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGGridDeleteWatchTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGGridDeleteWatchTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGGridFileReaderTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGGridFileReaderTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGGridLoadTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGGridLoadTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGGroundSampleTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGGroundSampleTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGHeavyLoadTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGHeavyLoadTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGHologramTypingTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGHologramTypingTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGIdleHelmSleepTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGIdleHelmSleepTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGIgnitionExposeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGIgnitionExposeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGIgnitionLitTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGIgnitionLitTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGJamSleepTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGJamSleepTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGLightIndexTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGLightIndexTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGLightSoundTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGLightSoundTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGMetabolizerQueueTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGMetabolizerQueueTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGMigrationCacheTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGMigrationCacheTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGMoverParkingTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGMoverParkingTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGNavMapDeltaTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGNavMapDeltaTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGNavMapTrimTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGNavMapTrimTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGNavmeshBuildTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGNavmeshBuildTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGNetDispatchWatchTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGNetDispatchWatchTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGNpcSearchTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGNpcSearchTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGObstacleBoundsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGObstacleBoundsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGPassiveDamagePaceTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGPassiveDamagePaceTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGPathSearchTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGPathSearchTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGPlanCutTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGPlanCutTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGPlayerRestTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGPlayerRestTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGPreferencesRefreshTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGPreferencesRefreshTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGRadarBoltedTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGRadarBoltedTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGRadarFixedTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGRadarFixedTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGRadarRebuildTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGRadarRebuildTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGRadarReportTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGRadarReportTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGRadarRequestTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGRadarRequestTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGRadiusHeaterTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGRadiusHeaterTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGReactionChoiceTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGReactionChoiceTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGRoboticArmPileTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGRoboticArmPileTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGRoofDeltaTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGRoofDeltaTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGSharedWalkTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGSharedWalkTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGSpawnItemsPriceCacheTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGSpawnItemsPriceCacheTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGSplitConsoleMapTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGSplitConsoleMapTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGSpreadPaceTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGSpreadPaceTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGSpreadTotalsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGSpreadTotalsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGStaleRefSweepTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGStaleRefSweepTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGStomachQueueTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGStomachQueueTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGStorageFreeSpotTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGStorageFreeSpotTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGSuitSensorPaceTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGSuitSensorPaceTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGThrusterBurnTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGThrusterBurnTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGWallRegionTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGWallRegionTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGWorldgenChurnTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGWorldgenChurnTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Performance/WGZLevelOffsetTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Performance/WGZLevelOffsetTest.cs)

### Unit tests

- [`Content.Tests/_WG/Performance/WGAimThrottleTest.cs`](../../../Content.Tests/_WG/Performance/WGAimThrottleTest.cs)
- [`Content.Tests/_WG/Performance/WGDispatchClockTest.cs`](../../../Content.Tests/_WG/Performance/WGDispatchClockTest.cs)
- [`Content.Tests/_WG/Performance/WGGcWatchTest.cs`](../../../Content.Tests/_WG/Performance/WGGcWatchTest.cs)
- [`Content.Tests/_WG/Performance/WGPassShareTest.cs`](../../../Content.Tests/_WG/Performance/WGPassShareTest.cs)
- [`Content.Tests/_WG/Performance/WGRadarLineTest.cs`](../../../Content.Tests/_WG/Performance/WGRadarLineTest.cs)
- [`Content.Tests/_WG/Performance/WGRequestCapTest.cs`](../../../Content.Tests/_WG/Performance/WGRequestCapTest.cs)
- [`Content.Tests/_WG/Performance/WGTickBucketsTest.cs`](../../../Content.Tests/_WG/Performance/WGTickBucketsTest.cs)
- [`Content.Tests/_WG/Performance/WGTickReportTest.cs`](../../../Content.Tests/_WG/Performance/WGTickReportTest.cs)
- [`Content.Tests/_WG/Performance/WGTickSpreadTest.cs`](../../../Content.Tests/_WG/Performance/WGTickSpreadTest.cs)

### Localization

- [`Resources/Locale/en-US/_WG/Performance/performance.ftl`](../../../Resources/Locale/en-US/_WG/Performance/performance.ftl)

### Docs

- [`Docs/_WG/Performance/README.md`](../../../Docs/_WG/Performance/README.md)

## Non-modular edits

- [`Content.Client/_CE/ZLevels/Core/CEClientZLevelsSystem.cs`](../../../Content.Client/_CE/ZLevels/Core/CEClientZLevelsSystem.cs)
  - a height from the server joins the sprite passes
  - spawned off the ground
  - the raised list and the lookup that replace the all-entity query
  - walk only raised entities; nothing else has a height to strip
  - the raised list and the lookups that replace the all-entity query
  - walk only raised entities; one that has landed leaves the list
  - removed after the walk, which can't change the set it enumerates
- [`Content.Client/_Goobstation/Weapons/LaserPointer/LaserPointerSystem.cs`](../../../Content.Client/_Goobstation/Weapons/LaserPointer/LaserPointerSystem.cs): a wielded pointer's aim is sent when it changes, at most 10 times a second
- [`Content.Client/_Mono/Radar/RadarBlipsSystem.cs`](../../../Content.Client/_Mono/Radar/RadarBlipsSystem.cs)
  - blips arrived at 2 Hz, so a curving missile lurched between straight-line guesses.
  - lookups and colours for the missile lines, which are rebuilt on every draw frame
  - removals arrive one batch a tick
  - bolted blips are held from earlier answers
  - the held bolted blips drop it too
  - the server sends only what changed of the bolted blips held
  - the sent coord already names its grid, so only an off-grid blip needs the query
  - one dictionary lookup per missile, not a scan of every blip per missile.
- [`Content.Client/Atmos/Consoles/AtmosMonitoringConsoleNavMapControl.cs`](../../../Content.Client/Atmos/Consoles/AtmosMonitoringConsoleNavMapControl.cs): wizden#38974, subnets carry a Color instead of a hex string
- [`Content.Client/Chat/TypingIndicator/TypingIndicatorSystem.cs`](../../../Content.Client/Chat/TypingIndicator/TypingIndicatorSystem.cs)
  - what the server was last told
  - every key pressed in chat sent the same state again
- [`Content.Client/Pinpointer/NavMapSystem.cs`](../../../Content.Client/Pinpointer/NavMapSystem.cs): removals are named directly
- [`Content.Client/Shuttles/UI/ShuttleNavControl.xaml.cs`](../../../Content.Client/Shuttles/UI/ShuttleNavControl.xaml.cs)
  - the sweep divided by the zero interval, so the sweep hand keeps a period of its own.
  - the sweep hand's own timer, since the request accumulator is zeroed each frame
  - the sweep hand turns on its own timer, so it keeps moving while requests are throttled
  - this divided by a zero interval and drew the sweep to a NaN point every frame
  - distant rocks from their field lists
- [`Content.Client/Weapons/Ranged/Systems/GunSystem.cs`](../../../Content.Client/Weapons/Ranged/Systems/GunSystem.cs): wizden#36641, was EntityUid
- [`Content.IntegrationTests/PoolManager.Cvars.cs`](../../../Content.IntegrationTests/PoolManager.Cvars.cs)
  - test grids have nobody near and expect full-speed atmos
  - purchase tests check the ship the moment they buy it
  - tests read a navmesh with no NPC near it soon after changing it
  - how much a slow test machine builds in a tick shouldn't decide a test; the navmesh test turns it on
  - tests check a removed hull is gone the tick it goes; spread deletion has its own tests
- [`Content.IntegrationTests/Tests/Gravity/WeightlessStatusTests.cs`](../../../Content.IntegrationTests/Tests/Gravity/WeightlessStatusTests.cs)
  - weightlessness now refreshes half a second after gravity changes
  - batched weightlessness refresh
- [`Content.Server/_CE/ZLevels/Core/CEZGridConnectorSystem.cs`](../../_CE/ZLevels/Core/CEZGridConnectorSystem.cs): links only depend on a tile existing, so ignore swaps between solid tiles and runs with no connector
- [`Content.Server/_CE/ZLevels/Core/CEZLevelsSystem.Gravity.cs`](../../_CE/ZLevels/Core/CEZLevelsSystem.Gravity.cs)
  - scratch collections instead of three allocations per call
  - scratch state for CollectRigidSet
- [`Content.Server/_CE/ZLevels/Core/CEZLevelsSystem.GroundFriction.cs`](../../_CE/ZLevels/Core/CEZLevelsSystem.GroundFriction.cs): reuse a parked grid's sample instead of re-walking its hull every tick
- [`Content.Server/_CE/ZLevels/Core/CEZLevelsSystem.Transit.cs`](../../_CE/ZLevels/Core/CEZLevelsSystem.Transit.cs)
  - grids are force-sent and nearby viewers get transit z-eyes; a global override recursed every hull child each tick
  - the matching add was removed
- [`Content.Server/_CE/ZLevels/Core/CEZLevelsSystem.WallCollision.cs`](../../_CE/ZLevels/Core/CEZLevelsSystem.WallCollision.cs): a sleeping hull has not moved since its last check
- [`Content.Server/_Crescent/ShipShields/ShipShieldsSystem.cs`](../../_Crescent/ShipShields/ShipShieldsSystem.cs)
  - unused, and the lookup is costly
  - nearby sessions only, not a global override
- [`Content.Server/_EinsteinEngines/Silicon/Charge/Systems/SiliconChargeSystem.cs`](../../_EinsteinEngines/Silicon/Charge/Systems/SiliconChargeSystem.cs)
  - drain pass timing
  - a battery swap is handled on the next tick instead of waiting for the 1 s pass
  - make the next drain pass due immediately
  - every silicon drains on a 1 s accumulator; NPCs keep their cvar delay
  - drainTime replaces frameTime
  - the event fan-out and speed refresh only matter when the state changes
- [`Content.Server/_EinsteinEngines/Silicon/Death/Systems/SiliconChargeDeathSystem.cs`](../../_EinsteinEngines/Silicon/Death/Systems/SiliconChargeDeathSystem.cs): already dead, nothing to redo
- [`Content.Server/_EinsteinEngines/Silicon/EmitBuzzOnCrit/EmitBuzzWhileDamagedSystem.cs`](../../_EinsteinEngines/Silicon/EmitBuzzOnCrit/EmitBuzzWhileDamagedSystem.cs)
  - time since the last walk, see Update
  - every fifth tick, with the time since the last
- [`Content.Server/_HL/Traits/Physical/LightSensitivitySystem.cs`](../../_HL/Traits/Physical/LightSensitivitySystem.cs)
  - the timer is checked before the shadekin lookup
  - the slowdown depends on nothing else that changes
- [`Content.Server/_Mono/Claws/ClawsSystem.cs`](../../_Mono/Claws/ClawsSystem.cs): GrowTimer is not networked and the stage did not change
- [`Content.Server/_Mono/Detection/ThermalSignatureSystem.cs`](../../_Mono/Detection/ThermalSignatureSystem.cs)
  - each signature has its own tick of the second, and is refreshed on every fourth turn
  - the signatures are spread over the second instead of one pass over all of them
- [`Content.Server/_Mono/Drone/EntitySystems/DeleteNearbyDronesSystem.cs`](../../_Mono/Drone/EntitySystems/DeleteNearbyDronesSystem.cs)
  - throttle for Update
  - drones read once per pass
  - throttled to 2 Hz, drones read once per pass, and only drones on the grid's own map count
- [`Content.Server/_Mono/FireControl/FireControlSystem.Console.cs`](../../_Mono/FireControl/FireControlSystem.Console.cs)
  - drop the console's fire-message throttle
  - a console's refresh walks every weapon in the world; once a second
  - the cursor sends this 10 times a second; the state is rebuilt at most 4
- [`Content.Server/_Mono/FireControl/FireControlSystem.cs`](../../_Mono/FireControl/FireControlSystem.cs)
  - only the weapon's own grid can block, so the ray ends where it does
  - no .ToList(), the result is only tested for emptiness
  - was raycastResults.Count == 0
- [`Content.Server/_Mono/FireControl/FireControlSystem.TargetGuided.cs`](../../_Mono/FireControl/FireControlSystem.TargetGuided.cs): send console states the fire-message throttle held back
- [`Content.Server/_Mono/Fuel/MaterialFuelSystem.cs`](../../_Mono/Fuel/MaterialFuelSystem.cs): was return, which skipped every later burning fuel entity
- [`Content.Server/_Mono/NPC/HTN/ShipSteeringSystem.cs`](../../_Mono/NPC/HTN/ShipSteeringSystem.cs)
  - how often steering works out a new input
  - how many steering turns one area search for obstacles lasts
  - steering works every other tick and holds its input between, saving its scans
  - holds this pilot's last obstacle search
  - the same for every direction looked at
  - this input holds for the whole turn
  - held until the next turn
  - thrust factors are looked up once a turn
  - the area searches run every few turns; what they found is looked at again every turn
  - fills the kept set, was a new one per search
  - end of the area searches
  - a hull's kept bounds say where it is; its world bounds walked every fixture each turn
  - with nothing to avoid the wish is clear, so skip working out every sector's thrust
- [`Content.Server/_Mono/NPC/HTN/ShipTargetingSystem.cs`](../../_Mono/NPC/HTN/ShipTargetingSystem.cs)
  - how often a ship's guns are aimed; a shot attempt lasts 0.2 s, so they keep firing between
  - each turn covers the whole period
  - each ship aims on its own tick of the period
- [`Content.Server/_Mono/Projectiles/TargetSeeking/TargetSeekingSystem.cs`](../../_Mono/Projectiles/TargetSeeking/TargetSeekingSystem.cs)
  - mines (zero scan arc) never acquire; hoist the per-seeker values out of the loop
  - other maps and out-of-range consoles are rejected before the angle math
  - hoisted above
  - computed and range-tested above
  - see above
- [`Content.Server/_Mono/Radar/RadarBlipSystem.cs`](../../_Mono/Radar/RadarBlipSystem.cs)
  - new blips join the cached squares before the next sort
  - a blip bolted down or come loose is filed anew at once
  - removals go only to sessions that asked recently
  - the server caps how often it answers one player; the client's throttle is not enforced
  - what is bolted to a ship is looked at twice a second, not for every answer
  - only the bolted blips this player doesn't hold yet
  - send removals only to recent radar users, none during round cleanup
  - whether to look at bolted blips
  - missile arcs go only with blips this radar is sent
  - radars share one walk of the blips per tick and skip the squares out of reach
  - what is sent of a blip doesn't depend on who asks, so it is worked out once a tick
  - source positions are taken once, not twice per hitscan
  - source positions are taken once, and only lines passing within range are sent
- [`Content.Server/_Mono/Ships/Systems/ShuttleRestrictionsSystem.cs`](../../_Mono/Ships/Systems/ShuttleRestrictionsSystem.cs): integer division made this 0 or 1, so the 0.5 threshold needed every console powered
- [`Content.Server/_Mono/Temperature/Systems/EntityRadiusHeaterSystem.cs`](../../_Mono/Temperature/Systems/EntityRadiusHeaterSystem.cs)
  - each heater takes its own tick of the second, not all on one
  - what a fire warms is loose; skipping anchored and stored things skips the trees round a planet's fires
  - each heater takes its own tick
- [`Content.Server/_NF/CrateMachine/CrateMachineSystem.Animation.cs`](../../_NF/CrateMachine/CrateMachineSystem.Animation.cs): a closed, empty machine was redrawn every tick for good
- [`Content.Server/_NF/Shipyard/Systems/ShipyardSystem.Consoles.cs`](../../_NF/Shipyard/Systems/ShipyardSystem.Consoles.cs)
  - the hull's file is parsed off the main thread first; the purchase runs again once it is
  - the console shows an appraisal up to 15 s old; the sale itself appraises afresh
- [`Content.Server/_NF/Shipyard/Systems/ShipyardSystem.cs`](../../_NF/Shipyard/Systems/ShipyardSystem.cs)
  - only logged, and it priced every entity aboard on the purchase tick
  - logged without the appraisal; the console's admin log records the price paid
  - a purchase that waited for its hull takes the one loaded for it the tick before
- [`Content.Server/_NF/StationEvents/Events/BluespaceErrorRule.cs`](../../_NF/StationEvents/Events/BluespaceErrorRule.cs)
  - see Ended
  - loading and moving every grid here stalled the tick; WGLoadGrids does one step a tick
  - the rest of the loop above as its own method, since a loaded grid gets here ticks later
  - frontier#4800 extended, appraise at spawn only for the currency injection
  - drops the grids still to come, and the hull waiting to move
  - frontier#4800, skip the end appraisal when nothing uses the value
  - a dungeon of 20,000 to 30,000 entities stalled the server for half a second, so it goes over several ticks
- [`Content.Server/_NF/StationEvents/EventSystems/LinkedLifecycleGridSystem.cs`](../../_NF/StationEvents/EventSystems/LinkedLifecycleGridSystem.cs)
  - wgSpread deletes the hull over several ticks
  - a spread deletion moves the grid off its map now, so it can't take anyone back
- [`Content.Server/_Onyx/Body/Systems/OrganHealthSystem.cs`](../../_Onyx/Body/Systems/OrganHealthSystem.cs)
  - the failed-organ scan runs once a second, and at once when an organ fails or a body revives
  - the failed-organ scan runs once a second, not every tick
  - an organ that just failed is handled next tick, not at the next timed scan
- [`Content.Server/_Onyx/Wounds/WoundBleedingSystem.cs`](../../_Onyx/Wounds/WoundBleedingSystem.cs): clotting deadlines are checked four times a second, not every tick
- [`Content.Server/_Starlight/Shadekin/ShadekinSystem.cs`](../../_Starlight/Shadekin/ShadekinSystem.cs)
  - finds lights without walking everything in range
  - reused by GetLightExposure
  - for the range test below
  - the lookup walked every wall, cable and pocket within 10 m for its lights
  - was lightQuery
  - cheap tests first, and no occlusion ray to a light whose radius can't reach
  - it was sent to everyone near each second, changed or not
  - High and Extreme slow by the base speeds, which can change with no word of it
- [`Content.Server/Administration/Logs/AdminLogManager.Cache.cs`](../../Administration/Logs/AdminLogManager.Cache.cs)
  - forget dropped rounds that left the cache queue
  - a round past the cache cap is searched in the database
  - drop the round's cache past wg.admin_logs.cache_max
  - a round whose cache was dropped at the cap is read from the database
- [`Content.Server/Administration/Systems/AdminVerbSystem.cs`](../../Administration/Systems/AdminVerbSystem.cs)
  - a lung's gas isn't sent as it changes, so the window showing it asks for it
  - and once as it opens, for what the lung already holds
- [`Content.Server/Anomaly/AnomalySystem.Generator.cs`](../../Anomaly/AnomalySystem.Generator.cs): wizden#41390, was IsTileAirBlocked
- [`Content.Server/Atmos/Consoles/AtmosAlertsComputerSystem.cs`](../../Atmos/Consoles/AtmosAlertsComputerSystem.cs)
  - off the tick other one-second systems start on
  - consoles with a closed UI share one sweep of the alarms
  - closed consoles only need the alert level for their screen
- [`Content.Server/Atmos/Consoles/AtmosMonitoringConsoleSystem.cs`](../../Atmos/Consoles/AtmosMonitoringConsoleSystem.cs)
  - wizden#38974
  - every piece of a broken hull walked every pipe on the server
  - wizden#38974, drop pipe data of removed pipe nets
  - mapped whole, so single tiles update it again
  - its next console maps it whole
  - wizden#38974, was pipeColor.Color.ToHex()
- [`Content.Server/Atmos/EntitySystems/AtmosphereSystem.API.cs`](../../Atmos/EntitySystems/AtmosphereSystem.API.cs)
  - wizden#41390, cached airtight check
  - wizden#38974, tell the atmos monitor a pipe net is gone
  - wizden#38974, pipe net removal event
- [`Content.Server/Atmos/EntitySystems/AtmosphereSystem.Commands.cs`](../../Atmos/EntitySystems/AtmosphereSystem.Commands.cs)
  - a grid in play keeps its markers' modes, not the markers
  - the mode a marker left behind when the grid entered play
- [`Content.Server/Atmos/EntitySystems/AtmosphereSystem.cs`](../../Atmos/EntitySystems/AtmosphereSystem.cs)
  - no shared timer
  - an unpaused grid rejoins the cached grid atmosphere list
  - exposed entities are spread over the second
  - each exposed entity takes its own tick of the second, not all on one
- [`Content.Server/Atmos/EntitySystems/AtmosphereSystem.CVars.cs`](../../Atmos/EntitySystems/AtmosphereSystem.CVars.cs): skip wind searches too weak to push
- [`Content.Server/Atmos/EntitySystems/AtmosphereSystem.DeltaPressure.cs`](../../Atmos/EntitySystems/AtmosphereSystem.DeltaPressure.cs)
  - fixed-size tile buffer for ProcessDeltaPressureEntity
  - skip the shared RNG when the chance is certain (also thread-safe)
  - stack buffer instead of a per-entity array allocation
  - span so callers can use a stack buffer
- [`Content.Server/Atmos/EntitySystems/AtmosphereSystem.GridAtmosphere.cs`](../../Atmos/EntitySystems/AtmosphereSystem.GridAtmosphere.cs): rebuild the cached grid atmosphere list
- [`Content.Server/Atmos/EntitySystems/AtmosphereSystem.HighPressureDelta.cs`](../../Atmos/EntitySystems/AtmosphereSystem.HighPressureDelta.cs)
  - wind below the throw force moves nothing, so skip the search
  - a crowded tile left the set huge and slowed every clear
- [`Content.Server/Atmos/EntitySystems/AtmosphereSystem.Hotspot.cs`](../../Atmos/EntitySystems/AtmosphereSystem.Hotspot.cs): a crowded tile left the set huge and slowed every clear
- [`Content.Server/Atmos/EntitySystems/AtmosphereSystem.Monstermos.cs`](../../Atmos/EntitySystems/AtmosphereSystem.Monstermos.cs)
  - without space nothing past the equalize limit is ever used, so stop the search there
  - search limit reached
  - used range for the cleanup below
  - clear only the range this run used
- [`Content.Server/Atmos/EntitySystems/AtmosphereSystem.Processing.cs`](../../Atmos/EntitySystems/AtmosphereSystem.Processing.cs)
  - most grids have nothing changed, and reading the clock for each adds up
  - clearing takes a lock, and it is nearly always empty
  - reuse the grid atmosphere list instead of walking every grid each tick
  - on most ticks a grid only counts up, so the checks below wait until its step is due
  - the rest is checked above; time spent paused doesn't count
  - was AtmosTime
- [`Content.Server/Atmos/EntitySystems/AutomaticAtmosSystem.cs`](../../Atmos/EntitySystems/AutomaticAtmosSystem.cs): unclaimed wrecks never need an atmosphere
- [`Content.Server/Atmos/EntitySystems/BarotraumaSystem.cs`](../../Atmos/EntitySystems/BarotraumaSystem.cs)
  - each body is checked on its own tick of the second
  - bodies are spread over the ticks of the second instead of all falling on one
  - was continue
- [`Content.Server/Atmos/EntitySystems/GasTileOverlaySystem.cs`](../../Atmos/EntitySystems/GasTileOverlaySystem.cs): don't send empty chunk lists
- [`Content.Server/Atmos/EntitySystems/HeatExchangerSystem.cs`](../../Atmos/EntitySystems/HeatExchangerSystem.cs): wizden#41390, was IsTileAirBlocked
- [`Content.Server/Atmos/Piping/Unary/EntitySystems/GasVentPumpSystem.cs`](../../Atmos/Piping/Unary/EntitySystems/GasVentPumpSystem.cs)
  - a vent wakes its tile below, once it moves gas, not every cycle
  - see above
- [`Content.Server/Atmos/Piping/Unary/EntitySystems/GasVentScrubberSystem.cs`](../../Atmos/Piping/Unary/EntitySystems/GasVentScrubberSystem.cs): a scrubber wakes its tile only once it moves gas
- [`Content.Server/Atmos/Rotting/RottingSystem.cs`](../../Atmos/Rotting/RottingSystem.cs)
  - something still owes updates after the last walk
  - every third of a second does for timers that run in seconds
  - caught up a tick at a time
- [`Content.Server/Body/Systems/BloodstreamSystem.cs`](../../Body/Systems/BloodstreamSystem.cs)
  - updates come off a queue
  - only the due ones are visited, their next update already moved on
  - entities loaded already map-initialised get no MapInitEvent
- [`Content.Server/Body/Systems/InternalsNoiseSystem.cs`](../../Body/Systems/InternalsNoiseSystem.cs)
  - replaced below
  - breathing makes no sound entity
- [`Content.Server/Body/Systems/MetabolizerSystem.cs`](../../Body/Systems/MetabolizerSystem.cs)
  - queued by its next update
  - a paused metabolizer left the queue
  - only the due metabolizers come off the queue, instead of a walk of every organ
  - back in the queue at the new times
- [`Content.Server/Body/Systems/RespiratorSystem.cs`](../../Body/Systems/RespiratorSystem.cs)
  - entities loaded already map-initialised get no MapInitEvent
  - updates come off a queue
  - only the due ones are visited, their next update already moved on
- [`Content.Server/Body/Systems/StomachSystem.cs`](../../Body/Systems/StomachSystem.cs)
  - queued by its next update
  - a paused stomach left the queue
  - only the due stomachs come off a queue, moved on already, instead of a walk of every one
  - see below
  - nothing left the stomach, so its chemistry hasn't changed
- [`Content.Server/Body/Systems/ThermalRegulatorSystem.cs`](../../Body/Systems/ThermalRegulatorSystem.cs): every third tick, as finding what's due walks them all and the timer keeps the rate
- [`Content.Server/Camera/CameraRecoilSystem.cs`](../../Camera/CameraRecoilSystem.cs): kicks are the client's alone, so the server has none to ease
- [`Content.Server/Chat/Systems/ChatSystem.Emote.cs`](../../Chat/Systems/ChatSystem.Emote.cs)
  - plays emote sounds
  - emotes make no sound entity
- [`Content.Server/Chemistry/EntitySystems/SolutionRegenerationSystem.cs`](../../Chemistry/EntitySystems/SolutionRegenerationSystem.cs)
  - every third tick, as finding what's due walks them all and the timer keeps the rate
  - a tick early, as a visit comes a tick late on average
- [`Content.Server/Chunking/ChunkingSystem.cs`](../../Chunking/ChunkingSystem.cs): mining rocks never hold decals or gas, and are only sent to players near them
- [`Content.Server/CrewManifest/CrewManifestSystem.cs`](../../CrewManifest/CrewManifestSystem.cs)
  - the rebuilt manifest was thrown away; the next viewer builds it
  - thrown away too, and a station sync raised this once per record it had read
  - one build a tick, shared by every viewer that asks in it
  - the same first match, from a map instead of localising every job
  - walk the players, not every entity's metadata to find them
  - the same first match, from a map instead of localising every job per player
- [`Content.Server/Destructible/Thresholds/Behaviors/PlaySoundBehavior.cs`](../../Destructible/Thresholds/Behaviors/PlaySoundBehavior.cs): a break nobody could hear makes no sound entity
- [`Content.Server/Explosion/EntitySystems/ExplosionSystem.Processing.cs`](../../Explosion/EntitySystems/ExplosionSystem.Processing.cs)
  - the bullet-sized blasts count against the same per-tick budget
  - restarted above, before the bullet-sized blasts
  - a heavy volley of small blasts still leaves full explosions half the budget
  - Debug, was Info; it logged every step of every explosion
- [`Content.Server/Explosion/EntitySystems/ExplosionSystem.Visuals.cs`](../../Explosion/EntitySystems/ExplosionSystem.Visuals.cs): sessions on the explosion's map instead of every client
- [`Content.Server/Explosion/EntitySystems/ProjectileGrenadeSystem.cs`](../../Explosion/EntitySystems/ProjectileGrenadeSystem.cs): wizden#36641, the grenade is deleted so it can't be the gun; was uid, null
- [`Content.Server/Fluids/EntitySystems/DrainSystem.cs`](../../Fluids/EntitySystems/DrainSystem.cs)
  - each drain takes its own tick
  - each drain takes its own tick of the second, not all on one
  - an empty buffer has nothing to lose
  - most empty drains have no puddle anywhere near
  - puddles are never in containers
  - a dry drain searches less often
- [`Content.Server/Fluids/EntitySystems/PuddleSystem.cs`](../../Fluids/EntitySystems/PuddleSystem.cs)
  - new floor wakes a puddle that had nowhere to go
  - awake
  - walled in and alone, it split off its overflow and took it back for ever; a wall or door that opens, or floor laid beside it, wakes it
- [`Content.Server/GameTicking/Rules/GameRuleSystem.Utility.cs`](../../GameTicking/Rules/GameRuleSystem.Utility.cs): wizden#41390, was IsTileAirBlocked
- [`Content.Server/Ghost/GhostSystem.cs`](../../Ghost/GhostSystem.cs)
  - see IsValidSpawnPosition
  - a hull being emptied over several ticks isn't terminating yet, and a ghost put back on it was deleted again without end
- [`Content.Server/Holopad/HolopadSystem.cs`](../../Holopad/HolopadSystem.cs): a new hologram takes over its user's typing, as the client only reports changes
- [`Content.Server/IgnitionSource/IgnitionSourceSystem.cs`](../../IgnitionSource/IgnitionSourceSystem.cs)
  - expose once per atmos step; repeats between steps change nothing
  - walk a copy of the lit list; a fire this starts can light another source
- [`Content.Server/Maps/MapMigrationSystem.cs`](../../Maps/MapMigrationSystem.cs)
  - a prototype reload reads the files again
  - the files are parsed once instead of on every grid load
- [`Content.Server/Mech/Systems/MechSystem.cs`](../../Mech/Systems/MechSystem.cs): searches go by the pilot's factions at once
- [`Content.Server/Medical/HealthAnalyzerSystem.cs`](../../Medical/HealthAnalyzerSystem.cs)
  - analyzers scanning somebody, found again by a walk every few ticks
  - starting a scan sends its first report itself, so a new one can wait for the walk
  - the report goes to whoever has the window open, so it isn't made for nobody
- [`Content.Server/Medical/SuitSensors/SuitSensorSystem.cs`](../../Medical/SuitSensors/SuitSensorSystem.cs)
  - every sensor is looked over twice a second, and those due are spread over the ticks between
  - a walk files the sensors due before the next one, each under its own tick
  - only the sensors filed for this tick
  - half a walk early, as a sensor is looked at within half a walk of when it is due
  - the status is built below, once a server is known to be there to take it.
  - check the server before building the status and its packet.
  - the status and packet, moved here from above.
- [`Content.Server/Movement/Systems/LagCompensationSystem.cs`](../../Movement/Systems/LagCompensationSystem.cs)
  - only entities holding recent positions are culled each tick
  - walk only the entities that hold positions instead of every lag-compensated mob
  - now holds a position to cull
- [`Content.Server/Movement/Systems/MobCollisionSystem.cs`](../../Movement/Systems/MobCollisionSystem.cs): a sleeping body is not moving or being moved, so it has nothing to push
- [`Content.Server/NPC/HTN/HTNPlanJob.cs`](../../NPC/HTN/HTNPlanJob.cs)
  - planning stopped as no plan left to find could replace the running one
  - every plan still to be found ranks lower too
  - whether the branches taken so far rank below the running plan's
- [`Content.Server/NPC/HTN/HTNSystem.cs`](../../NPC/HTN/HTNSystem.cs)
  - the plan this job stopped short for has ended since, so plan again at once
  - was 0.02; keeps one planning slice under the 0.004 queue budget
- [`Content.Server/NPC/HTN/PrimitiveTasks/Operators/MoveToOperator.cs`](../../NPC/HTN/PrimitiveTasks/Operators/MoveToOperator.cs): a replan toward the coordinates steering already walks to keeps that path instead of running A* again
- [`Content.Server/NPC/Pathfinding/GridPathfindingChunk.cs`](../../NPC/Pathfinding/GridPathfindingChunk.cs): a bit for each tile whose polygons the rebuild under way replaced
- [`Content.Server/NPC/Pathfinding/PathfindingSystem.AStar.cs`](../../NPC/Pathfinding/PathfindingSystem.AStar.cs)
  - entries carry their cost
  - an entry filed before a cheaper way to its polygon was found is dropped, uncounted
- [`Content.Server/NPC/Pathfinding/PathfindingSystem.BFS.cs`](../../NPC/Pathfinding/PathfindingSystem.BFS.cs)
  - entries carry their cost
  - an entry filed before a cheaper way to its polygon was found is dropped, uncounted
- [`Content.Server/NPC/Pathfinding/PathfindingSystem.Common.cs`](../../NPC/Pathfinding/PathfindingSystem.Common.cs): entries also carry their cost
- [`Content.Server/NPC/Pathfinding/PathfindingSystem.cs`](../../NPC/Pathfinding/PathfindingSystem.cs)
  - how many chunks this tick may build
  - grids NPCs or paths need are not put off
  - requests waiting for a grid leave the tick's places to the others
  - requests on a grid still being built wait for it
- [`Content.Server/NPC/Pathfinding/PathfindingSystem.Grid.cs`](../../NPC/Pathfinding/PathfindingSystem.Grid.cs)
  - aggregate pre-reject in OnMoveEvent
  - how chunks are dirtied and built
  - how long a grid nobody walks on waits
  - only the grids with something to rebuild, not every rock and ship on the server
  - a grid with no NPC aboard and no path asked for waits until it settles
  - counts rebuilds
  - a single chunk, the usual case, is built in place
  - a single chunk is cleared in place
  - a single chunk is linked in place
  - what a chunk costs, for the next tick's share
  - every item picked up, bullet and casing raised this and rebuilt the chunk it was in
  - a new body has no old layer, so what it blocks now is all there is to ask
  - anchoring something nobody bumps into changes no path
  - the body's aggregate layer, mask and hard bound every fixture's, so skip the fixture walk
  - that is the grid it is on now, so a deleted wall stayed in the mesh until an item fell nearby
  - no NPC walks a mining rock, and building its nav chunks cost ~2.6 ms per new rock grid
  - UpdateGrid looks only at these
  - wizden#44340, tile entities carry their fixtures
  - one lookup for the whole chunk, sorted by tile
  - was a lookup a tile, 64 a chunk
  - wizden#44340, resolve transforms and hard fixtures once per tile
  - wizden#44340, iterate the cached hard fixtures
  - a tile that is the same all over is one poly, with no lines to find and merge
  - only the tiles replaced below are linked again
  - link this tile again
  - an unchanged tile's links stand; links go both ways, so a changed neighbour makes its own to this one
- [`Content.Server/NPC/Pathfinding/PathPoly.cs`](../../NPC/Pathfinding/PathPoly.cs): one tile polygon is one object, so it is told apart by that and not by hashing eight fields
- [`Content.Server/NPC/Pathfinding/PathRequest.cs`](../../NPC/Pathfinding/PathRequest.cs): an entry keeps the cost it was filed with, and polygons are told apart by reference
- [`Content.Server/NPC/Systems/NPCCombatSystem.Ranged.cs`](../../NPC/Systems/NPCCombatSystem.Ranged.cs)
  - was return, which skipped every NPC after one whose gun was cooling down
  - an NPC's pointer line is redrawn at most 20 times a second
- [`Content.Server/NPC/Systems/NPCRetaliationSystem.cs`](../../NPC/Systems/NPCRetaliationSystem.cs)
  - expired grudges are dropped every eighth tick
  - most NPCs remember nobody
- [`Content.Server/NPC/Systems/NPCSteeringSystem.Context.cs`](../../NPC/Systems/NPCSteeringSystem.Context.cs)
  - the cosine of the angle between two directions is their dot product
  - LINQ's Last made an enumerator for every walking NPC each tick
  - it returns a new list, which nothing read
  - as above
  - keeps the bodies near
  - looked up every few ticks, not every one
  - Separation runs next and uses this list
  - CollisionAvoidance's list, on its way to Separation
  - the wider avoidance lookup holds all of this one; its static bodies have no velocity, so the loop skips them
  - the list is reused by the next NPC
- [`Content.Server/NPC/Systems/NPCSteeringSystem.cs`](../../NPC/Systems/NPCSteeringSystem.cs)
  - how long a walking NPC keeps the bodies near it
  - kept between ticks; it was a new array each tick
  - a plain loop; Parallel.For held to one thread only added its own setup and garbage
  - steering keeps the bodies near
- [`Content.Server/NPC/Systems/NPCSystem.cs`](../../NPC/Systems/NPCSystem.cs)
  - replaced by a snapshot pass spread over ~60 ticks
  - see above
  - process the next slice of the sleep/wake snapshot
- [`Content.Server/NPC/Systems/NPCUtilitySystem.cs`](../../NPC/Systems/NPCUtilitySystem.cs)
  - reused by NearbyHostilesQuery
  - how long an empty search is remembered
  - a search that just found nothing isn't repeated at once
  - remember the search that found nothing
  - nothing in view was wanted, which is as good as nothing in view
  - scratch-list overload avoids LINQ and per-call allocation
- [`Content.Server/Physics/Controllers/MoverController.cs`](../../Physics/Controllers/MoverController.cs)
  - gauge of sleeping movers skipped
  - HandleShuttlePilot no longer collects the pilots
  - idle-mover skip
  - movers skipped this tick for being asleep with no input
  - reused by HandleShuttleMovement
  - idle movers leave the update list until woken
  - woken movers rejoin before the walk
  - reset idle-skip counter
  - a sleeping, input-less, player-less mover has nothing to move
  - parks idle movers and sets the skipped gauge
  - what holds for every direction can be looked up once and passed in
  - walk the piloted shuttles, not every grid's shuttle component, each physics step
  - two lists were allocated per shuttle per tick
  - set below, once the inputs are known; idle helms let the hull sleep
  - a hull whose pilots all give no input may sleep; thrust wakes it in ApplyForce
  - Enum.GetValues allocated every tick per shuttle
  - a dictionary and lists were allocated each step only to call AddPilot
  - registered here instead of through a dictionary of lists
- [`Content.Server/Pinpointer/NavMapSystem.cs`](../../Pinpointer/NavMapSystem.cs)
  - a planet layer grid's nav map would cover the whole world and nothing shows it
  - back in use, so no longer a removal
  - what the tile showed before, to leave the map alone when nothing on it changes
  - every player in range was sent the beacons and regions again
  - deltas name removed chunks; the rebuild below takes back any still in use
  - the history of removed chunks stays bounded
  - a chunk that was never sent changes nothing for clients
  - deltas name removed chunks, and the history of them stays bounded
- [`Content.Server/Power/EntitySystems/ApcSystem.cs`](../../Power/EntitySystems/ApcSystem.cs): every APC is walked for a UI refresh or a deferred state update that can wait a tick or two
- [`Content.Server/Power/EntitySystems/BatteryInterfaceSystem.cs`](../../Power/EntitySystems/BatteryInterfaceSystem.cs)
  - UI state is pushed at 4 Hz, and only for interfaces with a viewer
  - ActiveUserInterfaceComponent is the engine's open-UI marker
  - skip the ActiveUserInterfaceComponent slot
- [`Content.Server/Power/EntitySystems/BatterySystem.cs`](../../Power/EntitySystems/BatterySystem.cs): was -= _updateAccumulator, which zeroed it
- [`Content.Server/Power/EntitySystems/PowerMonitoringConsoleSystem.cs`](../../Power/EntitySystems/PowerMonitoringConsoleSystem.cs): every piece of a broken hull walked every cable on the server
- [`Content.Server/Power/EntitySystems/PowerNetSystem.cs`](../../Power/EntitySystems/PowerNetSystem.cs): off the tick other one-second systems start on; the solver needs every net at once
- [`Content.Server/Power/Generator/GeneratorSystem.cs`](../../Power/Generator/GeneratorSystem.cs)
  - time since the last walk, see Update
  - every fifth tick, burning the fuel of all five
- [`Content.Server/Power/Generator/PortableGeneratorSystem.cs`](../../Power/Generator/PortableGeneratorSystem.cs)
  - UI state is pushed at 4 Hz, and only for generators with a viewer
  - ActiveUserInterfaceComponent is the engine's open-UI marker
  - skip the ActiveUserInterfaceComponent slot
- [`Content.Server/PowerCell/PowerCellSystem.Draw.cs`](../../PowerCell/PowerCellSystem.Draw.cs): every third tick, as finding what's due walks them all and the timer keeps the rate
- [`Content.Server/Procedural/DungeonJob/DungeonJob.cs`](../../Procedural/DungeonJob/DungeonJob.cs)
  - the event that asked for it ended and deleted the grid
  - the move, the split check and the wake-up are each long on a big dungeon
  - a step that ran far over its slice is logged with where it ended, since a trace can't say
- [`Content.Server/Procedural/DungeonJob/DungeonJob.DunGenPrefab.cs`](../../Procedural/DungeonJob/DungeonJob.DunGenPrefab.cs): a room of a few hundred entities took 30 ms in one go
- [`Content.Server/Procedural/DungeonJob/DungeonJob.PostGenCornerClutter.cs`](../../Procedural/DungeonJob/DungeonJob.PostGenCornerClutter.cs): yield between tiles so a big dungeon never finishes in one tick
- [`Content.Server/Procedural/DungeonJob/DungeonJob.PostGenCorridorDecalSkirting.cs`](../../Procedural/DungeonJob/DungeonJob.PostGenCorridorDecalSkirting.cs): yield between tiles so a big dungeon never finishes in one tick
- [`Content.Server/Procedural/DungeonJob/DungeonJob.PostGenDungeonEntrance.cs`](../../Procedural/DungeonJob/DungeonJob.PostGenDungeonEntrance.cs): yield between entrances so a big dungeon never finishes in one tick
- [`Content.Server/Procedural/DungeonJob/DungeonJob.PostGenEntranceFlank.cs`](../../Procedural/DungeonJob/DungeonJob.PostGenEntranceFlank.cs): yield between spawns so a big dungeon never finishes in one tick
- [`Content.Server/Procedural/DungeonJob/DungeonJob.PostGenRoomEntrance.cs`](../../Procedural/DungeonJob/DungeonJob.PostGenRoomEntrance.cs): yield between rooms so a big dungeon never finishes in one tick
- [`Content.Server/Procedural/DungeonSystem.Rooms.cs`](../../Procedural/DungeonSystem.Rooms.cs)
  - a dungeon job spreads a big room over ticks; everyone else takes it whole
  - the template can go between steps
- [`Content.Server/Radiation/Systems/RadiationSystem.GridCast.cs`](../../Radiation/Systems/RadiationSystem.GridCast.cs)
  - a receiver only meets its own map's sources
  - sources on other maps never reach it
- [`Content.Server/Shuttles/Components/ShuttleComponent.cs`](../../Shuttles/Components/ShuttleComponent.cs): what SetAngularThrust last set every angular thruster to; null once one is added
- [`Content.Server/Shuttles/Systems/DockingSystem.Shuttle.cs`](../../Shuttles/Systems/DockingSystem.Shuttle.cs)
  - rule out pairs that land elsewhere before the tile walk, not after
  - chunk-first walk, same result; this ran per dock pair for every fixture
  - read the dock index instead of walking every entity on the grid
- [`Content.Server/Shuttles/Systems/GridDeletionContainerSystem.cs`](../../Shuttles/Systems/GridDeletionContainerSystem.cs): logs grids that take long to delete
- [`Content.Server/Shuttles/Systems/ShuttleConsoleSystem.cs`](../../Shuttles/Systems/ShuttleConsoleSystem.cs)
  - consoles should see a new dock at once
  - consoles should see an undock at once
  - every open console asks for this, so share one walk of the docks
  - seconds since the pilots were last checked
  - asking whether every pilot can still act, ten times a second is as good as every tick
- [`Content.Server/Shuttles/Systems/ThrusterSystem.cs`](../../Shuttles/Systems/ThrusterSystem.cs)
  - the arrival hasn't been set yet
  - visits the thrusters with something in their flame, not every thruster
  - fixed list instead of Enum.GetValues on every call
  - idle shuttles call this every tick with everything already off
  - idle shuttles call this every tick with every thruster already set
- [`Content.Server/Sound/EmitSoundSystem.cs`](../../Sound/EmitSoundSystem.cs)
  - half a second between walks
  - finding what's due walks every spammer; NextSound keeps the rate
  - walks come this late on average
- [`Content.Server/Speech/SpeechNoiseSystem.cs`](../../Speech/SpeechNoiseSystem.cs)
  - plays the speech sound
  - speech makes no sound entity
- [`Content.Server/Spreader/SpreaderSystem.cs`](../../Spreader/SpreaderSystem.cs)
  - see Update
  - SpreaderGrid is created lazily by the first spreader on the grid
  - create the grid's queues on first use
  - empty queues for a grid that just got its first spreader; no scan, so spreaders still waiting for MapInit are not queued twice
  - queue spreaders deferred from the previous pass
  - fires, smoke, foam and growths keep the queueing they are paced by
  - a puddle put to sleep earlier this tick is done, though its component goes at the tick's end
  - adding a SpreaderGrid mid-query is unsafe, so defer spreaders moving to a grid without one
  - a puddle that went to sleep queues itself when woken; queueing it here too left it in the queue twice
- [`Content.Server/Station/Systems/StationJobsSystem.cs`](../../Station/Systems/StationJobsSystem.cs)
  - seconds until the job list may go out again
  - the job list goes to every player at most once a second
- [`Content.Server/Storage/EntitySystems/SpawnItemsOnUseSystem.cs`](../../Storage/EntitySystems/SpawnItemsOnUseSystem.cs)
  - reloaded prototypes clear the item prices
  - each item is priced once per prototype instead of spawned and deleted per pricing
- [`Content.Server/Temperature/Systems/TemperatureSystem.cs`](../../Temperature/Systems/TemperatureSystem.cs)
  - kept as one set for each tick of the interval, in TemperatureSystem.WGDamageSpread
  - each entity takes its interval's damage on its own tick
  - WGTakeDamageDue clears the ones it hands out
  - was ShouldUpdateDamage.Add(temperature)
- [`Content.Server/Tools/ToolSystem.cs`](../../Tools/ToolSystem.cs)
  - the time and ticks since the welders were last walked
  - every third tick, with the time since the last, as nearly every welder is off
  - only what leaves the timer below, or the rest is charged again next time
- [`Content.Server/VendingMachines/VendingMachineSystem.cs`](../../VendingMachines/VendingMachineSystem.cs)
  - time since the last walk, see Update
  - every third tick, with the time since the last
- [`Content.Server/Weapons/Ranged/Systems/GunSystem.AutoFire.cs`](../../Weapons/Ranged/Systems/GunSystem.AutoFire.cs)
  - guns mid-burst, filled from OnBurstActivated
  - only visit bursting guns and auto-shoot guns, not every GunComponent
  - a gun still cooling down can't fire
- [`Content.Server/Weapons/Ranged/Systems/GunSystem.cs`](../../Weapons/Ranged/Systems/GunSystem.cs)
  - nothing here uses it and building it checks every player
  - hits make no sound entity
- [`Content.Server/Worldgen/Systems/Debris/DebrisFeaturePlacerSystem.cs`](../../Worldgen/Systems/Debris/DebrisFeaturePlacerSystem.cs): still in its chunk, so the index needs no churn
- [`Content.Server/Worldgen/Systems/Debris/SimpleFloorPlanPopulatorSystem.cs`](../../Worldgen/Systems/Debris/SimpleFloorPlanPopulatorSystem.cs): spawns are queued and made a few ms per tick instead of in this handler
- [`Content.Server/Worldgen/Systems/GC/GCQueueSystem.cs`](../../Worldgen/Systems/GC/GCQueueSystem.cs)
  - queue minimum age
  - leave entities queued until the queue's minimum age has passed
  - keep an age-protected entry's first time, and overflow such queues within the time limit
- [`Content.Server/Worldgen/Systems/LocalityLoaderSystem.cs`](../../Worldgen/Systems/LocalityLoaderSystem.cs)
  - each loader checks twice a second on its own tick; a player can't outrun that
  - see above
  - looked up, where it used to make each chunk round the debris, which nothing freed
  - restrictions come from a per-tick index, and the player scans run only if the grid holds one
- [`Content.Server/Worldgen/Systems/WorldControllerSystem.cs`](../../Worldgen/Systems/WorldControllerSystem.cs)
  - chunk unload grace
  - idle helms load nothing
  - unloaded chunks are deleted after a while
  - loaded chunks with nothing in them are data
  - drop a deleted chunk's unload grace timer
  - no longer a candidate for freeing
  - freed once it has been unloaded long enough
  - loads the next few chunks the last sweep asked for
  - the sweep's four parts run on successive ticks
  - grids that have a player or pilot
  - parked, empty helms don't load worldgen
  - the next part, run by WGContinueSweep a tick later
  - wait out the unload grace, so passing ships don't unload and respawn debris
  - forget empty chunks past the unload grace
  - delete chunks unloaded long ago
  - loaded-chunk counter
  - the map can be deleted between the sweep's parts
  - loaded already, and with nothing in it
  - new chunks load over the next few ticks
  - the nearest ones load now
  - an empty chunk kept as data gets its entity back, still loaded
- [`Content.Shared/_CE/ZLevels/Core/Components/CEZPhysicsComponent.cs`](../../../Content.Shared/_CE/ZLevels/Core/Components/CEZPhysicsComponent.cs): raises AfterAutoHandleState so the client notes a height from the server
- [`Content.Shared/_CE/ZLevels/Core/EntitySystems/CESharedZLevelsSystem.Activation.cs`](../../../Content.Shared/_CE/ZLevels/Core/EntitySystems/CESharedZLevelsSystem.Activation.cs)
  - a deleted entity leaves the sprite passes
  - a deleted body leaves the slope set
- [`Content.Shared/_CE/ZLevels/Core/EntitySystems/CESharedZLevelsSystem.Cache.cs`](../../../Content.Shared/_CE/ZLevels/Core/EntitySystems/CESharedZLevelsSystem.Cache.cs): a removed grid's wall region goes with it
- [`Content.Shared/_CE/ZLevels/Core/EntitySystems/CESharedZLevelsSystem.cs`](../../../Content.Shared/_CE/ZLevels/Core/EntitySystems/CESharedZLevelsSystem.cs): a wall anchored or unanchored drops the region caches on its grid
- [`Content.Shared/_CE/ZLevels/Core/EntitySystems/CESharedZLevelsSystem.Movement.cs`](../../../Content.Shared/_CE/ZLevels/Core/EntitySystems/CESharedZLevelsSystem.Movement.cs)
  - reused by OnTileChanged
  - List.Contains per MoveEvent went quadratic in battles
  - below this a z set is a no-op
  - bodies whose ground varies within their tile
  - set by ComputeGroundHeightInternal on a stair curve
  - one typed query over the union of the changed tiles instead of an untyped query per tile
  - stair height and stickiness change within a tile
  - remember who stands on a stair curve
  - set lookup instead of List.Contains
  - reset the stair flag for this lookup
  - this ground varies within the tile
  - skip the dirty and wake when a convoy or parachute re-sets the same height
  - raised entities join the sprite passes
  - skip the dirty and wake when the velocity is unchanged
  - recompute ground height only when the tile changed
  - release a battle's oversized set afterwards
- [`Content.Shared/_CE/ZLevels/Core/EntitySystems/CESharedZLevelsSystem.Update.cs`](../../../Content.Shared/_CE/ZLevels/Core/EntitySystems/CESharedZLevelsSystem.Update.cs): predicted height joins the sprite passes
- [`Content.Shared/_CE/ZLevels/Core/EntitySystems/CESharedZLevelsSystem.WallCollision.cs`](../../../Content.Shared/_CE/ZLevels/Core/EntitySystems/CESharedZLevelsSystem.WallCollision.cs)
  - reused by GetWallContacts
  - cache a region around the grid, not the swept area each tick a jittering grid moves
  - pooled copy, WallCollides removes from the set while we walk it
  - the grid's bounds are computed once per pass, and the region cache keeps what it holds
- [`Content.Shared/_Goobstation/Factory/RoboticArmComponent.cs`](../../../Content.Shared/_Goobstation/Factory/RoboticArmComponent.cs): a pile is looked through a part at a time
- [`Content.Shared/_Goobstation/Factory/RoboticArmSystem.cs`](../../../Content.Shared/_Goobstation/Factory/RoboticArmSystem.cs)
  - items of a pile one arm checks each time
  - the check was inverted, so the arms never ran
  - a pile the destination won't take was checked whole by every arm twice a second
  - the newest comes first again
  - an idle arm sent its unchanged state twice a second
- [`Content.Shared/_Goobstation/Weapons/SmartGun/SharedLaserPointerSystem.cs`](../../../Content.Shared/_Goobstation/Weapons/SmartGun/SharedLaserPointerSystem.cs)
  - one pointer's aim is taken at most 20 times a second, however often a client sends it
  - a line that hasn't moved isn't sent to every client again
- [`Content.Shared/_Mono/CloakHeat/Systems/CloakHeatSystem.cs`](../../../Content.Shared/_Mono/CloakHeat/Systems/CloakHeatSystem.cs)
  - only dirty when the networked state changes
  - skip the dirty when nothing networked changed
- [`Content.Shared/_Mono/Fixtures/FixtureDamageDealerSystem.cs`](../../../Content.Shared/_Mono/Fixtures/FixtureDamageDealerSystem.cs)
  - off the tick other one-second systems start on
  - a pass's dealers are shared out over half a second instead of one tick
  - done by WGDealersDue
- [`Content.Shared/_Mono/ForceParent/ForceParentSystem.cs`](../../../Content.Shared/_Mono/ForceParent/ForceParentSystem.cs): the second call was outside the if and ran on every move
- [`Content.Shared/_Mono/PersonalShield/SharedPersonalShieldSystem.cs`](../../../Content.Shared/_Mono/PersonalShield/SharedPersonalShieldSystem.cs): one switched off, down and whole has nothing to do, so its stats aren't asked for
- [`Content.Shared/_Mono/Radar/RadarMessages.cs`](../../../Content.Shared/_Mono/Radar/RadarMessages.cs)
  - blips bolted to a grid are sent only when what the radar sees of that grid changes
  - whether the client holds no bolted blips and needs all of them
- [`Content.Shared/_Mono/Shipyard/ShipGuestAccessComponent.cs`](../../../Content.Shared/_Mono/Shipyard/ShipGuestAccessComponent.cs)
  - was AutoGenerateComponentState; WGDeletedRefStateSystem sends the sets, whose entries can be deleted first
  - networked by WGDeletedRefStateSystem
- [`Content.Shared/_Mono/VendingMachine/VendingMachinePurchaseComponent.cs`](../../../Content.Shared/_Mono/VendingMachine/VendingMachinePurchaseComponent.cs): not networked, the client never reads it and the grid can be deleted first
- [`Content.Shared/_NF/Interaction/Components/HandPlaceholderRemoveableComponent.cs`](../../../Content.Shared/_NF/Interaction/Components/HandPlaceholderRemoveableComponent.cs): the sweep drops a deleted placeholder
- [`Content.Shared/_NF/Shipyard/Components/ShuttleDeedComponent.cs`](../../../Content.Shared/_NF/Shipyard/Components/ShuttleDeedComponent.cs): WGDeletedRefStateSystem sends the state, since the ship can be deleted first
- [`Content.Shared/_Onyx/Targeting/TargetingSnapshotComponent.cs`](../../../Content.Shared/_Onyx/Targeting/TargetingSnapshotComponent.cs): not networked; a thrown item outlives its thrower and sent a deleted entity every state
- [`Content.Shared/_Onyx/Wounds/PainSystem.cs`](../../../Content.Shared/_Onyx/Wounds/PainSystem.cs)
  - each body and part takes its second on its own tick
  - one walk a second files each body that hurts; the three steps run in order per body, its parts together
  - done in Update, one entity at a time
  - no pain reads zero whatever numbs or suppresses it
  - new pain starts to recover without waiting for the next walk
  - a recovering body follows once, after its last part
  - the same reading as GetPainBeforeAdrenaline(entity) since adrenaline stopped counting
  - new relief starts to wear off without waiting for the next walk
- [`Content.Shared/_Shitmed/BodyEffects/BodyPartEffectSystem.cs`](../../../Content.Shared/_Shitmed/BodyEffects/BodyPartEffectSystem.cs): this only puts back effects that went missing, each part every 5 s, so it needn't look every tick
- [`Content.Shared/_Shitmed/BodyEffects/OrganEffectSystem.cs`](../../../Content.Shared/_Shitmed/BodyEffects/OrganEffectSystem.cs): this only puts back effects that went missing, each organ every 5 s, so it needn't look every tick
- [`Content.Shared/_White/Standing/SharedLayingDownSystem.cs`](../../../Content.Shared/_White/Standing/SharedLayingDownSystem.cs): only viewers of the body need it
- [`Content.Shared/Atmos/Consoles/Components/AtmosMonitoringConsoleComponent.cs`](../../../Content.Shared/Atmos/Consoles/Components/AtmosMonitoringConsoleComponent.cs)
  - wizden#38974, subnets carry a Color
  - wizden#38974, was string HexCode
- [`Content.Shared/Body/Systems/LungSystem.cs`](../../../Content.Shared/Body/Systems/LungSystem.cs): nothing on a client reads the gas in a lung
- [`Content.Shared/Body/Systems/SharedBodySystem.Body.cs`](../../../Content.Shared/Body/Systems/SharedBodySystem.Body.cs): the kept organ list is out of date
- [`Content.Shared/Body/Systems/SharedBodySystem.cs`](../../../Content.Shared/Body/Systems/SharedBodySystem.cs)
  - every walk of a body asks for these, so they are built once
  - was PartSlotContainerIdPrefix + slotId
  - was OrganSlotContainerIdPrefix + slotId
- [`Content.Shared/Body/Systems/SharedBodySystem.Parts.cs`](../../../Content.Shared/Body/Systems/SharedBodySystem.Parts.cs): the kept organ list is out of date
- [`Content.Shared/CCVar/CCVars.Atmos.cs`](../../../Content.Shared/CCVar/CCVars.Atmos.cs): fewer thread-pool jobs per pass
- [`Content.Shared/Chemistry/Components/SolutionManager/ContainedSolutionComponent.cs`](../../../Content.Shared/Chemistry/Components/SolutionManager/ContainedSolutionComponent.cs)
  - was AutoGenerateComponentState; WGDeletedRefStateSystem sends Container, which can be deleted first
  - networked by WGDeletedRefStateSystem
- [`Content.Shared/Chemistry/EntitySystems/SharedSolutionContainerSystem.cs`](../../../Content.Shared/Chemistry/EntitySystems/SharedSolutionContainerSystem.cs)
  - built once a name, not once a lookup
  - was $"solution@{name}"
  - the gas in a lung changes with every breath and no client reads it
- [`Content.Shared/Chemistry/Reaction/ChemicalReactionSystem.cs`](../../../Content.Shared/Chemistry/Reaction/ChemicalReactionSystem.cs)
  - filled and never read
  - only the reactions whose reactants are all there; most solutions have none
  - an effect may have added the reactant one was missing
- [`Content.Shared/Climbing/Systems/ClimbSystem.cs`](../../../Content.Shared/Climbing/Systems/ClimbSystem.cs)
  - the server visits only bodies on their way up
  - every mob can climb, so the server keeps a list of those that are
  - the rest of the step is below, for both walks
  - one body's step, as it was in the loop above
  - the server's list of bodies on their way up
- [`Content.Shared/Damage/DamageSpecifier.cs`](../../../Content.Shared/Damage/DamageSpecifier.cs): size once
- [`Content.Shared/Damage/Systems/DamageableSystem.cs`](../../../Content.Shared/Damage/Systems/DamageableSystem.cs)
  - size the dictionary once instead of growing it from empty on every spawn
  - size once
- [`Content.Shared/Damage/Systems/DamageOnHighSpeedImpactSystem.cs`](../../../Content.Shared/Damage/Systems/DamageOnHighSpeedImpactSystem.cs)
  - tells whether a thud would be heard
  - a thud nobody could hear makes no sound entity
- [`Content.Shared/Damage/Systems/PassiveDamageSystem.cs`](../../../Content.Shared/Damage/Systems/PassiveDamageSystem.cs)
  - every third tick; WGSetNext keeps the pace of looking on every one
  - the other components are looked up only once a second's turn comes
  - most bodies' passive damage is emptied by Wolfmed and does nothing
  - healing has nothing to do on an unhurt body, unless its wounds or parts carry the damage
- [`Content.Shared/Disposal/Unit/SharedDisposalUnitSystem.cs`](../../../Content.Shared/Disposal/Unit/SharedDisposalUnitSystem.cs): every third tick, as nearly every unit is idle and the timers run in seconds; a client still predicts its own each tick
- [`Content.Shared/Doors/Systems/SharedDoorSystem.cs`](../../../Content.Shared/Doors/Systems/SharedDoorSystem.cs)
  - doors make no sound entity
  - was Audio.PlayPredicted
  - was Audio.PlayPvs
- [`Content.Shared/Examine/ExamineSystemShared.cs`](../../../Content.Shared/Examine/ExamineSystemShared.cs): open windows are checked on several threads, and two must not update the tree at once
- [`Content.Shared/Fluids/Components/DrainComponent.cs`](../../../Content.Shared/Fluids/Components/DrainComponent.cs): when a dry auto-drain next searches for puddles
- [`Content.Shared/Gravity/SharedGravitySystem.cs`](../../../Content.Shared/Gravity/SharedGravitySystem.cs)
  - batched weightlessness refresh
  - batch per grid and walk only its entities, not every gravity-affected entity
  - upstream loop kept for merges
- [`Content.Shared/IgnitionSource/SharedIgnitionSourceSystem.cs`](../../../Content.Shared/IgnitionSource/SharedIgnitionSourceSystem.cs)
  - the server walks only lit sources
  - overridden on the server, which keeps the list of lit sources
- [`Content.Shared/Interaction/SharedInteractionSystem.cs`](../../../Content.Shared/Interaction/SharedInteractionSystem.cs)
  - a window may outlive its range by the few ticks between checks
  - the server checks each player's open windows every fifth tick
- [`Content.Shared/Light/Components/RoofComponent.cs`](../../../Content.Shared/Light/Components/RoofComponent.cs): networked by SharedRoofSystem.WGDelta, which sends only changed chunks
- [`Content.Shared/Light/EntitySystems/SharedRoofSystem.cs`](../../../Content.Shared/Light/EntitySystems/SharedRoofSystem.cs): delta state sends only changed chunks
- [`Content.Shared/Materials/SharedMaterialStorageSystem.cs`](../../../Content.Shared/Materials/SharedMaterialStorageSystem.cs): only a silo's client has more than it holds, so nothing else needs the copy and the event
- [`Content.Shared/Movement/Systems/SharedMoverController.cs`](../../../Content.Shared/Movement/Systems/SharedMoverController.cs)
  - reuse a still mob's result for a few ticks
  - footsteps make no sound entity
  - its state doesn't hold this, so only a client, resetting its prediction, marks it
  - an angle off zero by a rounding error was resent every step
  - only static bodies count below, so skip the rest of the lookup and keep the set small
- [`Content.Shared/Movement/Systems/SharedMoverController.Input.cs`](../../../Content.Shared/Movement/Systems/SharedMoverController.Input.cs): Equals(object) boxed the nullable every call
- [`Content.Shared/NPC/Systems/NpcFactionSystem.cs`](../../../Content.Shared/NPC/Systems/NpcFactionSystem.cs)
  - searches see a new or changed member before everyone is filed again
  - searches keep what they read of a member's factions
  - allocation-free hostile search for the NPC utility query
  - from the filed members, and no search when no faction could match
- [`Content.Shared/Nutrition/EntitySystems/HungerSystem.cs`](../../../Content.Shared/Nutrition/EntitySystems/HungerSystem.cs)
  - tells the server's walk from the client's
  - every third tick, as finding what's due walks them all and the timer keeps the rate
  - a tick early, as a visit comes a tick late on average
- [`Content.Shared/Nutrition/EntitySystems/ThirstSystem.cs`](../../../Content.Shared/Nutrition/EntitySystems/ThirstSystem.cs)
  - tells the server's walk from the client's
  - every third tick, as finding what's due walks them all and the timer keeps the rate
- [`Content.Shared/Pinpointer/SharedNavMapSystem.cs`](../../../Content.Shared/Pinpointer/SharedNavMapSystem.cs)
  - a client behind the trimmed removal history gets a full state
  - no chunk changed since
  - name only the removals since the client's ack, not every chunk on the grid
  - was allChunks, every chunk on the grid
  - replaces AllChunks
  - removals are named directly
  - removals are named directly; copies now fill the new data and new chunks count
- [`Content.Shared/Projectiles/ProjectileComponent.cs`](../../../Content.Shared/Projectiles/ProjectileComponent.cs)
  - was AutoGenerateComponentState; WGDeletedRefStateSystem sends the state, since Shooter and Weapon can be deleted first
  - networked by WGDeletedRefStateSystem
- [`Content.Shared/Silicons/StationAi/SharedStationAiSystem.cs`](../../../Content.Shared/Silicons/StationAi/SharedStationAiSystem.cs): camera vision is worked out only on the tick the player's windows are checked
- [`Content.Shared/Sound/SharedEmitSoundSystem.cs`](../../../Content.Shared/Sound/SharedEmitSoundSystem.cs)
  - throws and repeated noises make no sound entity
  - bumps make no sound entity
- [`Content.Shared/Station/Components/StationDataComponent.cs`](../../../Content.Shared/Station/Components/StationDataComponent.cs)
  - was AutoGenerateComponentState; WGDeletedRefStateSystem sends Grids, whose entries can be deleted first
  - networked by WGDeletedRefStateSystem
- [`Content.Shared/StationRecords/SharedStationRecordsSystem.cs`](../../../Content.Shared/StationRecords/SharedStationRecordsSystem.cs): a deleted station goes out as invalid, without logging an error on a PVS thread
- [`Content.Shared/StepTrigger/Components/StepTriggerComponent.cs`](../../../Content.Shared/StepTrigger/Components/StepTriggerComponent.cs): the stale-reference sweep clears deleted entities
- [`Content.Shared/Storage/EntitySystems/MagnetPickupSystem.cs`](../../../Content.Shared/Storage/EntitySystems/MagnetPickupSystem.cs)
  - a magnet over a pile it can take nothing from looked at the whole pile every second
  - a server cvar doesn't exist on a client, which goes without the limit
  - finding what's due walks every magnet; NextScan keeps the rate
  - a scan has taken up to 211 ms of a live tick, so it notes what on
  - over the budget the rest stay due, and look first among those due 3 ticks later
  - one set reused for every magnet, and a big pile it can take none of waits 5 s
  - timed
  - out of time with a pile still to take, it goes on at the next look
  - a magnet that took something from a big pile keeps its one-second scan
- [`Content.Shared/Storage/EntitySystems/MaterialStorageMagnetPickupSystem.cs`](../../../Content.Shared/Storage/EntitySystems/MaterialStorageMagnetPickupSystem.cs): finding what's due walks every magnet; NextScan keeps the rate
- [`Content.Shared/Storage/EntitySystems/SharedStorageSystem.cs`](../../../Content.Shared/Storage/EntitySystems/SharedStorageSystem.cs): the same spots in the same order, with the stored items marked once and not asked about every square
- [`Content.Shared/Stunnable/SharedStunSystem.cs`](../../../Content.Shared/Stunnable/SharedStunSystem.cs): only viewers of the body need it
- [`Content.Shared/Teleportation/Components/LinkedEntityComponent.cs`](../../../Content.Shared/Teleportation/Components/LinkedEntityComponent.cs): the stale-reference sweep clears deleted entities
- [`Content.Shared/Temperature/Systems/SharedTemperatureSystem.cs`](../../../Content.Shared/Temperature/Systems/SharedTemperatureSystem.cs): every third tick, as the slowdown already waits a second and finding one walks every mover
- [`Content.Shared/Vehicle/Components/VehicleComponent.cs`](../../../Content.Shared/Vehicle/Components/VehicleComponent.cs): the stale-reference sweep clears a deleted rider
- [`Content.Shared/Weapons/Melee/MeleeSoundSystem.cs`](../../../Content.Shared/Weapons/Melee/MeleeSoundSystem.cs)
  - plays swings and skips unheard hits
  - swings make no sound entity
  - a hit nobody could hear makes no sound entity
- [`Content.Shared/Weapons/Melee/SharedMeleeWeaponSystem.cs`](../../../Content.Shared/Weapons/Melee/SharedMeleeWeaponSystem.cs): a target can be deleted before the swing arrives
- [`Content.Shared/Weapons/Ranged/Components/TargetedProjectileComponent.cs`](../../../Content.Shared/Weapons/Ranged/Components/TargetedProjectileComponent.cs)
  - was AutoGenerateComponentState; WGDeletedRefStateSystem sends Target, which can be deleted first
  - networked by WGDeletedRefStateSystem
- [`Content.Shared/Weapons/Ranged/Systems/RechargeBasicEntityAmmoSystem.cs`](../../../Content.Shared/Weapons/Ranged/Systems/RechargeBasicEntityAmmoSystem.cs)
  - plays the recharge sound
  - recharging makes no sound entity, and the silent sound no sound
- [`Content.Shared/Weapons/Ranged/Systems/SharedGunSystem.Ballistic.cs`](../../../Content.Shared/Weapons/Ranged/Systems/SharedGunSystem.Ballistic.cs)
  - drop stale uids
  - a cartridge that left the container by other means must not stay in Entities
- [`Content.Shared/Weapons/Ranged/Systems/SharedGunSystem.cs`](../../../Content.Shared/Weapons/Ranged/Systems/SharedGunSystem.cs)
  - lets the server track bursting guns
  - wizden#36641, gunUid was not nullable
  - wizden#36641, a projectile may have no shooter
  - server hook so auto-fire only walks bursting guns
  - casings make no sound entity
- [`Resources/Prototypes/_CE/Entities/Structures/water.yml`](../../../Resources/Prototypes/_CE/Entities/Structures/water.yml): bottomless pools never need refilling, and each tile cost a check every tick
- [`Resources/Prototypes/_Mono/Entities/Objects/Specific/Planet/flora.yml`](../../../Resources/Prototypes/_Mono/Entities/Objects/Specific/Planet/flora.yml)
  - decorative flora has no physics body, so passing mobs build no contacts with it
  - does nothing without a solution, and every tree cost a visit
- [`Resources/Prototypes/_NF/Entities/Tiles/water.yml`](../../../Resources/Prototypes/_NF/Entities/Tiles/water.yml): bottomless pools never need refilling, and each tile cost a check every tick
- [`Resources/Prototypes/Entities/Tiles/water.yml`](../../../Resources/Prototypes/Entities/Tiles/water.yml): bottomless pools never need refilling, and each tile cost a check every tick
- [`Resources/Prototypes/GC/world.yml`](../../../Resources/Prototypes/GC/world.yml): debris overflow deleted in one tick; larger depth and a minimum age spread it

<!-- WOLFGATE-GENERATED END -->
