# Rubbish
wg-goblin-scrap-not-rubbish = That isn't rubbish.
wg-goblin-scrap-not-empty = There is still something in {THE($item)}. Empty it first.

# Rigged tools
wg-rigged-verb-category = Rig a tool
wg-rigged-verb-message = Takes {$count} pieces of rubbish within reach and 6 seconds. It breaks after a few uses, or in 10 minutes.
wg-rigged-too-little = You need more rubbish within reach.
wg-rigged-start = You bend and fold the rubbish into shape.
wg-rigged-done = {CAPITALIZE(THE($tool))} will do for now.
wg-rigged-broke = {CAPITALIZE(THE($tool))} falls to bits.
wg-rigged-examine = {$uses ->
    [one] It has [color=orange]one more use[/color] in it.
   *[other] It has [color=yellow]{$uses} uses[/color] left in it.
}
wg-rigged-examine-age = {$minutes ->
    [one] It won't hold together for another minute.
   *[other] It won't hold together for more than {$minutes} minutes.
}
wg-rigged-examine-pieces = It is made of {$pieces}.
wg-rigged-noresale = It is made of rubbish. Nobody will pay for it.

# Lashed tools
wg-lashed-verb = Lash {THE($held)} to it
wg-lashed-verb-message = Ties two plain tools into one with a piece of rubbish. Anyone can take it apart again.
wg-lashed-start = You start tying the two together.
wg-lashed-done = One {$tool}. It will hold.
wg-lashed-already = {CAPITALIZE(THE($item))} is two tools already.
wg-lashed-refuse = You can't lash {THE($item)}. Only plain wirecutters, screwdrivers, wrenches, crowbars and horns will do.
wg-lashed-same-job = Those two do the same job.
wg-lashed-out-of-reach = Hold one tool, and keep the other in your other hand or on the floor beside you.
wg-lashed-no-binding = You need a piece of rubbish to tie them with.
wg-lashed-turned = You turn {THE($half)} outward.
wg-lashed-in-use = Finish what you are doing with it first.
wg-lashed-examine = It is {INDEFINITE($half)} {$half} and {INDEFINITE($other)} {$other}, back to back.
wg-lashed-examine-bound = It is {INDEFINITE($half)} {$half} and {INDEFINITE($other)} {$other}, tied together with {INDEFINITE($binding)} {$binding}.
wg-lashed-examine-pieces = {CAPITALIZE(THE($tool))} is made of {$pieces}.
wg-lashed-examine-turn = {CAPITALIZE(THE($half))} points outward. Use it in your hand to turn it round.

# The name: the front of one tool and the back of the other
wg-lashed-name = {$front}{$back}
wg-lashed-front-anchoring = span
wg-lashed-front-cutting = snip
wg-lashed-front-honking = honk
wg-lashed-front-prying = crow
wg-lashed-front-screwing = screw
wg-lashed-back-anchoring = wrench
wg-lashed-back-cutting = cutter
wg-lashed-back-honking = horn
wg-lashed-back-prying = bar
wg-lashed-back-screwing = driver

# Taking either apart
wg-kitbash-verb-apart = Take apart
wg-kitbash-stuck = Something won't leave your hand.

# Quirks
wg-quirk-rattles = Something in it is loose.
wg-quirk-sparks = It crackles a little.
wg-quirk-sparks-popup = {CAPITALIZE(THE($tool))} spits a few harmless sparks.
wg-quirk-squeaks = It squeaks if you so much as look at it.
wg-quirk-fish = It smells of fish.
wg-quirk-fish-popup = Your hands smell of fish now.
wg-quirk-creaks = It creaks like an old door.
wg-quirk-sticky = It is sticky, and you would rather not know why.
wg-quirk-sticky-popup = You peel your fingers off {THE($tool)}.
wg-quirk-warm = It is oddly warm.
wg-quirk-warm-popup = {CAPITALIZE(THE($tool))} gets a bit warmer.
wg-quirk-crinkles = It crinkles when you move it.
