# Shards

Zones: maps that exist on disk while nobody is in them and are built back when somebody wants in. It is a load type and
nothing more. What a zone is for, who may enter and what lies beyond its edge belong to the features that use it.

Off by default. `wg.shards.enabled` turns it on for a server. That also switches off `game.auto_pause_empty`: a server that stands still
while nobody is on it would never save the zone the last player left.

## Using it

- `WGShardSystem.Create(kind, seed)` makes a zone, `Store` sends it to disk, `Wake` brings it back, `Blink` saves it
  where it stands, `Delete` removes it and `Rewind` puts an older file in the place of the one that counts. All of them
  return at once; the work follows over the next seconds. `WGShardStateChangedEvent` says when a zone gets somewhere.
  `Listed` says whether the zones of the last run are known yet.
- A kind (`wgShardKind`) names a source, which makes the ground. A new sort of ground is a class under `WGShardSource`
  with one method.
- For staff: `wgshard list`, `make`, `store`, `wake`, `blink`, `tp`, `delete`, `files <id>` and `rewind <id> <file>` to go back
  to an older file, and `trips <id> <count>`, which sends a zone to disk and back and prints what each trip cost.

| State | Meaning |
|---|---|
| `Queued`, `Building` | Wanted, and being made or loaded |
| `Awake` | A map like any other |
| `Blinking` | Standing still for a few seconds while it is saved |
| `Leaving` | Being saved, then deleted. Nobody may enter |
| `Stored` | On disk only. Time stands still in it |

An empty zone goes to disk after `wg.shards.empty_seconds` (60). One with people in it blinks every
`wg.shards.blink_minutes` (20). A ghost doesn't keep a zone awake, a body whose player has left does.

## How a trip works

All work shares `wg.shards.slice_ms` (4) of each tick.

**Out:** the zone is paused. Its things are serialized a few at a time and handed to another thread, which writes them as
text, compresses them, puts the file on disk and reads it back. Then the file gets its name and counts, and the map is
deleted piece by piece. If anything goes wrong before that, the zone just goes on. The last thing in a file is a mark,
without which it isn't read, so one that was cut short is refused as a whole.

**Back:** another thread reads the file and makes it fit this build. The engine's staged loader builds the map, paused.
Then come the parts that no file carries: the ground's atmosphere (`WGShardSource.Dress`), what a map init would have
set up (`UsedShipReinitSystem`) and the gas in the pipes. Only then does the zone wake.

Things to know before changing it:

- **Hand things over as you go.** A save that held the whole zone in memory until its end stopped the server for up to 180 ms
  whenever memory was cleaned up during it.
- **The pause stays out of the file.** The engine leaves a map that is saved as paused running after a staged load.
- **Migrations, but no holidays.** Renamed prototypes are renamed from `migration.yml`. The engine's own way would also swap in
  what a holiday puts in place of ordinary things, and a zone saved that day would keep it.
- **What the game no longer has** is left out and logged. What it held is set down where it stood. A missing floor becomes plating.

## Files

One folder for each zone under `shards` in the server's data folder, with the last `wg.shards.keep_files` (5) files. A file is
an ordinary map file, compressed with Brotli, with a `wgShard` part of its own that holds the version. An older one is never taken
by itself, because what has left a zone since would then exist twice.

## The list

`wolfgate_shard` in the database has a row for each zone with the name of the file that counts. A save puts its file on disk
first and changes the row after. So whenever the server dies, the row names a whole file: the one from before the save or the
new one. The server reads the list when it starts, once for its own row in `server`, and makes and loads nothing before that.

- **No database:** a save whose row can't be changed has failed. The zone goes on, its last file counts and the next save tries
  again. The new file stays on disk, because the row may have been changed and only the answer lost. If the database is away
  when the server stops, what happened since the last save is lost.
- **The end of a round or of the server:** every zone that is awake is saved in one go, four side by side, before anything is
  cleared away (`SaveAllNow`). The server does nothing else until that is over.
