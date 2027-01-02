# The Wolfden panel, the staff's window in the game. What it shares with the staff's pages is in boards.ftl.

## Ways in
cmd-wolfden-desc = Opens the Wolfden panel: every zone, everybody who is on, and how the server is. With nothing named it starts on the zone you are in.
cmd-wolfden-help = Usage: { $command } [here | hub | people | server | start of a zone's id]
cmd-wolfden-hint = [here | hub | people | server | zone id]
cmd-wolfden-no-zone = There is no one zone for "{ $zone }".
wg-den-panel-button = Wolfden
wg-den-panel-verb = Wolfden
wg-den-panel-verb-message = Open the Wolfden panel on { $zone }.

## Window
wg-den-panel-title = Wolfden
wg-den-panel-loading = Loading...
wg-den-panel-off = This server has no Wolfden. Both wg.shards.enabled and wg.den.enabled have to be on.
wg-den-panel-page-zones = Zones
wg-den-panel-page-people = People
wg-den-panel-page-server = Server
wg-den-panel-count = { $shown } of { $total }
wg-den-panel-needs-flag = Needs the { $flag } permission.
wg-den-panel-pick-player = Pick a Player
wg-den-panel-pick-first = Pick a player first.
wg-den-panel-none = None
wg-den-panel-never = Never

## Times
wg-den-panel-ago = { $time } UTC, { $ago } ago
wg-den-panel-due-in = { $time } UTC, in { $left }
wg-den-panel-due-now = The next time somebody comes home
wg-den-panel-span-minutes = { $count } min
wg-den-panel-span-hours = { $count } h
wg-den-panel-span-days = { $count ->
    [one] 1 day
   *[other] { $count } days
}

## Zones
wg-den-zone-next-hub = Next Hub
wg-den-zone-old-hub = Last Hub
wg-den-kind-wgshardhome = Home
wg-den-kind-wgshardwild = Asclepiu Wilds
wg-den-kind-wgshardwildsilva = Silva Wilds
wg-den-kind-wgshardwildmerak = Merak Wilds
wg-den-kind-wgshardwildamoena = Amoena Wilds
wg-den-kind-wgshardwildvestigia = Vestigia Wilds
wg-den-kind-wgsharddeep = Deep Asclepiu Wilds
wg-den-kind-wgsharddeepsilva = Deep Silva Wilds
wg-den-kind-wgsharddeepmerak = Deep Merak Wilds
wg-den-kind-wgsharddeepamoena = Deep Amoena Wilds
wg-den-kind-wgsharddeepvestigia = Deep Vestigia Wilds
wg-den-kind-wgshardlandingasclepiu = Asclepiu Landing
wg-den-kind-wgshardlandingmerak = Merak Landing
wg-den-kind-wgshardasclepiu = Asclepiu
wg-den-kind-wgsharddenhub = Hub
wg-den-panel-state-asleep = Asleep
wg-den-panel-state-queued = Waiting
wg-den-panel-state-building = Being Built
wg-den-panel-state-awake = Awake
wg-den-panel-state-saving = Being Saved
wg-den-panel-state-goingtosleep = Going to Sleep
wg-den-panel-state-goingaway = Being Deleted
wg-den-panel-search-zones = Search names, owners or IDs...
wg-den-panel-no-zones = No zone fits that.
wg-den-panel-pick-zone = Pick a zone from the list.
wg-den-panel-filter-all = All Zones
wg-den-panel-filter-homes = Homes
wg-den-panel-filter-wild = Wild Zones
wg-den-panel-filter-awake = Awake
wg-den-panel-filter-asleep = Asleep
wg-den-panel-filter-people = With Players
wg-den-panel-filter-faults = With a Fault
wg-den-panel-sort-kind = By Kind
wg-den-panel-sort-name = By Name
wg-den-panel-sort-owner = By Owner
wg-den-panel-sort-people = Most Players
wg-den-panel-sort-visited = Last Visited
wg-den-panel-nobody = Nobody there
wg-den-panel-here = { $count } here
wg-den-panel-asleep = { $count } asleep
wg-den-panel-here-and-asleep = { $count } here, { $asleep } asleep
wg-den-panel-row-shared = { $owner }'s, { $people }
wg-den-panel-row-tooltip = { $name }
    Last visit: { $visited }
wg-den-panel-row-fault = Something went wrong with it last time.
wg-den-panel-summary = { $kind } | { $people } | Saved: { $saved }
wg-den-panel-jump = Jump There
wg-den-panel-jump-tooltip = Puts you into this zone.

## Overview
wg-den-panel-tab-overview = Overview
wg-den-panel-zone = Zone
wg-den-panel-wake = Wake
wg-den-panel-wake-help = Loads it from disk. With nobody in it, it goes back to sleep by itself.
wg-den-panel-sleep = Put to Sleep
wg-den-panel-sleep-help = Saves it and takes it out of memory. It wakes when somebody wants in.
wg-den-panel-save = Save Now
wg-den-panel-save-help = It stands still for a few seconds while it is saved.
wg-den-panel-line-state = State
wg-den-panel-line-kind = Kind
wg-den-panel-line-saved = Last Save
wg-den-panel-line-size = Size
wg-den-panel-size = { $size } tiles across, { $things } things when it was last saved
wg-den-panel-size-unsaved = { $size } tiles across
wg-den-panel-line-seed = Made from Number
wg-den-panel-line-id = ID
wg-den-panel-line-fault = Last Fault
wg-den-panel-who = Who Is There
wg-den-panel-occupant = { $player }
wg-den-panel-occupant-asleep = { $player }, not on the server
wg-den-panel-unknown-player = A player who is not on the server
wg-den-panel-more = and { $count } more
wg-den-panel-costs = What It Cost
wg-den-panel-costs-help = The last time each was done. The work is spread over many ticks, and the longest is the most one of them had to wait.
wg-den-panel-cost-0 = Making It
wg-den-panel-cost-1 = Saving
wg-den-panel-cost-2 = Loading
wg-den-panel-cost-3 = Clearing Away
wg-den-panel-cost = { $ms } ms over { $ticks } ticks, longest { $longest } ms, { $mb } MB of memory
wg-den-panel-no-costs = Nothing since the server started

## Home
wg-den-panel-line-sort = Sort
wg-den-panel-own-home = Own Home
wg-den-panel-shared-home = Shared Home
wg-den-panel-line-code = Code
wg-den-panel-set-door = Set Door
wg-den-panel-type-name = Type another name first.
wg-den-panel-door-same = The door is set to that already.
wg-den-panel-door-closed = Nobody can be invited while the door is closed.
wg-den-panel-no-code = The door asks for no code.
wg-den-panel-owner = { $name }, owner
wg-den-panel-take-back-warning = The invitation is gone. They can be invited again.
wg-den-panel-give-help = To somebody who is on the server. Somebody who lives there can have it by Hand Over, also while they are away.

## Land
wg-den-panel-line-shape = Shape
wg-den-panel-line-resets = Times Made Anew
wg-den-panel-line-season = Season
wg-den-panel-anew-help = The land around the core is made anew the next time somebody comes home and nobody is there. They choose its shape. The core of 36 by 36 tiles stays.
wg-den-panel-any-form = Any Form
wg-den-panel-any-folk = Any Crowd
wg-den-panel-number-hint = Number (empty: any)
wg-den-panel-number-help = The number has to be a whole one from 1 on, or empty.
wg-den-panel-building-already = Another hub is being built already.
wg-den-panel-previewed = This is what it would look like. Build Another builds just this one while the fields stay as they are.

## The stone
wg-den-panel-line-mood = Mood
wg-den-panel-line-wear = Harm This Season
wg-den-panel-cause-hint = Cause
wg-den-panel-stir-minutes-hint = Minutes (empty: until calmed)
wg-den-panel-no-causes = Nothing stirs it.
wg-den-panel-until-calmed = until calmed
wg-den-panel-cause-line = { $cause }, strength { $strength }, { $left }
wg-den-panel-type-cause = Type a cause first.
wg-den-panel-strength-help = The strength has to be a number from 0.1 to 10.
wg-den-panel-minutes-help = The minutes have to be a number, or empty.

## Events
wg-den-panel-by-itself = By Itself
wg-den-panel-event-choice = { $event } ({ $tone })
wg-den-panel-nothing-by-itself = Nothing is due
wg-den-panel-nothing-fits = Nothing now
wg-den-panel-end-events = End Events
wg-den-panel-end-events-help = What came with events goes once nobody is near. Weather stays; set it below.
wg-den-panel-begin = Begin
wg-den-panel-begin-help = Now, or after some minutes. For a dangerous one everybody there is asked first. What is planned is forgotten when the server restarts.
wg-den-panel-after-hint = Minutes from now (empty: now)
wg-den-panel-event-minutes-help = The minutes have to be a number up to 1440.
wg-den-panel-nothing-planned = Nothing is planned.
wg-den-panel-planned-line = { $event }, { $where }, in { $minutes } min
wg-den-panel-planned-missed = { $event }, { $where }: it could not begin
wg-den-panel-say = Say It
wg-den-panel-type-words = Type something first.
wg-den-panel-set-weather = Set Weather
wg-den-panel-clear-weather = None
wg-den-panel-nobody-there = Nobody is there.

## Danger
wg-den-panel-tab-danger = Danger
wg-den-panel-there = Now: { $people }
wg-den-panel-empty = Send Everyone to the Hub
wg-den-panel-empty-help = A zone can only be deleted with nobody in it, and those who sleep there count.
wg-den-panel-empty-warning = Everybody in this zone is taken to the hub, asleep or not.
wg-den-panel-older = Go Back to an Older File
wg-den-panel-show-files = Show Files
wg-den-panel-older-help = Only while the zone is asleep. The name of a file says when it was written, in UTC.
wg-den-panel-no-files = It was never saved.
wg-den-panel-file-used = { $file } (in use)
wg-den-panel-rewind = Go Back
wg-den-panel-rewind-warning = What happened there since is gone, and whatever left the zone since then exists twice.
wg-den-panel-delete = Delete
wg-den-panel-delete-help = Gates that led to it lead somewhere new.
wg-den-panel-delete-warning = The zone and everything in it are gone for good.

## People
wg-den-panel-search-people = Search players, characters or zones...
wg-den-panel-no-people = Nobody fits that.
wg-den-panel-pick-person = Pick a player from the list.
wg-den-panel-row-person = { $player } | { $zone }
wg-den-panel-body-ghost = Ghost
wg-den-panel-body-none = No Body
wg-den-panel-person-where = Where They Are
wg-den-panel-player-panel = Player Panel
wg-den-panel-open-zone = Show Zone
wg-den-panel-open-home = Show Home
wg-den-panel-open-shared = Show Shared Home
wg-den-panel-take = Take Them Somewhere
wg-den-panel-take-help = With what they carry, pull and sit in.
wg-den-panel-to-home = To Their Home
wg-den-panel-to-player = To This Player
wg-den-panel-make-home = Make a Home
wg-den-panel-make-home-help = For somebody who has none of their own. Otherwise it is made when they first walk up to the edge of the hub.

## Server
wg-den-panel-load = Load Control
wg-den-panel-line-step = Held Back
wg-den-panel-line-own = By This Server
wg-den-panel-line-asked = By the Web Panel
wg-den-panel-line-tick = Work in a Tick
wg-den-panel-line-memory = Free Memory
wg-den-panel-step-0 = Nothing
wg-den-panel-step-1 = New Homes
wg-den-panel-step-2 = New Wild Zones
wg-den-panel-step-3 = Empty Zones Leave Soon
wg-den-panel-step-4 = Animals and Events
wg-den-panel-ms = { $ms } ms
wg-den-panel-ms-strain = { $ms } ms, { $strain } of them made up by staff
wg-den-panel-gb = { $gb } GB
wg-den-panel-unknown-yet = Not known yet
wg-den-panel-steps = Limits
wg-den-panel-steps-help = From what on each is held back, with those above it. They are set with the dials.
wg-den-panel-limit-both = { $ms } ms in a tick, or { $gb } GB left
wg-den-panel-limit-ms = { $ms } ms in a tick
wg-den-panel-limit-gb = { $gb } GB left
wg-den-panel-limit-off = Off
wg-den-panel-limit-now = { $limit } (held back now)
wg-den-panel-settings-help = How often things happen without anybody doing them.
wg-den-panel-line-ready = State
wg-den-panel-ready = Ready
wg-den-panel-not-ready = Not ready yet
wg-den-panel-line-busy = In Between
wg-den-panel-line-empty = Empty Zones Sleep
wg-den-panel-line-save = Zones Are Saved
wg-den-panel-line-event = Something Happens
wg-den-panel-line-land = Homes Get New Land
wg-den-panel-after-seconds = After { $count } s
wg-den-panel-every-minutes = Every { $count } min
wg-den-panel-about-minutes = About every { $count } min
wg-den-panel-after-hours = After { $count } h
wg-den-panel-everywhere = What you begin, say or set here counts for every zone somebody is in. For one zone, use its Events tab.
wg-den-panel-no-keepers = This hub has no shops of its own.
wg-den-panel-keeper = { $name } | { $sorts } sorts, { $goods } goods
wg-den-panel-keeper-wants = Still buys: { $wants }
wg-den-panel-open-shelves = Shelves
wg-den-panel-close-shelves = Close Shelves
wg-den-panel-goods = { $left } left, { $price } thlr each

## The Player Panel's tab
wg-den-section = Wolfden
wg-den-panel-asleep-in = Asleep In
wg-den-panel-line-role = There As
wg-den-panel-lives-there = Lives There

## What came of it
wg-den-panel-unknown = That can't be done.
wg-den-panel-no-permission = You don't have the permission for that.
wg-den-panel-unconfirmed = That has to be confirmed first.
wg-den-panel-gone = That zone is gone.
wg-den-panel-bad-value = One of the values doesn't fit.
wg-den-panel-error = Something went wrong. The server log has more.
wg-den-panel-not-asleep = Only a zone that is asleep can be woken.
wg-den-panel-not-awake = The zone isn't awake, or it is being saved.
wg-den-panel-woken = It is being woken.
wg-den-panel-sleeps = It is being put to sleep.
wg-den-panel-sleep-refused = Somebody is in it, or it can't go to sleep now.
wg-den-panel-hub-stays = A hub stays awake. Only the people in it are saved.
wg-den-panel-saves = It is being saved.
wg-den-panel-save-refused = It can't be saved now. It isn't awake, or something is being done to it.
wg-den-panel-empty-refused = Only a zone that is awake can be emptied, and not the hub.
wg-den-panel-emptied = { $left ->
    [0] { $count } taken to the hub.
   *[other] { $count } taken to the hub, and { $left } could not go. Try again in a moment.
}
wg-den-panel-rewound = It goes back to { $file }.
wg-den-panel-rewind-refused = Only a zone that is asleep can go back, and only to another file of its own.
wg-den-panel-delete-hub = The hub can't be deleted. Build another in its place on the Land tab.
wg-den-panel-deleted = It is being deleted.
wg-den-panel-given = The home is { $player }'s now.
wg-den-panel-new-land-due = New land is made the next time somebody comes home.
wg-den-panel-new-land-refused = There is nothing to make anew, or new land is turned off on this server.
wg-den-panel-ended = { $count ->
    [one] 1 thing goes once nobody is near.
   *[other] { $count } things go once nobody is near.
}
wg-den-panel-nothing-to-end = Nothing from an event is there.
wg-den-panel-home-changed = The home is changed.
wg-den-panel-home-refused = That can't be changed about this home now.
wg-den-panel-no-own-body = You have no body or ghost to put there.
wg-den-panel-jumped = You are in { $zone }.
wg-den-panel-no-cause = There is no such cause any more.
wg-den-panel-forgotten = It is off the plan.
wg-den-panel-event-gone = That isn't planned any more.
wg-den-panel-player-gone = That player isn't on the server any more.
wg-den-panel-no-body = They have no body in the world now.
wg-den-panel-no-home = They have no home yet.
wg-den-panel-has-home = They have a home of their own already.
wg-den-panel-home-made = A home for { $player } is being made.
wg-den-panel-no-new-homes = No new homes can be made now. The server holds them back, or it isn't ready.
wg-den-panel-taken = { $player } is there now.
wg-den-panel-keeper-gone = That shopkeeper is gone.
wg-den-panel-buys-nothing = This shopkeeper buys nothing.
wg-den-panel-nowhere = There is no such zone for them.
wg-den-panel-opened = The Wolfden panel is open on { $zone }.
