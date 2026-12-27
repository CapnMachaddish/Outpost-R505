# What stops a Felinid, whatever it was about to do
wg-felinid-refuse-out = You can't do that right now.
wg-felinid-refuse-cuffed = Your hands are bound.
wg-felinid-refuse-down = You have to be on your feet.
wg-felinid-refuse-knocked = You were just knocked down. Catch your breath first.
wg-felinid-refuse-far = You have to be closer.

# Climbing onto furniture
wg-felinid-perch-verb = Climb on Top
wg-felinid-perch-verb-message = Two seconds of climbing, with both hands empty. You can't walk, fight or throw from up there, and anyone can shake you off.
wg-felinid-perch-hands = You need both hands empty to climb.
wg-felinid-perch-up = { CAPITALIZE(THE($user)) } climbs onto { THE($spot) } and settles down.

# Waiting at a mousehole
wg-felinid-mouse-verb = Wait for a Mouse
wg-felinid-mouse-verb-message = Sit still for 20 to 60 seconds, then grab within two seconds of the squeak. After a catch the hole is empty for 15 minutes, and you wait 10 for your next.
wg-felinid-mouse-verb-grab = Grab!
wg-felinid-mouse-start = { CAPITALIZE(THE($user)) } crouches by { THE($hole) } and goes very still.
wg-felinid-mouse-hands = You need an empty hand to grab with.
wg-felinid-mouse-one = Your last catch is still alive. One at a time.
wg-felinid-mouse-rest = You caught something in the last ten minutes. The rest are still too wary of you.
wg-felinid-mouse-empty = Nothing stirs in there. Try again later, or somewhere else.
wg-felinid-mouse-stirs = Your ears twitch. Something moves! Grab it!
wg-felinid-mouse-early = Too early. Whatever was in there has fled.
wg-felinid-mouse-late = Too slow. It got away.
wg-felinid-mouse-stopped = You give up the wait.
wg-felinid-mouse-caught = { CAPITALIZE(THE($user)) } pounces and comes up with { INDEFINITE($prey) } { $prey }!
wg-felinid-mouse-wait-alert-name = Waiting at a mousehole
wg-felinid-mouse-wait-alert-desc = Sit still. When your ears twitch, you have two seconds to grab.
wg-felinid-mouse-grab-alert-name = Grab it!
wg-felinid-mouse-grab-alert-desc = Something stirs in there. Click to grab it.
wg-felinid-present-verb = Leave at Their Feet
wg-felinid-present = proudly drops { INDEFINITE($prey) } { $prey } at { THE($target) }'s feet.
wg-felinid-present-someone = proudly drops { INDEFINITE($prey) } { $prey } at someone's feet.
wg-felinid-present-refuse = You can't leave it there.

# Catnaps
ent-WGActionCatnap = Catnap
    .desc = Curl up by a lit hearth, in a bag or up on a perch. To nap in someone's lap, right-click them while they sit.
wg-felinid-nap-nowhere = Find a lap, a lit hearth, a bag to curl up in or a high perch first.
wg-felinid-nap-start = { CAPITALIZE(THE($user)) } curls up and dozes off.
wg-felinid-nap-end = { CAPITALIZE(THE($user)) } wakes with a long stretch.
wg-felinid-lap-verb = Nap in Their Lap
wg-felinid-lap-verb-message = Asks them first. After a minute it makes you both comfortable. You are asleep, and any touch wakes you.
wg-felinid-lap-ask = { CAPITALIZE(THE($user)) } wants to nap in your lap. Click the paw to agree.
wg-felinid-lap-ask-self = You look up at { THE($target) } and wait.
wg-felinid-lap-asked = Give them a moment.
wg-felinid-lap-seated = They have to be sitting down.
wg-felinid-lap-taken = That lap is taken.
wg-felinid-lap-busy = You can't curl up there right now.
wg-felinid-lap-late = It's too late for a nap there.
wg-felinid-lap-ask-alert-name = A nap in your lap?
wg-felinid-lap-ask-alert-desc = Someone wants to nap in your lap. Click to agree, or leave it to refuse.
wg-felinid-lap-cat-alert-name = Asleep in Your Lap
wg-felinid-lap-cat-alert-desc = After a minute, this makes you both comfortable. Click, or stand up, to end it.

# Knocking things off tables
wg-felinid-knock-verb = Knock It Off
wg-felinid-knock-wait = Not so fast. Let them pick that one up first.
wg-felinid-knock-stuck = It won't budge.
wg-felinid-knock-nowhere = There is nowhere for it to fall.
wg-felinid-knock = holds eye contact and slowly pushes { THE($item) } off { THE($table) }.
