# Three nymphs in a coat (WGNymphCoatSystem).
ent-WGActionWearCoat = Get into the Coat
    .desc = Pick a long coat that lies on the floor, with two other nymphs beside you. In 5 seconds the three of you are a person, more or less.
ent-WGActionLeaveCoat = Climb Out of the Coat
    .desc = All three of you climb down.
ent-WGActionOpenLegs = Let Ghosts Be the Legs
    .desc = Ghosts can take the two nymphs below you. They can talk and climb out, and they leave when the coat does.

wg-diona-coat-ask-alert-name = Get into a coat?
wg-diona-coat-ask-alert-desc = A nymph wants you as a part of three nymphs in a coat. Click to agree. You can talk in there, and climb out whenever you like.
wg-diona-coat-asked = A nymph points at a coat, and at you. Click the alert to get in with it.
wg-diona-coat-ask = You ask the nymphs beside you. They have 15 seconds.
wg-diona-coat-ask-or-go = You ask the nymphs beside you. Press again to go without them.
wg-diona-coat-start = Something small crawls under { THE($coat) }.
wg-diona-coat-done = The coat gets up. Somebody is in it, probably.
wg-diona-coat-done-self = You are a person now. Any shove, hit, slip or jump of the ship brings you down.
wg-diona-coat-you-are-middle = You are the middle. Somebody stands on your head.
wg-diona-coat-you-are-legs = You are the legs. Everybody stands on your head.
wg-diona-coat-voice-head = { $coat } (a voice at the collar)
wg-diona-coat-voice-middle = { $coat } (a voice at the belt)
wg-diona-coat-voice-legs = { $coat } (a voice at the hem)

wg-diona-coat-examine = [color=#7FB04A]There are too many feet under that coat.[/color]
wg-diona-coat-verb-open = Open the Coat
wg-diona-coat-verb-open-message = Takes 3 seconds. You and everyone near see who is in there.
wg-diona-coat-opening = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "take", "takes") } hold of { THE($coat) } and { CONJUGATE-BASIC($user, "unbutton", "unbuttons") } it.
wg-diona-coat-opened = Three nymphs stand on each other's heads in there. They blink.
wg-diona-coat-fall = The coat falls open, and three nymphs roll out of it!

wg-diona-coat-legs-open = The hem is up. Ghosts can take the nymphs below you.
wg-diona-coat-legs-taken = There is nobody below you to let a ghost into.
wg-diona-coat-role-middle = The Middle of a Coat
wg-diona-coat-role-legs = The Legs of a Coat
wg-diona-coat-role-desc = Three nymphs stand on each other's heads in a coat and pass for a person. You are one of the lower two. You can talk and complain, but the one on top does the walking.
wg-diona-coat-role-rules = You are with the nymph on top. You know what it knows, and nothing you saw as a ghost. You leave when the coat comes apart.

wg-diona-coat-refuse-now = You can't get into a coat now.
wg-diona-coat-refuse-coat = That won't hide three of you. Find a long coat.
wg-diona-coat-refuse-floor = The coat has to lie on the floor beside you.
wg-diona-coat-refuse-others = You need two more nymphs on the floor within 2 tiles: your own, or ones whose player agrees.
wg-diona-coat-refuse-deft = A hand on the end of three nymphs isn't deft enough for that.
wg-diona-coat-refuse-size = That is too big for one small hand.
wg-diona-coat-refuse-reform = There is no room in here. Climb out of the coat first.