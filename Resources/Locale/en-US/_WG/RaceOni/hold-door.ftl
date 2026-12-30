# Getting under a fire shutter or a dead airlock and holding it up.
wg-oni-door-verb = Hold It Up
wg-oni-door-verb-desc = Raise a fire shutter or an airlock without power, step under it and keep it open. It takes both hands and tires you fast. Step out of the gap to let go. A door you raised comes down again.
wg-oni-door-verb-drop = Let It Down
wg-oni-door-start = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "get", "gets") } { POSS-ADJ($user) } fingers under { THE($door) } and { CONJUGATE-BASIC($user, "heave", "heaves") }.
wg-oni-door-held = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "hold", "holds") } { THE($door) } up!
wg-oni-door-dropped = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "let", "lets") } go of the door.
wg-oni-door-spent = { CAPITALIZE(POSS-ADJ($user)) } arms give out!

# Why a door can't be held.
wg-oni-door-refuse-wait = Your arms need another { $seconds } { $seconds ->
    [one] second
   *[other] seconds
}.
wg-oni-door-refuse-welded = { CAPITALIZE(THE($door)) } is welded shut.
wg-oni-door-refuse-bolted = { CAPITALIZE(THE($door)) } is bolted.
wg-oni-door-refuse-powered = { CAPITALIZE(THE($door)) } has power. The motor is stronger than you.
wg-oni-door-refuse-stuck = It won't move.
wg-oni-door-refuse-blocked = Something else is shut in the same doorway.
wg-oni-door-refuse-reach = You can't step under it from here. Stand right in front of it.
