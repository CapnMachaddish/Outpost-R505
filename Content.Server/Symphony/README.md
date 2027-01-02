# Symphony

The hooks for the SSymphony panel. It is the one module outside `_WG`: its files are `Content.*/Symphony/`,
`*.Symphony.cs` and `Resources/Locale/en-US/symphony/`, as listed in `Tools/_WG/Ci/modules.yml`.

- Status host endpoints, behind the admin API token: `/symphony/hub` switches hub advertising while the server runs,
  `/symphony/players` lists who is connected with their character and job, and which admins are stealthed;
  `/symphony/roles` and `/symphony/roles/refresh` list the whitelisted roles to map and re-read a player's rows after
  the panel writes them,
  and `/symphony/cvars` lists every CVar and sets one while the server runs (confidential ones are never shown or set).
  `/symphony/commands` lists every console, Toolshed and client command with its description, help and the admin
  flags it needs, read the way the admin manager reads them, for the panel's staff handbook.
  `/symphony/lobby/shenanigans` sets a lobby shenanigan off for every client, the only way one is set off, or clears
  them all (the
  [LobbyShenanigans module](../_WG/LobbyShenanigans/README.md)).
- Player feedback: the panel reads bug reports and suggestions straight from `wolfgate_feedback_report`.
  `/symphony/feedback/status` sets a report's status and message and tells its player in game;
  `/symphony/feedback/refresh` does the telling after the panel wrote the row itself. The table, the context JSON and
  both calls are laid out in the [Feedback module](../_WG/Feedback/README.md).
- Censuses: the panel reads `wolfgate_census` and `wolfgate_census_response`, lists and saves censuses through
  `/symphony/census` (GET and POST) and deletes one through `/symphony/census/delete`; opening one tells the players
  online. Laid out in the [Census module](../_WG/Census/README.md).
- Dials (contract version 30, `SymphonyDialsSystem`): `/symphony/dials` lists the settings the game marks for staff, each with
  name, help, range and when a change counts, and changes them; `/symphony/dials/history` lists the changes and
  `/symphony/dials/undo` undoes one. Laid out in the [Dials module](../_WG/Dials/README.md).
- Zones (contract version 31, `SymphonyZonesSystem`): `/symphony/zones` lists the zones a server keeps on disk and what load
  control holds back, `/symphony/zones/load` asks for more to be held back, and `/symphony/zones/act` wakes, stores or saves a
  zone. Laid out in the [Shards module](../_WG/Shards/README.md).
- Boards (contract version 32, `SymphonyBoardsSystem`): `/symphony/boards` lists pages for staff that the game describes, with
  facts, lists and actions, and `/symphony/boards/act` does one of the actions. Laid out in the
  [Boards module](../_WG/Boards/README.md).
- Server log: `/symphony/logs?after=<seq>` answers the server's latest log lines (the last 5000, what its console
  prints), each with a sequence number so the panel asks only for what is new. A line repeated straight after itself is
  counted on one entry. Kept in memory by `SymphonyLogBuffer`; the panel's own polls are left out of it.
- Mentors (contract version 26, `SymphonyMentorsSystem`): the game owns mentor status and the panel mirrors it onto
  one Discord role. The panel reads `wolfgate_mentor` and `wolfgate_mentor_application` (laid out in the
  [Mentors module](../_WG/Mentors/README.md)) and calls:

  | Path | Method | Body or query | Does |
  |---|---|---|---|
  | `/symphony/mentors` | GET | | The roster: `user_id`, `tier`, `state`, `active`, `source`, `granted_at`, `last_active_at`, `promoted_at`, and the tier list. |
  | `/symphony/mentors` | POST | `{"user_id", "action": "grant\|revoke\|tier\|restore", "tier", "reason", "actor"}` | Changes the roster through the game's rules; a revoke needs a reason. 409 when nothing changed, as for a grant or restore while a ban is in force, or a grant without a tier to someone already on the roster; 404 for a grant to a user id the server has never seen. |
  | `/symphony/mentors/refresh` | POST | `{"users": [...]}` or no body | Re-reads rows the panel wrote itself, for connected players. |
  | `/symphony/mentors/application` | POST | `{"id", "decision": "approve\|deny", "reason", "reapply_days", "actor"}` | Reviews a pending application; a denial needs a reason the player sees (500 characters at most) and `reapply_days` is held to 1 to 365. 409 with the reason as text when it can't. |
  | `/symphony/mentors/leaderboard` | GET | `?period=week\|month\|all` | The ranked leaderboard of players on the roster, with escalations and fallbacks. |

  `actor` names the panel user: it goes into the row's history (`via`) and the admin log. The Discord role goes to
  linked mentors whose row is `active` and comes off everyone else, on the panel's timer and after each change;
  mentor status stays out of the Discord-role-to-admin sync.
