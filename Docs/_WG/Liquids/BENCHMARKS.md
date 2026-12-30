# Terrain measurements

Base `72cb3c7dc9`, with only the measurement fixture added, DebugOpt, .NET SDK 10.0.203,
Ryzen 9 7950X3D, 64 GiB RAM. Run `Tools/_WG/Testing/test.ps1 -Workers 1 -Integration -Test LiquidTerrainTest`
with `WG_LIQUID_RADIUS` set to 256 or 384. Without the variable the CI sample uses radius 48.
Read the lines starting with `terrain=` in the NUnit XML under `test_results/integration`.

Seed 20260913. The fixture loads every 8×8 chunk whose centre falls inside the circle, stashes idle chunks
and returns to the central 5×5 chunks. The control is dirt. The synthetic sea uses Monolith water terrain
and dirt islands. Asclepiu uses its real biome layers including flora and rock. The sample excludes POIs,
ships, network clients and the planet boundary. Totals include short-lived entities and contained solutions.
The working set belongs to the whole test process. Single-run load times include warm-up and vary by test order.

| Base biome | Radius | Tiles | Load ms | Thread allocated bytes | Process working set | Peak live delta | After stash | After restore | Solutions | Step triggers |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Bare | 256 | 206592 | 1191.5 | 83842736 | 2478534656 | 0 | 0 | 0 | 0 | 0 |
| Asclepiu | 256 | 206592 | 12639.5 | 1046366224 | 2816815104 | 76423 | 44350 | 44465 | 3585 | 3585 |
| Sea | 256 | 206592 | 1128.1 | 29193872 | 2858442752 | 0 | 0 | 0 | 0 | 0 |
| Bare | 384 | 462848 | 3079.1 | 187334120 | 2596503552 | 0 | 0 | 0 | 0 | 0 |
| Asclepiu | 384 | 462848 | 26697.9 | 2332771584 | 3535167488 | 170446 | 101141 | 101256 | 7196 | 7196 |
| Sea | 384 | 462848 | 554.7 | 64138072 | 3545964544 | 0 | 0 | 0 | 0 | 0 |

All six runs created zero puddles. A separate live run is needed for network bytes, tick percentiles
and simultaneous viewers. The integration harness returns default network statistics.

## With terrain water

Same harness and route, with the production archipelago as a fourth sample.

| Biome | Radius | Tiles | Load ms | Thread allocated bytes | Process working set | Peak live delta | After stash | After restore | Solutions | Step triggers |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Bare | 256 | 206592 | 2267.0 | 83840384 | 2610511872 | 0 | 0 | 0 | 0 | 0 |
| Asclepiu | 256 | 206592 | 12951.3 | 960315360 | 2824368128 | 69253 | 44350 | 44465 | 0 | 0 |
| Sea | 256 | 206592 | 1166.7 | 29193872 | 2855059456 | 0 | 0 | 0 | 0 | 0 |
| Archipelago | 256 | 206592 | 1276.4 | 28563256 | 2858950656 | 0 | 0 | 0 | 0 | 0 |
| Bare | 384 | 462848 | 2616.4 | 187331768 | 2533994496 | 0 | 0 | 0 | 0 | 0 |
| Asclepiu | 384 | 462848 | 23141.1 | 2150473136 | 3290021888 | 156054 | 101141 | 101256 | 0 | 0 |
| Sea | 384 | 462848 | 313.7 | 63549584 | 3512004608 | 0 | 0 | 0 | 0 | 0 |
| Archipelago | 384 | 462848 | 346.9 | 62240944 | 3575705600 | 0 | 0 | 0 | 0 | 0 |

Asclepiu saved 7,170 and 14,392 peak entities respectively. Its stashed and restored counts stayed
the same. Radius 256 loaded 312 ms slower in this sample, radius 384 loaded 3,557 ms faster.
These single runs measure entity reduction more reliably than speed. Both ocean samples remained
at zero additional entities at both sizes.

## Live route

DebugOpt, same host, radius 256, loopback, Sandbox on Empty, 30 Hz, `wg.planet_networks=true`,
`wg.planet_preload=true`, `game.auto_pause_empty=false`. A full integration run shared the
machine. The server ran `wgplanet spawn WGSurfaceNeris` and `wgliquid sample` for each window.
The ground preloaded 3,336 chunks in 4.3 s including 6,296 rim tiles, then stashed 3,304 chunks.
The fixture above uses the interior circle only. The launch area was at (-4, 4), the island at (12, -12).

