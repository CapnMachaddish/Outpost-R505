# Engine

Wolfgate runs on **Lupine**, a thin fork of RobustToolbox at
[VanguardControl/Lupine](https://github.com/VanguardControl/Lupine). The `RobustToolbox` submodule points at it. Lupine
is an upstream release tag plus a short stack of patches, rebased onto each new major tag (an upstream hotfix tag is
merged in instead); it is not a diverging engine.

## Rule: official clients can always join

Two clients play on the server:

- **The official client.** The standard SS14 launcher installs space-wizards' engine by the version string the server
  reports. Lupine never changes that string (`RobustToolbox/MSBuild/Robust.Engine.Version.props`, `299.2.5`, which the
  publish workflow reads).
- **The Lupine client.** Our launcher, [Gantry](https://github.com/VanguardControl/Gantry), installs the exact build the
  server names in the `lupine` object of `/info` and `/status`. The name and protocol come from
  `RobustToolbox/MSBuild/Lupine.Version.props`; raise the build number with every published build. This client only joins
  servers that run Lupine.

What that means for the engine (`Robust.*`):

- The wire format, the serialised types, the networked components and the existing messages stay as upstream has them.
- A new message goes only to a client that has set `lupine.client_build`. That setting is a claim, not proof: use it to
  decide whether a client may be sent something extra, never for trust, bans or rewards.
- Shared code also runs on Gantry players' machines. A setting only the server needs is `SERVERONLY`, and shared systems
  read it through `Subs.ServerCVar`, which gives a client the default.
- Shared code may not change what an official client would predict. An improvement for the Lupine client may not cost
  official players anything.
- A replicated setting upstream doesn't have must be left out in `SharedReplayRecordingManager.GetRecordedCVars`, or
  official clients can't load the server's replays.

What it means for content:

- `Content.Client` and `Content.Shared` are one download for both clients, so they refer only to members the official
  engine has. The Test Packaging workflow checks this with `Tools/_WG/Engine/OfficialEngineCheck`: it downloads the
  official client of the pinned version, following the manifest's redirects, runs that engine's own assembly check on the
  packaged client, and names each missing type or member.
- `Content.Client` and `Content.Shared` can't add files to the game's at run time (`IResourceManager.AddRoot`, blocked for
  them since 299.2.5). Sprites from memory come from `WGMadeSprites` (module `MadeSprites`), and sounds are decoded with
  `IAudioManager` and put in the resource cache.
- Lupine's own API is for `Content.Server`. `Content.Client` can look a Lupine setting up by name, after
  `IsCVarRegistered`.

Before a new pin merges, run Gantry's join check on a Linux PC, with a Wolfgate clone whose `RobustToolbox` is at the new
commit. It joins a packaged Wolfgate server with a real official client and a real Lupine client, and builds in the clone:
`python check.py join <clone>`, from the Gantry repository.

## v299 (2026-12-16)

On v297 any game state over 488 bytes went out reliably, so one lost packet froze that player until it was resent.
Upstream v299 (#7306) sends states unreliably and lets Lidgren fragment them. The move to v299 was meant to end those
freezes, and QUIC was shelved for it.

The first live test merge (2026-12-17) ran at 5 tps. Lidgren's unreliable channel has a 128-message window and drops
fragments that don't fit, which loses the whole state; the next delta starts from the same old tick and is larger.
The server logged 286,794 dropped states in 25 minutes. Lupine#21 sends states over 488 bytes reliably again
(`net.pvs_reliable_size`), as v297 did, so a lost packet can still hold up a player's large states until it is resent.

The content side follows upstream #7300, which replaced `IPlacementManager` on client and server with
`PlacementSystem` / `SharedPlacementSystem` and turned its net messages into entity events. Content's port follows
space-wizards/space-station-14#47215. The server's `AllowPlacementFunc` is now `PlacementRequestAttemptEvent`, which
names only the player and the kind of request, so mapping mode checks each request's coordinates and prototype in a
network handler ordered before the engine's (`WGMappingModeSystem.Placement`). Placement events now list every entity
or tile a request touched, and line and grid placement send one request instead of one per cell.

v298 also made a fixture's `shape` required (no default unit box) and v299 registers components alphabetically, which
changes start-up and event order where nothing orders it. Test pairs now fail on errors logged during start-up.

Lupine#26 merged v299.2.2 with two later server changes from upstream (#7341, #7342). The server remembers what it sent a
client for 60 ticks instead of 20, tells a client only about deleted entities it was sent, and clients repeat their
inputs until they are acked. It shipped with the limits on clients (Lupine#30) on 2026-12-22, without a live test first.

Lupine#31 and #32 merged v299.2.3 and v299.2.4, upstream's two security releases. The client of v299.2.4 writes only the file types listed in
`Robust.Shared/ContentPack/WritableDirProvider.cs` (such as `.dat`, `.sav`, `.png`, `.yml`, `.zip` or no extension) to user
data, and throws on any other. Test clients keep user data in memory and accept every name, so check a new file's extension
against that list.

Lupine#43 merged v299.2.5, a third one, for client and server. On the server, a client's messages are at most 100 ticks ahead
(`net.entity_msg_max_tick_lead`) and one with more than 512 waiting is disconnected (`net.entity_msg_max_queued_per_client`).
On the client, content can't mount its own files, and the engine refuses at run time to make most of its own types for
content, which no static check sees. `SandboxedCopierTest` covers the one case that came up. Only joining a packaged server
with a real official client shows the rest.

## Contained errors (Lupine#29)

An exception in one of these places costs only what raised it, and the tick goes on:

| Where | What is lost | In the log |
|---|---|---|
| Collision filter, start, end and wake events; an item taken aboard by a moving grid | that pair's collision or that handler | "Caught exception while colliding" |
| A queued event or a queued deletion | that event or deletion | "Caught exception while raising queued event", "Caught exception while deleting a queued entity" |
| A component's get-state handler | that component, until a retry works; logged once per component type | "Caught exception while getting the state of" |
| A deleted entity still in a PVS chunk | that entity and what is under it | "Left a deleted or terminating entity out of PVS chunk" |
| Anything else in one player's state | that player's state for the tick | "Caught exception while serializing game state for", then "sending a full state next" after 19 ticks |

Errors that repeat are logged once a minute per pair, event type or chunk, with "more ... were not logged" for the rest.
They are errors in the log only: `IRuntimeLog.ExceptionCount`, and so the `exceptions` field of a bug report, doesn't
count them. A throw from a physics controller, or from a move event raised in the solver, still ends the physics step on
every map.

## Limits on clients (Lupine#30)

Each has a server setting, which its description in `Robust.Shared/CVars.cs` explains; 0 turns a limit off.

- **On:** `net.client_collection_limit`, `net.client_error_limit`, `net.login_timeout`, `net.pvs_ack_timeout`,
  `net.send_backlog_timeout`, `net.pvs_full_state_limit` with `net.pvs_full_state_window`.
- **Logged and counted only:** `net.client_budget_messages`, `net.client_budget_bytes`, `net.client_budget_time`,
  `net.client_budget_transfer_bytes` and `net.client_message_max_bytes`, until `net.client_budget_enforce` is set. Take the
  limits from the `robust_net_client_*_per_second` metrics with a full server first.
- **In the log:** search for "acknowledged none of the messages", "has acked no state", "it now gets one every" and
  "over its". The first two are players who were disconnected and asked to reconnect.

## Cheaper ticks (Lupine#37)

Nothing changes on the wire. What an operator can see or set:

- `net.pvs_forced_budget` (250, 0 is off) spreads the grids a client gets on joining, on a full state and on changing
  system over several states, nearest first. Distant grids arrive over about a second. Maps, grids under or near a viewer
  and grids joined to one the client has don't wait.
- `net.pvs_client_budget_max` (1000) caps the PVS budgets a client can ask for, and `net.pvs_full_state_limit` is 8.
- `metrics.allocation_sample_interval` (32, 0 is off) counts allocated bytes per system, part of the tick and PVS phase on
  one tick in that many. Divide by `robust_allocation_sampled_ticks_total`.
- A joint to a grid the client doesn't have is left out of its state and follows with that grid.

## Cheaper joins and moves (Lupine#39)

Nothing changes on the wire, and official clients play as before. What an operator can see or set:

- A joining player's map state is written in blocks, and a chunk's tiles are built once for all players until one changes.
  That costs 2 KB for each chunk ever sent, about 30 to 100 MB in a long round.
- `physics.tree_refit` (on) leaves a moved body in its place in the broadphase tree for up to 40 cm, as long as it stays near its neighbour there.
- `lookup.skip_contained` (on) skips what a person carries in containers when they move.
- `log.slow_callback_ms` (50, 0 is off) names in the log what held up `engine Inputs` or `engine AsyncTasks`. A client message has to take 5 ms at least, however low it is set.
- The engine's own transform and physics states can be shared between players once `net.pvs_share_states` is on. It is off.

## Cheaper lookups and paused bodies (Lupine#41, Lupine#42)

Nothing changes on the wire, and official clients play as before.

- **Lookups:** `TransformComponent` and `MetaDataComponent` are read from the engine's own `DenseComponentStore`, also by loops
  over two to four components. It has no setting. Loops find the same entities in the same order.
- **Paused bodies:** a body that wakes while its entity is paused, such as one made on a sleeping planet, stays out of the
  physics loops until the pause ends. Before, only a body already awake when the pause began did.
  `physics.sleep_paused_bodies` (on, server only) covers both. When it is turned off, a body that is already out stays out
  until its pause ends.
- **For content:** `SharedPhysicsSystem.AwakeBodies` leaves these bodies out, though their `Awake` is true. During the pause
  they keep their speed without friction, and two that touch start touching when it ends. `IgnorePaused` bodies are never
  left out.
- **After a deploy:** `wg_physcensus` counts the paused bodies still in the loops. It read about 825 on 31 December 2026 and
  should fall to nearly none.

## Development clients (Lupine#38)

Upstream's "Harder hardening" loaded a development client's modules twice, and it crashed on start with an
`UnregisteredDependencyException`. Without a load context they come from disk again, checked and held open until loaded.
Packaged clients were never affected. `ROBUST_DISABLE_SANDBOX=1` is no longer needed to start one.

Lupine#36 tells server content what an admin changed through View Variables.

## v297 rollback and re-land (2026-11-30)

v297 (#913) went live on 2026-11-30, and players rubber-banded through open firelocks and airlocks. It was rolled back the
same evening (#924) and re-landed with the fix (#926). The bug was in content, not the engine: Goobstation's
`AutomationSystem` turned collision on for any body unanchored, including a door detached when it leaves a client's
view. v295 hid that because re-entry re-applied every component; v297 (upstream #6807) re-applies only what the server
changed. Content that changes a networked component during a client's detach (anchor or parent events with
`Detaching`) now keeps that change after re-entry; check new handlers for it. The EngineCompat README has the details.
While `main` was on v295 it took the Toolshed fix (Lupine#8, #929); Lupine#9 carries the same two commits onto
`wolfgate/v297`, and the re-land pins that.

On CI, #924's v295 engine lost the `wg-npc` test shard's runner twice, probably to memory; v296 cut memory use (#6901).

## Patch stack (branch `wolfgate/v299`, base `v299.0.0`)

Rebased from `wolfgate/v297` onto `v299.0.0` on 2026-12-16, with the fixes then waiting on side branches of the fork
(pause parking, the eviction subtree, PVS metrics, the full-state guard, the transfer fallback memory) on top.
Lupine#17 to #20, merged into `wolfgate/v297` the same day, were carried onto it as well (`d2d865585`). Lupine#21
(`fe748fe61`) is for v299 only. Lupine#22 to #24 (`c8b72b349`) followed the live run at peak. The
event-bus pooled-buffer patch (Lupine#5) is dropped: upstream v298 (#7246, #7262) removed `RaiseLocalOrdered`, and
every raise now walks the archetype's precomputed handler array, which allocates nothing. Its ordered-dispatch tests
stay, to pin handler order on the new dispatch. Upstream v298 also added `AnchorStateChangedEvent.Reanchoring`
(#7226); the stack still carries `GridFixtureSystem.IsReanchoring` because content's `SharedWGReanchorSystem` reads
it.

The v297 stack was rebased from `wolfgate/v295` (base `v295.0.3`, at `2e4515099`, Lupine#5 included) on 2026-11-30. Only the far-grid
precision patch needed a hand fix: its physics shutdown handler takes v297's by-ref `ComponentShutdown`. Upstream's
v296/v297 client changes to PVS re-entry (#6807, only dirty and structural components re-applied) and implicit states
(#7105, skipped where the server sent a full state) are covered by the stack's eviction rule: an evicted entity comes
back as new, with every component. The minimal tree capacities (#7206) leave the broadphase margin patch as it was.
The two commits of Lupine#6 (PVS acks without the lock) were cherry-picked on top, unchanged.

Lupine#13 (2026-12-16) merged upstream's v297.0.2 hotfix into the branch. It moves Lidgren from `4a111ba` to
`a383ab1`, upstream's fix for GHSA-gm8w-55rc-xq58: a peer could send an acknowledge with an out-of-range sequence
number, and the connection queued it. The engine version is now 297.0.2, a stock release, so launchers fetch the
patched client too. v297.0.1's Toolshed fix (#7257) was already on the branch as a cherry-pick.

`wolfgate/v295` was rebased from `wolfgate/v291` (base `v291.0.4`) on 2026-11-23, which also folded in the `netstats`,
duplicate-pair and `cold-storage` lines. Upstream v292.0.0 took over the PVS ack locks and removed the island
partition, so those halves of the first and fourth patches are gone.

| Patch | Area | Why |
|---|---|---|
| `transfer socket loss handling` | Transfer | A lost transfer websocket killed the process from a finalizer. Formerly `Docs/_WG/LiveFixes/engine-live-fixes.patch`; its `PendingAcks` lock is upstream's since v292.0.0. |
| `pvs eviction, per-session deletions, range-limited roots` | PVS | Clients never dropped entities that left view, so a ghost touring the sector held the whole sector (110k entities, 7 GB). The server now tells a client to delete entities unseen for `net.pvs_evict_seconds` (default 300), `net.pvs_evict_budget` per sweep every `net.pvs_evict_interval` seconds, and sends them as new on return. Deletion lists are built per session (only deletions newer than that client's ack) instead of one list for everyone. `PvsOverrideSystem.SetRangeLimited(uid, true)` takes a grid or map out of the global force-send, so planet layers need not be serialised for every join and full-state request; such a root is deleted on a client when it leaves view (the stock client can't re-attach a detached grid) and sent as new when a viewer returns. Content opts grids in; nothing is range-limited by default. |
| `double-precision solver origin` | Physics | Float world coordinates hold about a centimetre 100 km out, so bodies on far grids jittered and moved off-axis. The island solver now works relative to a double-precision origin per island (per body for the lone island). The Lupine client predicts with the same solver; the official client uses the stock one. |
| `identical-result perf fixes` | Entities, physics, serialization | `Component` and `FixtureProxy` hash by a stored counter instead of the runtime's slow first identity hash (mass spawns). `IsEntityOrParentInContainer` stops at the first grid or map parent (runs on every move). `CollideContacts` skips a sleeping pair before touching transforms. Paused awake bodies are parked until unpaused (`physics.sleep_paused_bodies`; see the parking row). The server precompiles the serializer's write delegates for every component on a worker thread after PostInit (`serialization.precompile`), so the first ship save no longer stalls 2 s. |
| `broadphase margin, traversal fast path, anchored swap-remove` | Physics, map | Behaviour-changing, each behind a cvar. **Off by default, opt-in for a test-server round:** the broadphase tree stores a fat box (`physics.broadphase_margin`, 0 = exact; 0.1 made the swept ship-round test detonate behind its wall, cause not yet found) so a body is reinserted and re-paired only when its exact box leaves it, with lookup queries kept exact; a body over a non-empty tile of its own grid skips the map-wide grid lookup (`physics.traversal_tile_fast_path`, off: it keeps the current grid where two overlap, and content's gravity test encodes the lookup's choice). **On:** removing an anchored entity from a tile swap-removes (`map.anchored_swap_remove`), which changes enumeration order on that tile. |
| `net: serialise broadcasts once, decrypt batches in parallel` | Network | A message to many clients is serialised once and the bytes copied per recipient (`net.broadcast_serialize_once`, on). Each tick's packets are read as a batch and the encrypted ones can be decrypted with `Parallel.For` before being handled in order (`net.parallel_decrypt`, **off** until a test server has run it, batches of at least `net.parallel_decrypt_min`). Integration tests use an in-memory network, so neither path is covered by them; the dev server boot covers the broadcast path with one client. |
| `pvs eviction sweeps a slice of the table` | PVS | A full scan of the entity table per player every 5 s cost 24 ms/s at 100 players. Each sweep now scans `net.pvs_evict_scan` slots (16384) from where the last stopped, once a second. |
| `transfer: fall back to the game connection when the socket can't connect` | Transfer | A joining client that hasn't reached the websocket channel within `transfer.http_fallback_seconds` (8) is disconnected and told to join again, as an official client since 299.2.5 leaves when it gets a second transfer init (Lupine#43; before, it was switched during the join). The API lock stops that after the socket connected. A player whose socket failed, dropped, or who left with "Error in transfer socket" or "Failed to connect transfer channel" gets the game connection straight away on later joins from the same address for `transfer.http_fallback_remember_minutes` (30; 0 keeps it until restart), each address of a player kept on its own (Lupine#18). It was per player until restart, which left players on the slow link for days after one proxy reload. `IServerTransferStatus` tells content which channel each player got; the join console shows it as a green or red fast-file-channel row. An official client whose socket drops mid-session disconnects itself; the remembering makes that a one-off. A Lupine client stays and moves to the game connection (Lupine#34). |
| `broadphase: skip moved grids without a body instead of throwing every tick` | Physics | Round 317: content lifted a planet map (its terrain is the map's own grid, with no physics body) into a transit map. `FindGridContacts` threw on the missing body every substep and physics stopped for every map for 12 minutes. Moved grids without a body or fixtures are now dropped from the moved set with one error log each. |
| `pvs: wait for the deletions job before sessions are freed or added` | PVS | Upstream race: the job clearing freed entity slots walks every session's data on worker threads, but a disconnect freed that session's memory (and a join added a session) without waiting for it. CI crashed with an access violation in `ClearEntityPvsData`; live, a player leaving at the wrong tick could take the server down. `ProcessDisconnections` now waits for the job first. |
| `physics: scan only awake contacts` | Physics | `CollideContacts` walked every contact each step though most are between sleeping bodies (13.6 to 15.4 ms/s live). A contact is parked once it passes the checks before the sleep test and taken back when either body wakes, `CanCollide` turns off, the map changes or a refilter runs; woken contacts merge back in creation order, so results are the upstream ones (`physics.awake_contacts`, on). Gauges `physics_contact_count`, `physics_awake_contact_count`. |
| `physics: keep island lists across steps`, `lone bodies hand their island lists back` | Physics | Island lists came from capped first-in first-out pools, so they were regrown or reallocated every step (3.1 of `BuildIslands`' 3.7 ms/s). An uncapped last-in first-out free list keeps their capacity; lone bodies return theirs. |
| `physics: far grids keep their solved position, far contacts are built locally` | Physics | A float is 8 mm coarse 76 km out. The solver leaves the position it reached with the transform system for an entity parented to a map, while the float still matches (`physics.precise_root_positions`), and a far contact's manifold places the first body at zero and the second by a difference taken in doubles (`physics.precise_contacts`). Positions on the wire are still floats. |
| `net: netstats command` | Network | `netstats start <seconds>` breaks down sent traffic by message, event, component and prototype. Its entity-state and deletion rates were game states per second until Lupine#14. |
| `physics: skip a pair collected twice in one step instead of asserting` | Physics | The parallel pair search can collect a pair twice in one step; the second tripped `AddPair`'s already-in-contact assert and is now skipped. |
| `pvs: force-sent entities are only added to a state when they changed` | PVS | Stock PVS re-adds every grid and map to every session's send set each tick, and the ack and leave jobs walk them again. With `net.pvs_force_delta`, a session that provably holds the full list only gets the force-sent entities modified or added since its last acked state; joins, full-state requests and lagging clients take the stock walk. |
| `map loader: load a grid over several ticks`, and four follow-ups | Map loader | Staged loads (cold storage): a grid loads over several ticks, onto an existing grid if asked, keeping references to live entities outside the save, can skip prototype migrations, can save with kept parents and put loose entities back under them, and presents each staged entity whole, with its delta components sent in full, the tick it starts. |
| `pvs: evict what a client holds under a range-limited root along with it` | PVS | Leaving a map-scoped grid's system and coming back showed its floor but none of its walls or objects until the player reconnected. The stock client moves a deleted entity's children to nullspace without marking them out of view, and it had reached only 75 of their departures a tick when the grid's deletion arrived, so the rest were never restored on return. Everything a client holds under an evicted range-limited root is now evicted with it, on the main thread before the next state, and sent as new when a viewer comes back. Picked from Lupine#4 (`wolfgate/v291`) on 2026-11-28. |
| `grid split and merge: walk a copy of each tile's anchored entities` | Map | Since v292 a split or merge moves an anchored entity with an unanchor and an anchor, so its handlers run mid-move. Both loops walked the tile's live anchored list by index, and a handler that took a second entity off the tile ran the index off the end: `ArgumentOutOfRangeException`, with the split or merge left half done. Content's hull-section reattach hit it in `CrashReattachTest`. Both now walk a copy, and an entity a handler already moved goes with the loose-entity pass. Upstream master has the same loops. |
| `grid split and merge: tell server content which entity is being re-anchored` | Map | Content handlers took a split's unanchor for a real one: guns dropped off hardpoints, docks undocked, armed devices disarmed, machines switched off. `GridFixtureSystem.IsReanchoring(uid)` (Robust.Server, so the stock client never needs it) is true through both legs of the move; content's `SharedWGReanchorSystem` reads it. Upstream's `AnchorStateChangedEvent.Reanchoring` (#7226) shipped in v298 and can replace it once content reads that instead. `ReAnchor` also keeps the body static instead of flipping it to dynamic and back. |
| `toolshed: a reconnecting player's context never runs as the console` | Console | A player's cached Toolshed context lost its shell on disconnect and got it back only at InGame, while commands are accepted from connect; content reads a missing session as the server console, so every Toolshed check passed in that window. Upstream #7257 (cherry-picked) reattaches the live session and refuses a player context without one. Lupine also binds the console context, shared by the host and every `sudo` caller, to the calling shell, so output stops going to its first caller. Lupine#8; on `wolfgate/v297` through Lupine#9. |
| `ci: build and test the wolfgate branches` | CI | Upstream's Build & Test only ran for `master`; it now runs for `wolfgate/**` pushes and pull requests too. |
| `pvs: client acks take no lock against the send job` | PVS | Client acks took the `PendingAcks` lock on the game thread while the previous tick's async send job took it on workers after every reliable send (about 37 ms/s live in `Monitor.Enter`). The send job now records its reliable tick per session and `ProcessQueuedAcks` folds it in once the job has been waited for; the result matches the lock. Carried from Lupine#6 (`wolfgate/v295`). |
| `net: say why net.parallel_decrypt stays off` | Network | Documents on the cvar that parallel decrypt waits behind the async PVS send's pool items (4 to 9 ms per batch against 0.1 to 0.8 ms serially), so it stays off. Carried from Lupine#6. |
| `parallel: a blocking job's caller runs its own batches` | Threading | `ProcessNow` queued every batch behind whatever was in the thread pool and blocked the game thread. The previous tick's async PVS send is still running when systems update, so physics' pair search, narrowphase and island solve waited behind it. Without the ack lock above, the game thread no longer stalls in `ProcessPackets` first, so on v297 the wait landed in `PhysicsSystem`: 154 to 173 ms/s at 140 players and about 690k entities in round 462 (90 to 105 minutes in), against 101 to 137 on v295 late in round 460 at 126 to 141 players and 655k to 704k entities. The counts are close, but the round ages differ, and a v295 trace at matched load is still to be taken. A live trace of round 462 showed 22 ms/s of main-thread block (5 to 7 on v291). The caller now claims batches alongside queued helpers and waits only for batches a worker has started. There is one helper fewer than there are batches, capped at the number of cores or at `thread.parallel_count` if that is set lower, and at least one. The default `thread.parallel_count` of 0 resolves to the thread pool's available worker count, so cores are the cap. Batches and results are unchanged. Metrics, labelled by job as `Declaring.Job`: histogram `robust_parallel_caller_wait{job}`, counters `robust_parallel_caller_batches_total{job}` and `robust_parallel_batches_total{job}`. Lupine#10. |
| `lookup: a per-entity fat-box margin for fixture proxies` | Physics | `EntityLookupSystem.SetProxyMargin(uid, margin)` gives one entity's proxies a fat box of their own, whatever `physics.broadphase_margin` says, so a body moving inside it is neither reinserted in the tree nor re-paired. For ship shields: a map-parented shield follows its hull every tick, and reinserting its 64+ edges was 9.4 of the 34.8 ms/s of lookup-tree work in round 462. Shield edges have an empty mask, so only moving rounds pair with them, and those keep exact boxes and search the tree every tick. Rays still test exact boxes. Server-side state only. Lupine#11, on top of Lupine#10. |
| `profiling: guards sample nothing while profiling is off` | Profiling | Every system update runs inside a profiler guard that read the clock and the thread's allocation counter at both ends, then dropped the result because `prof.enabled` is off on servers: about 31,000 guards a second at 1,025 systems. They now sample only while profiling is on. Estimated at 1 to 2 ms/s. Lupine#12. |
| `pvs: go through a small grid's own chunks rather than every cell in view` | PVS | Each viewer probed about 49 cells for every grid near it, though an asteroid has one or two chunks. A grid with fewer chunks than the view has cells is walked through its own chunk set, and one with none is skipped. The visible set is the same. Estimated at 2 to 4 ms/s at 160 players. Lupine#12. |
| `physics: park a paused body outside the awake set`, and a review follow-up | Physics | `physics.sleep_paused_bodies` used to put a paused awake body to sleep, which reset its velocity, raised `PhysicsSleepEvent` (landing thrown items) and slept `IgnorePaused` bodies such as the admin ghost and mapping observers. A paused awake body now only leaves the awake set and the contact scan; `Awake`, velocity and the networked state are untouched and no event is raised. Unpausing puts it back and drops built-up force. Putting a parked body to sleep clears its flag, so it stays asleep after unpausing. Lupine#14. |
| `netstats: report entity states and deletions per second, not game states` | Network | The report printed one count per game state for both rates. Lupine#14. |
| `pvs: the eviction sweep takes an entity's held subtree with it` | PVS | The sweep could evict a parent and leave its child for a later sweep; a player who came back in view before the client acked the parent got the child attached to a deleted entity, left in nullspace. Everything a client holds under an evicted entity now goes with it, force-sent descendants excepted, and counts against the budget. Lupine#14. |
| `pvs: sweep evictions after the send set, and keep what this state sends` | PVS | The sweep ran before the send set, so an entity sent last tick and reparented this tick under a long-unseen parent (cryo, a remote container, a teleport) could be evicted while in view, the player's own mob included. The sweep now runs after the state's entities are chosen and skips anything in this tick's state. Lupine#14. |
| `pvs: per-session metrics for each phase, entity counts and ack lag`, and a review follow-up | PVS | `net.pvs_session_metrics` (on) adds `robust_pvs_session_seconds_total{phase}` (build, serialize, ack, leave, send; thread time), `robust_pvs_session_entities_total{kind}`, `robust_pvs_ack_lag_ticks`, `robust_pvs_ack_missed_total` and `robust_pvs_full_states_total`. Nothing changes on the wire. Lupine#15. |
| `pvs and net: disconnect a client stuck on one full state; count encryption channel waits` | PVS, network | A stock client holding a full state it can't apply keeps acking but never takes another full state, and re-requests every 10 s, each one rebuilding its PVS data (1,147 times in three hours for one client on 2026-12-14). After `net.pvs_full_state_repeat_limit` (12) requests from the same tick, at least `net.pvs_full_state_repeat_interval` (5 s) apart, the server disconnects it with a reason asking it to reconnect; 0 turns it off. `robust_net_encrypt_channel_waits_total` and `robust_net_encrypt_channel_wait_seconds_total` count ordered sends that blocked on a full encryption channel. Lupine#16. |
| `transfer: remember a failed socket per address and for a while` | Transfer | See the fallback row above. Lupine#16. |
| `physics: per-phase time, awake bodies, islands and broadphase tree quality` | Physics | PhysicsSystem is the top main-thread system (about 144 ms/s at peak, one substep a tick live). `robust_physics_phase_seconds_total{phase}` times pre_solve, broadphase, collide, build_islands, solve_islands, cleanup, clear_forces and post_solve; `robust_physics_awake_bodies`, `robust_physics_islands`, `robust_physics_steps_total`. Nothing rebuilds the broadphase trees during a round, so `BroadphaseTreeMetricsSystem` samples every tree's nodes, area ratio and height every `physics.tree_metrics_interval` (30) seconds as `robust_physics_tree_*{scope,tree}`. Lupine#17. |
| `pvs: shorter main-thread waits` | PVS | The game state cost about 155 ms/s of main-thread time at peak, mostly the game thread waiting. Same states, only scheduling, each on by default: sessions build through ParallelManager's caller-runs loop, most expensive first (`net.pvs_claim_serialize`); sessions gather visible chunks on workers with a serial merge (`net.pvs_parallel_gather`); the dirty-chunk job runs caller-runs after the serial work instead of behind the acks (`net.pvs_chunk_caller_runs`). New: `robust_pvs_slowest_session_seconds`, and "Wait Previous Jobs" and "Ack Wait" in `robust_game_state_update_usage`. Lupine#20. |
| `pvs: force delta for per-session force-send lists` | PVS | `net.pvs_force_delta` for per-session lists, which map-scoped PVS uses for every grid in a watched system: a session whose acked state covers its list only gets the grids modified or added since; the leave job and eviction sweep skip what it holds, and an entry leaving the list is sent once more. Non-grid entries keep the stock walk. `net.pvs_session_force_delta`, **off** until a test server has run it. Lupine#20. |
| `pvs: share component states between players within a tick` | PVS | Each changed component's state was built again for every player who sees it. With `net.pvs_share_states` (**off**), a per-tick cache keyed by component and from-tick reuses it. Auto-generated states share automatically, and so do the hand-written ones of the engine listed in `EngineSharedTypes`, such as transforms and physics; those of content only once it calls `PvsOverrideSystem.AllowSharedState<T>()`; `SessionSpecific` components and replays never. `net.pvs_share_states_verify` rebuilds 1 in 32 shared states and stops sharing a type on a mismatch. `robust_pvs_shared_states_total{result}`. Lupine#19. |
| `pvs: send states over 488 bytes reliably again` | PVS, network | Upstream v299 sends every state unreliably unless forced, and Lidgren drops the fragments of a large one that don't fit its window (see the v299 section). States over `net.pvs_reliable_size` (488 bytes compressed, v297's limit) go reliably and count as acked once sent; 0 gives upstream's behaviour, and it can be changed on a running server. `robust_pvs_states_sent_total{delivery}` and `robust_pvs_state_bytes_total{delivery}` count them, with `net.pvs_session_metrics` on. Lupine#21. |
| `pvs: skip an empty state when a client is too far behind for dirty lists` | PVS | With PVS off, a client more than 20 ticks behind gets a state built from every entity, and one whose only changes were in a component that player may not see (an owner-only one on someone else's mob) logged an error, which fails a test. It is skipped, as the dirty-list path already did; a state built from tick zero still logs. Lupine#21. |
| `pvs: count the ack of a forced reliable state after an overflow` | PVS | A client more than 20 ticks behind has an overflow entry for its oldest sent state. An ack for a newer tick discarded the entry and the ack with it, and a forced reliable send always hit that, so every later state held everything in view in full and the client never caught up. The stale entry is discarded and the acked tick is then looked up in the history. Lupine#21. |
| `net: measure how far each client really trails, and the spread of resends` | PVS, network | `robust_pvs_ack_lag_ticks` counts a reliable send as an ack, so it reads one tick whatever the client gets. `robust_pvs_client_ack_age_ticks` is the age of the newest tick the client itself acked, for every session every tick: its round trip, its state buffer and any time its states are held up. `robust_net_connection_rtt_seconds` and `robust_net_connection_resent_ratio` sample each connection every `net.connection_metrics_interval` seconds (10; 0 turns it off), so a few bad links can be told from a fault everyone has. No player is named. Lupine#22. |
| `deps: System.Text.Json 10.0.16` | Dependencies | 10.0.0 has two high severity denial of service vulnerabilities (GHSA-jhxf-6qff-p2jg, GHSA-mr7c-36pq-2g89). Lupine#23. |
| `tests: a late dispose no longer kills a pair another test has borrowed` | Test pool | A test returns its pair to the pool and then disposes it. A test running in parallel could borrow it in between, and the dispose killed it there, failing both. Pairs record who borrowed and who returned them, and a dispose from a test that has returned the pair leaves the next borrower's alone. Lupine#24. |
| `log: write the console and the log file from one thread`, and a follow-up | Logging | The console handler writes and flushes under a lock that every logging thread takes, so a stuck console stopped the game thread for up to 5.3 s. A log call now queues its rendered line and one background thread writes the console and the file. A full queue drops new lines and says so in the log; fatal lines, shutdown and exit wait for the queue, 5 s at most. `log.writer_thread` (on, read at startup). `robust_log_queue_lines`, `robust_log_dropped_lines_total{reason}`, `robust_log_longest_write_seconds`. Lupine#27. |
| `physics: don't queue a proxy that grid traversal has just replaced` | Physics | A grid moving over a loose body with two fixtures takes it aboard, which replaces its proxies while the contact search is still collecting them. The replaced one was queued and tripped `FindPairs`' collision assert on a worker. It is now skipped, as the new one is queued already. Upstream master has the same loop. Lupine#28. |
| `upstream v299.2.2, #7341 and #7342`, with two fixes | PVS, input | See the v299 section. Acked and already held entities don't count against upstream's cap on unacked entering entities, and evictions go on the per-client deletion list. Lupine#26. |
| `upstream v299.2.3` | Upstream release | Upstream's security release. No Lupine patch changed. Lupine#31. |
| `upstream v299.2.4` | Upstream release | A second security release: a stricter client sandbox and a list of file types a client may save. No Lupine patch changed. Lupine#32. |
| `net: limits on what one client can send and cost` | Network, PVS, serialization | See "Limits on clients". A throw while handling one packet, or gathering one player's view, no longer affects the others in the batch. Lupine#30. |
| `one exception no longer stops physics, hides a chunk or blanks a screen` | Physics, PVS, entities | A collision handler that threw ended the physics step on every map, and the uncleared move buffer made it throw again on the next one. A dead entity in a PVS chunk hid that 8x8 area from everyone for good. One failing component state left every player in view without a game state. Each is contained; see "Contained errors". Lupine#29. |
| `net: name the Lupine build in /info, /status and the handshake` | Network, status | The `lupine` object (`build`, `protocol`, `min_protocol`) is compiled in and set after content's own fields, so content can't change it, and it adds to the size of `/status`. The server appends the same values to its two login messages, where the official client doesn't look; a Lupine client that finds none leaves before it uses the login token. Clients report their build in `lupine.client_build`, which is empty for an official client. On an upstream merge, check that the marker still follows everything upstream writes to `MsgEncryptionRequest` and `MsgLoginSuccess`. Lupine#33. |
| `shared code ready for a Lupine client` | Transfer, physics, settings | A Lupine client that loses its transfer socket in the game asks for the game connection and stays; the server holds back up to 32 transfers during the move, files already on their way are lost, and a client that doesn't confirm within 30 s is disconnected. `IServerTransferStatus.MovedToGameConnection` tells server content. Ten physics, map and network settings exist on the server only. A client goes on with a batch after a packet that throws. `NetTrafficStats` is internal, and `SetProxyMargin` gives 32 m at most. Lupine#34; #35 fixes its tests. |
| `cheaper map states, moves and carried items` | Serialization, map, physics, lookup | See "Cheaper joins and moves". A chunk removed twice since a player's last ack no longer makes the grid's state throw. On an upstream merge, check that `NetTileArraySerializer` still writes `Tile` as upstream does and that nothing else changes a chunk's tiles without dropping its copy. Lupine#39. |
| `ci: run less, update the actions, allow runs started by hand`, and a test fix | CI | Engine tests run on Linux for a pull request, and on Linux and Windows for a merge into a `wolfgate/v*` branch. Lupine#40. |
| `entities: keep transforms and metadata in a store of the engine's own, and use it in loops` | Entities | See "Cheaper lookups and paused bodies". A loop looked every component after its first up in a dictionary, and the `Arch.LowLevel` array behind the other `Transform` and `MetaData` lookups was about as slow. That array also read stray memory for an entity whose whole block of 256 ids was gone; such a lookup now finds nothing. On an upstream merge, check that every read of a dense component still goes through the store. Lupine#41. |
| `physics: park a body that wakes while its entity is paused` | Physics | See "Cheaper lookups and paused bodies". An entity made on a paused map is paused before its body starts, so the pause event found nothing to park. A staged load clears pauses without an event and gives its bodies back through `UnparkBody`; new code that does the same has to call it too. Lupine#42. |
| `upstream v299.2.5`, with the socket fallback changed | Upstream release, transfer | See the v299 section and the transfer row. Lupine's cleanup of a leaving client's messages uses upstream's, and modules loaded without a load context are still checked, which upstream skips. Lupine#43. |

Tests: `Robust.Server.IntegrationTests/GameStates/PvsEvictionTest.cs`, `PvsRangeLimitedGridTest.cs`, `PvsForceDeltaTest.cs`,
`NetTrafficStatsTest.cs`, `PvsFullStateGuardTest.cs`, `PvsSessionMetricsTest.cs`, `PvsSessionForceDeltaTest.cs`, `PvsSharedStatesTest.cs`, `PvsStateDeliveryTest.cs`, `ClientLagMetricsTest.cs`, `Robust.Server.IntegrationTests/Network/TransferFallbackTest.cs`, `Robust.Server.IntegrationTests/Log/LogWriteQueueTest.cs`,
`Robust.Shared.IntegrationTests/Physics/FarOriginPrecision_Test.cs`, `FarGridPrecision_Test.cs`, `AwakeContacts_Test.cs`,
`IslandListPool_Test.cs`, `PausedBodySleep_Test.cs`, `BodilessMovedGrid_Test.cs`, `Robust.Shared.IntegrationTests/Map/GridReAnchorEvents_Tests.cs`,
`Robust.Shared.IntegrationTests/EntitySerialization/StagedGridLoadTest.cs`, `Robust.Shared.IntegrationTests/Testing/TestPairReturnTest.cs`,
`Robust.Shared.IntegrationTests/GameObjects/EntityEventBusTests.OrderedDispatchBuffer.cs`,
`Robust.Shared.IntegrationTests/Toolshed/ToolshedSessionTest.cs`, `Robust.Shared.IntegrationTests/Threading/ParallelCallerRuns_Test.cs`, `Robust.Shared.IntegrationTests/Physics/ProxyMargin_Test.cs`,
`Robust.Shared.IntegrationTests/Physics/PhysicsPhaseMetrics_Test.cs`, `BroadphaseTreeMetrics_Test.cs`, `GridTraversalProxy_Test.cs`,
`ContactErrors_Test.cs`, `ClientPausedBody_Test.cs`, `Robust.Shared.IntegrationTests/GameObjects/TickErrors_Test.cs`,
`Robust.Shared.IntegrationTests/GameState/ComponentStateErrorTest.cs`, `Robust.Server.IntegrationTests/GameStates/PvsChunkErrorTest.cs`,
`PvsStateErrorTest.cs`, `PvsGatherErrorTest.cs`, `Robust.Server.IntegrationTests/ServerStatus/LupineStatusTest.cs`,
`Robust.Shared.Tests/Networking/LupineHandshakeTest.cs`, `LupineMarkerTest.cs`,
`Robust.Shared.IntegrationTests/Networking/LupineClientBuildTest.cs`, `Robust.Client.IntegrationTests/Network/ClientTransferSocketLostTest.cs`,
for Lupine#39 `NetSerializerBlockWritesTest`, `GridSharedStateTest`, `TreeRefit_Test`, `LooseChildrenLookupTest` and `SlowCallbackTest`,
and for Lupine#41 `DenseComponentStoreTest` and `EntityQueryTests`, with `MultiComponentQueryBenchmark` for its times.

## Working on Lupine

- The Wolfgate submodule gitlink must point at a commit on `wolfgate/v299`, and there is one line: a patch for the
  live server goes on that branch, not on a side branch the gitlink follows.
- Engine bump: fetch upstream tags, `git switch -c wolfgate/vNEW wolfgate/v299`, then
  `git rebase --onto vNEW v299.0.0` (the newest upstream tag merged into the branch), so `wolfgate/v299` stays as it
  was. Fix conflicts, push `wolfgate/vNEW` and let
  Lupine's Build & Test run on it (the PVS and physics namespaces are `Server.GameStates` and `Shared.Physics`). Then move the gitlink and `.gitmodules`' branch in a content PR and run
  `git submodule sync --recursive` in content checkouts.
- Generic fixes (the performance items in the engine docket) go upstream as PRs to space-wizards and are picked up at
  the next bump; only Wolfgate-specific or urgent fixes join the stack.
- New engine topics are filed in the engine docket artifact first, not patched ad hoc.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Tools

- [`Tools/_WG/Engine/OfficialEngineCheck/OfficialEngineCheck.csproj`](../../../Tools/_WG/Engine/OfficialEngineCheck/OfficialEngineCheck.csproj)
- [`Tools/_WG/Engine/OfficialEngineCheck/Program.cs`](../../../Tools/_WG/Engine/OfficialEngineCheck/Program.cs)

### Docs

- [`Docs/_WG/Engine/DOCKET.md`](DOCKET.md)

## Non-modular edits

- [`.github/workflows/test-packaging.yml`](../../../.github/workflows/test-packaging.yml)
  - client code too, for the official engine check
  - fail when the packaged client won't load on the official engine players run
- [`.github/workflows/wg-modules.yml`](../../../.github/workflows/wg-modules.yml): fails while the engine gitlink is not a commit on the Lupine branch .gitmodules names
- [`.gitmodules`](../../../.gitmodules): The engine submodule points at the Lupine fork (branch wolfgate/v299) instead of space-wizards.
- [`BuildChecker/git_helper.py`](../../../BuildChecker/git_helper.py): pick up the Lupine URL in clones made before the submodule moved off space-wizards

<!-- WOLFGATE-GENERATED END -->
