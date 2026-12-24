# An Oni holds two ships together with their arms and hands people across.
wg-oni-span-arms = arms
wg-oni-span-start = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "reach", "reaches") } for the other ship.
wg-oni-span-set = { CAPITALIZE(THE($user)) } { CONJUGATE-HAVE($user) } a ship in each hand! Click { OBJECT($user) } to get across.
wg-oni-span-off = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "let", "lets") } go of the ships.
wg-oni-span-time = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "let", "lets") } go. That was all { SUBJECT($user) } had.
wg-oni-span-spent = { CAPITALIZE(POSS-ADJ($user)) } arms give out!
wg-oni-span-torn = The ships tear out of { POSS-ADJ($user) } hands!
wg-oni-span-other = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "go", "goes") } with the other ship.
wg-oni-span-too-far = The other ship is out of reach.
wg-oni-span-passed = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "hand", "hands") } { THE($target) } across.
wg-oni-span-verb-pass = Be Handed Across
wg-oni-span-verb-pass-desc = It takes a second. Whatever you drag comes along if there is room for it.
wg-oni-span-examine = { CAPITALIZE(SUBJECT($user)) } { CONJUGATE-BASIC($user, "hold", "holds") } two ships together, for { $seconds } more { $seconds ->
    [one] second
   *[other] seconds
}. Click to be handed across.

# Why it doesn't work.
wg-oni-span-no-hull = You need a ship's deck under your feet, right at its edge.
wg-oni-span-no-other = No other ship is near enough with a free spot to stand on. The gap can be 2.5 tiles.
wg-oni-span-moving = The ships have to lie still beside each other, with their engines off.
wg-oni-span-protected = You can't hold on to this station.
wg-oni-span-loose = One of these ships got out of an Oni's hands less than 30 seconds ago. Give it time to get clear.
wg-oni-span-heavy = Both ships are too heavy for you.
wg-oni-span-no-pass = You can't be handed across now. The way has to be free, and whatever you drag needs room. People have to ask for themselves, so nobody can be in your arms, on your back or in what you drag.

wg-oni-span-alert-name = A Ship in Each Hand
wg-oni-span-alert-desc = You hold two ships together. It costs 3 stamina a second, and more while they pull apart. Click to let go.
wg-oni-span-choice-name = Which ship?
wg-oni-span-choice-desc = Your grip broke. You are still on the ship you stood on. Click within 4 seconds to go with the other one.
