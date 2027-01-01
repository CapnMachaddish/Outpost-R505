## Window

wg-log-investigator-title = Log Investigator
wg-log-investigator-round = Round
wg-log-investigator-current = Current
wg-log-investigator-from = From
wg-log-investigator-to = to
wg-log-investigator-end = end
wg-log-investigator-time-tooltip = Round time as h:mm:ss, mm:ss or minutes. On the current round, -15 means 15 minutes ago.
wg-log-investigator-recent = Last { $minutes } min
wg-log-investigator-players = Players
wg-log-investigator-player-search = Find a player by account or character name (Enter adds the first)
wg-log-investigator-all-players = Only logs involving all of them
wg-log-investigator-all-players-tooltip = With two or more players, only logs that name every one of them. Encounter then counts only fights between them.
wg-log-investigator-entity = Entity { $id }
wg-log-investigator-entity-named = { $name } ({ $id })
wg-log-investigator-excluded = Not { $name }
wg-log-investigator-on-ship-chip = On { $name }
wg-log-investigator-unknown-player = Unknown player ({ $id }…)
wg-log-investigator-text = Text in the message (Enter searches)
wg-log-investigator-non-players = Include logs with no player
wg-log-investigator-oldest-first = Oldest first
wg-log-investigator-near = Only players near the picked log
wg-log-investigator-near-tooltip = Searches only the players who were within the radius of the picked log's position at its moment, placed between their position samples either side of it.
wg-log-investigator-near-none = Pick a log with a position first; combat, chat, pickups and a few other kinds record one.
wg-log-investigator-bad-time = Can't read the { $field } time "{ $text }". Use h:mm:ss, mm:ss, a number of minutes, or -15 for 15 minutes ago.
wg-log-investigator-ago-current = A time like -15 (minutes ago) only works on the current round.
wg-log-investigator-bad-damage = Can't read the minimum damage "{ $text }".
wg-log-investigator-no-types = Tick at least one category or type.
wg-log-investigator-more-filters = More filters
wg-log-investigator-role = Chosen players as
wg-log-investigator-role-any = Either side
wg-log-investigator-role-attacker = The one acting
wg-log-investigator-role-victim = The one acted on
wg-log-investigator-exclude-text = Leave out logs with this text
wg-log-investigator-prototype = Entity prototype, such as WeaponRifleAk
wg-log-investigator-prototype-tooltip = Only logs naming an entity of this prototype: a weapon, an item, a mob.
wg-log-investigator-min-damage = Least damage logged
wg-log-investigator-admin-involved = Only logs naming an admin
wg-log-investigator-categories = Categories
wg-log-investigator-type-search = Find a type
wg-log-investigator-search = Search
wg-log-investigator-search-stale = Search (filters changed)
wg-log-investigator-searching = Searching…
wg-log-investigator-reset = Reset
wg-log-investigator-reset-tooltip = Puts every filter back as the window opens, keeping the round, and searches.
wg-log-investigator-pop-out = Pop out
wg-log-investigator-pop-out-tooltip = Moves the investigator into a window of its own, outside the game window.
wg-log-investigator-find = Find in the loaded logs
wg-log-investigator-find-tooltip = Shows only the loaded logs with this text or type, without searching again.
wg-log-investigator-no-results = No logs match these filters.
wg-log-investigator-no-find = No loaded log has "{ $text }".
wg-log-investigator-collapse = Fold repeats
wg-log-investigator-live = Live
wg-log-investigator-live-tooltip = On this round's newest-first list with no end time, new logs keep coming in.
wg-log-investigator-new-logs = { $count ->
    [one] 1 new log
   *[other] { $count } new logs
} (show)
wg-log-investigator-many-new-logs = Many new logs came in: search again to see them
wg-log-investigator-more = Load more
wg-log-investigator-copy = Copy all
wg-log-investigator-copy-tooltip = Copies the loaded logs with ids, round and clock times, headed with the round and filters.
wg-log-investigator-copy-header = Round { $round } · { $filters } · copied { $time }
wg-log-investigator-copy-types = { $count } types
wg-log-investigator-copy-everything = all logs
wg-log-investigator-count = { $loaded } loaded of { $total }
wg-log-investigator-behind = (this round: the last few seconds may not be in yet)
wg-log-investigator-run = ×{ $count } over { $seconds }s:
wg-log-investigator-refold = ▾ fold these { $count }:
wg-log-investigator-pick-row = Pick a log to see who and what it names. Arrow keys step through the list; Escape or a second click lets go.
wg-log-investigator-detail-times = Log #{ $id } · { $utc } UTC · { $local } your time{ $ago ->
    [-1] {""}
    [0] {" "}· just now
   *[other] {" "}· { $ago } min ago
}
wg-log-investigator-context = Context
wg-log-investigator-context-tooltip = Every log in the minute either side of this one, from anyone. With "Only players near the picked log" ticked, only those near it.
wg-log-investigator-copy-row = Copy
wg-log-investigator-deselect = Let go
wg-log-investigator-deselect-tooltip = Unpicks the log, so new logs flow in again.
wg-log-investigator-admin = admin
wg-log-investigator-filter = Filter
wg-log-investigator-exclude = Leave out
wg-log-investigator-follow = Follow
wg-log-investigator-vv = Inspect
wg-log-investigator-nearby = Nearby
wg-log-investigator-timeline = Timeline
wg-log-investigator-timeline-tooltip = The chosen players' logs in phases, with where they were. With a log picked and no window, the 10 minutes either side of it.
wg-log-investigator-deaths = Deaths
wg-log-investigator-deaths-tooltip = Who killed the chosen player: each death, the hits in the minute before it, and what came after.
wg-log-investigator-ship = Ship
wg-log-investigator-on-ship = On ship
wg-log-investigator-grid-of = { $name }'s grid
wg-log-investigator-encounter = Encounter
wg-log-investigator-encounter-tooltip = The fights the chosen players were in: who struck first, who hit whom, deaths and their likely causes, ship fire and what was said.
wg-log-investigator-between = Between them
wg-log-investigator-between-tooltip = Encounter counting only fights where both sides are chosen players.
wg-log-investigator-between-need = Choose two or more players first.
wg-log-investigator-radius = Nearby radius (m)
wg-log-investigator-radius-tooltip = How far from a log's position Nearby, Encounter and "Only players near the picked log" look for players. Being on the same grid doesn't count on its own.
wg-log-investigator-report-filter = Filter the logs to these players
wg-log-investigator-report-building = Building the report…
wg-log-investigator-report-failed = The report failed: { $reason }
wg-log-investigator-copy-report = Copy
wg-log-investigator-line-logs = Shows the logs behind this line.
wg-log-investigator-note-line = (the logs behind a report line; Search runs your filters again)
wg-log-investigator-note-no-start = This round has no recorded start, so the time window was ignored.
wg-log-investigator-note-entities = Only the first { $count } entities were searched.
wg-log-investigator-note-nobody-near = Nobody was near the picked log at its moment.
wg-log-investigator-failed-generic = Something went wrong on the server; try again.
wg-log-investigator-failed-round = Round { $round } couldn't be loaded; pick a round again.
wg-log-investigator-failed-report-input = That report needs something the search doesn't have.
wg-log-investigator-prefill-named = { $name } (named in the ticket: "{ $said }")
wg-log-investigator-preset-all = All logs
wg-log-investigator-preset-none = None
wg-log-investigator-preset-combat = Combat
wg-log-investigator-preset-comms = Chat and comms
wg-log-investigator-preset-ships = Ships
wg-log-investigator-preset-economy = Economy
wg-log-investigator-preset-save = Save filters
wg-log-investigator-preset-save-tooltip = Saves the types, impacts, text and checkboxes as a button here, on this computer. Players aren't saved, as they change by round.
wg-log-investigator-preset-remove = Remove this saved set
wg-log-investigator-preset-default = Saved filters