- **The clock:** a server with zones writes its game time to `shards/clock` once a minute, and the next one starts from there.
  Machines and cooldowns that are saved with the time they are due would otherwise wait for as long as the last server had been up.
  After weeks of this the time is a large number; code that turns it into a `float` loses a quarter of a second after a month.
- **Deleted zones** keep their row and files for a week. Files that no row knows of go after a week too.

Rollback: the files that counted when the last 12 rounds began are kept however often a zone is saved, as many as the panel has
snapshots. Its rollback changes the row back; the next start of the server reads it.

## Practice

The first loads on a fresh server run code that isn't compiled yet and stop everything for up to 0.4 seconds. So the server
sends a zone nobody sees to disk and back `wg.shards.practice_trips` (12) times before it does anything else. Zones asked for
earlier wait.

## Not here yet

- People and animals are not saved. A zone with a player's body in it stays awake; animals are lost with their zone.
- Nothing stops people at a zone's edge.

## Tests

`ShardTest`, and `ShardRegisterTest` for the list. For a long run set `WG_SHARD_TRIPS` to a number of trips, and `WG_SHARD_BIG` to 1 for a colony of 11,000 things:
the cost of every trip is written to `shard-trips.txt` beside the test binaries.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Shards/ServerDbBase.Shards.cs`](ServerDbBase.Shards.cs)
- [`Content.Server/_WG/Shards/ServerDbManager.Shards.cs`](ServerDbManager.Shards.cs)
- [`Content.Server/_WG/Shards/WGShard.cs`](WGShard.cs)
- [`Content.Server/_WG/Shards/WGShardCleaner.cs`](WGShardCleaner.cs)
- [`Content.Server/_WG/Shards/WGShardCommand.cs`](WGShardCommand.cs)
- [`Content.Server/_WG/Shards/WGShardComponent.cs`](WGShardComponent.cs)
- [`Content.Server/_WG/Shards/WGShardFile.cs`](WGShardFile.cs)
- [`Content.Server/_WG/Shards/WGShardKindPrototype.cs`](WGShardKindPrototype.cs)
- [`Content.Server/_WG/Shards/WGShardPlanetSource.cs`](WGShardPlanetSource.cs)
- [`Content.Server/_WG/Shards/WGShardStore.cs`](WGShardStore.cs)
- [`Content.Server/_WG/Shards/WGShardSystem.cs`](WGShardSystem.cs)
- [`Content.Server/_WG/Shards/WGShardSystem.Jobs.cs`](WGShardSystem.Jobs.cs)
- [`Content.Server/_WG/Shards/WGShardSystem.Register.cs`](WGShardSystem.Register.cs)
- [`Content.Server/_WG/Shards/WGShardSystem.Trips.cs`](WGShardSystem.Trips.cs)

### Shared

- [`Content.Shared/_WG/Shards/WGShardCVars.cs`](../../../Content.Shared/_WG/Shards/WGShardCVars.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Shards/ShardColony.cs`](../../../Content.IntegrationTests/Tests/_WG/Shards/ShardColony.cs)
- [`Content.IntegrationTests/Tests/_WG/Shards/ShardRegisterTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Shards/ShardRegisterTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Shards/ShardTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Shards/ShardTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Shards/kinds.yml`](../../../Resources/Prototypes/_WG/Shards/kinds.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Shards/commands.ftl`](../../../Resources/Locale/en-US/_WG/Shards/commands.ftl)

## Non-modular edits

- [`Content.Client/Entry/EntryPoint.cs`](../../../Content.Client/Entry/EntryPoint.cs): kinds of zones are server-only
- [`Content.Server.Database/Model.cs`](../../../Content.Server.Database/Model.cs)
  - zones that live on disk, and which file of each counts
  - a server reads all of its own zones when it starts
- [`Content.Server/Entry/EntryPoint.cs`](../../Entry/EntryPoint.cs): saves the zones that are awake while they and the database are still there

<!-- WOLFGATE-GENERATED END -->
