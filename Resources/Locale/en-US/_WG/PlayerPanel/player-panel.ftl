# The Player Panel, staff's window for one player at a time

## Opening it
wg-player-panel-verb = Player Panel
wg-player-panel-command-hint-tab = [tab]

## Window
wg-player-panel-title = Player Panel
wg-player-panel-nobody = Pick a player from the list.
wg-player-panel-ready = Pick a player from the list, or right-click one and choose Player Panel.
wg-player-panel-no-picture = No Body
wg-player-panel-copy = Copy the username
wg-player-panel-pin = Pin this player to the top of the list
wg-player-panel-unpin = Take this player off the top of the list
wg-player-panel-refresh = Load this tab again
wg-player-panel-loading = Loading...
wg-player-panel-open-round = In the Round
wg-player-panel-open-left = In the Round, Player Disconnected
wg-player-panel-open-saved = Saved Character
wg-player-panel-open-none = Not in the Round
wg-player-panel-needs-flag = Needs the { $flag } permission.
wg-player-panel-blocked-round = This needs a character in the round.
wg-player-panel-blocked-saved = This doesn't work on a saved character.

## Player list
wg-player-panel-list-search = Name, job or ship
wg-player-panel-list-search-tooltip = Finds players by character, username, job or ship.
wg-player-panel-list-pinned = Pinned
wg-player-panel-list-recent = Recent
wg-player-panel-list-players = Players
wg-player-panel-list-count = { $shown } of { $total } players
wg-player-panel-list-aboard = Aboard { $ship }
wg-player-panel-filter-hurt = Hurt
wg-player-panel-filter-new = New
wg-player-panel-filter-antagonist = Antags
wg-player-panel-filter-disconnected = Left
wg-player-panel-filter-ticket = Tickets
wg-player-panel-filter-ticket-tooltip = Players with an open ticket.
wg-player-panel-filter-hurt-tooltip = Players who are hurt, critical or dead.
wg-player-panel-filter-new-tooltip = Players who are new to the server.
wg-player-panel-filter-antagonist-tooltip = Antagonists.
wg-player-panel-filter-disconnected-tooltip = Players who disconnected and left a body.
wg-player-panel-list-none = Nobody matches.
wg-player-panel-flag-new = New player
wg-player-panel-flag-antagonist = Antagonist
wg-player-panel-flag-disconnected = Disconnected
wg-player-panel-flag-ticket = Open ticket
wg-player-panel-flag-handover = Handover note

## States
wg-player-panel-state-none = No Body
wg-player-panel-state-ghost = Ghost
wg-player-panel-state-alive = Alive
wg-player-panel-state-hurt = Hurt
wg-player-panel-state-critical = Critical
wg-player-panel-state-dead = Dead
wg-player-panel-state-left = Left
wg-player-panel-condition-functional = Well
wg-player-panel-condition-wounded = Wounded
wg-player-panel-condition-severe = Badly wounded
wg-player-panel-condition-downed = Downed
wg-player-panel-condition-knockedout = Knocked out
wg-player-panel-condition-incapacitated = Unconscious
wg-player-panel-condition-dying = Dying
wg-player-panel-condition-rebooting = Rebooting
wg-player-panel-condition-offline = Shut down
wg-player-panel-condition-dead = Dead

## Header and Quick Actions
wg-player-panel-heading-quick = Quick Actions
wg-player-panel-quick-you = You
wg-player-panel-quick-player = Player
wg-player-panel-quick-pinned = Pinned Tools
wg-player-panel-pinned-empty = Pin tools on the Tools tab to keep them here.
wg-player-panel-pinned-open = Open Tools, where your pinned tools come first.
wg-player-panel-frozen = Frozen
wg-player-panel-section-header = Player
wg-player-panel-ping = { $ping } ms
wg-player-panel-connected = on for { $minutes ->
    [one] 1 minute
   *[other] { $minutes } minutes
}
wg-player-panel-idle = { $minutes ->
    [0] active now
    [one] idle for 1 minute
   *[other] idle for { $minutes } minutes
}
wg-player-panel-go-to = Go To
wg-player-panel-bring = Bring
wg-player-panel-follow = Follow
wg-player-panel-freeze = Freeze
wg-player-panel-unfreeze = Unfreeze
wg-player-panel-ahelp = AHelp
wg-player-panel-second-chance = Second Chance
wg-player-panel-second-chance-tooltip = Asks the player whether they want to come back. A yes puts them in their body, fully healed.
wg-player-panel-inspect = Inspect