- Companies (contract version 28, `SymphonyCompaniesSystem`): the panel reads the `wolfgate_company*` tables itself and
  changes a company only through `POST /symphony/companies/action`, since the game keeps companies in memory. The body is
  `{"id", "action": "lock|unlock|warn|disburse|delete", "request_id", "reason", "actor", "payouts":
  [{"profile_id", "amount"}], "remove", "forfeit"}`. `disburse` pays the listed members, online or not, and takes `remove`
  out of the game; `delete` refuses a company with money left (409 `has_balance`) unless `forfeit` is true. The answer
  has `balance`, `locked` and `payouts`, each with whether it was `paid`; a share that could not be paid stays in the account.
  The same `request_id` sent again gets the first answer and does nothing, until the server restarts; with other contents
  it is refused (409 `request_changed`). Refusals are `{ "error", "message" }`: 400 `bad_request` or `invalid`, 404
  `not_found`, 409 `loading`, `not_member`, `overdraw`, `has_balance`, `empty` (an unlock with no members left) or
  `request_changed`, 500 `failed`.
- Log investigation (contract version 22): `GET /symphony/investigate/meta` names every log type and impact and lists
  the investigator's categories with their types, and `POST /symphony/investigate/report` builds one of the
  investigator's reports (Encounter, Timeline, Nearby, Deaths, Ship) for any round, with the admin log ids behind
  each line and section. One report at a time (409 `busy`), cancelled after 90 s (504 `timeout`). The request and
  answer are laid out in the [LogInvestigator module](../_WG/LogInvestigator/README.md).
- Performance (contract version 25): `GET /symphony/perf?after=<seq>` answers the last two minutes second by second
  (tick times, entities, memory, network) and how long ago the last tick ran, and `GET /symphony/perf/detail` the tables
  of what the time and the entities go to. Neither waits for the main thread, so both answer during a stall. Laid out
  in the [PerfProbe module](../_WG/PerfProbe/README.md).
