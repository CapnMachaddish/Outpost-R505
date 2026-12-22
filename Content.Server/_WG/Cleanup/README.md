# Cleanup

Keeps Mono's cleanup systems (`Content.Server/_Mono/Cleanup`) safe and cheap at high entity counts.

- `CleanupHelperSystem` fails closed: a protection radius that is zero, negative or not finite keeps the entity.
- Player protection (`HasNearbyPlayers`) checks distances against a snapshot of player-bound entity positions,
  rebuilt on the first check of a tick (`CleanupHelperSystem.Players.cs`), instead of a spatial lookup per candidate.
  It walks the round's minds to the bodies they own, not every mob's mind container.
- `SpaceCleanupSystem` makes the same decisions as before but rejects candidates before pricing them whenever the
  answer doesn't depend on price (`SpaceCleanupSystem.Fast.cs`), and runs its wall-stuck overlap test through a
  compiled delegate instead of a reflection `Invoke` per contact.
- Wall-stuck means stuck in a wall or window, with the centre at least 0.15 m inside it; a door, machine or table, or
  a crate resting against a wall, doesn't count (`SpaceCleanupSystem.Walls.cs`). Cyberware and parts with paid-for
  augments are never swept up, nor is a severed limb with either anywhere on it, such as a flesh leg on a bought foot.
- `GridCleanupSystem` leaves a deeded ship alone while one of its owners is in the round
  (`GridCleanupSystem.Owners.cs`). Without that, a bought ship worth 30,000 or less with its IFF label hidden, no
  charged APC and nobody within 628 m was deleted after half an hour. An owner is any account in
  `WGShipAdminSystem.OwnerAccounts` that is connected and has joined, or is disconnected with a living body, and
  anyone connected who carries the deed. Each check that finds one starts the wait over, so an
  abandoned hull goes `wg.cleanup.owned_ship_duration` (half an hour) later, however short the wait for other grids is.
  A ship kept for as long as cleanup waits is logged: `Kept owned ship ... from cleanup`.

- `GridCleanupSystem` leaves alone the asteroids and wrecks a world chunk owns (`GridCleanupSystem.Fields.cs`,
  `wg.cleanup.keep_field_debris`). The chunk queues them for deletion when it unloads. Before, a short cleanup wait
  emptied loaded fields within a minute or two, and every chunk that loaded again with none of its rocks left laid out
  a whole new field.
- A grid cleanup picks leaves its map at once and is emptied over several ticks under `wg.grid_delete_budget_ms`
  (`WGGridDeleteSystem`), instead of the whole hull being deleted at the end of one tick.

`CleanupRadiusTest`, `CleanupPlayerSnapshotTest`, `GridCleanupOwnerTest`, `GridCleanupFieldTest` and `CleanupCVarTest` cover it.

## CVars

Distances are metres, times seconds, values spesos. Every one applies as soon as it is set: a shorter interval brings the
next pass forward, and zero drops the pass in progress. Only a grid pass already running still counts as the interval it
started with.

| CVar | Default | What it does |
|---|---|---|
| `wg.cleanup.grid_interval` | 300 | Time between grid passes, and what each pass adds to a grid's timer. Zero or less turns grid cleanup off. |
| `wg.cleanup.mob_interval` | 300 | Time between mob passes. Zero or less turns mob cleanup off. |
| `wg.cleanup.space_interval` | 600 | Time between space passes, each of which walks every entity with physics. Zero or less turns them off; impact sweeps stay. |
| `wg.cleanup.keep_field_debris` | true | Grid cleanup leaves the asteroids and wrecks a world chunk owns to the chunk, which deletes them when it unloads. |
| `mono.cleanup.debug` | false | Every system starts a pass each 15 s, and a grid pass still counts as a whole `grid_interval`, so grid timers run 20 times fast at the defaults. For testing; on a live server set the intervals instead. |
| `mono.cleanup.log` | true | An info line per deleted entity; for space junk, only with `wg.cleanup.space_log` on too. The count at the end of a pass is always logged. |
| `wg.cleanup.space_log` | false | A line per piece of space junk deleted. A pass deletes hundreds, and each line can make the game wait for the console. |
| `mono.grid_cleanup_duration` | 1800 | How long a grid must be free of players, power, a shown IFF label and value before it goes. It goes on the first pass after the timer is full, one interval later. Not a number: never. |
| `wg.cleanup.owned_ship_duration` | 1800 | A deeded ship's wait in place of `grid_cleanup_duration`, from when its last owner left the round. It goes by the clock: `mono.cleanup.debug` and the ship's size don't shorten it. Zero or less: the same wait as any grid. Not a number: never. |
| `mono.grid_cleanup_aggressive_tiles` | 10 | A grid with fewer tiles (mass, so dense rock counts for more) has its timer sped up by `tiles / this` and its player distance cut by the square of that. Zero switches the scaling off; negative keeps every grid. |
| `mono.cleanup.grid.distance` | 628 | A player this close restarts a grid's timer. Zero or less keeps every grid. |
| `mono.cleanup.grid.max_value` | 30000 | A grid appraised above this is kept. Not a number keeps every grid. |
| `mono.cleanup.mob.distance` | 1280 | An NPC off-grid with no player this close, and no grid within `max_grid_distance`, is deleted. |
| `mono.cleanup.max_grid_distance` | 30 | Mobs: half the side of the box searched for grids. Space junk: the same, scaled by price as below. |
| `mono.cleanup.space.distance` | 628 | Space junk is kept within `this × aggression × √(price / max_value)` of a player, never less than 0.5 m. Negative keeps everything. |
| `mono.cleanup.space.max_value` | 3000 | Space junk priced above this is kept. Raising it also shrinks the radius protecting everything cheaper. |
| `mono.cleanup.impact.aggression` | 0.1 | Multiplies both protection radii for the sweep after a ramming, so lower is more aggressive and 1 is a normal pass. Negative: no sweep. |
| `mono.cleanup.impact.delay` | 5 | Time from a ramming to its sweep, so thrown debris has left the hull. |
| `mono.cleanup.impact.radius` | 60 | Radius of that sweep. Zero or less: no sweep. |

