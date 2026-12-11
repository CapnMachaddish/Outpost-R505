## Traits

trait-wg-hemophagia-name = Hemophagia
trait-wg-hemophagia-desc = A tumor has replaced your heart. You don't eat or breathe, but the tumor uses blood all the time, faster the harder you work, and you have to keep drinking it to stay alive. Any blood will do. Fresh from a living person it fills you best, and other species' blood leaves its own effects on you for a while. Bottled, injected and cooked blood fills you less, and universal globin fills you but turns your stomach. Your body throws up ordinary food and drink.
trait-wg-hemophagia-masquerade-name = Hemophagia (Masquerade)
trait-wg-hemophagia-masquerade-desc = Same as Hemophagia, but your tumor puts up with ordinary food and drink, so you can eat with everyone else without throwing up. It does nothing for you, though, and every meal leaves you a little queasy.

wg-hemophage-spawn-text = You are a [color=#c00000]Hemophage[/color]. Your tumor always uses blood, faster when you run or fight. Drink blood, or pull someone and use Drain Victim to feed on them; a living person's blood fills you best. The hunger alert shows how hungry you are and the blood alert how much you have. Click the blood alert to see the exact amount.

## Organs

ent-WGOrganHemophageTumor = pulsating tumor
    .desc = It almost looks like a heart, except it's black as coal and grown into a shape no heart should have. Someone was alive because of this thing.

ent-WGOrganHemophageTongue = tongue
    .desc = A fleshy muscle, mostly used for lying. This one is used for drinking.

wg-tumor-corrupted-organ = corrupted { $organ }
wg-tumor-atrophied-organ = atrophied { $organ }
wg-tumor-corrupted-organ-desc = It's shaped like a normal organ, but it's swollen with black, pulsing tissue.

## Actions

ent-WGActionHemophageDormant = Enter Dormant State
    .desc = Put your tumor to sleep. It barely uses any blood and you can eat normal food, but you can't use your other powers, you move slowly and you take a lot more damage. Waking it up again takes a while.
wg-hemophage-action-dormant-enter = Enter Dormant State
wg-hemophage-action-dormant-enter-desc = Put your tumor to sleep. It barely uses any blood and you can eat normal food, but you can't use your other powers, you move slowly and you take a lot more damage. Waking it up again takes a while.
wg-hemophage-action-dormant-exit = Exit Dormant State
wg-hemophage-action-dormant-exit-desc = Wake your tumor back up. Once it's awake, you'll have to wait a while before you can put it to sleep again.

ent-WGActionHemophageRegen = Hemokinetic Regeneration
    .desc = Slowly heal your bruises, cuts and burns using your blood. It works more slowly when you're badly hurt, and not at all while you're starving.
ent-WGActionHemophageClot = Hemokinetic Clot
    .desc = Spend some blood to stop your worst bleeding wound. It's only a quick fix, and the wound opens up again if that limb gets hurt. It doesn't work while you're starving.
ent-WGActionHemophageMaster = Master of the House
    .desc = Take your lungs back from the tumor. You'll need to breathe again, and you'll be slower with half your stamina. If you're starving, your blood slowly comes back up to a full bloodstream, but no further.
ent-WGActionHemophageDrain = Drain Victim
    .desc = Drink blood from the person you're pulling. They can't fight back while you feed. A living person's blood fills you best, and their kind of blood leaves its effects on you for a while.

## Alerts

wg-alert-hemophage-blood-name = Blood
wg-alert-hemophage-blood-desc = How much blood you have, your reserve included. Click to see the exact amount.
wg-alert-hemophage-sated-name = Sated
wg-alert-hemophage-sated-desc = Your reserve is full and your tumor is quiet.
wg-alert-hemophage-fed-name = Fed
wg-alert-hemophage-fed-desc = You have blood to spare in your reserve.
wg-alert-hemophage-hungry-name = Hungry
wg-alert-hemophage-hungry-desc = Your reserve is nearly gone. Feed soon, or the tumor starts on your own blood.
wg-alert-hemophage-starving-name = Starving
wg-alert-hemophage-starving-desc = Your tumor is using up your own blood. You're slower, your powers don't work, and you'll start to feel the blood loss. Feed now.
wg-alert-hemophage-satiated-name = Satiated
wg-alert-hemophage-satiated-desc = Fresh human blood has quieted your tumor. It uses blood more slowly for a while.
wg-alert-hemophage-dormant-name = Dormant
wg-alert-hemophage-dormant-desc = Your tumor is asleep. It barely uses any blood, but you're slow and fragile, and your other powers don't work.
wg-alert-hemophage-nausea-name = Nauseous
wg-alert-hemophage-nausea-desc = Something you took in didn't agree with your tumor. It will pass.
wg-alert-hemophage-meal-name = Blood Effects
wg-alert-hemophage-meal-desc = The last blood you drank from a living person is still affecting you. Click to see how and for how long.
wg-alert-hemophage-regen-name = Hemokinetic Regeneration
wg-alert-hemophage-regen-desc = Your wounds are slowly closing. It's costing you blood.
wg-alert-hemophage-master-name = Master of the House
wg-alert-hemophage-master-desc = You've taken your lungs back from the tumor. You need air again and you're slower, but if you starve, your blood comes back up to a full bloodstream.
wg-alert-hemophage-slave-name = Slave to the Tumor
wg-alert-hemophage-slave-desc = You gave your lungs back to the tumor. It needs a little time to fix them up.

## Messages

wg-hemophage-ran-out = You ran out of blood!
wg-hemophage-convulse = { CAPITALIZE(THE($target)) } convulses as black veins bulge across { POSS-ADJ($target) } skin!
wg-hemophage-blood-level = Blood: { $current }u of { $max }u, { $reserve }u of it in your reserve.
wg-hemophage-blood-too-low = You're starving. You don't have the blood for that!
wg-hemophage-hungry-pang = Your stomach drops. Your tumor wants blood.
wg-hemophage-starving-pang = Your veins ache as the tumor feeds on your own blood.

wg-hemophage-meal-boon = { $name }: { $minutes ->
        [1] 1 more minute.
       *[other] { $minutes } more minutes.
    }
wg-hemophage-meal-cost = { $name }: { $minutes ->
        [1] 1 more minute.
       *[other] { $minutes } more minutes.
    }
wg-hemophage-meal-cost-later = { $name } will follow.

wg-hemophage-dormant-entering = You start to calm your tumor...
wg-hemophage-dormant-leaving = You start to wake your tumor...
wg-hemophage-dormant-cancelled = You lose focus.
wg-hemophage-dormant-start = Your tumor's pulse slows to a crawl. You feel weak, and every step takes effort.
wg-hemophage-dormant-end = Your tumor starts pumping again and blood rushes through your veins. You feel strong again.

wg-hemophage-regen-on = You start pushing blood into your wounds.
wg-hemophage-regen-off = You stop healing yourself.
wg-hemophage-regen-starving = You're starving. You can't spare the blood to heal yourself any more.

wg-hemophage-clot-nothing = You aren't bleeding anywhere!
wg-hemophage-clot-done = The blood in your { $part } thickens and the bleeding stops.
wg-hemophage-clot-reopened = The clot on your { $part } tears open!
wg-hemophage-blood-warmth = Warmth spreads through you as the fresh blood sinks in. Your wounds feel a little better.

wg-hemophage-master-recovering = Your lungs haven't recovered yet.
wg-hemophage-master-on = You take your lungs back from the tumor. You'll have to breathe again.
wg-hemophage-master-off = You let the tumor have your lungs back.
wg-hemophage-slave-start = Relief washes over you as the tumor takes over again.

wg-hemophage-tasted-awful = That tasted awful...
wg-hemophage-nausea = Your stomach turns.

wg-hemophage-drain-no-target = You need to be pulling someone to feed on them!
wg-hemophage-drain-no-consent = {CAPITALIZE(THE($target))} can't be fed on.
wg-hemophage-drain-full = You're already full!
wg-hemophage-drain-dead = You can't feed on the dead!
wg-hemophage-drain-unsuitable = You can't drink { THE($target) }'s blood!
wg-hemophage-drain-holy-victim = { CAPITALIZE(THE($user)) } goes to bite you, then flinches away!
wg-hemophage-drain-holy = { CAPITALIZE(THE($target)) } is blessed! You pull back before you burn yourself.
wg-hemophage-drain-garlic-victim = { CAPITALIZE(THE($user)) } goes to bite you, then recoils in disgust!
wg-hemophage-drain-garlic = { CAPITALIZE(THE($target)) } reeks of garlic! You can't bring yourself to bite.
wg-hemophage-drain-capped = Blood like that won't fill you up any more than this.
wg-hemophage-drain-stopped = You stop feeding.
wg-hemophage-drain-held = { CAPITALIZE(THE($user)) } sinks { POSS-ADJ($user) } teeth into you! You can't break free!
wg-hemophage-drain-victim = { CAPITALIZE(THE($user)) } drinks your blood!
wg-hemophage-feed-donor = { CAPITALIZE(THE($user)) } drinks from you.
wg-hemophage-drain-drink = You drink from { THE($target) }. { $taste }
wg-hemophage-drain-slaked = You're full. You can't drink any more.
wg-hemophage-drain-pale = They're starting to look pale...
wg-hemophage-drain-pale-victim = You feel cold, clammy and very tired...
wg-hemophage-drain-dry = { CAPITALIZE(THE($target)) } is almost bled dry.
wg-hemophage-drain-hesitate = If you take much more from { THE($target) }, it'll kill { OBJECT($target) }. Part of you doesn't care.

## Food and drink

ent-WGFoodBloodRiceRaw = uncooked blood rice
    .desc = A clump of raw rice, drenched in blood.
ent-WGFoodBloodRicePearl = kessen shinju
    .desc = Little balls of sticky rice rolled in fresh blood. Best eaten hot.
ent-WGFoodBloodNoodles = boiled blood noodles
    .desc = Plain noodles boiled in blood. Could use a few more ingredients.
ent-WGFoodBoatNoodles = boat noodles
    .desc = Curly noodles and blood curds in a dark, spiced blood broth. Smells strongly of iron.
ent-WGFoodBloodCurd = blood curd
    .desc = Cooked, set blood, sometimes called blood tofu. Soft, smooth and a little chewy.
ent-WGFoodBloodCake = ti hoeh koe
    .desc = Steamed sticky rice and pig's blood, rolled in sugar. This one is heavy on the blood.
ent-WGFoodBloodSoup = dinuguan
    .desc = A rich, spicy stew of blood curds, vinegar, chili and garlic.

wg-recipe-blood-rice-pearl = kessen shinju recipe
wg-recipe-blood-curd = blood curd recipe
wg-recipe-blood-noodles = blood noodles recipe
wg-recipe-boat-noodles = boat noodles recipe
wg-recipe-blood-cake = ti hoeh koe recipe
wg-recipe-blood-soup = dinuguan recipe

wg-flavor-complex-congealed-blood = like congealed blood
wg-flavor-complex-bloodshot = like thick, rich blood
wg-flavor-complex-bloodshot-base = like a protein shake with a shot in it

reagent-name-wg-bloodshot-base = bloodshot base
reagent-desc-wg-bloodshot-base = The nutrient and alcohol mix that goes into a Bloodshot. Not great on its own.
reagent-name-wg-bloodshot = bloodshot
reagent-desc-wg-bloodshot = A blood cocktail made for hemophages. Tastes like a hangover cure and refills lost blood fast.
reagent-name-wg-taste-suppressor = taste suppressor
reagent-desc-wg-taste-suppressor = A clear medicine that numbs your sense of taste. While it's in you, a hemophage's tumor won't reject food or drink.

wg-reagent-effect-guidebook-suppress-taste =
    { $chance ->
        [1] Dulls
       *[other] chance to dull
    } the sense of taste, so a hemophage's tumor accepts any food

wg-reagent-effect-guidebook-hemophage-feed =
    { $chance ->
        [1] Feeds
       *[other] chance to feed
    } a hemophage's tumor, which takes it as a meal of blood

wg-reagent-effect-condition-guidebook-hemophage =
    the target { $hemophage ->
        [true] is
       *[false] isn't
    } a hemophage

## Ask to feed

ent-WGActionHemophageAskFeed = Ask to Feed
    .desc = Ask a person within reach to let you drink from them. If they agree, you feed for a few seconds, and they can step away to stop you. Blood given freely fills you a little better than a bite.
wg-hemophage-ask-title = Someone asks to feed
wg-hemophage-ask-text = { CAPITALIZE(THE($asker)) } is asking to drink from you. If you accept, { SUBJECT($asker) } will take some of your blood over a few seconds; step away at any time to stop.
wg-hemophage-ask-accept = Let { OBJECT($asker) } drink
wg-hemophage-ask-deny = Refuse
wg-hemophage-ask-no-target = You can only ask a person.
wg-hemophage-ask-pending = You're still waiting for an answer.
wg-hemophage-ask-wait = You asked { THE($target) } not long ago. Give { OBJECT($target) } some time.
wg-hemophage-ask-sent = You ask { THE($target) } if you can drink from { OBJECT($target) }.
wg-hemophage-ask-declined = { CAPITALIZE(THE($target)) } doesn't let you drink.
wg-hemophage-ask-accepted = { CAPITALIZE(THE($target)) } lets you drink.
wg-hemophage-ask-out-of-reach = { CAPITALIZE(THE($target)) } is out of reach.
wg-hemophage-ask-feeding-donor = { CAPITALIZE(THE($user)) } starts to drink from you. Step away to stop { OBJECT($user) }.

## Examine

wg-hemophage-examine-hungry = { CAPITALIZE(SUBJECT($target)) } { CONJUGATE-BE($target) } pale, with dark rings under { POSS-ADJ($target) } eyes.
wg-hemophage-examine-starving = { CAPITALIZE(SUBJECT($target)) } { CONJUGATE-BE($target) } deathly pale, and { POSS-ADJ($target) } lips are grey.
wg-hemophage-examine-bite-mark = { CAPITALIZE(SUBJECT($target)) } { CONJUGATE-HAVE($target) } two small puncture marks on { POSS-ADJ($target) } neck.

## Health analyzer

wg-hemophage-scan = A tumor beats where the heart should be. Blood held in reserve: { $reserve }u.
