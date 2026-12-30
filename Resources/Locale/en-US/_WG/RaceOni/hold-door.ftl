# Getting under a fire shutter and holding it up, and prying an airlock open.
wg-oni-door-verb = Hold It Up
wg-oni-door-verb-desc = Raise a fire shutter, step under it and keep it open. It takes both hands and tires you fast. Step out of the gap to let go. A door you raised comes down again.
wg-oni-door-verb-drop = Let It Down
wg-oni-door-verb-pry = Pry It Open
wg-oni-door-verb-pry-desc = Force the airlock open with both hands. It costs no stamina. Without power it takes a second and stays open. With power it takes 9 seconds, and the door shuts by itself afterwards. Bolts and welds are too much for you.
wg-oni-door-pry-start = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "dig", "digs") } { POSS-ADJ($user) } fingers into { THE($door) } and { CONJUGATE-BASIC($user, "heave", "heaves") }.
wg-oni-door-start = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "get", "gets") } { POSS-ADJ($user) } fingers under { THE($door) } and { CONJUGATE-BASIC($user, "heave", "heaves") }.
wg-oni-door-held = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "hold", "holds") } { THE($door) } up!
wg-oni-door-dropped = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "let", "lets") } go of the door.
wg-oni-door-spent = { CAPITALIZE(POSS-ADJ($user)) } arms give out!

# Why a door can't be held, pried or torn out.
wg-oni-door-refuse-wait = Your arms need another { $seconds } { $seconds ->
    [one] second
   *[other] seconds
}.
wg-oni-door-refuse-welded = { CAPITALIZE(THE($door)) } is welded shut.
wg-oni-door-refuse-bolted = { CAPITALIZE(THE($door)) } is bolted.
wg-oni-door-refuse-powered = { CAPITALIZE(THE($door)) } has power. The motor won't let go of the door.
wg-oni-door-refuse-stuck = It won't move.
wg-oni-door-refuse-blocked = Something else is shut in the same doorway.
wg-oni-door-refuse-reach = You can't step under it from here. Stand right in front of it.