Each window covers 300 wall-clock intervals between updates, including sleep and scheduling.
These are cadence measurements. They cannot isolate simulation CPU time. Bytes are server-wide
outbound traffic including unrelated entities, measured after each move and excluding login.
With one session this is also the single client's total. Two-session totals cannot show the split.

| Window | Sessions | p95 ms | p99 ms | Sent bytes | Changed chunks |
|---|---:|---:|---:|---:|---:|
| Preload | 0 | 34.87 | 120.18 | 0 | 4 |
| Stashed idle | 0 | 34.56 | 37.29 | 0 | 4 |
| First visit at (0, 0) | 1 | 33.80 | 34.29 | 41,259 | 4 |
| Back on starting map | 1 | 33.83 | 34.38 | 43,284 | 4 |
| Revisit at (0, 0) | 1 | 33.96 | 37.77 | 66,650 | 4 |
| Additional visitor at (120, 120) | 2 | 33.84 | 34.31 | 67,806 | 4 |

The flooded wreck straddles four chunks. All six end samples had zero queued hulls, pending
basin rebuilds and local surface spills. A second client logged a missing decal component
during the map change. Neither client reported a sandbox violation. The route measured the
first marine build before the client wake overlay and configurable seabed were added.

### Repeat with the wake overlay and seabed prototype

The same route preloaded in 4.1 s. The second player reached (119.96, 120.00) while
the first remained at (0.05, 0). Both clients reached gameplay. Neither client nor
the headless server logged an error, fatal error or sandbox violation. The repeat
allowed seven seconds after each login before teleporting. The earlier decal error
did not recur. This does not establish its cause.

| Window | Sessions | p95 ms | p99 ms | Sent bytes | Changed chunks |
|---|---:|---:|---:|---:|---:|
| Preload | 0 | 34.82 | 221.71 | 0 | 4 |
| Stashed idle | 0 | 34.29 | 40.08 | 0 | 4 |
| First visit | 1 | 33.85 | 34.42 | 44,267 | 4 |
| Departure | 1 | 33.78 | 34.14 | 49,070 | 4 |
| Revisit | 1 | 33.76 | 34.57 | 43,264 | 4 |
| Two visitors | 2 | 33.81 | 33.98 | 57,630 | 4 |

## Repeat including the seabed

After registering lake and ice terrain with planetary atmosphere, the new test case also
loads the underwater layer in isolation. Both radii passed the spawn assertions. The
archipelago and seabed produced no entity initializations or deletions during the route.
Asclepiu had the same peak, post-stash and post-restore counts as in the first patched run.
The base test did not contain Neris. The standalone benchmark does not include atmospheric
simulation. The separate `LoadedTerrainCostsAtmosNothing` test checks that loaded natural
terrain leaves the planetary atmosphere's tracked tiles and invalidation queue empty.

| Biome | Radius | Load ms | Thread allocated bytes | Process working set | Peak live delta |
|---|---:|---:|---:|---:|---:|
| Bare | 256 | 2167.0 | 83842736 | 2619183104 | 0 |
| Asclepiu | 256 | 16422.4 | 960297088 | 2787827712 | 69253 |
| Sea | 256 | 1935.1 | 29193872 | 2803585024 | 0 |
| Archipelago | 256 | 1972.4 | 28563256 | 2808913920 | 0 |
| Seabed | 256 | 2045.3 | 58089136 | 2825609216 | 0 |
| Bare | 384 | 4460.1 | 187334120 | 2607882240 | 0 |
| Asclepiu | 384 | 37895.5 | 2155005240 | 3472400384 | 156054 |
| Sea | 384 | 407.1 | 63549584 | 3473354752 | 0 |
| Archipelago | 384 | 474.8 | 62240944 | 3475292160 | 0 |
| Seabed | 384 | 446.1 | 128103032 | 3477356544 | 0 |

Asclepiu took 3.78 s and 11.20 s longer than the respective base runs in this repeat.
Even the bare controls took 0.98 s and 1.38 s longer. No speedup is assumed. The repeat
saved 86,069,136 and 177,766,344 allocated bytes on the loading thread respectively.

### Automatic seabed

At radius 256, the surface and derived bottom each loaded 206,592 tiles. Both recorded zero
entity creations and deletions through load, stash and restore. The surface took 2,097 ms and
allocated 69,135,816 bytes on the loading thread. The bottom took 1,736 ms and allocated
60,189,696 bytes. The YAML linter was running concurrently, so timing comparisons are unreliable.

## Reduced graphics smoke test

