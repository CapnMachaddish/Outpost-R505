## The admin contracts window (Admin > Wolfgate > Contracts) and its console commands.

wg-contract-admin-title = Contracts
wg-contract-admin-tab-characters = Characters
wg-contract-admin-tab-board = Board
wg-contract-admin-tab-sector = Sector events
wg-contract-admin-search-characters = Search characters or players
wg-contract-admin-search-templates = Search by name, contractor, kind or id
wg-contract-admin-no-characters = No characters in the round.
wg-contract-admin-character-entry = {$character} ({$player})
wg-contract-admin-character-entry-away = {$character} ({$player}, away)
wg-contract-admin-pick = Pick a character on the left.
wg-contract-admin-pick-character = Pick a character first.
wg-contract-admin-bad-number = Type a whole number first.
wg-contract-admin-header = {$character}, played by {$player}. Owed {$owed} thalers.
wg-contract-admin-header-loading = {$character}, played by {$player}. Their stored standing is still loading.
wg-contract-admin-live = Live: {$contracts}
wg-contract-admin-live-none = No live contracts.
wg-contract-admin-contractor = Contractor
wg-contract-admin-favours = Favours
wg-contract-admin-story = Story
wg-contract-admin-set = Set
wg-contract-admin-add = Add
wg-contract-admin-set-favours = Set favours
wg-contract-admin-set-chapters = Set chapters done
wg-contract-admin-story-hint = Chapters done: 0 starts a story over, or grants an admin's story. The story's length finishes it.
wg-contract-admin-story-admin = {$name} (admin)
wg-contract-admin-standing = Standing
wg-contract-admin-stories = Stories
wg-contract-admin-col-contractor = Contractor
wg-contract-admin-col-points = Points
wg-contract-admin-col-rank = Rank
wg-contract-admin-col-favours = Favours
wg-contract-admin-col-streak = In a row
wg-contract-admin-standing-none = Neutral with everyone.
wg-contract-admin-stories-none = No stories started.
wg-contract-admin-story-entry = {$name}: {$done} of {$count} chapters
wg-contract-admin-templates = Templates
wg-contract-admin-reserve = Keep it for the character picked on the Characters tab
wg-contract-admin-custom = Your own offer
wg-contract-admin-custom-help = Write your own title, briefing, pay or time, then press Post on the template whose work it runs. Leave a field blank to keep the template's.
wg-contract-admin-custom-title = Title
wg-contract-admin-custom-briefing = Briefing
wg-contract-admin-custom-pay = Pay
wg-contract-admin-custom-minutes = Minutes
wg-contract-admin-custom-copies = Copies
wg-contract-admin-custom-clear = Clear
wg-contract-admin-posted = Posted {$count ->
    [one] #{$id}
   *[other] {$count} copies from #{$id}
}: "{$title}", {$reward} thalers.
wg-contract-admin-lookup = Look up someone not in the round
wg-contract-admin-lookup-player = Player
wg-contract-admin-lookup-character = Character name
wg-contract-admin-lookup-button = Look up
wg-contract-admin-lookup-needs = Give a player and a character name to look up.
wg-contract-admin-lookup-done = {$character} is on the list, read from the database.
wg-contract-admin-lookup-failed = Could not read {$character} from the database. See the server log.
wg-contract-admin-forget = Take off the list
wg-contract-admin-header-away = {$character}, played by {$player}, not in the round. Changes are stored at once.
wg-contract-admin-template-entry = T{$tier} {$title} ({$kind})
wg-contract-admin-more-templates = More match. Narrow the search to see them.
wg-contract-admin-post = Post
wg-contract-admin-on-board = On the board
wg-contract-admin-board-empty = Nothing on the board.
wg-contract-admin-offer-entry = #{$id} {$status}: {$title}, {$reward} th
wg-contract-admin-offer-entry-held = #{$id} {$status}: {$title}, {$reward} th, {$holder}
wg-contract-admin-withdraw = Take down
wg-contract-admin-shift = This shift
wg-contract-admin-shift-now = Short of hands: {$short}. Sale day: {$sale}.
wg-contract-admin-none = nobody
wg-contract-admin-short-handed = Make short of hands
wg-contract-admin-sale-day = Give them the sale day
wg-contract-admin-sector-help = A sector event posts each chapter on every board, open to anyone, and moves on once enough of it is done. Start one at any chapter, move it on by hand, or stop it. Stopping pays nothing; a shift that ends mid-event pays each participant a share.
wg-contract-admin-start-at = Start at chapter
wg-contract-admin-sector-none = No sector events are written yet. A wgContractStory with sector: true appears here.
wg-contract-admin-sector-idle = Not running. {$count} chapters, for {$contractor}.
wg-contract-admin-sector-running = Chapter {$chapter} of {$count}: {$done} of {$needed} done, {$people} taking part.
wg-contract-admin-start = Start
wg-contract-admin-advance = Move on
wg-contract-admin-stop = Stop
wg-contract-admin-done = Done.
wg-contract-admin-loading = {$character}'s stored standing is still loading. Try again in a moment.
wg-contract-admin-unknown-contractor = There is no contractor {$id}.
wg-contract-admin-unknown-story = There is no personal story {$id}.
wg-contract-admin-not-offer = #{$id} is not an offer waiting on the board.
wg-contract-admin-not-running = The sector event {$id} is not running.