## Overview
wg-player-panel-section-overview = Overview
wg-player-panel-heading-account = Account
wg-player-panel-heading-character = Character
wg-player-panel-heading-heals = Full Heals
wg-player-panel-rejuvenate = Rejuvenate
wg-player-panel-second-chance-line = Asks the player, puts them back in their body, then heals.
wg-player-panel-rejuvenate-line = Heals the body as it stands and asks nobody.
wg-player-panel-heals-both = Both cure everything and regrow lost limbs and organs. A lost augment comes back as the natural part.
wg-player-panel-heading-on-file = On File
wg-player-panel-no-problems = Nothing needs attention.
wg-player-panel-open-ticket = Open Ticket
wg-player-panel-open-tab = Open
wg-player-panel-online = Connected
wg-player-panel-offline = Disconnected
wg-player-panel-hours = { $hours } h
wg-player-panel-line-username = Username
wg-player-panel-line-connection = Connection
wg-player-panel-line-playtime = Playtime
wg-player-panel-line-notes = Notes
wg-player-panel-line-bans = Bans
wg-player-panel-line-shared = Shared Connections
wg-player-panel-line-name = Name
wg-player-panel-line-species = Species
wg-player-panel-line-job = Job
wg-player-panel-line-company = Company
wg-player-panel-line-aboard = Aboard
wg-player-panel-line-state = State
wg-player-panel-state-detail = { $state } ({ $detail })
wg-player-panel-line-balance = Balance
wg-player-panel-line-antagonist = Antagonist
wg-player-panel-problem-condition = { $condition }, blood at { $blood }%
wg-player-panel-problem-state = State: { $state }
wg-player-panel-problem-ticket = { $number ->
    [0] Open ticket
   *[other] Open ticket #{ $number }
}
wg-player-panel-problem-handover = Handover note from { $by }: { $text }
wg-player-panel-problem-bans = { $count ->
    [one] 1 running ban
   *[other] { $count } running bans
}
wg-player-panel-problem-role-bans = { $count ->
    [one] 1 running role ban
   *[other] { $count } running role bans
}
wg-player-panel-problem-notes = { $count ->
    [one] 1 note in the last two weeks
   *[other] { $count } notes in the last two weeks
}
wg-player-panel-problem-left = Not connected.
wg-player-panel-problem-left-body = Disconnected. The body is still in the round.

## This Round
wg-player-panel-section-round = This Round
wg-player-panel-heading-timeline = Timeline
wg-player-panel-timeline-all = Show All { $count }
wg-player-panel-timeline-latest = Show Latest 8
wg-player-panel-timeline-none = Nothing has happened to them this round.
wg-player-panel-caption-round-time = Round Time
wg-player-panel-heading-logs = Latest Log Entries
wg-player-panel-caption-clock = Clock
wg-player-panel-logs-not-loaded = Not loaded yet. Load Latest reads up to 50 entries of this round.
wg-player-panel-logs-none = No log entries this round.
wg-player-panel-load-logs = Load Latest
wg-player-panel-open-logs = Open Full Search

