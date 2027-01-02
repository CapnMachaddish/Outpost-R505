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
`wg.shards.blink_minutes` (20). Only somebody who is on the server keeps a zone awake. Ghosts don't,
and neither do bodies whose players have left: those go to disk with their zone.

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

## People and animals

Everything with a mob state, a vehicle or a mech goes along, although their prototypes say that maps leave them out.

- **Somebody who leaves the server** sleeps where they are. The row of a zone says whose bodies are in each of its files
  (`people`). When the player is back, the zone wakes and they are in their body again, after a restart as well. Until then they get
  no second body (`PlayerBeforeSpawnEvent`), and nobody is spawned before the list is read (`HoldSpawn`). `WGShardSystem.Return` does the same for somebody who is on the server already.
- **In two files at once:** somebody can go from one zone to another and the server die before both are saved. The newer file counts.
  The older copy is taken out when its zone is loaded, with all it carries. It is known by its number (`WGShardSleeperComponent.Body`),
  which a body keeps for good. One whose player lives on in quite another is no copy and is left alone.
- **The crew of a scenario** is the exception: Crew Setup puts them in place there and then, in a new body, whether the list is read or
  not. The old body stays in its zone with all it has. If the zone is loaded or saved while they live in the new one, the old one is
  nobody's from then on.
- **What no file carries** is noted before a save and put back after a load (`WGShardSystem.Notes.cs`): a body's hands, and which button or
  organ each of its abilities belongs to. That covers any component field that points at something in the same body, so a new ability
  needs nothing of its own.
- **Any other value** that a body has to keep needs a `[DataField]`, or is worked out again on `WGShardBodyLoadedEvent`. What is set on map init
  and nowhere else is lost: a zone's things have been through that already.
- **A component that can't be written** is left out with an error in the log, and the rest of the thing goes along. **A thing that can't be written** at all is left out. A player's body never is: the save fails, and the zone stays awake
  with them in it.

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

The first loads on a fresh server run code that isn't compiled yet and stop everything for up to 0.4 seconds, and for up to 1.5 if there are bodies in it. So the server
sends a zone nobody sees, with a body of each species in it, to disk and back `wg.shards.practice_trips` (12) times before it does anything else. Zones asked for
earlier wait.

## From one zone to another

`WGShardSystem.Cross` takes somebody to another zone with what they wear, carry and pull, or whatever carries them. However people get
from one zone to another, the two are tied from then on until both are saved (`WGShardSystem.Ties.cs`):

- Tied zones are saved together, also by way of a third. All stand still, all files are written, and then one transaction changes all their
  rows. A server that dies at any moment has everybody and everything in one zone, and never in two or in none.
- While they are saved nobody crosses between them (`IsOpen`). If somebody does by other means, every save that is under way starts over.
  Once the rows are being changed it is too late for that: that save counts, and the two stay tied until the next.
- A zone that is to be deleted is saved with those it is tied to first, until nothing is tied to it. If that fails, it stays and is tried
  again every 5 seconds. If the server stops before it worked, the zone is there again after the start.
- One that was never saved is deleted right away, since nobody is in a file of it. Those it was tied to are tied to each other then. They are
  not saved because of it, so save them yourself if it matters.
- A zone that is on disk already isn't tied to anything: it was saved after the last one had left it.
- `WGShard.Note` is for the game mode: what it has to know of a zone that is on disk, such as whose home it is. It is kept for each file, so a
  rollback that puts a zone back to an older file has the note of that time. Who may enter or what a home is called can change without a new
  file. Rollback: such a change stays if the zone wasn't saved again in that round.
- A zone that only keeps its people (`keeps: People`), such as a hub, decides when those tied to it are saved, as it has the most people
  who would notice.

## Gates

A kind of zone with `gates` gets arches on its edges (`Gates/WGGateSystem.cs`). Where they stand comes from the zone's number, so they are
in the same places after every load, and `WGGatePlanner` keeps them apart. Trees and rocks are cleared away around them once.

- **What is behind an arch** is settled when the first person comes within 14 tiles, and then stays. It is built while they walk up to
  it; the arch lights up when it can be entered. A `wgGateTable` has the choices with their weights.
- **What somebody thinks of** pulls (`wg.shards.thought_pull`). A `wgThought` says what to hold: a log makes one think of woods, a
  flower of somebody. A thought that is about people can lead to a zone that others are in, if its kind allows it (`meet`).
