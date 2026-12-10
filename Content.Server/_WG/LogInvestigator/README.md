# LogInvestigator

The admin log window, rebuilt for investigations (`wg.admin_logs.investigator`, on by default; `adminlogs`, the
entity Logs verb and the Player Panel's Logs button open it).

- **Query:** a round and a round-time window (`-15` means 15 minutes ago on the current round; Last 5/15/60 min fill
  it in), players (any of them, or only logs involving all of them), entities, categories of log types
  (`Resources/Prototypes/_WG/LogInvestigator/log_categories.yml`; every type is in one, with a type search and None),
  impact (a click shows only that impact), and text. More filters: which side the chosen players are on (acting or
  acted on), text to leave out, an entity prototype, the least damage logged, and only logs naming an admin. From a
  picked log, Leave out excludes a player and On ship limits to a ship (logs naming it, or a player sampled aboard).
  Text and ids are matched as substrings. Search, Reset and Pop out sit at the top; Search says when the filters
  changed since. Filter sets can be saved as buttons on the staffer's own machine (`wg.admin_logs.saved_presets`).
- **Results:** each log wraps to the list's width, its type coloured by impact. Bursts of the same event between the
  same entities saying the same thing but for numbers fold into one row ("×14 over 6 s"); click to unfold. A find box
  narrows the loaded rows without searching. Picking a log shows its id, round, UTC and local time, and the entities
  it names with their prototype and Filter, Leave out, Follow and VV (current round only), Nearby, Timeline, Deaths,
  Ship and On ship. Context lists every log in the minute either side. Arrow keys step through rows; Escape or a
  second click lets go. On the current round a newest-first list with no end time stays live (Live): newer logs arrive
  every 5 s, at the top, or behind a button while the list is scrolled down, hovered or has a log picked; more than a
  page waits behind a "search again" button. Copy all, Copy and the report's Copy write ids, round and clock times.
  Text and entity searches skip the total count and show "N+". Failures are reported instead of leaving the window
  waiting.
- **Reports** (deterministic, from the logs alone; every line with logs behind it opens them in the list):
  - Encounter: what it covered, then the fights (split where the same people pause 90 s), each with who struck first
    (marked uncertain for turret hits credited to a gunner by timing, beams and blasts), who hit whom with logged damage
    (and hits that log none), and each death with its likely causes from the hits in the minute before. Flags worth a
    second look: hits on someone already Critical or Dead, one attacker hitting three players within 10 minutes, and a
    fight opened with no hit or word from either side before. Then players hit by non-players, players hitting
    non-players, ship weapons fired (gunner, ship, nearest ships), hits on the parties' ships, what was said from 10
    minutes before to 2 after, mind changes after the deaths, and who was nearby. Between them counts only fights
    where both sides are chosen.
  - Timeline: each chosen player's logs (up to 5) in phases split by a quiet minute, titled with their kinds of log and
    where the player was; two players also get a merged timeline marking logs that name both. With no window it covers
    the latest logs, or 10 minutes either side of a picked log.
  - Nearby: who was within the radius of a log's position at its moment, placed between their samples either side of
    it, so someone aboard a moving ship is where the ship was. Ghosts aren't sampled.
  - Deaths: a player's deaths, the hits on them in the minute before each, and their logs in the 2 minutes after.
  - Ship: a ship's shipyard logs, who was aboard and when, its gunners (flagging those not on record as buying it) and
    what hit it.
  A report that hit its 5000-row cap for a kind of log says so at the top.
- **Positions:** the log types in `wg.admin_logs.position_types` (combat, chat, pickups, drops, storage, shipyard and
  more) get each entity's map, grid and position under `wgPos` in their JSON, and `WGPlayerPositionSystem` stores
  every player's body (not ghosts) every `wg.admin_logs.position_interval` seconds (10) in `wolfgate_player_position`.
  Past rounds take character names from those samples. Prune that table with `admin_log` (WUFF's
  `prune-admin-logs.ps1`).
- **Round time** counts from the round's first spawns, not its lobby: the current round's start, or its first
  `RoundStartJoin` log. Pre-round logs show as negative times.
- Commands: `wglogs [round N] [player ID] [entity ID] [text ...]`, and `wginvestigate KEY` for an ahelp ticket, which
  adds the players the ticket names (whole names, or a capitalised part of a character's) and says why.

Reports are built by `LogReportBuilder` on a `LogRoundContext` (the round's id, start and players), with no admin
session, so the window (`LogInvestigatorEui`) and the SSymphony panel build the same report.

**For the panel** (`Content.Server/Symphony/SymphonyInvestigateSystem.cs`, behind the admin API token like every
Symphony endpoint):

- `GET /symphony/investigate/meta` answers `types` and `impacts` (`{id, name}` for every `LogType` and `LogImpact`),
  `categories` (`{id, name, order, types}` from the `wgLogCategory` prototypes, lowest order first) and `reports` (the
  report kinds by name).
- `POST /symphony/investigate/report` takes `{kind, round, fromSeconds, toSeconds, players, allPlayers,
  excludePlayers, entities, grid, types, impacts, text, point, radius}`; only `kind` and `round` are always needed.
  `point` is `{map, grid, x, y, at}` with `at` an ISO 8601 UTC time: a log's `wgPos` entry and its date. Encounter
  reads `players`, `allPlayers`, `entities`, the window and `radius`; Timeline needs `players` and reads the window
  and `types`; Deaths needs `players` (the first) and reads the window; Nearby needs `point` and reads `radius`; Ship
  needs `grid` (or the ship's id first in `entities`) and reads the window. The other fields are ignored, as the
  window's reports ignore those filters. It answers `{kind, round, title, sections: [{title, lines: [{text, logs}],
  logs}]}`: a line's `logs` are the admin log ids behind it (null when it has none, or stands on a search instead of
  ids, as a timeline's "more logs" line does), a section's are its rows'. Lines are plain text.
- Refusals are `{error, message}`: 400 `bad_request` (no JSON object), 400 `invalid` (a field, or a kind without
  what it needs), 404 `not_found` (no such round), 409 `busy` (one report at a time), 504 `timeout` (cancelled after
  90 s).

This module also carries the upstream log window's fixes: substring search on Postgres instead of English full text
search (which never found ids), cursor paging in the cache, the requested order and impacts applied on the server,
"all players" meaning every one of them, type tags on log lines, and non-player logs shown by default. Explosion hits
log their damage under the `damage` key.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/LogInvestigator/AdminLogManager.WGPositions.cs`](AdminLogManager.WGPositions.cs)
- [`Content.Server/_WG/LogInvestigator/LogInvestigatorCommands.cs`](LogInvestigatorCommands.cs)
- [`Content.Server/_WG/LogInvestigator/LogInvestigatorEui.cs`](LogInvestigatorEui.cs)
- [`Content.Server/_WG/LogInvestigator/LogReportBuilder.cs`](LogReportBuilder.cs)
- [`Content.Server/_WG/LogInvestigator/LogReports.cs`](LogReports.cs)
- [`Content.Server/_WG/LogInvestigator/LogRoundContext.cs`](LogRoundContext.cs)
- [`Content.Server/_WG/LogInvestigator/ServerDbBase.LogInvestigator.cs`](ServerDbBase.LogInvestigator.cs)
- [`Content.Server/_WG/LogInvestigator/ServerDbManager.LogInvestigator.cs`](ServerDbManager.LogInvestigator.cs)
- [`Content.Server/_WG/LogInvestigator/WGPlayerPositionSystem.cs`](WGPlayerPositionSystem.cs)
- [`Content.Server/_WG/LogInvestigator/WGVector2LogConverter.cs`](WGVector2LogConverter.cs)