A further launch used `light.resolution_scale=0.25`, `light.soft_shadows=false` and
`parallax.low_quality=true`. The server read back a target zoom of (2, 2). The client
entered gameplay, visited Neris, left and returned. The server and client logged no
errors, fatal errors or sandbox violations. The server logged main loop delays around
startup. The first visit had a 34.62 ms p99 interval and the revisit 35.97 ms. Both
ended with four changed chunks and no queued work. This checks execution and logging.
Visual inspection of live water at this zoom remains a playtest step.

## Landing island and depth bands

The measurements above predate the central island. The original spot at (0, 0) is now dry.
The radius 256 terrain fixture now adds the same landing bands that Neris uses after map
initialization. A repeat with 206,592 tiles per layer took 1,387.6 ms on the surface and
1,315.4 ms on the bed. The fixture recorded zero entity creations on either layer across
generation, stashing and restoration. These isolated counts exclude the separately loaded
sites, the two since-removed vessels and fauna. A local game server ran concurrently, so timings are indicative.

The latest client route started in the shallows, moved to open water five tiles north of
the harbour at (44, 44), descended to the wreck and returned. There was no swim action in
the shallows. The same action kept its slot on the way down and back up. Two runs put it
in different free slots. The client sent the standard action request for each crossing.
The second run also rendered the swimmer at 65% and 140% sprite height with opposing
pixel shifts. Both runs used muted clients.

## Ship flooding and sinking

`OceanTest.FloodingAndSinking` uses a 5 by 5 steel hull on a preloaded trench with a
passenger and a crowbar. The server recorded **zero entity initializations** during
36 manual flood steps, including a one-unit pump draw, a descent blocked by a diver
and the transfer to the seabed. The test starts counting after the breach opens.
It excludes initial hull construction, terrain loading, machinery, player actions,
client effects and ordinary background simulation. This measures entity creation
only. A larger deck still takes more memory and work to index and flood.

## Concurrent flooding and pumping

In `OceanTest.DrainsShareFloodBudgetAndReachDistantCells`, a 32 by 32 deck and a 5 by 5
deck share the flood budget. The larger one loses six units at a corner every other
step. After 120 steps, all 1,024 and 25 cells were wet respectively. The 120 steps
and 60 draws took **14.81 ms total** and allocated **774,864 bytes** on the server
thread in one DebugOpt run. This excludes deck construction and the subsequent
drain check. Eight high-capacity draws from the centre with no intervening reflood
cleared the large deck. This tests traversal independently of the machine's flow rate.

For the live run, start a local 30 Hz Sandbox server with preloaded radius 256 Neris
and two clients on the harbour pontoon at (44, 44). Run `wgliquid sample` once before
loading any grids. Start the second sample and load three copies of
`/Maps/_WG/Liquids/pontoon.yml` at (36, 40), (36, 46) and (52, 44). Run a third
sample with the clients still at the harbour. Each row covers 300 tick intervals.

| Window | p95 ms | p99 ms | Server bytes sent | Managed bytes allocated | Liquid snapshots sent |
|---|---:|---:|---:|---:|---:|
| Harbour | 33.90 | 34.29 | 111,650 | 21,179,024 | 0 |
| Load and flood three grids | 34.01 | 34.86 | 218,128 | 40,762,272 | 216 |
| Two hulls still flooding | 33.76 | 33.99 | 102,928 | 18,572,456 | 70 |

The server recorded three active hulls two seconds after loading. Both clients
and the server observed the same grid sink. The others stayed on the surface
through the third sample. Both clients were muted. All three logs were free of
errors, fatal messages and sandbox violations.

Intervals include the server's wait between ticks. Allocations cover the entire
server process and outbound bytes combine all traffic for both clients, including
grid creation and transfer. Only the snapshot count is specific to liquid replication.
It counts each recipient, including updates that clear a chunk. This single local run
does not establish a production player limit.

## Regression probes after the pump review

The same local DebugOpt probe ran before and after the fixes. Each split moved
a square of half-filled recessed floor into a second grid and left one bed
behind. Timing and allocation cover the synchronous split event on the server
thread, excluding tile placement and the next simulation update.

| Detached area | Before ms | After ms | Before bytes | After bytes |
|---|---:|---:|---:|---:|
| 4 by 4 | 3.77 | 0.26 | 55,576 | 15,680 |
| 8 by 8 | 3.12 | 0.46 | 201,112 | 38,432 |
| 16 by 16 | 42.95 | 1.41 | 805,696 | 146,280 |
| 32 by 32 | 635.05 | 14.84 | 3,243,280 | 599,680 |

These are single observations. The committed mixed-liquid split test also checks
that fractional shares and the original reagent totals survive a split. Its
final standard build run took 10.05 ms. The two-hull test with 120 steps and 60 draws
took 14.08 ms and allocated 804,384 bytes, compared with 14.81 ms and 774,864 bytes
in the earlier run. The new implementation tracks paths from individual breaches.

