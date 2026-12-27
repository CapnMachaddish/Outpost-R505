## Blood meals: the taste a drinker reads, and the short names of each meal's boon and cost.

wg-blood-meal-haemoglobin-taste = It tastes warm and rich, exactly as it should.

wg-blood-meal-argentaglobin-taste = It tastes of cold metal and something very old.
wg-blood-meal-argentaglobin-boon = Dark Sight
wg-blood-meal-argentaglobin-cost = Light Sensitivity

wg-blood-meal-haemocyanin-taste = It tastes of copper coins and seawater.
wg-blood-meal-haemocyanin-boon = Steady Temperature
wg-blood-meal-haemocyanin-cost = Quick Hunger

wg-blood-meal-ammonoglobin-taste = It stings the back of your nose like smelling salts.
wg-blood-meal-ammonoglobin-boon = Cold Immunity
wg-blood-meal-ammonoglobin-cost = Heat Sensitivity

wg-blood-meal-auroglobin-taste = It glitters on your tongue and tastes of honey.
wg-blood-meal-auroglobin-boon = Dulled Pain
wg-blood-meal-auroglobin-cost = Shifting Colours

wg-blood-meal-haemolymph-taste = It is thin and sweet, like nectar left out too long.
wg-blood-meal-haemolymph-boon = Radiation Ward
wg-blood-meal-haemolymph-cost = Cold Sluggishness

wg-blood-meal-sulfoglobin-taste = It tastes of struck matches and bad eggs.
wg-blood-meal-sulfoglobin-boon = Toxin Resistance
wg-blood-meal-sulfoglobin-cost = Goblin Tongue

wg-blood-meal-cytoplasm-taste = It slides down your throat in one cold lump.
wg-blood-meal-cytoplasm-boon = Clotting Blood
wg-blood-meal-cytoplasm-cost = Heavy Nausea

wg-blood-meal-phytoglobin-taste = It tastes of sap and cut grass.
wg-blood-meal-phytoglobin-boon = Slow Hunger
wg-blood-meal-phytoglobin-cost = Heavy Limbs

wg-blood-meal-gluten-taste = It is sweet and grainy, like cake batter.
wg-blood-meal-gluten-boon = Sugar Rush
wg-blood-meal-gluten-cost = Sugar Crash

wg-blood-meal-deep-blue-taste = It burns your throat with a cold, inky bitterness.
wg-blood-meal-deep-blue-boon = Abyssal Sight
wg-blood-meal-deep-blue-cost = Deep-blue Poison

wg-blood-meal-chlorocruorin-taste = It tastes of salt and green water.
wg-blood-meal-chlorocruorin-boon = Slowed Bleeding
wg-blood-meal-chlorocruorin-cost = Salt Thirst

wg-blood-meal-haemerythrin-taste = It tastes faintly of violets and iron.
wg-blood-meal-haemerythrin-boon = Restful Sleep

wg-blood-meal-pinnaglobin-taste = It tastes of brine and the inside of a shell.
wg-blood-meal-pinnaglobin-boon = Healing Rest

wg-blood-meal-melanocruorin-taste = It is thick and smoky, like charred wood.
wg-blood-meal-melanocruorin-boon = Heat Tolerance

wg-blood-meal-coboglobin-taste = It fizzes faintly on your tongue, like a battery.
wg-blood-meal-coboglobin-boon = Radiation Tolerance

wg-blood-meal-haemovanadin-taste = It is sharp and sour, like lemon on a cut.
wg-blood-meal-haemovanadin-boon = Acid Tolerance

wg-blood-meal-cryoglobin-taste = It is so cold it numbs your teeth.
wg-blood-meal-cryoglobin-boon = Cold Tolerance

wg-blood-meal-universal-globin-taste = It is smooth and filling, and it sits badly in your stomach.

wg-blood-meal-zombie-taste = It is rotten, and your whole body rejects it.
wg-blood-meal-zombie-cost = Rotten Blood

wg-blood-meal-hydraulic-fluid-taste = It is oil, not blood, and you cannot keep it down.

wg-blood-meal-animal-taste = It is coarse and gamey, and your stomach turns.
wg-blood-meal-animal-cost = Turned Stomach

wg-blood-meal-unknown-taste = It tastes wrong in a way you cannot name.
wg-blood-meal-unknown-cost = Uneasy Stomach

## Conditions a meal's effects can carry, for the guidebook.

wg-blood-meal-condition-light =
    the target is { $bright ->
        [true] in bright light
       *[false] in the dark
    }

wg-blood-meal-condition-resting =
    the target is { $asleep ->
        [true] asleep
       *[false] asleep, lying down or buckled in
    }