### Shared

- [`Content.Shared/_WG/LogInvestigator/LogInvestigatorCVars.cs`](../../../Content.Shared/_WG/LogInvestigator/LogInvestigatorCVars.cs)
- [`Content.Shared/_WG/LogInvestigator/LogInvestigatorMessages.cs`](../../../Content.Shared/_WG/LogInvestigator/LogInvestigatorMessages.cs)
- [`Content.Shared/_WG/LogInvestigator/LogInvestigatorText.cs`](../../../Content.Shared/_WG/LogInvestigator/LogInvestigatorText.cs)
- [`Content.Shared/_WG/LogInvestigator/WGLogCategoryPrototype.cs`](../../../Content.Shared/_WG/LogInvestigator/WGLogCategoryPrototype.cs)

### Client

- [`Content.Client/_WG/LogInvestigator/LogInvestigatorEui.cs`](../../../Content.Client/_WG/LogInvestigator/LogInvestigatorEui.cs)
- [`Content.Client/_WG/LogInvestigator/LogInvestigatorStyle.cs`](../../../Content.Client/_WG/LogInvestigator/LogInvestigatorStyle.cs)
- [`Content.Client/_WG/LogInvestigator/LogInvestigatorWindow.CaseFiles.cs`](../../../Content.Client/_WG/LogInvestigator/LogInvestigatorWindow.CaseFiles.cs)
- [`Content.Client/_WG/LogInvestigator/LogInvestigatorWindow.xaml`](../../../Content.Client/_WG/LogInvestigator/LogInvestigatorWindow.xaml)
- [`Content.Client/_WG/LogInvestigator/LogInvestigatorWindow.xaml.cs`](../../../Content.Client/_WG/LogInvestigator/LogInvestigatorWindow.xaml.cs)
- [`Content.Client/_WG/LogInvestigator/LogRowControl.cs`](../../../Content.Client/_WG/LogInvestigator/LogRowControl.cs)
- [`Content.Client/_WG/LogInvestigator/SidePaneSplit.cs`](../../../Content.Client/_WG/LogInvestigator/SidePaneSplit.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/LogInvestigator/LogInvestigatorLayoutTest.cs`](../../../Content.IntegrationTests/Tests/_WG/LogInvestigator/LogInvestigatorLayoutTest.cs)
- [`Content.IntegrationTests/Tests/_WG/LogInvestigator/LogInvestigatorTest.cs`](../../../Content.IntegrationTests/Tests/_WG/LogInvestigator/LogInvestigatorTest.cs)
- [`Content.IntegrationTests/Tests/_WG/LogInvestigator/LogReportBuilderTest.cs`](../../../Content.IntegrationTests/Tests/_WG/LogInvestigator/LogReportBuilderTest.cs)

### Unit tests

- [`Content.Tests/_WG/LogInvestigator/LogInvestigatorTextTest.cs`](../../../Content.Tests/_WG/LogInvestigator/LogInvestigatorTextTest.cs)
- [`Content.Tests/_WG/LogInvestigator/LogRefsTest.cs`](../../../Content.Tests/_WG/LogInvestigator/LogRefsTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/LogInvestigator/log_categories.yml`](../../../Resources/Prototypes/_WG/LogInvestigator/log_categories.yml)