## Categories

wg-log-category-combat = Combat
wg-log-category-chat = Chat and comms
wg-log-category-interaction = Interaction
wg-log-category-ships = Ships
wg-log-category-economy = Economy
wg-log-category-medical = Medical and hazards
wg-log-category-atmos = Atmos
wg-log-category-world = Construction and world
wg-log-category-round = Round and spawning
wg-log-category-admin = Admin
wg-log-category-wolfgate = Wolfgate actions

## Reports

wg-log-report-encounter-title = Encounter report
wg-log-report-timeline-title = Timeline of { $player }
wg-log-report-nearby-title = Who was within { $radius } m at { $time } (estimated from position samples)
wg-log-investigator-note-other-round = That log is from the round shown before; pick one from this round to search near it.
wg-log-investigator-impact-low = Low
wg-log-investigator-impact-medium = Medium
wg-log-investigator-impact-high = High
wg-log-investigator-impact-extreme = Extreme
wg-log-report-deaths-title = Deaths of { $player }
wg-log-report-ship-title = History of { $ship }
wg-log-report-covered = What this covers
wg-log-report-covered-players = Players: { $players }{ $between ->
    [true] {" "}(only fights between them)
   *[false] {""}
}
wg-log-report-covered-everyone = everyone
wg-log-report-covered-window = Window: { $from } to { $to }
wg-log-report-covered-start = the start
wg-log-report-covered-now = now
wg-log-report-covered-read = Logs read: { $rows }
wg-log-report-kind-combat = hits
wg-log-report-kind-guns = gunfire
wg-log-report-kind-states = state changes
wg-log-report-kind-chat = chat
wg-log-report-flags = Worth a second look
wg-log-report-flag-down = { $time }: { $attacker } hit { $victim } { $hits } times while they were { $state }.
wg-log-report-flag-spree = { $time }: { $attacker } hit { $victims } different players within { $minutes } minutes.
wg-log-report-flag-unprovoked = { $time }: { $attacker } opened on { $victim } with no hit or word from either of them in the { $minutes } minutes before.
wg-log-report-flag-not-buyer = { $gunner } fired this ship's guns but isn't on record as having bought it.
wg-log-report-fight-title = Fight { $number }: { $from }–{ $to } · { $sides }
wg-log-report-more-fights = { $count } more fights are left out; narrow the time window.
wg-log-report-first-strike-line = First: { $time } { $attacker } hit { $victim } with { $weapon }{ $sure ->
    [true] {""}
   *[false] {" "}(uncertain: a turret credited by timing, a beam or a blast)
}
wg-log-report-hits = Who hit whom
wg-log-report-hit-line = { $attacker } → { $victim }: { $hits } hits, { $damage } logged damage{ $unlogged ->
    [0] {""}
   *[other] {" "}(+{ $unlogged } with no damage logged)
} ({ $weapons }), { $first }–{ $last }{ $probably ->
    [true] {" "}· turret hits credited to its gunner by timing
   *[false] {""}
}
wg-log-report-no-hits = No player was hit in this window.
wg-log-report-via = { $gunner } (via { $gun })
wg-log-report-death-line = { $time }: { $victim } died. Likely causes, from logged hits in the minute before: { $causes }
wg-log-report-cause = { $attacker } ({ $hits } hits, { $damage } damage, last { $last })
wg-log-report-no-causes = none logged (the environment, a mob without logs, or something else)
wg-log-report-other-deaths = Other deaths
wg-log-report-hit-by-npc = Players hit by non-players
wg-log-report-npc = Players hitting non-players
wg-log-report-npc-line = { $attacker }: { $hits } hits on { $targets } targets
wg-log-report-guns = Ship weapons fired
wg-log-report-guns-line = { $gunner } fired { $ship }'s guns { $count } times, { $first }–{ $last }{ $hasTargets ->
    [true] {" "}· nearest ships: { $targets }
   *[false] {""}
}
wg-log-report-hull = Hits on the parties' ships
wg-log-report-hull-line = { $grid }: { $hits } hits, { $damage } logged damage, from { $from }, { $first }–{ $last }
wg-log-report-grid = grid { $id }
wg-log-report-space = open space
wg-log-report-chat-around = Said from 10 minutes before to 2 minutes after
wg-log-report-no-chat = Nothing was said by the parties, and no hails between their ships.
wg-log-report-mind-after = After the deaths
wg-log-report-deaths = Deaths
wg-log-report-no-deaths = No death of this player in the window.
wg-log-report-death-title = { $time }: { $victim } died
wg-log-report-death-after = { $count } logs of theirs in the 2 minutes after:
wg-log-report-ship-yard = Bought and sold
wg-log-report-ship-no-yard = No shipyard log names this ship in the window.
wg-log-report-ship-aboard = Who was aboard
wg-log-report-ship-aboard-line = { $name }: { $first }–{ $last } ({ $samples } samples)
wg-log-report-ship-nobody = Nobody was sampled aboard.
wg-log-report-ship-hits = What hit it
wg-log-report-ship-hit-line = { $attacker }: { $hits } hits, { $damage } logged damage, { $first }–{ $last }
wg-log-report-nearby = Nearby
wg-log-report-nearby-line = { $name }: { $distance } m at { $time }{ $sameGrid ->
    [true] , same grid
   *[false] {""}
}{ $alive ->
    [true] {""}
   *[false] , dead
}{ $spoke ->
    [true] , spoke
   *[false] {""}
}
wg-log-report-nobody-nearby = Nobody was sampled nearby. Positions are recorded every few seconds from when this feature went live; ghosts aren't counted.
wg-log-report-phases = Phases
wg-log-report-phase-title = { $from }–{ $to } · { $kinds }
wg-log-report-phase-where = At { $where }
wg-log-report-phase-moved = From { $from } to { $to }
wg-log-report-phase-shared = { $count } logs name both (show)
wg-log-report-phase-skipped = { $count } logs in the middle of this phase are left out (show)
wg-log-report-cut-title = Not every log was read
wg-log-report-cut = One kind of log passed { $rows } rows, so later ones are left out. Narrow the time window to see the whole of it.
wg-log-report-timeline-player = { $player }
wg-log-report-timeline-together = { $players } together
wg-log-report-timeline-more-title = More players
wg-log-report-timeline-more = { $count } more chosen players are left out; a timeline covers at most 5.
wg-log-report-timeline-cut = { $phases } more phases are left out; narrow the time window.
wg-log-report-no-logs = No logs for this player in the window.
wg-log-report-pick-player = Pick a player first.
wg-log-report-pick-ship = Pick a log on a ship and press Ship.

