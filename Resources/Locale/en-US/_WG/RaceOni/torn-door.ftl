# Tearing the door out of a dead airlock and taking it along.
wg-oni-torn-verb = Tear It Out
wg-oni-torn-verb-desc = Take the door out of its frame and carry it. It takes 6 seconds, a breath and 30 stamina, and the whole deck hears it. The door stops blows and shots from the front until it breaks. Only an airlock without power, bolts or welds.
wg-oni-torn-verb-lift = Pick the Door Up
wg-oni-torn-verb-mend = Put the Door Back
wg-oni-torn-start = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "dig", "digs") } { POSS-ADJ($user) } fingers into { THE($door) }. Metal screams!
wg-oni-torn-out = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "tear", "tears") } the door out of { THE($door) }!
wg-oni-torn-down = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "slam", "slams") } the door down as cover.
wg-oni-torn-broken = The door in front of { THE($user) } falls apart!
wg-oni-torn-shove = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "draw", "draws") } the door back...
wg-oni-torn-mending = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "fit", "fits") } a door into { THE($door) }.
wg-oni-torn-mended = The door is back in { THE($door) }.
wg-oni-torn-examine = [color=yellow]Its door was torn out.[/color] Put the door back, or use { $count } sheets of steel on it to make a new one.

# Why a door can't be torn out.
wg-oni-torn-refuse-breath = You need a breath for this. Sit still for a while.
wg-oni-torn-refuse-protected = You can't tear anything out here.
wg-oni-torn-refuse-kind = That isn't a door you can take along.