### Localization

- [`Resources/Locale/en-US/_WG/LogInvestigator/log-investigator.ftl`](../../../Resources/Locale/en-US/_WG/LogInvestigator/log-investigator.ftl)

## Non-modular edits

- [`Content.Client/Administration/UI/CustomControls/AdminLogLabel.cs`](../../../Content.Client/Administration/UI/CustomControls/AdminLogLabel.cs): each line names its type and is coloured by impact
- [`Content.Client/Administration/UI/Logs/AdminLogsControl.xaml.cs`](../../../Content.Client/Administration/UI/Logs/AdminLogsControl.xaml.cs): logs with no player (explosions, game rules) are shown unless turned off
- [`Content.Client/Administration/UI/Logs/AdminLogsEui.cs`](../../../Content.Client/Administration/UI/Logs/AdminLogsEui.cs): filter impact on the server, not only the loaded page
- [`Content.Server.Database/Model.cs`](../../../Content.Server.Database/Model.cs)
  - where players were, for "who was nearby"
  - a player's logs are read newest first, and this index hands them over in that order
  - position samples are read by round and time
  - where each player was every few seconds, pruned with the admin logs
- [`Content.Server/Administration/Commands/OpenAdminLogsCommand.cs`](../../Administration/Commands/OpenAdminLogsCommand.cs): the investigator replaces the log window while it is on
- [`Content.Server/Administration/Logs/AdminLogManager.Cache.cs`](../../Administration/Logs/AdminLogManager.Cache.cs)
  - ordered by id, since pages continue from the last id and pre-round logs join the cache late
  - page by the last log sent; new logs at the front made Skip repeat the tail
- [`Content.Server/Administration/Logs/AdminLogManager.cs`](../../Administration/Logs/AdminLogManager.cs): positions of the logged entities, for some types
- [`Content.Server/Administration/Logs/AdminLogsEui.cs`](../../Administration/Logs/AdminLogsEui.cs)
  - the requested order was dropped
  - a request replaced by a newer one is cancelled, not an error
  - the next page starts after the last row sent, in either order
- [`Content.Server/Administration/PlayerPanelEui.cs`](../../Administration/PlayerPanelEui.cs): open on the player, not a text search for their name
- [`Content.Server/Administration/Systems/AdminVerbSystem.cs`](../../Administration/Systems/AdminVerbSystem.cs): the investigator filters by the entity itself
- [`Content.Server/Database/ServerDbBase.cs`](../../Database/ServerDbBase.cs)
  - "all players" means the log involves every one of them, as in the cache
  - ties on date break by id, which the page cursor follows
- [`Content.Server/Database/ServerDbPostgres.cs`](../../Database/ServerDbPostgres.cs)
  - substring match, so entity ids and partial words are found like in the cache
  - escapes LIKE wildcards in a search
- [`Content.Server/Explosion/EntitySystems/ExplosionSystem.Processing.cs`](../../Explosion/EntitySystems/ExplosionSystem.Processing.cs): damage logged under a key

<!-- WOLFGATE-GENERATED END -->