- With one interior seal cycling every four steps on an open 32 by 32 deck,
  1,024 tiles became wet in 160 steps, up from 256.
- With reflooding paused and 33 high-capacity drain origins in one corner, the first
  round cleared the deck. Previously 749 cells were still wet after 12 rounds.
  The first round allocated 201,552 bytes, down from 571,624. These checks use
  artificial throughput to test reachability.
- Eight adjacent 25-unit spills each moved one tile, leaving 15 units per tile
  after dilution. Previously 120 units piled up at the last tile. Replacing the
  last spill with a 400-unit pool allowed the entire 400 units to be drawn.

## Local pool edits and pumping with a changing seal

Local DebugOpt probes compared the branch at `aa73808412` with the localized
pool and pump changes. Counts and managed allocation cover just the indicated
system calls on the server thread.

- On a connected deck with 64 independent half-full 4 by 4 pools, toggle an
  isolated tile between a recessed bed and steel three times. Each subsequent
  `WGBasinSystem.Update` previously created 64 solution holders, allocated
  616,832–762,832 bytes and took 7.28–11.78 ms. All three updates after the
  change created zero entities, allocated zero bytes and took at most 0.01 ms.
  This excludes the tile edit itself.
- Flood a 22 by 22 hull with perimeter walls and an isolated corner. Patch
  the breach and toggle a seal behind the two corner walls every simulated
  second. Run two flood steps and one powered 500-unit bilge pump stroke
  each second. After 1,000 cycles, 142 wet tiles remained before the change
  and none afterwards. Cumulative allocations inside `WGBilgePumpSystem.Step`
  fell from 6,463,976 to 48,352 bytes. The patch itself now clears its tile,
  so the initial wet counts were 398 and 397 respectively.

## Four-client flood test

Local DebugOpt server, 30 Hz, radius 256 Neris, four muted clients together
on the seabed at the harbour. The first client used the build before the planet
viewport correction. The other three used the corrected client. This measures
server behaviour only. Each window covers 300 wall-clock tick intervals.

A temporary server command created four open 16 by 16 grids with lower-left
corners at offsets of -19 or +3 on each axis from the harbour. Each contained a
half-full 8 by 8 pool and two anchored bilge pumps at (1, 1) and (14, 14).
The fixture bypassed the power requirement to avoid adding a power network.
All eight pumps reported active during flooding. In each filling window, nine
times about one second apart, each pool received eight 50-unit pours together.

| Window | p95 ms | p99 ms | Server bytes sent | Managed bytes allocated | Liquid snapshots sent |
|---|---:|---:|---:|---:|---:|
| Before loading | 33.93 | 34.29 | 275,650 | 27,413,416 | 0 |
| Load, flood and fill | 33.91 | 34.32 | 3,922,286 | 45,617,664 | 432 |
| Continue flooding and filling | 33.73 | 33.97 | 5,415,395 | 41,340,120 | 416 |
| Flooding with no new pours | 33.85 | 34.04 | 4,833,575 | 36,189,840 | 368 |

The first load includes grid creation. All windows include unrelated server activity
and the tick interval includes waiting. All clients shared the same host and received
nearby updates. The byte counts combine all network messages. Each liquid snapshot
replaces a whole changed chunk for one recipient. This stresses simultaneous updates
to dense chunks and does not establish a player limit.

### Repeat with compact liquid snapshots

The same four-client fixture used a table of distinct columns per snapshot. All
four clients used the corrected planet viewport. Each wet cell takes two bytes
plus its share of the column table and message overhead.

| Window | p95 ms | p99 ms | Server bytes sent | Managed bytes allocated | Liquid snapshots sent |
|---|---:|---:|---:|---:|---:|
| Before loading | 33.86 | 34.07 | 304,666 | 23,495,200 | 0 |
| Load, flood and fill | 33.91 | 34.33 | 713,683 | 31,242,472 | 368 |
| Continue flooding and filling | 33.84 | 34.10 | 659,581 | 21,512,224 | 448 |
| Flooding with no new pours | 33.78 | 34.02 | 576,201 | 21,250,744 | 352 |

Across the three active windows, aggregate outbound traffic fell from 14,171,256 to
1,949,465 bytes (86.2% lower). This comparison includes all traffic. The runs
differ in background activity, timing of pours and the number of messages sent.
The greatest savings come from many cells sharing one colour and depth. Distinct
columns are preserved at full precision. A separate replication test checked all
256 palette indices, repeated entries and removal of cells.

