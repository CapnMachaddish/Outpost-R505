reagent-name-wg-royal-jelly = royal jelly
reagent-desc-wg-royal-jelly = Pale jelly scraped from a hive core. It knits bruises and burns fast but works the heart hard with every sip; more than a jar in the blood at once turns poisonous.
wg-royal-jelly-heart-races = Your heart races.

ent-WGXenoRoyalJellyJar = jar of royal jelly
    .desc = Royal jelly from a xenonid hive core, sealed in a jar. A strong healer with a cost to the heart. Researchers pay well for it. Mix it with black goo in a container to turn every unit of jelly into a unit of goo.

ent-WGXenoEggStasisCase = egg stasis case
    .desc = A powered specimen case. Use it on a dormant xenonid egg to seal the egg inside.
ent-WGXenoEggStasisCaseSealed = egg stasis case
    .desc = A sealed specimen case with a live xenonid egg asleep inside. It runs on its power cell; if that fails, the egg wakes.
    .suffix = Sealed

wg-xeno-egg-stasis-not-dormant = Only a dormant egg can be sealed in.
wg-xeno-egg-stasis-sealing = You start easing the egg into the case...
wg-xeno-egg-stasis-sealed = The case seals with a hiss. The egg inside goes still.
wg-xeno-egg-stasis-examine-dormant = [color=lightblue]The egg inside is dormant.[/color]
wg-xeno-egg-stasis-examine-failing = [color=red]The stasis field is failing. Something inside is moving.[/color]
wg-xeno-egg-stasis-failing = The stasis case loses power. Something inside begins to stir!
wg-xeno-egg-stasis-restored = The stasis case hums back to life.
wg-xeno-egg-stasis-hatched = The stasis case bursts open!
wg-xeno-egg-stasis-verb-break = Break the seal

ent-WGXenoHeartSpecimenT1 = xenonid heart specimen
    .desc = A small acidic heart cut whole from a xenonid. A research server can learn from it. Grind it for 15u of black goo.
ent-WGXenoHeartSpecimenT2 = xenonid heart specimen
    .desc = An acidic heart cut whole from a xenonid. A research server can learn a good deal from it. Grind it for 35u of black goo.
ent-WGXenoHeartSpecimenT3 = xenonid heart specimen
    .desc = A large acidic heart cut whole from a xenonid. A research server can learn a great deal from it. Grind it for 75u of black goo.
ent-WGXenoHeartSpecimenTQ = royal heart specimen
    .desc = The enormous heart of a xenonid queen or king, cut out whole. A research server can learn more from it than from almost anything else. Grind it for 200u of black goo.

wg-xeno-immature-specimen = An immature specimen. It retains its research value but yields only {$amount}u of black goo when ground.
wg-xeno-dissect-verb = Dissect
wg-xeno-dissect-need-scalpel = You need a scalpel or another slicing tool.
wg-xeno-dissect-start = You start cutting into {THE($xeno)}.
wg-xeno-dissect-done = You extract {THE($heart)} and seal a blood sample from {THE($xeno)}.
wg-xeno-dissected-examine = Its chest has been opened and its heart cut out.

wg-xeno-heart-inserted = The server logs the heart: {$points} research points.
wg-xeno-heart-inserted-repeat = The server has studied {$times ->
    [one] a heart of this caste already
   *[other] {$times} hearts of this caste already
}: {$points} research points.
