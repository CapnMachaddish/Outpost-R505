# The staff panel for faction locks

wg-faction-lock-panel-title = Faction Locks
wg-faction-lock-panel-button = Faction Locks
wg-faction-lock-panel-button-tooltip = Shows which faction each of the player's characters is locked to, and changes it.
wg-faction-lock-panel-search = Character, username or job
wg-faction-lock-panel-no-match = Nobody fits. Press Enter to look for an account with exactly this username.
wg-faction-lock-panel-look-only = You can look at the locks. Changing them needs the Admin permission.
wg-faction-lock-panel-reason = Reason for the admin log (optional)
wg-faction-lock-panel-loading = Loading...
wg-faction-lock-panel-no-characters = This account has no characters here.
wg-faction-lock-panel-changes = Latest Changes by Staff
wg-faction-lock-panel-no-changes = None.
wg-faction-lock-panel-change = { $when }: { $text }

## When a change counts
wg-faction-lock-panel-place-offline = Offline. A change counts when they join again.
wg-faction-lock-panel-place-lobby = In the lobby. A change counts at once, in their job list too.
wg-faction-lock-panel-place-round = In the round. The character keeps the job it has now. A change counts from their next spawn.

## A character
wg-faction-lock-panel-slot = Slot { $slot }
wg-faction-lock-panel-tag-round = In the Round
wg-faction-lock-panel-tag-lobby = Selected
wg-faction-lock-panel-job = Prefers { $job }
wg-faction-lock-panel-job-blocked = Prefers { $job } (blocked by the lock)
wg-faction-lock-panel-unlocked = No lock. The next spawn in a faction job sets one.
wg-faction-lock-panel-locked = Locked to { $faction }
wg-faction-lock-panel-allies = The lock also allows { $factions }.
wg-faction-lock-panel-set = Set Lock
wg-faction-lock-panel-clear = Clear Lock
wg-faction-lock-panel-clear-all = Clear All Locks
wg-faction-lock-panel-clear-all-warning = Every character of this player loses its lock and can join any faction.

## Results
wg-faction-lock-panel-result-set = { $name } is locked to { $faction }.
wg-faction-lock-panel-result-cleared = { $name } has no lock any more.
wg-faction-lock-panel-result-cleared-all = { $count ->
    [0] { $player } had no locks to clear.
    [one] Cleared 1 lock of { $player }.
   *[other] Cleared { $count } locks of { $player }.
}
wg-faction-lock-panel-result-same = The character has that lock already.
wg-faction-lock-panel-result-norights = You don't have the permission for that.
wg-faction-lock-panel-result-nocharacter = That slot has no character any more.
wg-faction-lock-panel-result-changed = The character changed meanwhile. Nothing was done. Check the row and try again.
wg-faction-lock-panel-result-notlockable = Characters can't be locked to that faction.
wg-faction-lock-panel-result-error = That went wrong. The server log has the details.

## Commands
cmd-factionlock-desc = Opens the panel for faction locks, on a player if you name one.
cmd-factionlock-help = Usage: factionlock [player]
cmd-factionlock-server = The panel needs a player to open for. Use factionlock_get here.
wg-faction-lock-hint-player = <player>
wg-faction-lock-hint-slot = <slot>
wg-faction-lock-hint-faction = <faction>
wg-faction-lock-hint-offline = Offline
wg-faction-lock-hint-unlocked = { $name }, no lock
wg-faction-lock-hint-locked = { $name }, locked to { $faction }
