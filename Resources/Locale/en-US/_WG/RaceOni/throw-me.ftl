# An Oni throws a friend who agreed to it.
wg-oni-throw-verb-offer = Offer to Throw Them
wg-oni-throw-verb-offer-desc = They have 15 seconds to accept. You lift them in 2 seconds, then hold the right mouse button to aim and let go to throw. It costs a breath, or 40 stamina.
wg-oni-throw-verb-wish = Ask Them to Throw You
wg-oni-throw-verb-wish-desc = They have 15 seconds to accept. You fly up to 10 tiles, over tables, railings and people. You can't shoot until a second after you land.

wg-oni-throw-offered = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "offer", "offers") } { THE($target) } a throw.
wg-oni-throw-wished = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "say", "says") } to { THE($target) }: throw me!
wg-oni-throw-lifting = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "crouch", "crouches") } to lift { THE($target) }.
wg-oni-throw-lifted = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "hold", "holds") } { THE($target) } overhead!
wg-oni-throw-thrown = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "throw", "throws") } { THE($target) }!
wg-oni-throw-put-down = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "put", "puts") } { THE($target) } down.
wg-oni-throw-dropped = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "lose", "loses") } { POSS-ADJ($user) } grip and { CONJUGATE-BASIC($user, "drop", "drops") } { THE($target) }!
wg-oni-throw-spent = { CAPITALIZE(POSS-ADJ($user)) } arms give out, and { THE($target) } { CONJUGATE-BASIC($target, "come", "comes") } down.

# Open space at the far end.
wg-oni-throw-space-asked = There is open space on the way. They have to agree to that too.
wg-oni-throw-space-no = They don't want to go out there.
wg-oni-throw-space-sealed = This throw leads over open space! Your suit is sealed and your air is on.
wg-oni-throw-space-bare = This throw leads over open space! You have NO sealed suit with running air!

# Why it doesn't work.
wg-oni-throw-no-room = There is no room to land there.
wg-oni-throw-refuse-friend = { CAPITALIZE(THE($target)) } can't be lifted now. They have to stand right there, awake and free.
wg-oni-throw-refuse-load = { CAPITALIZE(THE($target)) } can't be thrown with someone or a crate on { POSS-ADJ($target) } back or in { POSS-ADJ($target) } arms.
wg-oni-throw-asked = Give { THE($target) } a moment to answer.
wg-oni-throw-refuse-again = { CAPITALIZE(THE($target)) } flew less than a minute ago.
wg-oni-throw-refuse-heavy = { CAPITALIZE(THE($target)) } { CONJUGATE-BE($target) } too heavy.

wg-oni-throw-alert-offer-name = A Throw
wg-oni-throw-alert-offer-desc = An Oni offers to throw you up to 10 tiles, over tables, railings and people. Click to be lifted. You see where you will land, and you can get down until you fly. You can't shoot until a second after you land.
wg-oni-throw-alert-wish-name = Someone Wants to Fly
wg-oni-throw-alert-wish-desc = Someone beside you asks to be thrown. Click to lift them. Then hold the right mouse button to aim, and let go to throw.
wg-oni-throw-alert-space-name = Into Open Space
wg-oni-throw-alert-space-sealed = The way leads over open space. You keep going until you touch something. Your suit is sealed and your air is on. Click to fly anyway.
wg-oni-throw-alert-space-bare = The way leads over open space. You keep going until you touch something. You have NO sealed suit with running air. Click to fly anyway.
wg-oni-throw-alert-lifting-name = Holding a Friend
wg-oni-throw-alert-lifting-desc = Hold the right mouse button to aim and let go to throw. A shove or a heavy blow makes you drop them. Click to put them down.
wg-oni-throw-alert-lifted-name = Held Overhead
wg-oni-throw-alert-lifted-desc = The dotted line shows where you will land. Click to get down.