## Console commands.

cmd-wg_contracts-desc = Opens the admin contracts window.
cmd-wg_contracts-help = Usage: wg_contracts. From the server console, use contractstanding, contractfavours, contractstory, contractpost, contractsector and contractshift instead.
cmd-wg_contracts-no-character = {$player} is not playing a character now. Name one instead of "-".
cmd-wg_contracts-offline-needs-name = {$player} is not connected. Name the character instead of "-".
cmd-wg_contracts-no-player = No player named {$player}.
cmd-wg_contracts-hint-player = <player>
cmd-wg_contracts-hint-character = <character name, or - for the one they play now>
cmd-wg_contracts-hint-contractor = <contractor>

cmd-contractstanding-desc = Shows, sets or moves a character's standing with a contractor. Works for characters not in the round.
cmd-contractstanding-help = Usage: contractstanding <player> <character|-> [<contractor> <set|add> <points>]
cmd-contractstanding-header = {$character}{$loaded ->
    [true] {""}:
   *[other] {""} (stored standing not read yet):
}
cmd-contractstanding-entry = {"  "}{$contractor}: {$points} ({$rank}), {$favours} favours
cmd-contractstanding-none = {"  "}Neutral with everyone.
cmd-contractstanding-hint-mode = <set|add>
cmd-contractstanding-hint-points = <points>

cmd-contractfavours-desc = Sets how many favours a contractor owes a character.
cmd-contractfavours-help = Usage: contractfavours <player> <character|-> <contractor> <count>
cmd-contractfavours-done = {$contractor} now owes {$character} {$count ->
    [one] {$count} favour
   *[other] {$count} favours
}.
cmd-contractfavours-hint-count = <count>

cmd-contractsector-desc = Runs a sector event: a story posted on every board for anyone, which moves on once enough of each chapter is done.
cmd-contractsector-help = Usage: contractsector list | start <story> [chapter] | advance <story> | stop <story> (stop pays nothing)
cmd-contractsector-running = {$id}: chapter {$chapter} of {$count}, {$done} done, {$people} taking part.
cmd-contractsector-idle = {$id}: not running, {$count} chapters.
cmd-contractsector-failed = That sector event doesn't exist, isn't running or has no such chapter.
cmd-contractsector-hint-action = <list|start|advance|stop>
cmd-contractsector-hint-story = <sector story>
cmd-contractsector-hint-chapter = <chapter to start at, from 1>

cmd-contractshift-desc = Shows or picks this shift's short-handed contractor and sale day.
cmd-contractshift-help = Usage: contractshift [<shorthanded|saleday> <contractor>]
cmd-contractshift-now = Short of hands: {$short}. Sale day: {$sale}.
cmd-contractshift-hint-event = <shorthanded|saleday>

cmd-contractcustom-desc = Posts offers from a template with your own title, briefing, pay and time, for an event run live.
cmd-contractcustom-help = Usage: contractcustom <template> <pay, 0 for the template's> <minutes, 0 for the template's> <copies> "<title>" "<briefing>" [<player> <character|->]
cmd-contractcustom-hint-pay = <pay, 0 for the template's>
cmd-contractcustom-hint-minutes = <minutes, 0 for the template's>
cmd-contractcustom-hint-copies = <copies>
cmd-contractcustom-hint-title = <"title", or "" for the template's>
cmd-contractcustom-hint-briefing = <"briefing", or "" for the template's>
