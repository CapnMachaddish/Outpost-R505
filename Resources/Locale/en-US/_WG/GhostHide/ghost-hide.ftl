## Hiding a player from your own ghost

wg-ghost-hide-verb = Hide This Player
wg-ghost-hide-title = Hide This Player
wg-ghost-hide-what = While you are a ghost, you won't see or hear {$name}. That goes for their body, their ghost, their chat and the ghost menu, and for every character they play in later shifts.
wg-ghost-hide-alive = While you are alive, you see and hear everybody as always.
wg-ghost-hide-forever = Only staff can undo this.
wg-ghost-hide-private = Nobody tells the player. Staff can see whom you hid.
wg-ghost-hide-note = A line for staff, if you like
wg-ghost-hide-cancel = Cancel
wg-ghost-hide-confirm = Hide Player
wg-ghost-hide-warning = You hide {$name} from your ghost. Only staff can undo it.
wg-ghost-hide-unnamed = A player without a character

wg-ghost-hide-result-hidden = {$name} is hidden while you are a ghost.
wg-ghost-hide-result-off = You can't hide players right now.
wg-ghost-hide-result-notghost = You can only hide players as a ghost.
wg-ghost-hide-result-nobody = No other player plays {$name}.
wg-ghost-hide-result-already = You hid that player before.
wg-ghost-hide-result-toomany = You have hidden {$limit} players, and that is the most. Ask staff to undo one first.
wg-ghost-hide-result-failed = That didn't work. Try again in a moment.

## The list in the ghost menu's settings

wg-ghost-hide-list-title = Players You Hid
wg-ghost-hide-list-empty = Nobody. Right-click a person in the ghost menu to hide them.
wg-ghost-hide-list-note = You don't see or hear them while you are a ghost. Only staff can undo it.
wg-ghost-hide-ask = Ask Staff to Undo
wg-ghost-hide-ask-tooltip = Sends staff a request to show this player again.
wg-ghost-hide-asked = Asked Staff
wg-ghost-hide-asked-tooltip = Staff have your request.
wg-ghost-hide-undone = Staff undid your hide of {$name}. You see and hear them again as a ghost.

## Staff

wg-ghost-hide-admin-button = Hidden Players
wg-ghost-hide-staff-requested = {$player} asks to see a player they hid from their ghost again ({$hidden}). Undo it under Hidden Players in the admin menu.
wg-ghost-hide-panel-title = Hidden Players
wg-ghost-hide-panel-search = Search players, characters and notes
wg-ghost-hide-panel-refresh = Refresh
wg-ghost-hide-panel-requests = Asked to Undo ({$count})
wg-ghost-hide-panel-hides = All Other Hides ({$count})
wg-ghost-hide-panel-no-requests = No requests.
wg-ghost-hide-panel-no-hides = No hides.
wg-ghost-hide-panel-row = {$player} ({$playerCharacter}) hid {$hidden} ({$hiddenCharacter})
wg-ghost-hide-panel-hidden-at = Hidden {$date}
wg-ghost-hide-panel-asked-at = {$hidden}, asked to undo {$date}
wg-ghost-hide-panel-note = For staff: {$note}
wg-ghost-hide-panel-pick = Pick this hide for Undo Selected.
wg-ghost-hide-panel-undo = Undo
wg-ghost-hide-panel-undo-picked = Undo Selected ({$count})
wg-ghost-hide-panel-undo-warning = The player sees and hears them again as a ghost, and is told so. Only the player can hide them again.
wg-ghost-hide-panel-read-only = Undoing a hide needs the Admin permission.
wg-ghost-hide-panel-loading = Loading...
wg-ghost-hide-panel-undone = { $count ->
    [one] Undid 1 hide.
    *[other] Undid {$count} hides.
}
wg-ghost-hide-panel-error = The database didn't answer. Try again.
wg-ghost-hide-panel-more = Only the newest {$count} hides are listed.

cmd-ghosthides-desc = Opens the panel of the players hidden from other players' ghosts.
cmd-ghosthides-help = ghosthides [player]
cmd-ghosthides-hint = [player]
