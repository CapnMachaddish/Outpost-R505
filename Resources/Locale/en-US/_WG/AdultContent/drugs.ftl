# The two adult drugs, in the words of pull request #1214. The lines a user reads reach only someone the drug works on, who
# has Adult content on.

wg-adult-drug-pomelustine = pomelustine
    .desc = A mild aphrodisiac synthesized from pomegranates. Often ingested to provoke desire and arousal.
reagent-name-pomelustine = { WGADULT("wg-adult-drug-pomelustine", "wg-adult-content-plain-drug") }
reagent-desc-pomelustine = { WGADULT("wg-adult-drug-pomelustine.desc", "wg-adult-content-plain-drug.desc") }

wg-adult-drug-libidinozenithine = libidinozenithine
    .desc = A potent aphrodisiac that stresses the circulatory system, with a low overdose threshold.
wg-reagent-name-libidinozenithine = { WGADULT("wg-adult-drug-libidinozenithine", "wg-adult-content-plain-drug") }
wg-reagent-desc-libidinozenithine = { WGADULT("wg-adult-drug-libidinozenithine.desc", "wg-adult-content-plain-drug.desc") }

ent-WGVialPomelustine = { ent-WGVial }
    .desc = { ent-WGVial.desc }
ent-WGVialLibidinozenithine = { ent-WGVial }
    .desc = { ent-WGVial.desc }
ent-WGNeurowareStickPomelustine = data stick ({ wg-neuroware-aphrodisiac })
    .desc = A data stick with a hand-written label. The port only fits a synthetic's maintenance jack.
ent-WGNeurowareStickLibidinozenithine = { ent-WGNeurowareStickPomelustine }
    .desc = { ent-WGNeurowareStickPomelustine.desc }

wg-adult-content-drug-family = aphrodisiacs
wg-drug-family-aphrodisiac = { WGADULT("wg-adult-content-drug-family", "wg-adult-content-plain-drug-family") }

wg-drug-popup-aphrodisiac-1 = Your breathing feels heavier.
wg-drug-popup-aphrodisiac-2 = You feel more sensitive to the touch.
wg-drug-popup-aphrodisiac-3 = Your face feels warm.
wg-drug-popup-aphrodisiac-4 = You can't catch your breath very well.
wg-drug-popup-aphrodisiac-5 = Your clothes feel uncomfortable.
wg-drug-popup-aphrodisiac-6 = The flush in your face is hard to ignore.
wg-drug-popup-aphrodisiac-7 = You need it. Badly.
wg-drug-popup-aphrodisiac-8 = The slightest touch makes you shiver.
wg-drug-popup-aphrodisiac-9 = Your whole body is burning up!
wg-drug-popup-aphrodisiac-10 = Your heart pounds.
wg-drug-popup-aphrodisiac-11 = You can't settle down.
wg-drug-popup-aphrodisiac-12 = Find someone. Anyone.
wg-drug-popup-aphrodisiac-crash-1 = You feel nauseous.
wg-drug-popup-aphrodisiac-crash-2 = You feel lightheaded.
wg-drug-popup-aphrodisiac-crash-3 = You feel your inhibitions normalize.

# On examine, for an examiner with Adult content on.
wg-drug-cue-aphrodisiac-face = [color=#d9b382]{ CAPITALIZE(POSS-ADJ($target)) } pupils are wide, { POSS-ADJ($target) } face flushed.[/color]
wg-drug-cue-aphrodisiac-body-heavy = [color=#d9b382]{ CAPITALIZE(SUBJECT($target)) } { CONJUGATE-BASIC($target, "sway", "sways") } loosely, eyes lingering on others.[/color]
wg-drug-cue-aphrodisiac-body-overdose = [color=#e08a5c]{ CAPITALIZE(SUBJECT($target)) } { CONJUGATE-BASIC($target, "rock", "rocks") } on { POSS-ADJ($target) } feet, listless and fidgety.[/color]

wg-withdrawal-craving-aphrodisiac-1 = Your senses feel dulled.
wg-withdrawal-craving-aphrodisiac-2 = You feel a little... flaccid.
wg-withdrawal-craving-aphrodisiac-3 = Everyone seems much less interesting.
wg-withdrawal-host-craving-aphrodisiac-1 = PROCESS WATCHDOG: { wg-neuroware-aphrodisiac } missing.
wg-withdrawal-host-craving-aphrodisiac-2 = HABIT LOOP: fluid processing idle.
wg-withdrawal-host-craving-aphrodisiac-3 = Social subroutines report low affect.

wg-neuroware-aphrodisiac = pom.g
wg-neuroware-aphrodisiac-banner = pom.g: SOCIAL WEIGHTS RAISED
wg-neuroware-aphrodisiac-fault-1 = UNSIGNED PROCESS: pom.g
wg-neuroware-aphrodisiac-fault-2 = CORE TEMPERATURE ABOVE NOMINAL

wg-adult-trait-dependent-aphrodisiac = Party Starter
    .desc = You start every shift already hooked on aphrodisiacs, with one vial of Pomelustine and a condom to your name, or a data stick of it if you run neuroware. Go more than a few minutes without and the shakes and exhaustion set in. Stay clean long enough and they ease to cravings, but the habit never fades. Performance issues? Never...
trait-wg-dependent-aphrodisiac-name = { WGADULT("wg-adult-trait-dependent-aphrodisiac", "wg-adult-content-plain-trait") }
trait-wg-dependent-aphrodisiac-desc = { WGADULT("wg-adult-trait-dependent-aphrodisiac.desc", "wg-adult-content-plain-trait.desc") }
