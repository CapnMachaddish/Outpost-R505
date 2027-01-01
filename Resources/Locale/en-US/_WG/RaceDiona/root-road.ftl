# The root road (WGRootRoadSystem).
ent-WGActionPlantCutting = Plant a Cutting
    .desc = Set a cutting of yourself in a world's open soil. It takes 10 seconds, some of your sap and water, and 10 minutes to grow into a tree of your root road. You can have four.
ent-WGRootCutting = root cutting
    .desc = A slip of living wood, set in the ground on purpose.
ent-WGRootTree = root tree
    .desc = Its roots run deeper than a tree this size should need. Knock, and it seems to listen.

wg-diona-road-refuse-ground = A cutting needs a world's open soil, with nothing over it.
wg-diona-road-refuse-many = You have four trees already. Let one wither first.
wg-diona-road-refuse-sap = You have too little sap left for a cutting.
wg-diona-road-refuse-water = You are too thirsty to grow a cutting.
wg-diona-road-refuse-near = You are too close to a ship or a building.
wg-diona-road-refuse-tree = There is no road from here to there.
wg-diona-road-refuse-far = Stand right beside your tree.
wg-diona-road-refuse-held = You have to stand on the ground by yourself.
wg-diona-road-refuse-hurt = You were hurt just now. The ground won't open for you yet.
wg-diona-road-refuse-rest = The road is resting. It takes 3 minutes.
wg-diona-road-refuse-someone = You are carrying someone. The ground takes nobody but you.
wg-diona-road-refuse-shut = There is no free ground around that tree to come up in.

wg-diona-road-plant-start = You break off a slip of yourself and press it into the soil.
wg-diona-road-planted = The cutting stands. It needs { $minutes } minutes to grow.
wg-diona-road-grown = One of your cuttings is grown: { $tree }.
wg-diona-road-lost = One of your trees is gone: { $tree }.
wg-diona-road-tree-name = tree { $number } at { $x }, { $y }

wg-diona-road-sink = { CAPITALIZE(THE($user)) } begins to sink into the ground beside the tree.
wg-diona-road-shake = { CAPITALIZE(THE($tree)) } shakes and creaks! Something is coming up.
wg-diona-road-gone = { CAPITALIZE(THE($user)) } is gone into the ground.
wg-diona-road-rise = { CAPITALIZE(THE($user)) } rises out of the ground.

wg-diona-road-verbs = Go by Root Road
wg-diona-road-verb-travel-message = It takes 20 seconds, and any hit stops it. You take what you wear and carry, and nobody else. The road then rests for 3 minutes.
wg-diona-road-verb-wither = Let It Wither
wg-diona-road-verb-wither-message = The tree goes at once, and you can plant another.
wg-diona-road-verb-knock = Knock
wg-diona-road-verb-knock-message = Whoever this tree belongs to hears what you say beside it for the next 15 seconds, and nobody else.
wg-diona-road-knock-self = You knock on the bark. Speak.
wg-diona-road-knock-again = It is listening already.
wg-diona-road-knocked = Someone knocks on { $tree }.
wg-diona-road-heard = [italic]Through { $tree } you hear: "{ $message }"[/italic]
wg-diona-road-heard-unknown = words you don't know

wg-diona-road-examine-cutting = It still needs about { $minutes } min to grow.
wg-diona-road-examine-tree = Knock on it, and what you say beside it is heard by whoever planted it.
wg-diona-road-examine-own = This is one of yours. Right-click it to go to another.
