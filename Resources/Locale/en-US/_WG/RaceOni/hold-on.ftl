# An Oni takes hold of the deck, and others hang on to them through a crash.
wg-oni-hold-verb = Hang On
wg-oni-hold-verb-desc = A crash, a jump or rushing air won't move you while they have hold of the deck. You can't walk, fight or use anything. Click the alert to let go.
wg-oni-hold-verb-release = Let Go
wg-oni-hold-start = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "reach", "reaches") } for the deck. Get close and hang on!
wg-oni-hold-set = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "take", "takes") } hold of the deck. Hang on!
wg-oni-hold-clung = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "hang", "hangs") } on to { THE($target) }. { $left ->
    [0] No room for more.
    [one] Room for one more.
   *[other] Room for { $left } more.
}
wg-oni-hold-endured = { $count ->
    [0] { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "hold", "holds") } fast!
    [one] { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "hold", "holds") } fast, with one person hanging on!
   *[other] { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "hold", "holds") } fast, with { $count } people hanging on!
}
wg-oni-hold-spent = { CAPITALIZE(POSS-ADJ($user)) } grip gives out!
wg-oni-hold-dropped = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "let", "lets") } go of the deck.
wg-oni-hold-released = You let go.
wg-oni-hold-examine = { CAPITALIZE(SUBJECT($user)) } { CONJUGATE-HAVE($user) } hold of the deck. { $left ->
    [0] Nobody else can hang on.
    [one] Click to hang on. There is room for one more.
   *[other] Click to hang on. There is room for { $left } more.
}

# Why it doesn't work.
wg-oni-hold-no-deck = There is no deck here to hold on to.
wg-oni-hold-full = There is no room left to hang on.
wg-oni-hold-cannot = You can't hang on now. Stand right beside them.
wg-oni-hold-no-hand = You need a free hand to hang on.

wg-oni-hold-alert-name = Holding Fast
wg-oni-hold-alert-desc = You have hold of the deck. Each jolt costs 15 stamina for you and for everyone who hangs on. When you have none left, a breath pays for one. Click to let go.
wg-oni-cling-alert-name = Hanging On
wg-oni-cling-alert-desc = You hang on to someone who has hold of the deck. Click to let go.
