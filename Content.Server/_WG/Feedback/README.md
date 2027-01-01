# Feedback

Player bug reports and suggestions. **Report a bug / Suggest** in the game menu (Esc) opens a window with three tabs:
a bug report form, a suggestion form, and **My reports**, the player's own reports with the status staff gave each
(Pending, Checked, Fixed, Non-Issue) and any message staff wrote back. A bug or suggestion that is still Pending or
Checked has a Withdraw button there, with an optional reason: the report is kept, marked Withdrawn, and staff can reopen it. When staff set a status the player gets a
notice in game: at once if they are online, otherwise when they next log in, and again each login until they close it.

The end of shift survey asks how much the player enjoyed the shift (1 to 5), whether they hit any issues and what
frustrated them. A small chip offers it when they go into cryo, or leave the round with their ship's sold AI core
(sent by the server), and when they press Disconnect or Quit in the game menu (leaving waits until they send it or
turn it down). The chip has Give feedback, Not now (or
Leave now) and Never show again (`wg.feedback.survey_never`, client side). One survey a round; it is stored, listed,
answered and noticed like any report.

Every report is stored in `wolfgate_feedback_report` with a snapshot of the moment, built for whoever, or whatever,
goes to fix it. The SSymphony panel reads that table and sets statuses.

The moment is when the form was opened, not when the report was sent. Opening it sends `FeedbackOpenEvent` with an id the
client makes up, and the server takes its half of the snapshot then. It holds the newest one of each account for 15
minutes, through a reconnect and a round restart, and takes at most one in 5 seconds. A report that names a moment the
server doesn't have gets a snapshot of when it was sent. After a report is stored the form is empty and counts as opened
again. When the player begins to write in an empty form that was opened over a minute ago, the moment starts anew: another
id and snapshot, and the client's half and a screenshot at the next pause in the typing. That screenshot is of the game
without the interface, so the form isn't in it. A form with text in it keeps its moment. A bug report asks when it happened (Just Now, A Few Minutes Ago, Earlier), which sets how far back its logs go.

What the player has written is kept on their disk, in `Feedback` under the client's user data, one form for each server and
account, without the screenshot. It comes back with the form after a crash, a lost connection or a closed window, and goes
once the server has stored the report or the player discards it. Coming back within 15 minutes keeps the first moment.
A report that is sent again, because the answer never came, is stored once: the server knows it by its key, area, severity
and text, and after a restart by all but the key among the player's reports of the last day. Until the server has answered
a report, no other can be sent.

Rollback: a report is never rolled back with the round it was sent in. In the database it is only its own row. The server's
memory also holds the moments, the numbers of the last reports, the logs and the last rounds past the end of a round, and
loses them when it restarts.