One ramming raises many impacts; a sweep whose centre a waiting sweep already covers isn't queued. A sweep happens where
the ramming was, wherever the ship is by then.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Cleanup/BaseCleanupSystem.Delete.cs`](BaseCleanupSystem.Delete.cs)
- [`Content.Server/_WG/Cleanup/BaseCleanupSystem.Interval.cs`](BaseCleanupSystem.Interval.cs)
- [`Content.Server/_WG/Cleanup/CleanupHelperSystem.Players.cs`](CleanupHelperSystem.Players.cs)
- [`Content.Server/_WG/Cleanup/GridCleanupSystem.Fields.cs`](GridCleanupSystem.Fields.cs)
- [`Content.Server/_WG/Cleanup/GridCleanupSystem.Owners.cs`](GridCleanupSystem.Owners.cs)
- [`Content.Server/_WG/Cleanup/SpaceCleanupSystem.Fast.cs`](SpaceCleanupSystem.Fast.cs)
- [`Content.Server/_WG/Cleanup/SpaceCleanupSystem.Walls.cs`](SpaceCleanupSystem.Walls.cs)

### Shared

- [`Content.Shared/_WG/Cleanup/WGCleanupCVars.cs`](../../../Content.Shared/_WG/Cleanup/WGCleanupCVars.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Cleanup/CleanupCVarTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cleanup/CleanupCVarTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cleanup/CleanupPlayerSnapshotTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cleanup/CleanupPlayerSnapshotTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cleanup/CleanupRadiusTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cleanup/CleanupRadiusTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cleanup/CleanupSeveredLimbTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cleanup/CleanupSeveredLimbTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cleanup/GridCleanupFieldTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cleanup/GridCleanupFieldTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cleanup/GridCleanupOwnerTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cleanup/GridCleanupOwnerTest.cs)

## Non-modular edits

- [`Content.Server/_Mono/Cleanup/BaseCleanupSystem.cs`](../../_Mono/Cleanup/BaseCleanupSystem.cs)
  - an interval cvar of zero or less turns this system's passes off
  - the time this pass stands for, whatever the cvar does meanwhile
  - see the log line below
  - at info and with the time, since this walk is the one part of a pass that takes a single tick
  - space cleanup deletes hundreds a pass, so it logs only their count
  - grid cleanup deletes a hull over several ticks; was QueueDel(uid)
- [`Content.Server/_Mono/Cleanup/CleanupHelperSystem.cs`](../../_Mono/Cleanup/CleanupHelperSystem.cs)
  - queries for the player snapshot
  - fail closed, an invalid protection radius must not permit cleanup or reach the spatial query
  - distance check against a player snapshot rebuilt each tick, not a spatial lookup per call
  - price-scaled cleanup can produce zero or non-finite radii, preserve the entity in that case
- [`Content.Server/_Mono/Cleanup/GridCleanupStateComponent.cs`](../../_Mono/Cleanup/GridCleanupStateComponent.cs)
  - how long only an owner in the round has kept this ship from the timer above
  - when an owned ship's own wait began
- [`Content.Server/_Mono/Cleanup/GridCleanupSystem.cs`](../../_Mono/Cleanup/GridCleanupSystem.cs)
  - a duration that isn't a number never ends, where it left the old one running
  - an owned ship's own wait
  - the hard-coded 300 s as a cvar
  - world chunks' debris is left to its chunk
  - a world chunk's asteroid or wreck goes when its chunk unloads
  - a banner keeps its grid, as the guidebook says
  - a wait that never ends
  - no tiles or a negative tile cvar would divide the timer step by zero or run it backwards
  - a max value that isn't a number keeps the grid
  - nothing to keep it from
  - a deeded ship is kept, its timer held at zero, while an owner is in the round
  - an owned ship waits its own time on the clock
  - by the interval this pass started with, without overflowing
- [`Content.Server/_Mono/Cleanup/MobCleanupSystem.cs`](../../_Mono/Cleanup/MobCleanupSystem.cs): the hard-coded 300 s as a cvar
- [`Content.Server/_Mono/Cleanup/SpaceCleanupSystem.cs`](../../_Mono/Cleanup/SpaceCleanupSystem.cs)
  - the 600 s above as a cvar
  - typed delegate for the per-contact wall-stuck overlap test
  - same decision with cheap rejections before pricing; unusual cvars fall through to the check below
  - cyberware and parts with paid-for augments are kept wherever they float
  - a bought item or trade crate caught in a wall is kept, its static price undersells it
  - floor the lookup radius, since a zero-price entity's zero radius asserted the server down.
  - vended crates spawn inside their vendor and can pile into walls; their worth is the price paid
  - only a wall or window counts, not a door, machine or table, and only with the centre well inside it
  - compiled call instead of a boxing reflection Invoke per contact
  - the caller passes a delay, which read as a time on the clock ran every sweep at once
- [`Content.Server/Shuttles/Systems/ShuttleSystem.Impact.cs`](../../Shuttles/Systems/ShuttleSystem.Impact.cs): a delay that isn't a number threw in every impact

<!-- WOLFGATE-GENERATED END -->