- **The way out** is on the opposite edge, by a dark arch that leads nowhere. There is no way back through it.
- **The marked gate** leads where the game mode says, which answers `WGGateLeadsEvent`. The same event can send anybody through any
  other gate somewhere else. Without an answer the marked one stays dark.
- **Wild zones** (`lastsHours`) are deleted once nobody has been in them for that long. One that somebody's body sleeps in stays.

## When the server has too much to do

`WGShardLoadSystem` looks at how long a tick takes, averaged over `wg.shards.load_seconds`, and at how much memory is left on the
computer. The worse of the two decides what is held back. Each step keeps those before it:

| Step | Held back | Tick from | Free memory up to |
|---|---|---|---|
| `NoHomes` | New homes | 20 ms | 12 GB |
| `NoWild` | New wild zones: a gate nobody has been through stays dark | 24 ms | 8 GB |
| `StoreSoon` | Empty zones go to disk after 10 seconds. One that somebody left for the hub waits for the hub's next save, which comes up to once a minute then | 28 ms | 5 GB |
| `Quiet` | No more wild animals come near people. Station events go on. What a game mode adds can look at the step | 31 ms | 3 GB |

Nobody is sent away, and a zone that exists can always be entered. A step begins at once. It ends when things have been a tenth better
than its limit for `wg.shards.load_calm_seconds`, one step at a time. All the numbers are first guesses and dials of the group
Load Control; 0 turns a limit off, which a server for development with little memory needs.

- A kind of zone says with `heldBackFrom` from which step on no more of it are made. Ask `WGShardLoadSystem.MayMake` before
  `WGShardSystem.Create`; staff with `wgshard make` are not held back.
- Anything else that can wait subscribes to `WGShardLoadChangedEvent` or reads `Step`.
- `WGShardLoadSystem.Ask` is for the panel, which also sees the other server on the same computer. It can hold back more than this
  server would by itself and never less. What it asked for counts for 60 seconds.
- `wgshard load` shows all of it. `wgshard strain 15 5` makes every tick take 15 ms longer for five minutes, to see it work.

## The panel

Contract version 31, behind the admin API token (`SymphonyZonesSystem`).

| Path | Method | Does |
|---|---|---|
| `/symphony/zones` | GET | `enabled`, `ready`, `load` and `zones`. `load` has `step` (what is held back, 0 to 4 as above), `own` (by itself), `asked` (by the panel), `tick_ms`, `strain_ms` and `free_gb`. Each zone has `id`, `kind`, `state`, `people`, `things`, `files`, `saved_at`, `empty_seconds`, `fault` and `work`: for `make`, `save`, `load` and `delete` what the last one cost in `ms`, the `longest` a tick had to wait for it and over how many `ticks`. |
| `/symphony/zones/load` | POST | `{"step"}`: hold back at least this much for the next 60 seconds. Answers like GET. |
| `/symphony/zones/act` | POST | `{"actor", "zone", "action"}` with `wake`, `store` or `save`. 404 if there is no such zone, 409 if it can't be done now, such as storing one that somebody is in. Goes into the admin log. |

## Not here yet

- Nothing stops people at a zone's edge.
- Things that get to another zone without a person, such as thrown ones, don't tie the two. Whoever moves them calls `WGShardSystem.Tie`.

## Tests