- Guidebook edits (contract version 27): `GET /symphony/guidebook/revisions?status=&page=&limit=` lists suggested page
  edits; `GET /symphony/guidebook/revision?id=N` answers one with its text and whether its page changed since it was
  written; `POST /symphony/guidebook/decide` `{ "id", "approve", "reviewer", "reviewer_user_id"?, "note"? }` approves or
  rejects one the way a reviewer in game does (409 `busy`, `stale` or `wrong_status`); `POST /symphony/guidebook/merged`
  `{ "ids", "actor"? }` marks edits as merged into the repository; `GET /symphony/guidebook/live` answers the edits being
  served, with their text and authors, for the bot that builds the pull request. `revisions`, `revision` and `live` give
  each edit's `path` (the entry's page file, such as `/ServerInfo/Guidebook/Medical/Medical.md`, or null for an unknown
  entry) and `format` (`markdown` or `xml`, from the path's extension), so the bot writes the right file. An edit's
  `text` is the whole page as stored, in that format.
- Guidebook web editor (contract version 27): `GET /symphony/guidebook/eligibility?player=<guid>` answers `player`,
  `can_suggest`, `reason` (null when it can), `message`, `license_agreed` (null when the account data can't be read),
  `remaining_today` (null for staff, any active admin, who skip the playtime floor and the daily limit),
  `minutes_left` (0 for staff), `reviewer` and `enabled`. It works for an offline player:
  playtime and admin flags then come from the database. `POST /symphony/guidebook/license` `{ "player" }` records the
  one-time licence agreement the in-game Agree button records, online or offline, and answers `player` and
  `license_agreed`. `POST /symphony/guidebook/suggest` `{ "page", "base_hash", "text", "summary", "author_user_id",
  "author_name" }` runs the checks a suggestion from the game gets and stores it pending; it answers `id` and `status`.
  `base_hash` is the panel's own FNV-1a 64 hash of the shipped page text with a BOM dropped and line endings made LF
  (`WGGuideTextHash.ContentHash`, 16 lowercase hex digits), since the live server's package has no `ServerInfo` folder.
  Refusals: 403 `{ "error": "not_eligible", "reason", "message" }` with `reason` `disabled`, `playtime`, `daily`,
  `loading`, `license` or `locked`; 409 `busy` (a suggestion from the same player is being stored) or `stale` (this
  server has the shipped page and its hash isn't `base_hash`); 400 `{ "error": "bad_request", "reason"?, "message" }`
  for a bad body or a text rule (`unknown-page`, `empty`, `too-long`, `unchanged`, `no-summary`, `summary-long`,
  `markup-comment`, `markup-tag`, `markup-text`); 500 `failed`. A reason is the game's Fluent id after
  `wg-guidebook-edit-error-`.
- Guidebook (contract version 27; 26 is the mentor roster on the Mentor pull requests), all GET and read-only: `/symphony/guidebook/stats?from=YYYY-MM-DD&to=YYYY-MM-DD&page=Id`
  answers each page's views, unique players and reading seconds per UTC day (`page` optional);
  `/symphony/guidebook/ratings?page=Id` answers Yes and No votes per page and text hash, with the No reasons counted
  (keep the hash that matches the page as it reads now); `/symphony/guidebook/misses?from=...&to=...&limit=50` answers
  the most made searches that found nothing. A missing `to` is today and a missing `from` 30 days before it, both ends
  included, at most 366 days; a bad day or limit is a 400 `{ "error": "bad_request", "message" }`. A restart forgets
  which players were counted that day, so one player can count twice towards a day's unique players. `stats` also
  answers `readers` (`[{ page, readers }]`, distinct players over the whole range, from the visit log) and
  `open_reports` (`{ "<page>": count }` of open page reports).
- Guidebook visit log, GET: `/symphony/guidebook/visits?player=<guid>&before=<ISO time>&limit=100` answers one
  player's visits newest first (`page`, `opened`, `seconds`), with their last seen `name` and `next_before` to pass as
  `before` for the next page (null on the last); `/symphony/guidebook/visitors?page=Id&from=...&to=...&limit=500`
  answers each player who opened a page over the range (`player`, `name`, `views`, `seconds`, `last_opened`), most
  views first. Visits are kept `wg.guidebook.visit_log_days` days (90; 0 keeps all) and only while
  `wg.guidebook.visit_log` is on.
- Guidebook page reports, kept apart from Feedback in `wolfgate_guidebook_report`:
  `GET /symphony/guidebook/reports?status=open|resolved|dismissed&page=Id&before=<report id>&limit=50` lists them newest
  first, and `POST /symphony/guidebook/reports/decide` takes `{ "id", "status", "reply", "staff", "staff_user_id" }`
  (`reply`, `staff` and `staff_user_id` optional; 404 for an unknown id). A reply reaches the player the next time they
  open the guidebook, until they dismiss it. Every field is laid out in the [Guidebook module](../_WG/Guidebook/README.md).
- `/status` reports the hook version, the round clock and the test merges the build carries (`SymphonyTestMerges`,
  read from `Resources/Symphony/testmerges.json`, which `Tools/_WG/Ci/test_merge.py` writes). The hub drops a server
  whose `/status` is over 2 KiB, so a long list loses detail to fit: first authors and commits, then links and long
  titles, then everything but the numbers; one too long even for that is cut short, with the count left out in `omitted`.
  Each merged entry may carry `body`, the pull request's description, which `/status` never reports, and `truncated`
  when that description was cut to fit; the lobby's test
  merge panel shows it (see the [TitleScreen module](../_WG/TitleScreen/README.md)). On a test merge build,
  `SymphonyTestMergeSystem` also announces the merged pull requests at round start and to each player joining the
  lobby (`symphony-test-merges-active`).
- Whitelist by Discord: with `symphony.url` set, a player the whitelist turns away gets a one-time link ticket, and
  the launcher's connect-failed screen shows Link Discord and Copy link buttons. A revoke is re-checked on reconnect.

`SharedSymphony.ModuleVersion` is the contract version; bump it when the status field, the refusal keys, the link
ticket table, the feedback table, the census tables, the guidebook tables, the mentor tables or any of the endpoints change.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/Audio/ContentAudioSystem.Symphony.cs`](../Audio/ContentAudioSystem.Symphony.cs)
- [`Content.Server/Connection/ConnectionManager.Symphony.cs`](../Connection/ConnectionManager.Symphony.cs)
- [`Content.Server/GameTicking/GameTicker.Symphony.cs`](../GameTicking/GameTicker.Symphony.cs)
- [`Content.Server/Symphony/SymphonyApi.cs`](SymphonyApi.cs)
- [`Content.Server/Symphony/SymphonyBoardsSystem.cs`](SymphonyBoardsSystem.cs)
- [`Content.Server/Symphony/SymphonyCensusSystem.cs`](SymphonyCensusSystem.cs)
- [`Content.Server/Symphony/SymphonyCommandsSystem.cs`](SymphonyCommandsSystem.cs)
- [`Content.Server/Symphony/SymphonyCompaniesSystem.cs`](SymphonyCompaniesSystem.cs)
- [`Content.Server/Symphony/SymphonyCVarsSystem.cs`](SymphonyCVarsSystem.cs)
- [`Content.Server/Symphony/SymphonyDialsSystem.cs`](SymphonyDialsSystem.cs)
- [`Content.Server/Symphony/SymphonyFeedbackSystem.cs`](SymphonyFeedbackSystem.cs)
- [`Content.Server/Symphony/SymphonyGuidebookEditsSystem.cs`](SymphonyGuidebookEditsSystem.cs)
- [`Content.Server/Symphony/SymphonyGuidebookSystem.cs`](SymphonyGuidebookSystem.cs)
- [`Content.Server/Symphony/SymphonyHubSystem.cs`](SymphonyHubSystem.cs)
- [`Content.Server/Symphony/SymphonyInvestigateSystem.cs`](SymphonyInvestigateSystem.cs)
- [`Content.Server/Symphony/SymphonyLinkTickets.cs`](SymphonyLinkTickets.cs)
- [`Content.Server/Symphony/SymphonyLobbySystem.cs`](SymphonyLobbySystem.cs)
- [`Content.Server/Symphony/SymphonyLogsSystem.cs`](SymphonyLogsSystem.cs)
- [`Content.Server/Symphony/SymphonyMentorsSystem.cs`](SymphonyMentorsSystem.cs)
- [`Content.Server/Symphony/SymphonyPerfSystem.cs`](SymphonyPerfSystem.cs)
- [`Content.Server/Symphony/SymphonyPlayersSystem.cs`](SymphonyPlayersSystem.cs)
- [`Content.Server/Symphony/SymphonyRequestLog.cs`](SymphonyRequestLog.cs)
- [`Content.Server/Symphony/SymphonyRolesSystem.cs`](SymphonyRolesSystem.cs)
- [`Content.Server/Symphony/SymphonyStatusSystem.cs`](SymphonyStatusSystem.cs)
- [`Content.Server/Symphony/SymphonyTestMerges.cs`](SymphonyTestMerges.cs)
- [`Content.Server/Symphony/SymphonyUploads.cs`](SymphonyUploads.cs)
- [`Content.Server/Symphony/SymphonyZonesSystem.cs`](SymphonyZonesSystem.cs)

### Shared

- [`Content.Shared/CCVar/CCVars.Symphony.cs`](../../Content.Shared/CCVar/CCVars.Symphony.cs)
- [`Content.Shared/Symphony/SharedSymphony.cs`](../../Content.Shared/Symphony/SharedSymphony.cs)
- [`Content.Shared/Symphony/SymphonyLobbyNotice.cs`](../../Content.Shared/Symphony/SymphonyLobbyNotice.cs)

### Client

- [`Content.Client/Launcher/LauncherConnectingGui.Symphony.cs`](../../Content.Client/Launcher/LauncherConnectingGui.Symphony.cs)
- [`Content.Client/Launcher/LauncherFlourish.Symphony.cs`](../../Content.Client/Launcher/LauncherFlourish.Symphony.cs)
- [`Content.Client/Lobby/SymphonyWait.Symphony.cs`](../../Content.Client/Lobby/SymphonyWait.Symphony.cs)
- [`Content.Client/Lobby/UI/AnimatedBackground.Symphony.cs`](../../Content.Client/Lobby/UI/AnimatedBackground.Symphony.cs)
- [`Content.Client/Lobby/UI/LobbyNotice.Symphony.cs`](../../Content.Client/Lobby/UI/LobbyNotice.Symphony.cs)

### Unit tests

- [`Content.Tests/Symphony/SymphonyRequestLogTest.cs`](../../Content.Tests/Symphony/SymphonyRequestLogTest.cs)
- [`Content.Tests/Symphony/SymphonyTestMergesTest.cs`](../../Content.Tests/Symphony/SymphonyTestMergesTest.cs)

### Localization

- [`Resources/Locale/en-US/symphony/connection-messages.ftl`](../../Resources/Locale/en-US/symphony/connection-messages.ftl)
- [`Resources/Locale/en-US/symphony/launcher-connecting.ftl`](../../Resources/Locale/en-US/symphony/launcher-connecting.ftl)
- [`Resources/Locale/en-US/symphony/test-merges.ftl`](../../Resources/Locale/en-US/symphony/test-merges.ftl)

## Non-modular edits

- [`.github/workflows/publish.yml`](../../.github/workflows/publish.yml): run name for the SSymphony panel
- [`Content.Client/Audio/ContentAudioSystem.LobbyMusic.cs`](../../Content.Client/Audio/ContentAudioSystem.LobbyMusic.cs)
  - attempt
  - an uploaded track is asked of the cache only once it is here, since the cache remembers a miss
  - a track the panel uploaded can arrive just after the playlist naming it
- [`Content.Client/Launcher/LauncherConnectingGui.xaml.cs`](../../Content.Client/Launcher/LauncherConnectingGui.xaml.cs)
  - Symphony, the Link Discord buttons, built in LauncherConnectingGui.Symphony.cs
  - Symphony, show or hide the Link Discord buttons
- [`Content.Client/Lobby/LobbyState.cs`](../../Content.Client/Lobby/LobbyState.cs)
  - a background the panel uploaded can arrive just after the status naming it
  - shown once the uploaded file is here. A big picture over a slow link can take
- [`Content.Client/Lobby/UI/LobbyGui.xaml`](../../Content.Client/Lobby/UI/LobbyGui.xaml)
  - an animated background the SSymphony panel made from a GIF, shown over the still one
  - the notice staff set from the SSymphony panel; hidden when there is none
- [`Content.Client/Lobby/UI/LobbyGui.xaml.cs`](../../Content.Client/Lobby/UI/LobbyGui.xaml.cs): the GIF background covers the screen as the still one does
- [`Content.Server/Audio/ContentAudioSystem.cs`](../Audio/ContentAudioSystem.cs): a playlist the SSymphony panel set plays in its own order, or reshuffled each round
- [`Content.Server/Connection/ConnectionManager.cs`](../Connection/ConnectionManager.cs)
  - Symphony, the Discord link as a property so the client can offer a button
  - Symphony, not one who passed a running whitelist, so a revoke holds
  - Symphony, with the Discord link that gets them whitelisted
  - Symphony, so a later revoke is checked on reconnect rather than waved through
- [`Content.Server/GameTicking/GameTicker.LobbyBackground.cs`](../GameTicking/GameTicker.LobbyBackground.cs)
  - a background the SSymphony panel set holds over every round until it is cleared
  - or one from the panel's pool, a different one each round

<!-- WOLFGATE-GENERATED END -->
