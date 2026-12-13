wg-faction-lock-disallowed = Locked to {$locked}; this character cannot join {$attempted} (civilian factions remain open).
wg-faction-lock-locked-chat = This character is now locked to {$faction}. They may still join civilian factions (Vagrant, Caelestinus), or an admin can reset the lock.

wg-faction-lock-warning-title = Faction lock
wg-faction-lock-warning-body = { $count ->
    [one] {$character} has no faction lock. If you spawn as this job, the game locks the character to the faction of the job:
   *[other] {$character} has no faction lock. Your job preferences include these faction jobs. If you spawn as one of these jobs, the game locks the character to the faction of that job:
}
wg-faction-lock-warning-entry = - {$job} ({$faction})
wg-faction-lock-warning-consequence = When the character has a lock, the character can only spawn as jobs of that faction, its allies, or civilian factions (Vagrant, Caelestinus). Only an admin can remove the lock.
wg-faction-lock-warning-confirm = Continue and lock
wg-faction-lock-warning-cancel = Cancel

wg-faction-lock-cmd-get-desc = Shows a player's per-character faction locks.
wg-faction-lock-cmd-get-help = Usage: factionlock_get <player> [slot]
wg-faction-lock-cmd-reset-desc = Clears a character's faction lock so they may join another faction.
wg-faction-lock-cmd-reset-help = Usage: factionlock_reset <player> <slot>
wg-faction-lock-cmd-set-desc = Sets a character's faction lock to a non-civilian faction id (e.g. TSF, PDV, MMC, TheViperGroup, USSP, WGAsf, WGUnderground).
wg-faction-lock-cmd-set-help = Usage: factionlock_set <player> <slot> <faction>

wg-faction-lock-cmd-player-not-found = Player '{$player}' not found.
wg-faction-lock-cmd-invalid-slot = Slot '{$slot}' must be a non-negative integer.
wg-faction-lock-cmd-slot-not-found = No character found in slot {$slot}.
wg-faction-lock-cmd-invalid-faction = '{$faction}' is not a lockable faction id.
wg-faction-lock-cmd-none = No faction locks recorded for {$player}.
wg-faction-lock-cmd-entry = Slot {$slot} ({$name}): {$faction}
wg-faction-lock-cmd-unlocked = Slot {$slot} ({$name}): unlocked
wg-faction-lock-cmd-cleared = Cleared faction lock for {$player} slot {$slot} ({$name}).
wg-faction-lock-cmd-set = Set faction lock for {$player} slot {$slot} ({$name}) to {$faction}.