## Commands

cmd-wglogs-desc = Opens the log investigator, filled in.
cmd-wglogs-help = Usage: wglogs [round N] [player GUID-or-username]... [entity ID]... [text WORDS...]
cmd-wglogs-bad-arg = Can't read "{ $arg } { $value }".
cmd-wglogs-off = The log investigator is off (wg.admin_logs.investigator); use adminlogs.
cmd-wginvestigate-desc = Opens the log investigator on an ahelp ticket, with its encounter report.
cmd-wginvestigate-help = Usage: wginvestigate TICKETKEY (the ticket panel's Investigate button runs this)
cmd-wginvestigate-no-ticket = No ticket with that key this round.

## Case files

wg-log-investigator-case-file = Case file
wg-log-investigator-case-file-tooltip = Shows the case file column, where logs and reports collect as evidence.
wg-log-investigator-add-log = Add log to case
wg-log-investigator-add-log-tooltip = Adds the picked log to the open case file.
wg-log-investigator-add-report = Add to case
wg-log-investigator-add-report-tooltip = Adds this report to the open case file, a section to an entry.
wg-log-investigator-add-no-case = Open or start a case file of this round first (Case file).
wg-log-investigator-impact-tooltip = With all shown, a click shows only this impact. Then clicks add or remove impacts; the list updates at once.
