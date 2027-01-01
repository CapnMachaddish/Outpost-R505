# The ship takes root (WGHeartRootSystem).
wg-diona-heart-floor-tile = living wood
ent-WGHeartRoot = heart root
    .desc = A stump that grips the deck. Its roots run off across the floor. It wants water, light and the odd scrap.
ent-WGRootMat = living wood
    .desc = Roots, woven tight across the deck. A welder or weed killer clears them.
ent-WGRootWall = root wall
    .desc = Living wood, grown where a wall used to be. It burns. A welder or weed killer clears it.

wg-diona-heart-ask-alert-name = Root a heart in your ship?
wg-diona-heart-ask-alert-desc = A Diona wants to plant a heart root here. It closes holes in the hull and freshens the air, and it burns. If it dies, all it grew withers in 5 minutes. Click to agree, or leave it to refuse.
wg-diona-heart-ask = { CAPITALIZE(THE($user)) } asks to plant a heart root in your ship. Click the alert to agree.
wg-diona-heart-ask-self = You ask the owner, and wait.

wg-diona-heart-verb-plant = Plant a Heart Root
wg-diona-heart-verb-plant-message = Roots a piece of you in the deck where you stand. The ship's owner has to agree. You can have one.
wg-diona-heart-verb-lead = Lead Your Roots Here
wg-diona-heart-verb-lead-message = Your heart root grows toward where you stand.
wg-diona-heart-verb-wither = Let Your Heart Root Die
wg-diona-heart-verb-wither-message = All of its wood withers within 5 minutes, and the floors and walls it grew go too.
wg-diona-heart-verb-cut = Pull It Up
wg-diona-heart-verb-cut-message = Your roots stay off this tile until you lead them here. A floor or wall they grew here withers in 5 minutes.

wg-diona-heart-refuse-ship = A heart root needs the deck of someone's ship.
wg-diona-heart-refuse-one = You have a heart root already.
wg-diona-heart-refuse-spot = There is no room for it here.
wg-diona-heart-refuse-owner = The ship's owner has to agree, and isn't aboard.
wg-diona-heart-refuse-asked = Give them a moment.

wg-diona-heart-planted = A piece of you takes hold in the deck.
wg-diona-heart-led = Your roots turn this way.
wg-diona-heart-torn = You feel your wood tear, { $tiles } tiles to the { $direction }.
wg-diona-heart-fed = It takes the scrap in and mends a little.

wg-diona-heart-examine = It covers { $tiles } of { $max } tiles, { $light }% of them in the light. It holds { $water } units of water.
wg-diona-heart-examine-still = It has stopped growing. It needs water, light on a third of its tiles and a whole ship.
wg-diona-heart-examine-dying = It is dying back. It needs water, light on a third of its tiles and a whole ship.
