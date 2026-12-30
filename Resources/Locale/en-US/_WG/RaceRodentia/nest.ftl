ent-WGRodentiaNest = nest
    .desc = A heap of torn cloth and paper, trodden into a hollow. There is room for a few to curl up in it.

wg-rodentia-nest-examine = Small things could easily be tucked away between the layers.
wg-rodentia-nest-examine-own = This one is yours. You have { $count } of { $max } things tucked away in it.
wg-rodentia-nest-moved = Your old nest falls apart. Whatever was in it is on the floor there.

wg-rodentia-nest-tucked = You tuck { THE($item) } away. ({ $count } of { $max })
wg-rodentia-nest-not-yours = This isn't your nest. You wouldn't know where to tuck it.
wg-rodentia-nest-full = There is no more room between the layers.
wg-rodentia-nest-refuse = { CAPITALIZE(THE($item)) } can't be hidden in a nest.
wg-rodentia-nest-stuck = You can't let go of { THE($item) }.

wg-rodentia-nest-take = Take Out
wg-rodentia-nest-verb-search = Search the Nest
wg-rodentia-nest-verb-tear = Pull the Nest Apart
wg-rodentia-nest-verb-tear-message = Takes five seconds. The nest is gone, and what was in it is on the floor.
wg-rodentia-nest-search-start = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "rummage", "rummages") } through the nest.
wg-rodentia-nest-tear-start = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "start", "starts") } to pull the nest apart!
wg-rodentia-nest-searched = { $count ->
    [0] There is nothing in it.
    [one] You turn up one thing.
   *[other] You turn up { $count } things.
}
