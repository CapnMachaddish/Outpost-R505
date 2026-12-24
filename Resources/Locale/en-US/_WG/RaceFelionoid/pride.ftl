ent-WGMeatPerson = strip of flesh (person)
    .desc = Raw flesh, clawed off the body of a dead person. There is no mistaking it for animal meat.

wg-felionoid-claw-verb = Claw open
wg-felionoid-claw-verb-animal = Tear a fresh kill open with your claws. Takes twice as long as a knife and gives the same cuts.
wg-felionoid-claw-verb-person = Tear two strips of flesh off someone who died in the last 5 minutes. They keep everything they have, and can still be revived. Admins can see who did it.
wg-felionoid-claw-start = You start to claw { THE($target) } open.
wg-felionoid-claw-start-others = { CAPITALIZE(THE($cat)) } starts to claw { THE($target) } open!
wg-felionoid-claw-done = You claw { THE($target) } open.

wg-felionoid-claw-alive = { CAPITALIZE(THE($target)) } { CONJUGATE-BE($target) } not dead.
wg-felionoid-claw-inside = Take { THE($target) } out of there first.
wg-felionoid-claw-again = { CAPITALIZE(THE($target)) } was clawed open before. There is nothing more to take.
wg-felionoid-claw-metal = There is no flesh on { THE($target) } for you.
wg-felionoid-claw-pet = { CAPITALIZE(THE($target)) } was somebody's pet. Leave them be.
wg-felionoid-claw-old = { CAPITALIZE(THE($target)) } { CONJUGATE-BE($target) } no longer a fresh kill.

wg-felionoid-pride-person-tag = (person)
wg-felionoid-pride-person-dish = { $dish } { wg-felionoid-pride-person-tag }
wg-felionoid-pride-examine-person = [color=#e06060]This is the flesh of a person.[/color]
wg-felionoid-pride-examine = It comes from the kill { $host } shares. Eat it near them and in company.
wg-felionoid-pride-examine-guest = { $guest } is the guest of this meal.
wg-felionoid-pride-guest = { CAPITALIZE(THE($guest)) } is the guest at the kill of { THE($host) }.
wg-felionoid-pride-alone = It would taste better in company.