Entry points: `FeedbackSystem` (server: checks, limits, storing, statuses and notices; `FeedbackSystem.Context.cs`
builds the snapshot), `FeedbackMoments` and `FeedbackReceipts` (what the server holds of a player between opening the form
and the answer), `FeedbackLogStore` (the warnings and errors of either side), `FeedbackLogJson` (the logs as they are
stored), `FeedbackDraft` (the form on the player's disk), `FeedbackUIController`,
`FeedbackWindow`, `FeedbackNoticeWindow`, `FeedbackSurveyChip` and `FeedbackSurveyWindow` (client), `FeedbackRules` (limits, categories, statuses) and
`SymphonyFeedbackSystem` (the panel's endpoints, in the Symphony module).

CVars: `wg.feedback.enabled`, `wg.feedback.screenshots`, `wg.feedback.cooldown` (seconds between reports, 60; active
admins have none),
`wg.feedback.log_minutes` (how long before the form was opened the logs start, 10),
`wg.feedback.daily_limit` (20), `wg.feedback.surveys`, `wg.feedback.admin_notice` (tell online admins in chat).

The screenshot is taken with the world drawn as someone with Adult content off sees it. Text already in a window or the
chat stays as it was.

## For the panel

### `wolfgate_feedback_report`

| Column | Type | |
|---|---|---|
| `wolfgate_feedback_report_id` | integer | The report's number, shown to the player as `#N`. |
| `kind` | varchar(16) | `bug`, `suggestion` or `survey`. |
| `category` | varchar(32) | `gameplay`, `ships`, `combat`, `medical`, `interface`, `map`, `visual`, `audio`, `performance` or `other`. |
| `severity` | varchar(16), null | `minor`, `major` or `blocking`, as the player rated a bug. Null for a suggestion. |
| `title` | varchar(100) | |
| `description` | text | Up to 4000 characters. |
| `steps` | text, null | How to make a bug happen again. |
| `expected` | text, null | What the player expected instead. |
| `rating` | integer, null | Surveys: enjoyment, 1 to 5. A survey's `description` is its issues answer and its title `Shift survey: N/5`. |
| `frustrations` | text, null | Surveys: what frustrated the player. |
| `player_user_id` | uuid | |
| `player_name` | varchar(64) | Account name when sent. |
| `created_at` | timestamptz | |
| `round_id` | integer | Joins `round` and `admin_log`. |
| `server_name` | varchar(128) | `game.hostname`. |
| `build_version` | varchar(128) | `build.version`: the commit a published build was made from. Empty on a dev build. |
| `context` | jsonb | The snapshot, below. |
| `screenshot` | bytea, null | JPEG (or PNG) of the player's screen, at most 768 KB and 1600 px on the long side. Leave it out of list queries. |
| `status` | varchar(16) | `pending`, `checked`, `fixed`, `non_issue`, `accepted`, `declined`, `read`, `resolved`, or `withdrawn`, which the player sets from the game. |
| `staff_message` | text, null | Shown to the player with the status. Cut to 1000 characters when shown. |
| `status_changed_at` | timestamptz, null | |
| `notify_player` | boolean | True while the player has yet to see the status. The game clears it when they close the notice. |

The game inserts rows and, through the calls below, writes the last four columns. When a player withdraws a report the game
sets `status` to `withdrawn` and `status_changed_at`, and adds `withdrawn` to `context`. Nothing else is ever changed.
To reopen a withdrawn report, set its status to `pending`; `context.withdrawn` stays as the record.

### Setting a status

`POST /symphony/feedback/status` with the admin API token (`Authorization: SS14Token <admin.api_token>`):

```json
{ "id": 12, "status": "fixed", "message": "Fixed in tonight's build.", "notify": true, "actor": "Gandalf" }
```

`message`, `notify` (default true) and `actor` (for the server log) are optional. The message replaces the last one;
leave it out for none. Answers `{ "symphony_module", "id", "status", "notify", "player_online" }`, 404 for an unknown
number, 400 for a body it can't read. `player_online` is whether the player is in game now, notified or not. With
`notify` the player is shown the notice now if online, or at login.

With the server down, write `status`, `staff_message`, `status_changed_at` and `notify_player = true` on the row
instead. Players see it at their next login. If the server is up when the row is written this way,
`POST /symphony/feedback/refresh` with `{ "users": ["<uuid>", ...] }` (or no body or `{}`, for everyone online) shows it
now and answers `{ "symphony_module", "online" }`. Malformed JSON, an empty `users` list or a bad id is a 400, never a
refresh of everyone.

`symphony_module` in `/status` is 8 or more on a build with all of this.

### `context`

`schema` is 2. Any part can be `{ "error": "..." }` if building it threw; the report is stored regardless. Times are UTC,
ISO 8601. `build`, `server`, `reporter`, `character` and `nearby` are from the moment that `moment.captured` says.

- `moment`: `captured` (`open` when those parts were taken as the form was opened, `submit` when the report came),
  `opened_utc` (when the form was opened, or when the player began to write if that was over a minute later; null when unknown; known for two hours, longer than the snapshot is held), `submitted_utc`, `when` (`now`,
  `minutes` or `earlier`, as the player said; null for a suggestion or survey), `round_id` (the round at the capture),
  `round_id_submitted` (the same as the column `round_id`) and `server_started_utc`.
- `log_window`: for each of `server`, `client` and `admin`, the time its log is about: `from_utc`, `to_utc`,
  `covered_from_utc` and `dropped`. See "The logs" below.
- `build`: `fork_id`, `version`, `engine_version`, `manifest_hash`, `symphony_module`, `test_merges` (as in `/status`).
- `server`: `name`, `time_utc`, `uptime_seconds`, `tick`, `tick_rate`, `players`, `round_id`, `run_level`,
  `round_seconds` (null in the lobby), `preset`, `map`, `stations`, `exceptions` (caught since boot).
- `reporter`: `user_id`, `name`, `state` (`lobby`, `ready`, `joining`, `playing`, `ghost`, as `/symphony/players`),
  `ping`, `connected_utc`, `playtime_minutes`, `admin`, `admin_active`, `admin_title`.
- `character`: null in the lobby. Otherwise the body the player is in: `entity` (net id), `prototype`, `name`,
  `description`, `ghost`, `job`, `job_name`, `antag_roles`, `own_body` (when they are a ghost or possessing something),
  `species`, `mob_state`, `damage_total`, `damage` (by type), `buckled_to`, `pulling`, `pulled_by`, `hands`,
  `equipment` (by slot), `status_effects`, `open_uis` (entity and UI key), `containers` (what they are inside,
  innermost first), `components` (every component on the body) and `position`: `map_id`, `map`, `world`,
  `rotation_degrees`, `grid`, `grid_local`, `tile`, `tile_type`, `station`, `parent`, `air` (`pressure_kpa`,
  `temperature_k`, `moles`). Entities are `{ entity, prototype, name }`.
- `nearby`: null in the lobby. `range` (5 tiles), `prototypes` (how many kinds), `entities`: up to 80 of
  `{ prototype, count, nearest }`, nearest first.
- `server_log`: the server's warnings and errors in the window, by their last time: `level` (`warning`, `error` or
  `fatal`), `sawmill`, `message` (with the exception and stack trace), `repeats` (how often in the window), `first_utc`
  and `time_utc` (the last time).
- `withdrawn`: only once the player has withdrawn the report. `time_utc`, `reason` (null when none was given) and `was`, the
  status it had.
- `survey`: surveys only. `trigger` (`cryo` or `leaving`) and `rating`.
- `admin_log`: the admin log's lines naming the player in the window, oldest first: `time_utc`, `type`, `impact`,
  `message`. The rest is in `admin_log` under `round_id`.
- `client`: sent by the client and not checked. `trusted` (always false), `screenshot` (whether one was kept),
  `info` (`time_utc`, `build.*`, `state`, `locale`, `window.size`, `window.mode`, `fps`, `ping`, `ui.scale`,
  `ui.layout`, `ui.theme`, `ui.style`, `ui.focused`, `ui.windows`, `eye.*`, `entity`), and `log`: the client's
  warnings and errors in the window, in the shape of `server_log`. `info` is from when the form was last opened, by the
  client's own clock.

### The logs

The window starts `wg.feedback.log_minutes` before the form was opened, 10 more for "a few minutes ago", as far back as the
server's log goes for "earlier", and ends when the report came. It starts on a whole minute.

Lines that are the same but for their digits are one entry, wherever they fall, with the first text as the example. Counts
are kept by the minute, so `repeats` is exact for the window.

- `covered_from_utc` is where the log begins to be whole. Later than `from_utc`, lines before it are missing: the client or
  the server started then, or older lines had been let go. An entry can still be older than it, as errors are kept apart
  from warnings and stay longer. For `admin` it is also later when the server knew no earlier round, or when the window has
  over 5,000 lines on the player.
- `dropped` counts the entries, not the occurrences, that were in the window and left out for size. Those furthest from the
  opening of the form went first, and no error went while a warning was left.

| | Kept in memory | In a report |
|---|---|---|
| Server | 2 hours, 1,500 different warnings and as many errors, 4 MiB each | 400 entries, 96 KiB |
| Client | 2 hours, 500 different warnings and as many errors, 1 MiB each | 400 entries, 96 KiB |
| Admin log | the current round and the three before | 150 lines, 64 KiB |

A line is cut at 4,000 characters, one of the admin log at 1,000.

What is approximate: the client sends the ages of its lines and the server counts back from when the report arrived, so they
are late by the time the report took to send, a few seconds with a screenshot on a slow line. The client's part of
`log_window` is what the client says, cut to the last two hours. Lines the admin log took in the lobby can't be read
until the round has started, and in a round past `wg.admin_logs.cache_max` the last seconds can be missing.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Feedback/FeedbackLogBuffer.cs`](FeedbackLogBuffer.cs)
- [`Content.Server/_WG/Feedback/FeedbackLogJson.cs`](FeedbackLogJson.cs)
- [`Content.Server/_WG/Feedback/FeedbackMoments.cs`](FeedbackMoments.cs)
- [`Content.Server/_WG/Feedback/FeedbackReceipts.cs`](FeedbackReceipts.cs)
- [`Content.Server/_WG/Feedback/FeedbackReportSummary.cs`](FeedbackReportSummary.cs)
- [`Content.Server/_WG/Feedback/FeedbackSystem.Context.cs`](FeedbackSystem.Context.cs)
- [`Content.Server/_WG/Feedback/FeedbackSystem.cs`](FeedbackSystem.cs)
- [`Content.Server/_WG/Feedback/ServerDbBase.Feedback.cs`](ServerDbBase.Feedback.cs)
- [`Content.Server/_WG/Feedback/ServerDbManager.Feedback.cs`](ServerDbManager.Feedback.cs)

### Shared

- [`Content.Shared/_WG/Feedback/FeedbackLogStore.cs`](../../../Content.Shared/_WG/Feedback/FeedbackLogStore.cs)
- [`Content.Shared/_WG/Feedback/FeedbackMessages.cs`](../../../Content.Shared/_WG/Feedback/FeedbackMessages.cs)
- [`Content.Shared/_WG/Feedback/FeedbackRules.cs`](../../../Content.Shared/_WG/Feedback/FeedbackRules.cs)
- [`Content.Shared/_WG/Feedback/FeedbackTrim.cs`](../../../Content.Shared/_WG/Feedback/FeedbackTrim.cs)

### Client

- [`Content.Client/_WG/Feedback/FeedbackClientLog.cs`](../../../Content.Client/_WG/Feedback/FeedbackClientLog.cs)
- [`Content.Client/_WG/Feedback/FeedbackDraft.cs`](../../../Content.Client/_WG/Feedback/FeedbackDraft.cs)
- [`Content.Client/_WG/Feedback/FeedbackEntryRow.cs`](../../../Content.Client/_WG/Feedback/FeedbackEntryRow.cs)
- [`Content.Client/_WG/Feedback/FeedbackNoticeWindow.xaml`](../../../Content.Client/_WG/Feedback/FeedbackNoticeWindow.xaml)
- [`Content.Client/_WG/Feedback/FeedbackNoticeWindow.xaml.cs`](../../../Content.Client/_WG/Feedback/FeedbackNoticeWindow.xaml.cs)
- [`Content.Client/_WG/Feedback/FeedbackSurveyChip.cs`](../../../Content.Client/_WG/Feedback/FeedbackSurveyChip.cs)
- [`Content.Client/_WG/Feedback/FeedbackSurveyWindow.xaml`](../../../Content.Client/_WG/Feedback/FeedbackSurveyWindow.xaml)
- [`Content.Client/_WG/Feedback/FeedbackSurveyWindow.xaml.cs`](../../../Content.Client/_WG/Feedback/FeedbackSurveyWindow.xaml.cs)
- [`Content.Client/_WG/Feedback/FeedbackSystem.cs`](../../../Content.Client/_WG/Feedback/FeedbackSystem.cs)
- [`Content.Client/_WG/Feedback/FeedbackUIController.cs`](../../../Content.Client/_WG/Feedback/FeedbackUIController.cs)
- [`Content.Client/_WG/Feedback/FeedbackUIController.Draft.cs`](../../../Content.Client/_WG/Feedback/FeedbackUIController.Draft.cs)
- [`Content.Client/_WG/Feedback/FeedbackUIController.MenuButton.cs`](../../../Content.Client/_WG/Feedback/FeedbackUIController.MenuButton.cs)
- [`Content.Client/_WG/Feedback/FeedbackUIController.Moment.cs`](../../../Content.Client/_WG/Feedback/FeedbackUIController.Moment.cs)
- [`Content.Client/_WG/Feedback/FeedbackWindow.xaml`](../../../Content.Client/_WG/Feedback/FeedbackWindow.xaml)
- [`Content.Client/_WG/Feedback/FeedbackWindow.xaml.cs`](../../../Content.Client/_WG/Feedback/FeedbackWindow.xaml.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Feedback/DiagonalWindowGrilleTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/DiagonalWindowGrilleTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/FeedbackMomentTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/FeedbackMomentTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/FeedbackTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/FeedbackTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/PlayerReportFixesTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/PlayerReportFixesTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WallMountReachTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WallMountReachTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1101Test.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1101Test.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1102bTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1102bTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1102Test.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1102Test.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1103Test.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1103Test.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1104bTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1104bTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1104Test.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1104Test.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1105Test.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1105Test.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1106bTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1106bTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1107bTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1107bTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1107Test.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1107Test.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1108Test.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1108Test.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1109Test.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1109Test.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1110Test.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1110Test.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1112Test.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1112Test.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1114Test.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1114Test.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1115Test.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1115Test.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1118Test.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1118Test.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1121AccessTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1121AccessTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1121AugTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1121AugTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1121BirdTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1121BirdTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1121CallsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1121CallsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1121DataTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1121DataTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1121FollowTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1121FollowTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1121GameTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1121GameTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1121ShipsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1121ShipsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1125Test.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1125Test.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1128Test.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1128Test.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1205Test_Bodies.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1205Test_Bodies.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1205Test_Contracts.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1205Test_Contracts.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1205Test_Items.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1205Test_Items.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1205Test_Npc.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1205Test_Npc.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1205Test_Ships.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1205Test_Ships.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1205Test_StorageUi.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1205Test_StorageUi.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1205Test_XenoVision.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1205Test_XenoVision.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1209Test_Ships.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1209Test_Ships.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1209WorldTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1209WorldTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1213ItemsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1213ItemsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1213Test_Bodies.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1213Test_Bodies.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1213WorldTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1213WorldTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1218EveningTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1218EveningTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1218FloorTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1218FloorTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1218LastTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1218LastTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1218NightTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1218NightTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1218Test.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1218Test.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1218Test_Bodies.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1218Test_Bodies.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1218Test_XenoCalls.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1218Test_XenoCalls.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1222ShipsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1222ShipsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1222SuggestionsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGFeedbackBatch1222SuggestionsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGGasTankLeakTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGGasTankLeakTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGGridGodModeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGGridGodModeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGHungerStateTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGHungerStateTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGPriedFirelockTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGPriedFirelockTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Feedback/WGTsfPayrollAccessTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Feedback/WGTsfPayrollAccessTest.cs)

### Unit tests

- [`Content.Tests/_WG/Feedback/FeedbackClientLogTest.cs`](../../../Content.Tests/_WG/Feedback/FeedbackClientLogTest.cs)
- [`Content.Tests/_WG/Feedback/FeedbackDraftTest.cs`](../../../Content.Tests/_WG/Feedback/FeedbackDraftTest.cs)
- [`Content.Tests/_WG/Feedback/FeedbackLogJsonTest.cs`](../../../Content.Tests/_WG/Feedback/FeedbackLogJsonTest.cs)
- [`Content.Tests/_WG/Feedback/FeedbackLogStoreTest.cs`](../../../Content.Tests/_WG/Feedback/FeedbackLogStoreTest.cs)
- [`Content.Tests/_WG/Feedback/FeedbackMomentsTest.cs`](../../../Content.Tests/_WG/Feedback/FeedbackMomentsTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Feedback/lathe_recipes.yml`](../../../Resources/Prototypes/_WG/Feedback/lathe_recipes.yml)
- [`Resources/Prototypes/_WG/Feedback/loadouts.yml`](../../../Resources/Prototypes/_WG/Feedback/loadouts.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Feedback/feedback.ftl`](../../../Resources/Locale/en-US/_WG/Feedback/feedback.ftl)
- [`Resources/Locale/en-US/_WG/Feedback/lathe-recipes.ftl`](../../../Resources/Locale/en-US/_WG/Feedback/lathe-recipes.ftl)

### Textures

- [`Resources/Textures/_WG/Feedback/attributions.yml`](../../../Resources/Textures/_WG/Feedback/attributions.yml)
- [`Resources/Textures/_WG/Feedback/bug.png`](../../../Resources/Textures/_WG/Feedback/bug.png)

## Non-modular edits

- [`Content.Client/Lobby/UI/LobbyGui.xaml`](../../../Content.Client/Lobby/UI/LobbyGui.xaml): big green bug report and suggestion entry
- [`Content.Client/Lobby/UI/LobbyGui.xaml.cs`](../../../Content.Client/Lobby/UI/LobbyGui.xaml.cs): bug report and suggestion entry in the lobby
- [`Content.Client/Options/UI/EscapeMenu.xaml`](../../../Content.Client/Options/UI/EscapeMenu.xaml): bug report and suggestion entry, green so players find it
- [`Content.Client/UserInterface/Systems/EscapeMenu/EscapeUIController.cs`](../../../Content.Client/UserInterface/Systems/EscapeMenu/EscapeUIController.cs)
  - bug report and suggestion entry in the game menu
  - offer the end of shift survey before leaving
  - offer the end of shift survey before quitting
- [`Content.Client/UserInterface/Systems/MenuBar/GameTopMenuBarUIController.cs`](../../../Content.Client/UserInterface/Systems/MenuBar/GameTopMenuBarUIController.cs): bug report button
- [`Content.Client/UserInterface/Systems/MenuBar/Widgets/GameTopMenuBar.xaml`](../../../Content.Client/UserInterface/Systems/MenuBar/Widgets/GameTopMenuBar.xaml): green bug report button beside ahelp
- [`Content.Server.Database/Model.cs`](../../../Content.Server.Database/Model.cs)
  - player bug reports and suggestions
  - counted by who sent it and when for the daily limit, and listed by status
  - player bug reports and suggestions, read by the SSymphony panel
- [`Content.Server/_NF/Bank/BankSystem.cs`](../../_NF/Bank/BankSystem.cs): the in-round creator shows the deposit; withdrawals are too frequent to push
- [`Content.Server/Content.Server.csproj`](../../Content.Server.csproj): a log handler keeps the latest warnings and errors for bug reports; the engine's interface takes Serilog's event
- [`Content.Server/Preferences/Managers/IServerPreferencesManager.cs`](../../Preferences/Managers/IServerPreferencesManager.cs): push a server-side change such as the bank balance to the client
- [`Content.Shared/Access/Systems/AccessReaderSystem.cs`](../../../Content.Shared/Access/Systems/AccessReaderSystem.cs): a vehicle opens doors for its rider, so the rider is the one logged
- [`Content.Shared/NightVision/SharedNightVisionSystem.cs`](../../../Content.Shared/NightVision/SharedNightVisionSystem.cs): clear the wearer's overlay, not the clothing's
- [`Resources/Prototypes/_HL/Body/Organs/synth.yml`](../../../Resources/Prototypes/_HL/Body/Organs/synth.yml): cryoxadone drains from a Synth like it does from a human
- [`Resources/Prototypes/_Mono/Catalogs/VendingMachines/Inventories/flatpackvendpremium.yml`](../../../Resources/Prototypes/_Mono/Catalogs/VendingMachines/Inventories/flatpackvendpremium.yml): heating for ships with cold-blooded crew
- [`Resources/Prototypes/_Mono/Entities/Objects/Economy/components.yml`](../../../Resources/Prototypes/_Mono/Entities/Objects/Economy/components.yml): the RPED leaves it out by name
- [`Resources/Prototypes/_Mono/Loadouts/TSFMC/universal_groups.yml`](../../../Resources/Prototypes/_Mono/Loadouts/TSFMC/universal_groups.yml)
  - for marines who need glasses
  - there is a choice now
  - for corpsmen who need glasses
- [`Resources/Prototypes/_Mono/Recipes/Lathes/Packs/ammo.yml`](../../../Resources/Prototypes/_Mono/Recipes/Lathes/Packs/ammo.yml): empty cases to keep weapons and ammunition in
- [`Resources/Prototypes/_Mono/tags.yml`](../../../Resources/Prototypes/_Mono/tags.yml): the RPED leaves it out by name
- [`Resources/Prototypes/_NF/Catalog/VendingMachines/Inventories/flatpackvend.yml`](../../../Resources/Prototypes/_NF/Catalog/VendingMachines/Inventories/flatpackvend.yml): heating for ships with cold-blooded crew
- [`Resources/Prototypes/_NF/Catalog/VendingMachines/Inventories/nfsddrobe.yml`](../../../Resources/Prototypes/_NF/Catalog/VendingMachines/Inventories/nfsddrobe.yml): the TSF utility cap was only in the hat loadout
- [`Resources/Prototypes/_NF/Entities/Objects/Specific/Research/rped.yml`](../../../Resources/Prototypes/_NF/Entities/Objects/Specific/Research/rped.yml)
  - also carries the trade goods machines are built with; its part swap skips them
  - industrial motors and basic components
- [`Resources/Prototypes/_NF/Entities/Structures/Machines/material_reclaimer.yml`](../../../Resources/Prototypes/_NF/Entities/Structures/Machines/material_reclaimer.yml): litter with no materials to give back
- [`Resources/Prototypes/_NF/Recipes/Lathes/Packs/Deprecated/engineering_techfab.yml`](../../../Resources/Prototypes/_NF/Recipes/Lathes/Packs/Deprecated/engineering_techfab.yml): fans were only sold, at a steep price
- [`Resources/Prototypes/_NF/Recipes/Lathes/Packs/Deprecated/service_techfab.yml`](../../../Resources/Prototypes/_NF/Recipes/Lathes/Packs/Deprecated/service_techfab.yml): clown basics
- [`Resources/Prototypes/Catalog/VendingMachines/Inventories/tankdispenser.yml`](../../../Resources/Prototypes/Catalog/VendingMachines/Inventories/tankdispenser.yml): unlimited, as the other vendors are; each was 10
- [`Resources/Prototypes/Catalog/VendingMachines/Inventories/theater.yml`](../../../Resources/Prototypes/Catalog/VendingMachines/Inventories/theater.yml): horns came only in clown bags, crates and loot
- [`Resources/Prototypes/Entities/Objects/Consumable/Smokeables/Cigarettes/cigarette.yml`](../../../Resources/Prototypes/Entities/Objects/Consumable/Smokeables/Cigarettes/cigarette.yml)
  - burns for about 7 and a half minutes, was 3
  - its 40 units already last 12 minutes, and slower would heal less
- [`Resources/Prototypes/Entities/Objects/Consumable/Smokeables/Cigars/cigar.yml`](../../../Resources/Prototypes/Entities/Objects/Consumable/Smokeables/Cigars/cigar.yml): burns for as long as a cigarette
- [`Resources/Prototypes/Roles/Jobs/Engineering/atmospheric_technician.yml`](../../../Resources/Prototypes/Roles/Jobs/Engineering/atmospheric_technician.yml): atmos techs can use air alarms
- [`Resources/ServerInfo/_FarHorizons/Guidebook/Engineering/NuclearReactor.md`](../../../Resources/ServerInfo/_FarHorizons/Guidebook/Engineering/NuclearReactor.md): bold was never closed and the colour closed twice, which broke the page

<!-- WOLFGATE-GENERATED END -->