## Record
wg-player-panel-section-record = Record
wg-player-panel-heading-handover = Handover Note
wg-player-panel-heading-notes = Notes
wg-player-panel-heading-bans = Bans
wg-player-panel-heading-role-bans = Role Bans
wg-player-panel-heading-whitelists = Whitelists
wg-player-panel-heading-playtime = Playtime
wg-player-panel-handover-note = Other staff see it here, on Overview and in the list until the round ends.
wg-player-panel-handover-placeholder = What the next one should know
wg-player-panel-handover-by = Written by { $by }.
wg-player-panel-set-handover = Save Note
wg-player-panel-open-notes = Open Notes
wg-player-panel-open-bans = Open Bans
wg-player-panel-ban = Ban
wg-player-panel-kick = Kick
wg-player-panel-heading-session = Session
wg-player-panel-kick-line = Disconnects them at once. They can join again.
wg-player-panel-kick-offline = They aren't connected.
wg-player-panel-kick-warning = They are disconnected at once. They can join again.
wg-player-panel-kicked = You were kicked by an admin.
wg-player-panel-open-whitelists = Role Whitelists
wg-player-panel-add-whitelist = Whitelist for All
wg-player-panel-remove-whitelist = Remove Whitelist
wg-player-panel-line-whitelist = All Roles
wg-player-panel-line-role-whitelists = Single Roles
wg-player-panel-playtime-overall = Overall
wg-player-panel-role-ban = { $roles }: { $reason }
wg-player-panel-entry-by = { $text } ({ $by })
wg-player-panel-entry-over = Over: { $text }
wg-player-panel-more = and { $count } older
wg-player-panel-none = None.
wg-player-panel-hidden = Your permissions don't cover this.
wg-player-panel-yes = Yes
wg-player-panel-no = No
wg-player-panel-moment-staff = { $staff }: { $action }
wg-player-panel-moment-joined-line = Joined the server
wg-player-panel-moment-left-line = Disconnected
wg-player-panel-moment-spawned-line = Spawned as { $text }
wg-player-panel-moment-died-line = Died
wg-player-panel-moment-revived-line = Revived
wg-player-panel-moment-ship-line = Went aboard { $text }
wg-player-panel-moment-staff-line = { $text }

## Tools
wg-player-panel-section-tools = Tools
wg-player-panel-use-tool = Use
wg-player-panel-tools-search = Search tools, tricks and smites
wg-player-panel-tools-pin = Pin to Quick Actions
wg-player-panel-tools-unpin = Take off Quick Actions
wg-player-panel-heading-all-tools = All Tools
wg-player-panel-heading-pinned-tools = Pinned
wg-player-panel-tools-count = { $shown } of { $total }
wg-player-panel-tools-nothing = No tool matches.
wg-player-panel-tools-no-body = The tools act through your own body or ghost, and you have neither.
wg-player-panel-tool-warning = { $tool } can hurt the player or remove them from the round, and it can't be undone.

## Results
wg-player-panel-result-no-permission = You don't have the permission for that.
wg-player-panel-result-unknown = The panel doesn't know that action.
wg-player-panel-result-unconfirmed = That needs a second press.
wg-player-panel-result-moved-on = The panel is on another player by now. Nothing was done.
wg-player-panel-result-nobody = Nobody by that account has been seen.
wg-player-panel-result-error = { $what } went wrong. The server log has the details.
wg-player-panel-result-no-body = You need a body or a ghost for that.
wg-player-panel-result-no-tool = That tool doesn't work on them any more.
wg-player-panel-result-used = { $tool } used on { $player }.
wg-player-panel-result-went = You are at { $player }.
wg-player-panel-result-brought = { $player } is with you.
wg-player-panel-result-following = Following { $player }.
wg-player-panel-result-frozen = { $player } is frozen.
wg-player-panel-result-unfrozen = { $player } can move again.
wg-player-panel-result-ahelp = AHelp opened for { $player }.
wg-player-panel-result-inspecting = Inspecting { $player }.
wg-player-panel-result-rejuvenated = { $player } is fully healed.
wg-player-panel-result-opened-notes = Notes on { $player } opened.
wg-player-panel-result-opened-bans = Bans of { $player } opened.
wg-player-panel-result-opened-ban = Ban window opened for { $player }.
wg-player-panel-result-opened-whitelists = Role whitelists of { $player } opened.
wg-player-panel-result-loaded-logs = Latest logs of { $player } from this round loaded.
wg-player-panel-result-opened-logs = Logs of { $player } opened.
wg-player-panel-result-not-online = { $player } isn't connected.
wg-player-panel-result-kicked = { $player } was kicked.
wg-player-panel-result-handover = Handover note on { $player } saved.
wg-player-panel-result-handover-gone = Handover note on { $player } removed.
wg-player-panel-result-whitelisted = { $player } is whitelisted for every role.
wg-player-panel-result-unwhitelisted = { $player } isn't whitelisted for every role any more.
wg-player-panel-result-whitelist-failed = The whitelist of { $player } couldn't be saved.
wg-player-panel-result-whitelisted-already = { $player } is whitelisted for every role already.
wg-player-panel-result-whitelisted-not = { $player } isn't whitelisted for every role.
