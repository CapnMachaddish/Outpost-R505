# Lend an arm (WGLendArmSystem).
ent-WGActionArmWave = Arm: Wave
    .desc = The arm you lent waves. All six share a 10 second wait.
ent-WGActionArmPoint = Arm: Point
    .desc = The arm you lent points at whoever is nearest to its wearer.
ent-WGActionArmThumbsUp = Arm: Thumbs Up
    .desc = The arm you lent gives a thumbs up.
ent-WGActionArmTap = Arm: Tap
    .desc = The arm you lent taps its wearer on the shoulder.
ent-WGActionArmHold = Arm: Hold on Tight
    .desc = The arm you lent won't let go of what it holds for 5 seconds. Not around a fight.
ent-WGActionArmLetGo = Arm: Let Go
    .desc = The arm you lent drops what it holds. Not around a fight.

wg-diona-arm-ask-alert-name = Take a wooden arm?
wg-diona-arm-ask-alert-desc = A Diona offers you one of its arms. The hand works, but the Diona is still in it: it can wave, point, tap you, hold on to what you carry for 5 seconds, or drop it. Around a fight it does neither of the last two. Slap it and it behaves for 5 minutes. You can end the loan at any time. Click to agree, or leave it to refuse.
wg-diona-arm-ask = { CAPITALIZE(THE($user)) } offers you an arm. Read the alert, and click it to agree.
wg-diona-arm-ask-self = You offer your arm, and wait.

wg-diona-arm-verb-offer = Lend Them an Arm
wg-diona-arm-verb-offer-message = One of your arms takes hold where they lost theirs. You have one hand until it comes back.
wg-diona-arm-verb-end-lender = Call Your Arm Home
wg-diona-arm-verb-end-wearer = Give the Wooden Arm Back
wg-diona-arm-verb-slap = Slap the Wooden Arm
wg-diona-arm-verb-slap-message = It behaves for the next 5 minutes.
wg-diona-arm-verb-take = Take Your Arm Back

wg-diona-arm-refuse-fit = None of your arms would fit there. It has to be your own wood, with nothing fitted in it.
wg-diona-arm-refuse-asked = They can't answer now.
wg-diona-arm-refuse-gone = Your arm is on nobody who could notice.
wg-diona-arm-refuse-far = Your arm is too far away to hear you.
wg-diona-arm-refuse-slapped = Your arm was slapped. It behaves for a while.
wg-diona-arm-refuse-fight = Its wearer was hurt just now. Your arm won't meddle.
wg-diona-refuse-operation = That is only on loan. It has to go back as it is.
wg-diona-arm-refuse-place = There is no room for that arm on you.

wg-diona-arm-start = { CAPITALIZE(THE($user)) } takes hold of one of { POSS-ADJ($user) } own arms and pulls.
wg-diona-arm-lent = { CAPITALIZE(THE($user)) } gives { THE($target) } an arm. Its fingers move.
wg-diona-arm-off = A wooden arm comes loose, and grows legs.
wg-diona-arm-home = A nymph climbs up { THE($user) } and is an arm again.
wg-diona-arm-withered = The wooden arm withers and falls to dust.
wg-diona-arm-lost = Your arm is gone! You have to grow another: 20 minutes of bright light.
wg-diona-arm-regrown = You have grown an arm again.
wg-diona-arm-slap = { CAPITALIZE(THE($user)) } slaps { POSS-ADJ($user) } own wooden arm.
wg-diona-arm-slapped = Someone slapped your arm!
wg-diona-arm-tapped = Your wooden arm taps you on the shoulder.
wg-diona-arm-examine = One of { POSS-ADJ($user) } arms is made of wood, and it moves by itself now and then.

# What everyone near reads: "Ash's wooden arm waves."
wg-diona-arm-name = { $user }'s wooden arm
wg-diona-arm-its-wearer = its own wearer
wg-diona-arm-does-wave = waves at nobody in particular.
wg-diona-arm-does-thumbs-up = gives a thumbs up.
wg-diona-arm-does-point = points straight at { $target }.
wg-diona-arm-does-tap = taps its wearer on the shoulder.
wg-diona-arm-does-hold = closes tight around { THE($item) }.
wg-diona-arm-does-let-go = opens its fingers and lets go.
wg-diona-arm-does-nothing = opens and closes on empty air.