## Spray entity counts

Run `Tools/_WG/Testing/test.ps1 -Workers 1 -Integration -Test SplashTest`.
`SprayAndImpact` counts server entity initializations during the call to `Spray`,
including entities that would disappear before the next tick. The user, tool
and existing pool are in place before counting starts.

| Shot | Dose | Server entities created | Result |
|---|---:|---:|---|
| Water bottle over three dry tiles | 10u | 1 | Sound and 10u of temporary film across the tiles |
| Water bottle stopped by a wall | 10u | 3 | Sound, puddle and its solution on the last reachable tile |
| Water bottle into an existing pool | 10u | 1 | Sound and 10u added to the pool |
| Extinguisher with 10u remaining into the same pool | 10u | 1 | Sound and 10u added to the pool |

These counts exclude later puddle spread, evaporation, client rendering and
the cost of creating a pool's first solution. A separate 40u impact in the same
test checks the initial puddle count and volume before spread.

## Rinsing, splatter and footprints

To repeat the stress checks after a Release build, run the command below. The larger terrain sample uses a 256-tile radius.

~~~powershell
$env:WG_LIQUID_RADIUS = '256'
Tools/_WG/Testing/test.ps1 -NoBuild -Configuration Release -Workers 1 -Integration -Where "test =~ 'ImmersionWashesExposedSurfaces|FluoroSprayBurnsOnlyWhileInContact|PrintsStopPilingUp|RinseDispersal|SplatterLandsOnWallsAndFloorsTest|DrainsShareFloodBudgetAndReachDistantCells|TerrainCost.*WG(Archipelago|Benthic)'"
~~~

The rinse fixture washes 128 already stained tools on 16 tiles in a single coating update.
It counts server entity initializations during the wash and checks the plumes on a connected
client. The payload measurement serializes only the events that reached this client. Grid ID
size can vary. Transport overhead, the ordinary coating state updates and other clients are
outside this measurement. The combat fixture counts immediate spray calls, before delayed
decal placement. The footprint fixture keeps soles stained and walks between two points
128 times. The control used the same route with the old decal lookup.

One two-worker Release regression run recorded the following server-thread samples.
Timings include warm-up and vary with other activity.

| Work | Elapsed | Allocated | Result |
|---|---:|---:|---|
| 128 rinses | 1.75 ms | 2,088 B | 0 new entities and 8 plumes, 320 B serialized |
| 128 combat sprays | 0.64 ms | 148,568 B | 0 new entities |
| 120 flood steps across two hulls with 60 pump draws | 9.77 ms | 780,200 B | Both hulls filled |

On the original footprint route, server-thread allocations fell from 136,664 B to
11,536 B. At the chunk boundary the old lookup allowed 127 prints to accumulate.
The new lookup kept both routes within 16 prints and allocated 11,536 B on each.

The renderer submits one triangle list per visible plume. The previous loop drew
26 circles per plume, each submitting at least 16 triangles individually. These
are calls into the engine drawing API. Actual GPU draw calls and frame times
were not measured.

The single-worker repeat loaded, stashed and restored 206,592 tiles on each Neris
layer without creating or deleting entities. Loading took 1,283 ms on the surface
and 1,208 ms on the seabed. The same run recorded 1.12 ms for the 128 rinses,
1.31 ms for the 128 sprays and 15.16 ms for the flood and pump loop. The rinse
burst again serialized to 320 bytes. This terrain sample excludes fauna and sites.

### Projectors and obstruction checks

A single-worker Release repeat on 18 December 2026 ran the stress filters above plus
`SprayAndImpact`. All 13 cases passed. These are individual observations on a shared
development machine. They do not measure client frame time.

| Work | Elapsed | Allocated on server thread | New entities |
|---|---:|---:|---:|
| 128 rinses | 1.17 ms | 2,088 B | 0 |
| 128 immediate combat contacts | 0.99 ms | 148,392 B | 0 |
| 120 flood steps and 60 draws | 7.05 ms | 603,224 B | Unmeasured |
| Neris surface, 206,592 tiles | 1,198.7 ms | 69,136,152 B | 0 |
| Neris seabed, 206,592 tiles | 1,120.1 ms | 60,189,696 B | 0 |

The terrain cases exclude fauna and sites. The 128-step footprint routes allocated
12,184 B at the tile centre and 11,536 B near the edge. A 10-unit water spray into an
existing basin created one sound entity. The wall case created three entities including
the puddle and its solution. `CatwalkRemovalAndPumpThresholdRefreshStationarySwimmer`
checks that pumping a flat basin down from 0.99 m to 0.98 m causes no occupant lookup.