`ShardTest`, `ShardRegisterTest` for the list, `ShardPeopleTest` for who is in a zone, `ShardCrossingTest`, which kills the server at seven points of a joint save, and `ShardGateTest`. For a long run set `WG_SHARD_TRIPS` to a number of trips, and `WG_SHARD_BIG` to 1 for a colony of 11,000 things:
the cost of every trip is written to `shard-trips.txt` beside the test binaries.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Shards/BodyRigSystem.Shards.cs`](BodyRigSystem.Shards.cs)
- [`Content.Server/_WG/Shards/Gates/WGGateComponents.cs`](Gates/WGGateComponents.cs)
- [`Content.Server/_WG/Shards/Gates/WGGatePlanner.cs`](Gates/WGGatePlanner.cs)
- [`Content.Server/_WG/Shards/Gates/WGGatePrototypes.cs`](Gates/WGGatePrototypes.cs)
- [`Content.Server/_WG/Shards/Gates/WGGateSystem.cs`](Gates/WGGateSystem.cs)
- [`Content.Server/_WG/Shards/Load/WGShardLoadPlanner.cs`](Load/WGShardLoadPlanner.cs)
- [`Content.Server/_WG/Shards/Load/WGShardLoadSystem.cs`](Load/WGShardLoadSystem.cs)
- [`Content.Server/_WG/Shards/ServerDbBase.Shards.cs`](ServerDbBase.Shards.cs)
- [`Content.Server/_WG/Shards/ServerDbManager.Shards.cs`](ServerDbManager.Shards.cs)
- [`Content.Server/_WG/Shards/VocalSystem.Shards.cs`](VocalSystem.Shards.cs)
- [`Content.Server/_WG/Shards/WGGuidSerializer.cs`](WGGuidSerializer.cs)
- [`Content.Server/_WG/Shards/WGShard.cs`](WGShard.cs)
- [`Content.Server/_WG/Shards/WGShardCleaner.cs`](WGShardCleaner.cs)
- [`Content.Server/_WG/Shards/WGShardCommand.cs`](WGShardCommand.cs)
- [`Content.Server/_WG/Shards/WGShardComponent.cs`](WGShardComponent.cs)
- [`Content.Server/_WG/Shards/WGShardFile.cs`](WGShardFile.cs)
- [`Content.Server/_WG/Shards/WGShardKindPrototype.cs`](WGShardKindPrototype.cs)
- [`Content.Server/_WG/Shards/WGShardNotesComponent.cs`](WGShardNotesComponent.cs)
- [`Content.Server/_WG/Shards/WGShardPlanetSource.cs`](WGShardPlanetSource.cs)
- [`Content.Server/_WG/Shards/WGShardSleeperComponent.cs`](WGShardSleeperComponent.cs)
- [`Content.Server/_WG/Shards/WGShardStore.cs`](WGShardStore.cs)
- [`Content.Server/_WG/Shards/WGShardSystem.Bodies.cs`](WGShardSystem.Bodies.cs)
- [`Content.Server/_WG/Shards/WGShardSystem.Crossing.cs`](WGShardSystem.Crossing.cs)
- [`Content.Server/_WG/Shards/WGShardSystem.cs`](WGShardSystem.cs)
- [`Content.Server/_WG/Shards/WGShardSystem.Faults.cs`](WGShardSystem.Faults.cs)
- [`Content.Server/_WG/Shards/WGShardSystem.Jobs.cs`](WGShardSystem.Jobs.cs)
- [`Content.Server/_WG/Shards/WGShardSystem.Journeys.cs`](WGShardSystem.Journeys.cs)
- [`Content.Server/_WG/Shards/WGShardSystem.Notes.cs`](WGShardSystem.Notes.cs)
- [`Content.Server/_WG/Shards/WGShardSystem.Packing.cs`](WGShardSystem.Packing.cs)
- [`Content.Server/_WG/Shards/WGShardSystem.Register.cs`](WGShardSystem.Register.cs)
- [`Content.Server/_WG/Shards/WGShardSystem.Sleepers.cs`](WGShardSystem.Sleepers.cs)
- [`Content.Server/_WG/Shards/WGShardSystem.Ties.cs`](WGShardSystem.Ties.cs)
- [`Content.Server/_WG/Shards/WGShardSystem.Trips.cs`](WGShardSystem.Trips.cs)
- [`Content.Server/_WG/Shards/WGShardTravellerComponent.cs`](WGShardTravellerComponent.cs)

### Shared

- [`Content.Shared/_WG/Shards/HumanoidAppearanceComponent.Shards.cs`](../../../Content.Shared/_WG/Shards/HumanoidAppearanceComponent.Shards.cs)
- [`Content.Shared/_WG/Shards/SharedHandsSystem.Shards.cs`](../../../Content.Shared/_WG/Shards/SharedHandsSystem.Shards.cs)
- [`Content.Shared/_WG/Shards/WGGateVisuals.cs`](../../../Content.Shared/_WG/Shards/WGGateVisuals.cs)
- [`Content.Shared/_WG/Shards/WGShardCVars.cs`](../../../Content.Shared/_WG/Shards/WGShardCVars.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Shards/ShardColony.cs`](../../../Content.IntegrationTests/Tests/_WG/Shards/ShardColony.cs)
- [`Content.IntegrationTests/Tests/_WG/Shards/ShardCrossingTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Shards/ShardCrossingTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Shards/ShardGateTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Shards/ShardGateTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Shards/ShardLoadTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Shards/ShardLoadTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Shards/ShardPeopleTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Shards/ShardPeopleTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Shards/ShardRegisterTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Shards/ShardRegisterTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Shards/ShardTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Shards/ShardTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Shards/ShardWildTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Shards/ShardWildTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Shards/gates.yml`](../../../Resources/Prototypes/_WG/Shards/gates.yml)
- [`Resources/Prototypes/_WG/Shards/kinds.yml`](../../../Resources/Prototypes/_WG/Shards/kinds.yml)
- [`Resources/Prototypes/_WG/Shards/wild.yml`](../../../Resources/Prototypes/_WG/Shards/wild.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Shards/commands.ftl`](../../../Resources/Locale/en-US/_WG/Shards/commands.ftl)
- [`Resources/Locale/en-US/_WG/Shards/gates.ftl`](../../../Resources/Locale/en-US/_WG/Shards/gates.ftl)
- [`Resources/Locale/en-US/_WG/Shards/load.ftl`](../../../Resources/Locale/en-US/_WG/Shards/load.ftl)

## Non-modular edits

- [`Content.Client/Entry/EntryPoint.cs`](../../../Content.Client/Entry/EntryPoint.cs): zones, and where their gates lead, are server-only
- [`Content.Server.Database/Model.cs`](../../../Content.Server.Database/Model.cs)
  - zones that live on disk, and which file of each counts
  - a server reads all of its own zones when it starts
- [`Content.Server/_CE/ZLevels/Core/CEZLevelsSystem.View.cs`](../../_CE/ZLevels/Core/CEZLevelsSystem.View.cs): or every return to a body leaves one more in it
- [`Content.Server/_Impstation/Thaven/ThavenMoodSystem.cs`](../../_Impstation/Thaven/ThavenMoodSystem.cs): one that comes back from disk has it already
- [`Content.Server/_Mono/GridPacifiedSystem.cs`](../../_Mono/GridPacifiedSystem.cs)
  - a body saved with its player in it has it already
  - one it was saved with is its own
- [`Content.Server/_Mono/SpawnCoordinates/SpawnCoordinatesSystem.cs`](../../_Mono/SpawnCoordinates/SpawnCoordinatesSystem.cs): only the place, as that is all anybody is told
- [`Content.Server/_NF/CryoSleep/PlayerJobComponent.cs`](../../_NF/CryoSleep/PlayerJobComponent.cs): without the map, whose number means nothing in the file of another
- [`Content.Server/Body/Components/RespiratorComponent.cs`](../../Body/Components/RespiratorComponent.cs): or a body breathes in again after every trip to disk
- [`Content.Server/Entry/EntryPoint.cs`](../../Entry/EntryPoint.cs): saves the zones that are awake while they and the database are still there
- [`Content.Shared/_HL/Silicons/Synths/Battery/SynthBatteryComponent.cs`](../../../Content.Shared/_HL/Silicons/Synths/Battery/SynthBatteryComponent.cs): or one that comes back from disk gets another battery
- [`Content.Shared/_Mono/GridPacifiedComponent.cs`](../../../Content.Shared/_Mono/GridPacifiedComponent.cs): saved with the body, so that it isn't taken for a trait when the body is loaded
- [`Content.Shared/Alert/AlertAutoRemoveComponent.cs`](../../../Content.Shared/Alert/AlertAutoRemoveComponent.cs): alerts aren't saved either, and an alert's key can't be written
- [`Content.Shared/CartridgeLoader/CartridgeComponent.cs`](../../../Content.Shared/CartridgeLoader/CartridgeComponent.cs): what is installed stays installed on disk
- [`Content.Shared/Humanoid/SharedHumanoidAppearanceSystem.cs`](../../../Content.Shared/Humanoid/SharedHumanoidAppearanceSystem.cs): a body loaded from disk has its looks already
- [`Content.Shared/Mech/Components/MechComponent.cs`](../../../Content.Shared/Mech/Components/MechComponent.cs): one that comes back from disk is as it was
- [`Content.Shared/Nutrition/Components/ThirstComponent.cs`](../../../Content.Shared/Nutrition/Components/ThirstComponent.cs): a body that comes back from disk still knows it
- [`Content.Shared/PDA/PdaComponent.cs`](../../../Content.Shared/PDA/PdaComponent.cs): it keeps its name on disk

<!-- WOLFGATE-GENERATED END -->
