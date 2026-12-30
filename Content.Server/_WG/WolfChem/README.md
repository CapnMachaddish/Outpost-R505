# WolfChem

Wolfgate chemistry in three parts, each in its own subfolder: `Narcotics` (street drugs, intoxication and
dependence), `Purity` (a grade any reagent can carry) and `Neuroware` (drug programs for synthetics). The design brief
for all three is [Docs/_WG/WolfChem/DESIGN.md](../../../Docs/_WG/WolfChem/DESIGN.md). `Thermobath` lets better capacitors
raise the thermobath's heating and cooling power (`WGThermoregulatorUpgradeSystem`). `Heating` lets a lit welder or
lighter (`WGFlameHeater`) warm an open beaker, jug or glass it is used on by 10 K or 5 K, two seconds a use.

`Containers` has the reinforced vial and bottle: 60u, no spilling or breaking, printed at a medical lathe once Advanced
Cleaning unlocks the reinforced jug.

Pax can't be obtained in play: no reaction, plant, loot or vendor gives it, and `PaxUnobtainableTest` fails on a new
source. The reagent, its bottle, cigarette and slime stay for admins.

## Bar alcohol

Ethanol doses `WGBarAlcohol` alongside the existing drunk timer. Blood levels of 2, 6, 9 and 12
progressively warm the view, change sound and speech, slow movement and ease pain. After 30 seconds
above threshold, sobering up brings a short stamina and movement hangover. Regular use builds tolerance
and dependence. The Drinker trait starts dependent, with a hip flask of vodka or a neuroware equivalent.
Normal alcohol is independent of adult features.

From 2 units a drunk body can't walk straight. `WGDrunkWalkSystem` swings each step left and right, by up to 8 degrees when
tipsy, 28 from 6 units and 50 from 12, at an unchanged speed. Alcohol tolerance lowers it as it does the double vision.

A human clears 0.012 units of ethanol a second, so each unit keeps a body drunk for about 83 seconds: 8 minutes
for a 50u bottle of beer and 17 for a 30u glass of vodka. Above 18 units it clears 0.032, which keeps spaced drinks from
piling up. Vomiting starts at 26 units and poisoning at 30. Neuroware drinks fade at the same 0.012.

## Narcotics

`WGIntoxicationSystem` selects the most advanced phase, then the greatest strength, within each
family. `WGIntoxicationOverlay` eases each family independently. Organic and neuroware shaders
take a weighted average of active looks from the same world image, with extra weight at overdose.
Trails use the longest active persistence, and the crash grade applies once. Organic opioid softness
shares the DisplayOptions focus pass. Reduced Motion freezes the drug motion and suppresses kicks
and trails. Private drink colours and pleasure effects enter after trail capture. Chat and audio
continue to follow the dominant high.

Street drugs and what they do to a body. Each drug doses a `wgDrugProfile` (tiers with speed, traits, popups and an
overlay, grouped into light, heavy and overdose phases; a crash; neuroware strings). A street drug's level follows the
units left in the blood (`WGDose`), so its metabolism rate sets the length of the high, the analyzer
shows it and purging ends it (rates finer than 0.01 u a tick carry over on the organ, `MetabolizerSystem.Granular.cs`, so a slow organ still clears it); the excess above an overdose flushes at `overdoseHalfLife`. Upstream reagents that dose a
profile (meth, ephedrine, THC, nicotine, the medical opioids) do the same, with their rates and per-tick effects
retuned; only neuroware feeds the level directly, and that part decays by `decay`,
set to the drug's metabolism rate so a twin lasts as long. A fresh dose in the blood also gives a rush (`rushGain`),
a short peak that can reach the heavy tier but never the overdose. `WGIntoxicationSystem` reads the
blood, ticks the levels, announces phase changes, runs tier effects and crashes, and grants trait components (damage
slowdown, halved stuns, pain numbness, Anvil's damper and its Poison repayment); a second combat drug strains the
heart. `WGAlcoholSystem` does the same
for ethanol: the `Drunk` effect's `perUnitInBlood` holds the drunk timer at the ethanol left (`inBloodAbove` for an
overdose one). Other upstream status effects from reagents (rainbows, muting, drowsiness, forced sleep) are held with
`refresh: true` the same way, and `perUnitInBlood` on `GenericStatusEffect` scales the held time by the units left
where a reagent's old length must stay (mute toxin, chloral hydrate, fentanyl); the recreational ones clear slower
so they last as long as they used to. A profile marked `quiet` changes phase without a popup and never counts as a high of its family: the stimulant auto-injector's
`WGCombatStabiliser` gives a light Crystal dose the heavy one's resistances for 200 seconds.
`WGDependenceSystem` builds a per-family habit with tolerance and withdrawal, which only reaching the family's first tier ends; a meter above the withdrawal mark
fades at a quarter of the rate, and six habit traits (stimulant, opioid, Halo, cannabis, nicotine, alcohol; the AdultContent module has a seventh) start a character dependent with a first fix in hand, a copied program stick for a neuroware host; the drinker's habit goes by how drunk the body is (tipsy or more counts, from any source), so spirits, bar drinks and program sticks all count; cannabis and nicotine withdrawal stop at cravings. The client blends the active families and tints incoming chat (`WGDrugChatSystem`) and changes world sounds (`WGDrugAudioSystem`);
`WGDrugSpeechSystem` rushes stimulant speech and trails opioid speech off, and `WGNodSystem` makes a heavy opioid high
nod off: the eyes shut and sound muffles for a few seconds while the body stays up and crawls (`WGNodOverlay`). `WGAnalyzerConditionsSystem` fills the health analyzer's
Conditions tab: each drug level, held status effect, crash and habit, with the reagents behind it, their clearance
time from the organs' rates, the reagents that remove them (`AdjustReagent`) and family antidotes
(`WGClearIntoxication`).

A high also shows from outside and at the helm. `WGDrugCuesSystem` adds examine lines that never name a drug: one for
the face (pupils, skin), which needs uncovered eyes and a close look and shows from a light high, and one for how the
body moves, which shows from a heavy high at any distance and through a sealed suit; drink, crashes and withdrawal
from its second stage have their own, and a neuroware host shows optics and servo faults instead.
`WGDrugPilotingSystem` changes the input a pilot gives a ship (`GetShuttleInputsEvent`): stimulants raise turn and
thrust and twitch the stick in an overdose, and their crash lowers both by more; opioids make the ship trail the stick
and hold it through a nod; cannabis softens the brakes and the turn; alcohol makes the heading wander.
`WGExoticSenseSystem` gives a tier with the `ExoticSense` trait (Chorus) a light on the screen
(`WGExoticSenseOverlay`) towards the nearest rock that would drop at least a shard of exotic matter, 500, 1,000 or
1,500 m out by phase, and makes the carrier it rides gain Drift half again as fast (`WGDriftGainEvent`).

Substances are grown (coca, the opium poppy, cannabis pressed into hash) or cooked through graded reactions, and the
solids keep their grade. Flour cuts cocaine and heroin (`fillers` on `wgReactionPurity`). `WGDeliverySystem` adds powder lines from a baggie and the bong; `WGSecondhandSmokeSystem` puts smoke
gas and a share of everything smoked into the air, and doses whoever breathes it nearby. Products other than hash,
which is legal like cannabis, are Class 3 contraband with grade-scaled prices and a sale tax, and `WGNarcoticGoodsSystem` gives the same marks
(`WGNarcoticMarks`) to any item or movable structure while one of its solutions holds a priced narcotic, a beaker, pill or storage tank as much as a baggie, and to a blank stick that takes a copy; the Strangers dealer sells cut stock, a Reaver
runner (`WGEncounterReaverDealer`, a trader encounter) sells full grade and buys nothing, the bong is
crafted from glass and plastic, and the uplink chemicals tab lists a few. The Bench has three laws
for it and the Medical guide a player page.

Selling at a cargo pallet is where the risk is (`WGNarcoticHeatSystem`). Each seller has a heat of their own: the street
value they sold lately, cooling at `wg.narcotics.heat_cooling` a second and capped at `heat_cap`. A buyer pays in full up
to `heat_free` and then less and less, down to `heat_floor` of the value, and only `heat_glut_floor` for what is sold
past `heat_cap`, where the market is saturated (`WGNarcoticHeatMath.Payout`), so the most a seller earns at full price
is the cooling rate and a stockpile sold at once, or held to the end of the round, fetches a small fraction. The fall is gentle (`heat_scale`), so selling past the line still pays: what it costs is exposure. The line
itself is fuzzy: each seller's sits up to `heat_fuzz` of `heat_free` either side of it, holds through a visit and is
drawn anew once they have kept from selling for `heat_fuzz_time`, so a load can't be sized to it beforehand. Heat follows the player, not the body, and nobody else's price moves. The console shows the cut price, and the
buyer's manner (a popup only the seller sees, before and after a sale) tells them which tier they are in, and when
the last fifth of their line is all that is left. Caelestinus
Security, the TSF and the PDV hear of sales on their channels (`TipChannels`), at most once per `tip_cooldown` for a
seller unless they have grown hotter: only the place while cold, the model of the seller's own ship once past
`heat_free`, and their species and clothing past `heat_hot`. A tip never names anyone, and it goes out from off any
map, so it reaches them from a world whose comms are down and no jammer at the pallet stops it. Past `heat_hot` customs also
puts a warrant out on the seller (`.Warrant`, through Drydock's `WGShipbreakerWarrantSystem`): it names them on the
bounty board, the one place they are named, and pays the players who hurt them in person once they die. Each sale adds
`warrant_share` of what it sold past the line, up to `warrant_cap`; the warrant outlasts the heat and goes with the
body. Smuggling crates, fenced NPC freight and Rook's jobs share this heat. For these transactions, `Sold`
applies the fraction of heat above the threshold to the credits earned before taking the warrant share.
`WantedByCustoms` checks both the current heat tier and the live board entry that Customs funded. `WGNarcoticStockSystem` adds up the narcotics aboard each deeded ship every 30 s
and, from `stock_signature` of street value up, puts a radar blip on its largest lot that every radar in reach sees. At
a contraband pallet narcotics hand in for a point per `turn_in_value` of the street value they hold together
(`WGNarcoticGoodsSystem.TurnIn`), with no flat reward, and the pallet takes every one it counted: seizing a stockpile
pays the same in a tank or in baggies, and splitting one into doses earns nothing more. A point cashes for 2,000,
which at 15,000 a point is about 13% of the value: under the `heat_floor` a dump sells for, so handing in never beats
selling. A shipyard pays nothing for narcotics aboard a hull it buys, nor for what holds them, a tank, a crate's
baggies or a spill (`ShipyardSystem.Narcotics.cs`), so a stockpile can't be sold past the heat inside a ship.
The Underground Black Market's pallets buy none at all: a grid with `WGRefusesNarcotics` (set by the POI) leaves
anything holding narcotics, packed or not, on the pallet and sells the rest (`CargoSystem.Narcotics.cs`).
Every sale pallet does the same in the round's last `wg.narcotics.closing_minutes` (30), counted to the end of the running
countdown or of the one the auto-call will start (`RoundEndSystem.WgTimeLeft`).

Entry points: `WGDose` and `WGClearIntoxication` (entity effects), `SharedWGIntoxicationSystem` (levels, tiers,
`IsNeurowareHost`), `WGIntoxicationSystem.Tick`, `WGDependenceSystem.Tick`, `WGDeliverySystem`,
`WGDrugCuesSystem.GetCues`, `WGDrugPilotingSystem.GetHandling`, `WGExoticSenseSystem.Tick`,
`WGNarcoticHeatSystem` (`Heat`, `Payout`, `Share`, `Sold`, `TipLine`, `Warrant`), `WGNarcoticStockSystem.Scan`, `WGNarcoticGoodsSystem.StreetValue`.

## Purity

A purity grade (0-100%) that any reagent in any solution can carry. A reagent with no grade is standard grade, so
untouched chemistry looks and behaves exactly as before. A graded reagent works at its grade when metabolised (60%
medicine heals 60%), its impure fraction deals Poison (`wg.purity.impurity_damage` per unit, default 1.0;
`wg.purity.narcotic_impurity_damage`, default 6.0, for the Narcotics reagent group), overdose thresholds count
effective units (units x grade), and it sells at its grade.

Grades live in a side table on `Solution` (`Solution.Purity`, keyed by reagent prototype; see `Solution.Purity.cs`),
which `Solution`'s add, split, transfer and remove methods keep in step. They come from:

- Reactions: the product takes the mean grade of the graded reactants it consumes (standard-grade ones don't raise
  it) times the reaction's process factor, set by a `wgReactionPurity` prototype keyed by reaction ID (`optimalTemp`,
  `tolerance`, `floor`, and `drift`, which `WGPurityDriftSystem` rolls into a per-round shift of the optimum). No
  entry means factor 1.0. A reaction that sets into a solid uses the `WGCreateGradedEntity` effect, which passes the
  grade to the spawned item.
- `WGProducePurity` on produce: grades by plant potency, 50% at 0 to 100% at 100.
- `WGSolutionPurity`: fixed grades at map init, for vendor, dealer and loot stock.

Dispensers give standard grade. Touch reactions, tile reactions and fuel ignore grades for now.

`WGPurityTint` sets an appearance flag while one reagent is at or above a grade (99.1% by default); a crystal shard
that good turns blue through a `GenericVisualizer`.

## Neuroware

Drugs for synthetics. A body whose brain organ has `WGNeurowareHost` (the positronic brains) ignores chemical doses
and takes data sticks instead: using a stick on a host loads its program (2 s on yourself, 4 s on someone else),
which feeds the twin drug profile's level at the stick's integrity and gives the drug's rush, so highs, crashes and
dependence all come from the Narcotics part. A full load is the profile's `neuroware.amount`. Copying a stick onto a
blank gives the copy one load at 85% of the source's integrity and costs the source a load and a tenth of its
integrity, so a stick yields at most as many sticks as it has loads; the missing
share makes a running program glitch (stun, a forced beep, scrambled speech, a false HUD fault). A blank used on
anything that holds a drug with a twin (3 s) reads it in and uses it up: the stick's integrity is the drug's grade,
and it takes up to three loads, none larger than a full one. An organic body with the Neural Jack trait
(`WGNeurowarePort`) loads sticks too. It isn't a host: chemical doses still work on it, and a fast program costs it heart
health through the drug profile rather than charge and heat. Blanks print at the autolathe. A written stick is a
narcotic at the market unless its profile is `legal`, as cannabis, nicotine and alcohol are. The Wolfmed synthetic HUD lists what is running as fault lines and its shader is driven by the tier,
Redline's speed costs charge and heat, and a chassis panel reboot stops every program, clears the levels and sobers the body up.

A use gives a full, half or quarter load, set from the stick's alternative verbs (`doseFraction`), so `loads` runs down
in parts; a copy still takes a whole one. `MUTE SOFTWARE` on the chassis panel (`WGChassisComponent.MuteSoftware`)
leaves programs, their reboot advice, the habit line and false faults out of the owner's readout. An overdose and its
advice, the crash after a program and all damage still show. Drinks overdose on how drunk the body is, all of them
together, and the client shows whatever the server still lists.

Drinks and smokes are programs too. `WGAlcohol` (family `Alcohol`) is fed only by sticks: `drunkPerLevel` holds a host's
`Drunk` timer through `WGAlcoholSystem`, at what the same units of ethanol would hold an organic body, and every alcohol
profile on a body counts towards one drunkenness. Bar drinks hold no ethanol until they are metabolised, so a
profile's `encodeFrom` matches a reagent by what it yields (`WGNeurowareSystem.Encode.cs`). The unusual drinks and smokes
are profiles of their own, for their name, banner and fault lines. The booze-o-mat and the cigarette machine stock the
basic sticks, with unusual ones behind the panel and the emag; `WGNeurowareStickVice` puts those in stick loot, among
random bottles and cigarettes, and on `WGNeurowareStickViceSpawner` for mappers. The pocket stick
(`WGNeurowareStickPersonal`, `rewritable`) is a synthetic's hip flask from the contractor's trinkets: it goes back to blank when
it runs out, takes only legal programs and can't be copied from. Each program's name is one string in
`Narcotics/twins.ftl`.

Entry points: `WGNeurowareSystem` (`TryStartLoad`, `Load`, `SetDose`, `TryCopy`, `TryStartEncode`, `Encode`, `Tick`), `WGNeurowareStickComponent`, and the
client partial of `WolfmedSyntheticHudOverlaySystem`. Sticks are in `Resources/Prototypes/_WG/WolfChem/Neuroware`.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/WolfChem/DrowsyNaps/DrowsinessSystem.Naps.cs`](DrowsyNaps/DrowsinessSystem.Naps.cs)
- [`Content.Server/_WG/WolfChem/DrowsyNaps/WGDrowsyNapComponent.cs`](DrowsyNaps/WGDrowsyNapComponent.cs)
- [`Content.Server/_WG/WolfChem/Heating/WGFlameHeaterSystem.cs`](Heating/WGFlameHeaterSystem.cs)
- [`Content.Server/_WG/WolfChem/Narcotics/BotanySystem.Narcotics.cs`](Narcotics/BotanySystem.Narcotics.cs)
- [`Content.Server/_WG/WolfChem/Narcotics/CargoSystem.Narcotics.cs`](Narcotics/CargoSystem.Narcotics.cs)
- [`Content.Server/_WG/WolfChem/Narcotics/HealthAnalyzerSystem.Narcotics.cs`](Narcotics/HealthAnalyzerSystem.Narcotics.cs)
- [`Content.Server/_WG/WolfChem/Narcotics/MetabolizerSystem.Granular.cs`](Narcotics/MetabolizerSystem.Granular.cs)
- [`Content.Server/_WG/WolfChem/Narcotics/RoundEndSystem.Narcotics.cs`](Narcotics/RoundEndSystem.Narcotics.cs)
- [`Content.Server/_WG/WolfChem/Narcotics/ShipyardSystem.Narcotics.cs`](Narcotics/ShipyardSystem.Narcotics.cs)
- [`Content.Server/_WG/WolfChem/Narcotics/WGAlcoholSystem.cs`](Narcotics/WGAlcoholSystem.cs)
- [`Content.Server/_WG/WolfChem/Narcotics/WGAnalyzerConditionsSystem.cs`](Narcotics/WGAnalyzerConditionsSystem.cs)
- [`Content.Server/_WG/WolfChem/Narcotics/WGDeliverySystem.cs`](Narcotics/WGDeliverySystem.cs)
- [`Content.Server/_WG/WolfChem/Narcotics/WGDependenceSystem.cs`](Narcotics/WGDependenceSystem.cs)
- [`Content.Server/_WG/WolfChem/Narcotics/WGDrugCuesSystem.cs`](Narcotics/WGDrugCuesSystem.cs)
- [`Content.Server/_WG/WolfChem/Narcotics/WGDrugPilotingSystem.cs`](Narcotics/WGDrugPilotingSystem.cs)
- [`Content.Server/_WG/WolfChem/Narcotics/WGDrugSpeechSystem.cs`](Narcotics/WGDrugSpeechSystem.cs)
- [`Content.Server/_WG/WolfChem/Narcotics/WGExoticSenseSystem.cs`](Narcotics/WGExoticSenseSystem.cs)
- [`Content.Server/_WG/WolfChem/Narcotics/WGIntoxicationSystem.Blood.cs`](Narcotics/WGIntoxicationSystem.Blood.cs)
- [`Content.Server/_WG/WolfChem/Narcotics/WGIntoxicationSystem.cs`](Narcotics/WGIntoxicationSystem.cs)
- [`Content.Server/_WG/WolfChem/Narcotics/WGIntoxicationSystem.Traits.cs`](Narcotics/WGIntoxicationSystem.Traits.cs)
- [`Content.Server/_WG/WolfChem/Narcotics/WGMetabolismCarryComponent.cs`](Narcotics/WGMetabolismCarryComponent.cs)
- [`Content.Server/_WG/WolfChem/Narcotics/WGNarcoticGoodsSystem.cs`](Narcotics/WGNarcoticGoodsSystem.cs)
- [`Content.Server/_WG/WolfChem/Narcotics/WGNarcoticHeatSystem.cs`](Narcotics/WGNarcoticHeatSystem.cs)
- [`Content.Server/_WG/WolfChem/Narcotics/WGNarcoticHeatSystem.Warrant.cs`](Narcotics/WGNarcoticHeatSystem.Warrant.cs)
- [`Content.Server/_WG/WolfChem/Narcotics/WGNarcoticMarkedComponent.cs`](Narcotics/WGNarcoticMarkedComponent.cs)
- [`Content.Server/_WG/WolfChem/Narcotics/WGNarcoticStockComponent.cs`](Narcotics/WGNarcoticStockComponent.cs)
- [`Content.Server/_WG/WolfChem/Narcotics/WGNarcoticStockSystem.cs`](Narcotics/WGNarcoticStockSystem.cs)
- [`Content.Server/_WG/WolfChem/Narcotics/WGNodSystem.cs`](Narcotics/WGNodSystem.cs)
- [`Content.Server/_WG/WolfChem/Narcotics/WGPilotImpairmentComponent.cs`](Narcotics/WGPilotImpairmentComponent.cs)
- [`Content.Server/_WG/WolfChem/Narcotics/WGRefusesNarcoticsComponent.cs`](Narcotics/WGRefusesNarcoticsComponent.cs)
- [`Content.Server/_WG/WolfChem/Narcotics/WGSecondhandSmokeSystem.cs`](Narcotics/WGSecondhandSmokeSystem.cs)
- [`Content.Server/_WG/WolfChem/Neuroware/WGNeurowarePortComponent.cs`](Neuroware/WGNeurowarePortComponent.cs)
- [`Content.Server/_WG/WolfChem/Neuroware/WGNeurowareSystem.cs`](Neuroware/WGNeurowareSystem.cs)
- [`Content.Server/_WG/WolfChem/Neuroware/WGNeurowareSystem.Dose.cs`](Neuroware/WGNeurowareSystem.Dose.cs)
- [`Content.Server/_WG/WolfChem/Neuroware/WGNeurowareSystem.Encode.cs`](Neuroware/WGNeurowareSystem.Encode.cs)
- [`Content.Server/_WG/WolfChem/Purity/BotanySystem.Purity.cs`](Purity/BotanySystem.Purity.cs)
- [`Content.Server/_WG/WolfChem/Purity/WGCreateGradedEntity.cs`](Purity/WGCreateGradedEntity.cs)
- [`Content.Server/_WG/WolfChem/Purity/WGProducePurityComponent.cs`](Purity/WGProducePurityComponent.cs)
- [`Content.Server/_WG/WolfChem/Purity/WGPurityDriftSystem.cs`](Purity/WGPurityDriftSystem.cs)
- [`Content.Server/_WG/WolfChem/Purity/WGPuritySystem.cs`](Purity/WGPuritySystem.cs)
- [`Content.Server/_WG/WolfChem/Purity/WGPurityTesterComponent.cs`](Purity/WGPurityTesterComponent.cs)
- [`Content.Server/_WG/WolfChem/Purity/WGPurityTesterSystem.cs`](Purity/WGPurityTesterSystem.cs)
- [`Content.Server/_WG/WolfChem/Purity/WGPurityTintComponent.cs`](Purity/WGPurityTintComponent.cs)
- [`Content.Server/_WG/WolfChem/Purity/WGPurityTintSystem.cs`](Purity/WGPurityTintSystem.cs)
- [`Content.Server/_WG/WolfChem/Purity/WGSolutionPurityComponent.cs`](Purity/WGSolutionPurityComponent.cs)
- [`Content.Server/_WG/WolfChem/Purity/WGSolutionPuritySystem.cs`](Purity/WGSolutionPuritySystem.cs)
- [`Content.Server/_WG/WolfChem/Thermobath/WGThermoregulatorUpgradeComponent.cs`](Thermobath/WGThermoregulatorUpgradeComponent.cs)
- [`Content.Server/_WG/WolfChem/Thermobath/WGThermoregulatorUpgradeSystem.cs`](Thermobath/WGThermoregulatorUpgradeSystem.cs)

### Shared

- [`Content.Shared/_WG/WolfChem/Heating/WGFlameHeaterComponent.cs`](../../../Content.Shared/_WG/WolfChem/Heating/WGFlameHeaterComponent.cs)
- [`Content.Shared/_WG/WolfChem/Narcotics/Delivery/WGBaggieSystem.cs`](../../../Content.Shared/_WG/WolfChem/Narcotics/Delivery/WGBaggieSystem.cs)
- [`Content.Shared/_WG/WolfChem/Narcotics/Delivery/WGDeliveryComponents.cs`](../../../Content.Shared/_WG/WolfChem/Narcotics/Delivery/WGDeliveryComponents.cs)
- [`Content.Shared/_WG/WolfChem/Narcotics/SharedWGIntoxicationSystem.cs`](../../../Content.Shared/_WG/WolfChem/Narcotics/SharedWGIntoxicationSystem.cs)
- [`Content.Shared/_WG/WolfChem/Narcotics/WGAnalyzerConditions.cs`](../../../Content.Shared/_WG/WolfChem/Narcotics/WGAnalyzerConditions.cs)
- [`Content.Shared/_WG/WolfChem/Narcotics/WGClearIntoxication.cs`](../../../Content.Shared/_WG/WolfChem/Narcotics/WGClearIntoxication.cs)
- [`Content.Shared/_WG/WolfChem/Narcotics/WGDependenceComponent.cs`](../../../Content.Shared/_WG/WolfChem/Narcotics/WGDependenceComponent.cs)
- [`Content.Shared/_WG/WolfChem/Narcotics/WGDose.cs`](../../../Content.Shared/_WG/WolfChem/Narcotics/WGDose.cs)
- [`Content.Shared/_WG/WolfChem/Narcotics/WGDrugProfilePrototype.cs`](../../../Content.Shared/_WG/WolfChem/Narcotics/WGDrugProfilePrototype.cs)
- [`Content.Shared/_WG/WolfChem/Narcotics/WGDrunkWalkSystem.cs`](../../../Content.Shared/_WG/WolfChem/Narcotics/WGDrunkWalkSystem.cs)
- [`Content.Shared/_WG/WolfChem/Narcotics/WGExoticSenseComponent.cs`](../../../Content.Shared/_WG/WolfChem/Narcotics/WGExoticSenseComponent.cs)
- [`Content.Shared/_WG/WolfChem/Narcotics/WGIntoxicationComponent.cs`](../../../Content.Shared/_WG/WolfChem/Narcotics/WGIntoxicationComponent.cs)
- [`Content.Shared/_WG/WolfChem/Narcotics/WGNarcoticHeatMath.cs`](../../../Content.Shared/_WG/WolfChem/Narcotics/WGNarcoticHeatMath.cs)
- [`Content.Shared/_WG/WolfChem/Narcotics/WGNarcoticsCVars.cs`](../../../Content.Shared/_WG/WolfChem/Narcotics/WGNarcoticsCVars.cs)
- [`Content.Shared/_WG/WolfChem/Narcotics/WGNeurowareHostComponent.cs`](../../../Content.Shared/_WG/WolfChem/Narcotics/WGNeurowareHostComponent.cs)
- [`Content.Shared/_WG/WolfChem/Narcotics/WGSedation.cs`](../../../Content.Shared/_WG/WolfChem/Narcotics/WGSedation.cs)
- [`Content.Shared/_WG/WolfChem/Neuroware/WGNeurowareComponents.cs`](../../../Content.Shared/_WG/WolfChem/Neuroware/WGNeurowareComponents.cs)
- [`Content.Shared/_WG/WolfChem/Purity/ChemicalReactionSystem.Purity.cs`](../../../Content.Shared/_WG/WolfChem/Purity/ChemicalReactionSystem.Purity.cs)
- [`Content.Shared/_WG/WolfChem/Purity/Solution.Purity.cs`](../../../Content.Shared/_WG/WolfChem/Purity/Solution.Purity.cs)
- [`Content.Shared/_WG/WolfChem/Purity/WGPurityCVars.cs`](../../../Content.Shared/_WG/WolfChem/Purity/WGPurityCVars.cs)
- [`Content.Shared/_WG/WolfChem/Purity/WGPurityText.cs`](../../../Content.Shared/_WG/WolfChem/Purity/WGPurityText.cs)
- [`Content.Shared/_WG/WolfChem/Purity/WGPurityTintVisuals.cs`](../../../Content.Shared/_WG/WolfChem/Purity/WGPurityTintVisuals.cs)
- [`Content.Shared/_WG/WolfChem/Purity/WGReactionPurityPrototype.cs`](../../../Content.Shared/_WG/WolfChem/Purity/WGReactionPurityPrototype.cs)
- [`Content.Shared/_WG/WolfChem/Thermobath/ThermoregulatorSystem.Power.cs`](../../../Content.Shared/_WG/WolfChem/Thermobath/ThermoregulatorSystem.Power.cs)

### Client

- [`Content.Client/_WG/WolfChem/Narcotics/WGDrugAudioSystem.cs`](../../../Content.Client/_WG/WolfChem/Narcotics/WGDrugAudioSystem.cs)
- [`Content.Client/_WG/WolfChem/Narcotics/WGDrugChatSystem.cs`](../../../Content.Client/_WG/WolfChem/Narcotics/WGDrugChatSystem.cs)
- [`Content.Client/_WG/WolfChem/Narcotics/WGExoticSenseOverlay.cs`](../../../Content.Client/_WG/WolfChem/Narcotics/WGExoticSenseOverlay.cs)
- [`Content.Client/_WG/WolfChem/Narcotics/WGExoticSenseSystem.cs`](../../../Content.Client/_WG/WolfChem/Narcotics/WGExoticSenseSystem.cs)
- [`Content.Client/_WG/WolfChem/Narcotics/WGIntoxicationOverlay.cs`](../../../Content.Client/_WG/WolfChem/Narcotics/WGIntoxicationOverlay.cs)
- [`Content.Client/_WG/WolfChem/Narcotics/WGIntoxicationSystem.cs`](../../../Content.Client/_WG/WolfChem/Narcotics/WGIntoxicationSystem.cs)
- [`Content.Client/_WG/WolfChem/Narcotics/WGNodOverlay.cs`](../../../Content.Client/_WG/WolfChem/Narcotics/WGNodOverlay.cs)
- [`Content.Client/_WG/WolfChem/Narcotics/WolfmedDiagnosticPanel.Conditions.cs`](../../../Content.Client/_WG/WolfChem/Narcotics/WolfmedDiagnosticPanel.Conditions.cs)
- [`Content.Client/_WG/WolfChem/Neuroware/WolfmedSyntheticHudOverlaySystem.Neuroware.cs`](../../../Content.Client/_WG/WolfChem/Neuroware/WolfmedSyntheticHudOverlaySystem.Neuroware.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/WolfChem/Containers/ReinforcedContainersTest.cs`](../../../Content.IntegrationTests/Tests/_WG/WolfChem/Containers/ReinforcedContainersTest.cs)
- [`Content.IntegrationTests/Tests/_WG/WolfChem/DrowsyNaps/DrowsyNapTest.cs`](../../../Content.IntegrationTests/Tests/_WG/WolfChem/DrowsyNaps/DrowsyNapTest.cs)
- [`Content.IntegrationTests/Tests/_WG/WolfChem/Heating/FlameHeaterTest.cs`](../../../Content.IntegrationTests/Tests/_WG/WolfChem/Heating/FlameHeaterTest.cs)
- [`Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/AlcoholTest.cs`](../../../Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/AlcoholTest.cs)
- [`Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/AnalyzerConditionsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/AnalyzerConditionsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/DeliveryTest.cs`](../../../Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/DeliveryTest.cs)
- [`Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/DependenceTest.cs`](../../../Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/DependenceTest.cs)
- [`Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/DrugCuesTest.cs`](../../../Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/DrugCuesTest.cs)
- [`Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/DrugPilotingTest.cs`](../../../Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/DrugPilotingTest.cs)
- [`Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/DrugSpeechTest.cs`](../../../Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/DrugSpeechTest.cs)
- [`Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/ExoticSenseTest.cs`](../../../Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/ExoticSenseTest.cs)
- [`Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/HarvestedNarcoticMarksTest.cs`](../../../Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/HarvestedNarcoticMarksTest.cs)
- [`Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/HeroinSedationTest.cs`](../../../Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/HeroinSedationTest.cs)
- [`Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/IntoxicationTest.cs`](../../../Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/IntoxicationTest.cs)
- [`Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/LowBloodDrunkTest.cs`](../../../Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/LowBloodDrunkTest.cs)
- [`Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/NarcoticHandInTest.cs`](../../../Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/NarcoticHandInTest.cs)
- [`Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/NarcoticHeatTest.cs`](../../../Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/NarcoticHeatTest.cs)
- [`Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/NarcoticRefusalTest.cs`](../../../Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/NarcoticRefusalTest.cs)
- [`Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/NarcoticTipPlanetTest.cs`](../../../Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/NarcoticTipPlanetTest.cs)
- [`Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/NodTest.cs`](../../../Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/NodTest.cs)
- [`Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/RadioProbeSystem.cs`](../../../Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/RadioProbeSystem.cs)
- [`Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/SecondhandSmokeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/SecondhandSmokeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/StatusInBloodTest.cs`](../../../Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/StatusInBloodTest.cs)
- [`Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/SubstanceTest.cs`](../../../Content.IntegrationTests/Tests/_WG/WolfChem/Narcotics/SubstanceTest.cs)
- [`Content.IntegrationTests/Tests/_WG/WolfChem/Neuroware/NeurowareTest.cs`](../../../Content.IntegrationTests/Tests/_WG/WolfChem/Neuroware/NeurowareTest.cs)
- [`Content.IntegrationTests/Tests/_WG/WolfChem/Neuroware/ViceStickTest.cs`](../../../Content.IntegrationTests/Tests/_WG/WolfChem/Neuroware/ViceStickTest.cs)
- [`Content.IntegrationTests/Tests/_WG/WolfChem/PaxUnobtainableTest.cs`](../../../Content.IntegrationTests/Tests/_WG/WolfChem/PaxUnobtainableTest.cs)
- [`Content.IntegrationTests/Tests/_WG/WolfChem/Purity/PurityTest.cs`](../../../Content.IntegrationTests/Tests/_WG/WolfChem/Purity/PurityTest.cs)

### Unit tests

- [`Content.Tests/_WG/WolfChem/Narcotics/WGNarcoticHeatMathTest.cs`](../../../Content.Tests/_WG/WolfChem/Narcotics/WGNarcoticHeatMathTest.cs)
- [`Content.Tests/_WG/WolfChem/Purity/SolutionPurityTest.cs`](../../../Content.Tests/_WG/WolfChem/Purity/SolutionPurityTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/WolfChem/Containers/reinforced.yml`](../../../Resources/Prototypes/_WG/WolfChem/Containers/reinforced.yml)
- [`Resources/Prototypes/_WG/WolfChem/Narcotics/encounters.yml`](../../../Resources/Prototypes/_WG/WolfChem/Narcotics/encounters.yml)
- [`Resources/Prototypes/_WG/WolfChem/Narcotics/Entities/dealer.yml`](../../../Resources/Prototypes/_WG/WolfChem/Narcotics/Entities/dealer.yml)
- [`Resources/Prototypes/_WG/WolfChem/Narcotics/Entities/delivery.yml`](../../../Resources/Prototypes/_WG/WolfChem/Narcotics/Entities/delivery.yml)
- [`Resources/Prototypes/_WG/WolfChem/Narcotics/Entities/marks.yml`](../../../Resources/Prototypes/_WG/WolfChem/Narcotics/Entities/marks.yml)
- [`Resources/Prototypes/_WG/WolfChem/Narcotics/Entities/produce.yml`](../../../Resources/Prototypes/_WG/WolfChem/Narcotics/Entities/produce.yml)
- [`Resources/Prototypes/_WG/WolfChem/Narcotics/Entities/reaver_dealer.yml`](../../../Resources/Prototypes/_WG/WolfChem/Narcotics/Entities/reaver_dealer.yml)
- [`Resources/Prototypes/_WG/WolfChem/Narcotics/Entities/solids.yml`](../../../Resources/Prototypes/_WG/WolfChem/Narcotics/Entities/solids.yml)
- [`Resources/Prototypes/_WG/WolfChem/Narcotics/Entities/vials.yml`](../../../Resources/Prototypes/_WG/WolfChem/Narcotics/Entities/vials.yml)
- [`Resources/Prototypes/_WG/WolfChem/Narcotics/guidebook.yml`](../../../Resources/Prototypes/_WG/WolfChem/Narcotics/guidebook.yml)
- [`Resources/Prototypes/_WG/WolfChem/Narcotics/listings.yml`](../../../Resources/Prototypes/_WG/WolfChem/Narcotics/listings.yml)
- [`Resources/Prototypes/_WG/WolfChem/Narcotics/profiles.yml`](../../../Resources/Prototypes/_WG/WolfChem/Narcotics/profiles.yml)
- [`Resources/Prototypes/_WG/WolfChem/Narcotics/reactions.yml`](../../../Resources/Prototypes/_WG/WolfChem/Narcotics/reactions.yml)
- [`Resources/Prototypes/_WG/WolfChem/Narcotics/reagents.yml`](../../../Resources/Prototypes/_WG/WolfChem/Narcotics/reagents.yml)
- [`Resources/Prototypes/_WG/WolfChem/Narcotics/Recipes/baggie.yml`](../../../Resources/Prototypes/_WG/WolfChem/Narcotics/Recipes/baggie.yml)
- [`Resources/Prototypes/_WG/WolfChem/Narcotics/Recipes/bong.yml`](../../../Resources/Prototypes/_WG/WolfChem/Narcotics/Recipes/bong.yml)
- [`Resources/Prototypes/_WG/WolfChem/Narcotics/Recipes/hash.yml`](../../../Resources/Prototypes/_WG/WolfChem/Narcotics/Recipes/hash.yml)
- [`Resources/Prototypes/_WG/WolfChem/Narcotics/Recipes/vial.yml`](../../../Resources/Prototypes/_WG/WolfChem/Narcotics/Recipes/vial.yml)
- [`Resources/Prototypes/_WG/WolfChem/Narcotics/shaders.yml`](../../../Resources/Prototypes/_WG/WolfChem/Narcotics/shaders.yml)
- [`Resources/Prototypes/_WG/WolfChem/Narcotics/tags.yml`](../../../Resources/Prototypes/_WG/WolfChem/Narcotics/tags.yml)
- [`Resources/Prototypes/_WG/WolfChem/Narcotics/traits.yml`](../../../Resources/Prototypes/_WG/WolfChem/Narcotics/traits.yml)
- [`Resources/Prototypes/_WG/WolfChem/Neuroware/lathe.yml`](../../../Resources/Prototypes/_WG/WolfChem/Neuroware/lathe.yml)
- [`Resources/Prototypes/_WG/WolfChem/Neuroware/loadout.yml`](../../../Resources/Prototypes/_WG/WolfChem/Neuroware/loadout.yml)
- [`Resources/Prototypes/_WG/WolfChem/Neuroware/loot.yml`](../../../Resources/Prototypes/_WG/WolfChem/Neuroware/loot.yml)
- [`Resources/Prototypes/_WG/WolfChem/Neuroware/shaders.yml`](../../../Resources/Prototypes/_WG/WolfChem/Neuroware/shaders.yml)
- [`Resources/Prototypes/_WG/WolfChem/Neuroware/sticks.yml`](../../../Resources/Prototypes/_WG/WolfChem/Neuroware/sticks.yml)
- [`Resources/Prototypes/_WG/WolfChem/Neuroware/traits.yml`](../../../Resources/Prototypes/_WG/WolfChem/Neuroware/traits.yml)
- [`Resources/Prototypes/_WG/WolfChem/Purity/Entities/Objects/purity_tester.yml`](../../../Resources/Prototypes/_WG/WolfChem/Purity/Entities/Objects/purity_tester.yml)
- [`Resources/Prototypes/_WG/WolfChem/Purity/Recipes/lathe.yml`](../../../Resources/Prototypes/_WG/WolfChem/Purity/Recipes/lathe.yml)

### Localization

- [`Resources/Locale/en-US/_WG/WolfChem/Containers/containers.ftl`](../../../Resources/Locale/en-US/_WG/WolfChem/Containers/containers.ftl)
- [`Resources/Locale/en-US/_WG/WolfChem/Heating/heating.ftl`](../../../Resources/Locale/en-US/_WG/WolfChem/Heating/heating.ftl)
- [`Resources/Locale/en-US/_WG/WolfChem/Narcotics/analyzer.ftl`](../../../Resources/Locale/en-US/_WG/WolfChem/Narcotics/analyzer.ftl)
- [`Resources/Locale/en-US/_WG/WolfChem/Narcotics/cues.ftl`](../../../Resources/Locale/en-US/_WG/WolfChem/Narcotics/cues.ftl)
- [`Resources/Locale/en-US/_WG/WolfChem/Narcotics/dealer.ftl`](../../../Resources/Locale/en-US/_WG/WolfChem/Narcotics/dealer.ftl)
- [`Resources/Locale/en-US/_WG/WolfChem/Narcotics/delivery.ftl`](../../../Resources/Locale/en-US/_WG/WolfChem/Narcotics/delivery.ftl)
- [`Resources/Locale/en-US/_WG/WolfChem/Narcotics/dependence.ftl`](../../../Resources/Locale/en-US/_WG/WolfChem/Narcotics/dependence.ftl)
- [`Resources/Locale/en-US/_WG/WolfChem/Narcotics/guidebook.ftl`](../../../Resources/Locale/en-US/_WG/WolfChem/Narcotics/guidebook.ftl)
- [`Resources/Locale/en-US/_WG/WolfChem/Narcotics/intoxication.ftl`](../../../Resources/Locale/en-US/_WG/WolfChem/Narcotics/intoxication.ftl)
- [`Resources/Locale/en-US/_WG/WolfChem/Narcotics/market.ftl`](../../../Resources/Locale/en-US/_WG/WolfChem/Narcotics/market.ftl)
- [`Resources/Locale/en-US/_WG/WolfChem/Narcotics/speech.ftl`](../../../Resources/Locale/en-US/_WG/WolfChem/Narcotics/speech.ftl)
- [`Resources/Locale/en-US/_WG/WolfChem/Narcotics/substances.ftl`](../../../Resources/Locale/en-US/_WG/WolfChem/Narcotics/substances.ftl)
- [`Resources/Locale/en-US/_WG/WolfChem/Narcotics/twins.ftl`](../../../Resources/Locale/en-US/_WG/WolfChem/Narcotics/twins.ftl)
- [`Resources/Locale/en-US/_WG/WolfChem/Neuroware/neuroware.ftl`](../../../Resources/Locale/en-US/_WG/WolfChem/Neuroware/neuroware.ftl)
- [`Resources/Locale/en-US/_WG/WolfChem/Purity/purity.ftl`](../../../Resources/Locale/en-US/_WG/WolfChem/Purity/purity.ftl)
- [`Resources/Locale/en-US/_WG/WolfChem/Thermobath/thermobath.ftl`](../../../Resources/Locale/en-US/_WG/WolfChem/Thermobath/thermobath.ftl)

### Textures

- [`Resources/Textures/_WG/WolfChem/Narcotics/Hydroponics/coca.rsi/`](../../../Resources/Textures/_WG/WolfChem/Narcotics/Hydroponics/coca.rsi/)
- [`Resources/Textures/_WG/WolfChem/Narcotics/Hydroponics/opium_poppy.rsi/`](../../../Resources/Textures/_WG/WolfChem/Narcotics/Hydroponics/opium_poppy.rsi/)
- [`Resources/Textures/_WG/WolfChem/Narcotics/Objects/baggie.rsi/`](../../../Resources/Textures/_WG/WolfChem/Narcotics/Objects/baggie.rsi/)
- [`Resources/Textures/_WG/WolfChem/Narcotics/Objects/bong.rsi/`](../../../Resources/Textures/_WG/WolfChem/Narcotics/Objects/bong.rsi/)
- [`Resources/Textures/_WG/WolfChem/Narcotics/Objects/powder_line.rsi/`](../../../Resources/Textures/_WG/WolfChem/Narcotics/Objects/powder_line.rsi/)
- [`Resources/Textures/_WG/WolfChem/Narcotics/Objects/solids.rsi/`](../../../Resources/Textures/_WG/WolfChem/Narcotics/Objects/solids.rsi/)
- [`Resources/Textures/_WG/WolfChem/Narcotics/Objects/vial.rsi/`](../../../Resources/Textures/_WG/WolfChem/Narcotics/Objects/vial.rsi/)
- [`Resources/Textures/_WG/WolfChem/Narcotics/Shaders/intoxication.swsl`](../../../Resources/Textures/_WG/WolfChem/Narcotics/Shaders/intoxication.swsl)
- [`Resources/Textures/_WG/WolfChem/Narcotics/Shaders/intoxication_trail.swsl`](../../../Resources/Textures/_WG/WolfChem/Narcotics/Shaders/intoxication_trail.swsl)
- [`Resources/Textures/_WG/WolfChem/Neuroware/Objects/stick.rsi/`](../../../Resources/Textures/_WG/WolfChem/Neuroware/Objects/stick.rsi/)
- [`Resources/Textures/_WG/WolfChem/Neuroware/Shaders/neuroware.swsl`](../../../Resources/Textures/_WG/WolfChem/Neuroware/Shaders/neuroware.swsl)

### Guidebook

- [`Resources/ServerInfo/_WG/WolfChem/Narcotics/Narcotics.md`](../../../Resources/ServerInfo/_WG/WolfChem/Narcotics/Narcotics.md)

### Docs

- [`Docs/_WG/WolfChem/DESIGN.md`](../../../Docs/_WG/WolfChem/DESIGN.md)

## Non-modular edits

- [`Content.Client/Chemistry/UI/ChemMasterWindow.xaml.cs`](../../../Content.Client/Chemistry/UI/ChemMasterWindow.xaml.cs): the chemical dispenser's amounts
- [`Content.Client/UserInterface/Systems/Chat/ChatUIController.cs`](../../../Content.Client/UserInterface/Systems/Chat/ChatUIController.cs): chat seen through the local player's high, before tags split the message text
- [`Content.IntegrationTests/Pair/TestPair.cs`](../../../Content.IntegrationTests/Pair/TestPair.cs): records radio sends for the narcotic heat test
- [`Content.Server/_NF/Contraband/Systems/ContrabandTurnInSystem.cs`](../../_NF/Contraband/Systems/ContrabandTurnInSystem.cs)
  - the street value of the narcotics handed in, summed over the pallets
  - narcotics hand in for what they hold together
- [`Content.Server/_NF/Shipyard/Systems/ShipyardSystem.cs`](../../_NF/Shipyard/Systems/ShipyardSystem.cs): a hull sale pays nothing for narcotics, which sell at a pallet under heat
- [`Content.Server/Body/Systems/BloodstreamSystem.cs`](../../Body/Systems/BloodstreamSystem.cs)
  - low blood holds a mild drunkenness
  - low blood's mild drunkenness
  - held at a mild level that never builds up and wears off once the blood is back.
- [`Content.Server/Body/Systems/MetabolizerSystem.cs`](../../Body/Systems/MetabolizerSystem.cs)
  - impurity damage
  - a rate below 0.01 u a tick builds up instead of rounding to nothing
  - a graded reagent works at its grade
  - the impure fraction is toxic
  - a tick that only carries a slow rate over still takes a slot
- [`Content.Server/Body/Systems/StomachSystem.cs`](../../Body/Systems/StomachSystem.cs)
  - read before the removal prunes it
  - a digested reagent keeps its grade
- [`Content.Server/Botany/Systems/BotanySystem.Produce.cs`](../../Botany/Systems/BotanySystem.Produce.cs)
  - narcotic produce is graded by potency
  - produce that grew a street drug is a narcotic
- [`Content.Server/Cargo/Systems/CargoSystem.Shuttle.cs`](../../Cargo/Systems/CargoSystem.Shuttle.cs): a grid that refuses narcotics leaves them on the pallet
- [`Content.Server/Cargo/Systems/PricingSystem.cs`](../../Cargo/Systems/PricingSystem.cs): a reagent is worth its grade
- [`Content.Server/Chemistry/EntitySystems/ChemMasterSystem.cs`](../../Chemistry/EntitySystems/ChemMasterSystem.cs)
  - read before the removal prunes it
  - the reagent keeps its grade on the way out of the buffer
  - the reagent keeps its grade on the way into the buffer
- [`Content.Server/Drowsiness/DrowsinessSystem.cs`](../../Drowsiness/DrowsinessSystem.cs)
  - drowsy naps end by themselves
  - adds the ForcedSleep status as before, and remembers who it put to sleep
- [`Content.Server/EntityEffects/EffectConditions/ReagentThreshold.cs`](../../EntityEffects/EffectConditions/ReagentThreshold.cs): thresholds count effective units (units x grade)
- [`Content.Server/EntityEffects/Effects/Drunk.cs`](../../EntityEffects/Effects/Drunk.cs): drunkenness that follows the reagent in the blood
- [`Content.Server/EntityEffects/Effects/StatusEffects/GenericStatusEffect.cs`](../../EntityEffects/Effects/StatusEffects/GenericStatusEffect.cs): status time that follows the reagent in the blood
- [`Content.Server/Medical/HealthAnalyzerSystem.cs`](../../Medical/HealthAnalyzerSystem.cs): drug levels, held effects and dependence
- [`Content.Shared/_Onyx/Medical/HealthAnalyzerChemicalInfo.cs`](../../../Content.Shared/_Onyx/Medical/HealthAnalyzerChemicalInfo.cs): the reagent's grade
- [`Content.Shared/Chemistry/Components/Solution.cs`](../../../Content.Shared/Chemistry/Components/Solution.cs)
  - a handled state gets a copy, so prediction can't write into the cached server state
  - copy the grades
  - a state's copy keeps the solution's name and reaction flag
  - a standard-grade addition dilutes a graded reagent
  - drop grades of reagents scaled away
  - drop grades of removed reagents
  - an empty solution has no grades
  - the remove and re-add below would lose grades
  - both halves keep their grades
  - the split-off solution takes the grades of what it received
  - RemoveAllSolution below would drop grades
  - blend each reagent with the other solution's grade
  - keep the grades of reagents that stay
- [`Content.Shared/Chemistry/EntitySystems/SharedSolutionContainerSystem.cs`](../../../Content.Shared/Chemistry/EntitySystems/SharedSolutionContainerSystem.cs): goggles show grades
- [`Content.Shared/Chemistry/Reaction/ChemicalReactionSystem.cs`](../../../Content.Shared/Chemistry/Reaction/ChemicalReactionSystem.cs)
  - read before the reactants go
  - the product takes the reaction's grade
- [`Content.Shared/Chemistry/SharedChemMaster.cs`](../../../Content.Shared/Chemistry/SharedChemMaster.cs)
  - the chemical dispenser's amounts
  - grades of Reagents
  - grades of BufferReagents
- [`Content.Shared/MedicalScanner/HealthAnalyzerScannedUserMessage.cs`](../../../Content.Shared/MedicalScanner/HealthAnalyzerScannedUserMessage.cs): drug levels, held effects and dependence
- [`Content.Shared/Movement/Systems/SharedMoverController.cs`](../../../Content.Shared/Movement/Systems/SharedMoverController.cs)
  - the drunk stumble
  - the drunk can't walk straight
- [`Content.Shared/Temperature/Components/ThermoregulatorComponent.cs`](../../../Content.Shared/Temperature/Components/ThermoregulatorComponent.cs): parts change it, and the client predicts the temperature
- [`Resources/Locale/en-US/_Mono/reagents/narcotics.ftl`](../../../Resources/Locale/en-US/_Mono/reagents/narcotics.ftl): the crystal takes 25u since Monolith's fent buff, and leftover fent explodes
- [`Resources/Prototypes/_EinsteinEngines/Entities/Mobs/Player/silicon_base.yml`](../../../Resources/Prototypes/_EinsteinEngines/Entities/Mobs/Player/silicon_base.yml): neuroware twins apply these to a synthetic's own body
- [`Resources/Prototypes/_ES/Reagents/gases.yml`](../../../Resources/Prototypes/_ES/Reagents/gases.yml): thin haze from smoking is harmless; fire-thick smoke still chokes
- [`Resources/Prototypes/_Impstation/Reagents/biological.yml`](../../../Resources/Prototypes/_Impstation/Reagents/biological.yml): held while it is in the blood instead of piling up each tick
- [`Resources/Prototypes/_Mono/Catalogs/Fills/Lockers/salvmaint_locker.yml`](../../../Resources/Prototypes/_Mono/Catalogs/Fills/Lockers/salvmaint_locker.yml): neuroware sticks turn up in maintenance lockers
- [`Resources/Prototypes/_Mono/CorticalBorer/cortical_borer_chemicals.yml`](../../../Resources/Prototypes/_Mono/CorticalBorer/cortical_borer_chemicals.yml): Pax can no longer be obtained in play, so borers cannot inject it
- [`Resources/Prototypes/_Mono/Entities/Objects/Misc/solids.yml`](../../../Resources/Prototypes/_Mono/Entities/Objects/Misc/solids.yml)
  - fits a baggie
  - 800 a unit, between crystal and cocaine, 10000 -> 20000
- [`Resources/Prototypes/_Mono/PointsOfInterest/underground.yml`](../../../Resources/Prototypes/_Mono/PointsOfInterest/underground.yml): the black market's pallets won't buy narcotics
- [`Resources/Prototypes/_Mono/Reagents/letoferol.yml`](../../../Resources/Prototypes/_Mono/Reagents/letoferol.yml): drunkenness follows the units in the blood
- [`Resources/Prototypes/_Mono/Reagents/medicine.yml`](../../../Resources/Prototypes/_Mono/Reagents/medicine.yml)
  - only in an overdose, like its jitter
  - drunkenness follows the units in the blood
- [`Resources/Prototypes/_Mono/Reagents/narcotics.yml`](../../../Resources/Prototypes/_Mono/Reagents/narcotics.yml)
  - doses the Heroin profile at one and a half strength
  - held while it is in the blood instead of piling up each tick
  - held at the units left, as long as it used to pile up to
  - drunkenness follows the units in the blood
- [`Resources/Prototypes/_Mono/Recipes/Lathes/med_assembler.yml`](../../../Resources/Prototypes/_Mono/Recipes/Lathes/med_assembler.yml): was 10, what the pen now holds
- [`Resources/Prototypes/_Mono/Recipes/Reactions/fentanyl.yml`](../../../Resources/Prototypes/_Mono/Recipes/Reactions/fentanyl.yml): under 25u it waits instead of eating the fentanyl for no crystal
- [`Resources/Prototypes/_NF/Body/Organs/goblin_organs.yml`](../../../Resources/Prototypes/_NF/Body/Organs/goblin_organs.yml): at full rate the stomach cleared ethanol before it could make a goblin drunk
- [`Resources/Prototypes/_NF/Entities/Markers/Spawners/Random/dungeon_items_medical.yml`](../../../Resources/Prototypes/_NF/Entities/Markers/Spawners/Random/dungeon_items_medical.yml): Pax can no longer be obtained in play
- [`Resources/Prototypes/_NF/Entities/Objects/Specific/Hydroponics/leaves.yml`](../../../Resources/Prototypes/_NF/Entities/Objects/Specific/Hydroponics/leaves.yml): fits a baggie
- [`Resources/Prototypes/_NF/Entities/Objects/Specific/Medical/hypospray.yml`](../../../Resources/Prototypes/_NF/Entities/Objects/Specific/Medical/hypospray.yml)
  - the dose is smaller, and lasts about six minutes
  - was 10, about 17 minutes at crystal's clearance
  - the resistances 10 u of desoxyephedrine gave for its first 200 seconds
- [`Resources/Prototypes/_NF/Loadouts/contractor_loadout_groups.yml`](../../../Resources/Prototypes/_NF/Loadouts/contractor_loadout_groups.yml): a synthetic's flask
- [`Resources/Prototypes/_NF/Reagents/Consumables/Drink/drinks.yml`](../../../Resources/Prototypes/_NF/Reagents/Consumables/Drink/drinks.yml): was 0.25, 25 times what the blood clears, so it piled up for an hour
- [`Resources/Prototypes/_NF/Recipes/Lathes/Packs/medical.yml`](../../../Resources/Prototypes/_NF/Recipes/Lathes/Packs/medical.yml): prints beside the reinforced jug
- [`Resources/Prototypes/_Onyx/Reagents/Medicine/medicine.yml`](../../../Resources/Prototypes/_Onyx/Reagents/Medicine/medicine.yml)
  - medical opioids build dependence slowly through the Opium profile
  - medical opioids build dependence slowly through the Heroin profile
- [`Resources/Prototypes/Body/Organs/moth.yml`](../../../Resources/Prototypes/Body/Organs/moth.yml): at full rate the stomach cleared ethanol before it could make a moth drunk
- [`Resources/Prototypes/Catalog/Fills/Crates/botany.yml`](../../../Resources/Prototypes/Catalog/Fills/Crates/botany.yml): drug crops come only from this crate and dealers
- [`Resources/Prototypes/Catalog/VendingMachines/Inventories/boozeomat.yml`](../../../Resources/Prototypes/Catalog/VendingMachines/Inventories/boozeomat.yml): a synthetic drinks from a stick
- [`Resources/Prototypes/Catalog/VendingMachines/Inventories/chemvend.yml`](../../../Resources/Prototypes/Catalog/VendingMachines/Inventories/chemvend.yml): Pax can no longer be obtained in play
- [`Resources/Prototypes/Catalog/VendingMachines/Inventories/cigs.yml`](../../../Resources/Prototypes/Catalog/VendingMachines/Inventories/cigs.yml)
  - a synthetic smokes from a stick, or reads a cigarette into a blank
  - a synthetic smokes from a stick
- [`Resources/Prototypes/Entities/Markers/Spawners/Random/Food_Drinks/drinks_bottles.yml`](../../../Resources/Prototypes/Entities/Markers/Spawners/Random/Food_Drinks/drinks_bottles.yml): a synthetic's drink turns up among the bottles
- [`Resources/Prototypes/Entities/Markers/Spawners/Random/maintenance.yml`](../../../Resources/Prototypes/Entities/Markers/Spawners/Random/maintenance.yml): neuroware sticks turn up in maintenance
- [`Resources/Prototypes/Entities/Markers/Spawners/Random/Salvage/tables_loot.yml`](../../../Resources/Prototypes/Entities/Markers/Spawners/Random/Salvage/tables_loot.yml): neuroware sticks turn up in salvage treasure
- [`Resources/Prototypes/Entities/Markers/Spawners/Random/smokables.yml`](../../../Resources/Prototypes/Entities/Markers/Spawners/Random/smokables.yml)
  - a synthetic's smoke turns up among the cigarettes
  - Pax can no longer be obtained in play
- [`Resources/Prototypes/Entities/Mobs/NPCs/elemental.yml`](../../../Resources/Prototypes/Entities/Mobs/NPCs/elemental.yml): Pax can no longer be obtained in play
- [`Resources/Prototypes/Entities/Objects/Consumable/Food/produce.yml`](../../../Resources/Prototypes/Entities/Objects/Consumable/Food/produce.yml): Pax can no longer be obtained in play
- [`Resources/Prototypes/Entities/Objects/Consumable/Smokeables/Cigarettes/cigarette.yml`](../../../Resources/Prototypes/Entities/Objects/Consumable/Smokeables/Cigarettes/cigarette.yml): the THC cigarette held plant fertiliser instead of THC
- [`Resources/Prototypes/Entities/Objects/Consumable/Smokeables/Cigarettes/packs.yml`](../../../Resources/Prototypes/Entities/Objects/Consumable/Smokeables/Cigarettes/packs.yml): Pax can no longer be obtained in play
- [`Resources/Prototypes/Entities/Objects/Specific/chemistry-bottles.yml`](../../../Resources/Prototypes/Entities/Objects/Specific/chemistry-bottles.yml): an injector pen fills a bottle, as it does a beaker
- [`Resources/Prototypes/Entities/Objects/Specific/Hydroponics/leaves.yml`](../../../Resources/Prototypes/Entities/Objects/Specific/Hydroponics/leaves.yml)
  - fits a baggie
  - fits a baggie and a bong bowl
- [`Resources/Prototypes/Entities/Objects/Specific/Medical/randompill.yml`](../../../Resources/Prototypes/Entities/Objects/Specific/Medical/randompill.yml): Pax can no longer be obtained in play
- [`Resources/Prototypes/Entities/Objects/Tools/lighters.yml`](../../../Resources/Prototypes/Entities/Objects/Tools/lighters.yml): heats an open beaker while lit, half as fast as a welder
- [`Resources/Prototypes/Entities/Objects/Tools/welders.yml`](../../../Resources/Prototypes/Entities/Objects/Tools/welders.yml): heats an open beaker while lit
- [`Resources/Prototypes/Entities/Structures/Machines/chemistry.yml`](../../../Resources/Prototypes/Entities/Structures/Machines/chemistry.yml)
  - cold enough for crystal shards and opium resin
  - better capacitors heat and cool faster, as a hot plate's do
- [`Resources/Prototypes/Entities/Structures/Specific/Anomaly/anomalies.yml`](../../../Resources/Prototypes/Entities/Structures/Specific/Anomaly/anomalies.yml): Pax can no longer be obtained in play
- [`Resources/Prototypes/Guidebook/medical.yml`](../../../Resources/Prototypes/Guidebook/medical.yml): drugs, grades and neuroware
- [`Resources/Prototypes/Hydroponics/randomChemicals.yml`](../../../Resources/Prototypes/Hydroponics/randomChemicals.yml): Pax can no longer be obtained in play
- [`Resources/Prototypes/Hydroponics/seeds.yml`](../../../Resources/Prototypes/Hydroponics/seeds.yml)
  - the opium poppy is a poppy mutation
  - Pax can no longer be obtained in play, so world peas grow without it
- [`Resources/Prototypes/Nyanotrasen/Reagents/Consumable/Drink/alcohol.yml`](../../../Resources/Prototypes/Nyanotrasen/Reagents/Consumable/Drink/alcohol.yml): was 0.33, scaled to the slower clearance
- [`Resources/Prototypes/Reagents/cleaning.yml`](../../../Resources/Prototypes/Reagents/cleaning.yml)
  - held while it is in the blood instead of piling up each tick
  - held while it is being digested instead of piling up each tick
- [`Resources/Prototypes/Reagents/Consumable/Drink/alcohol.yml`](../../../Resources/Prototypes/Reagents/Consumable/Drink/alcohol.yml)
  - was 0.5, drunk lasts while ethanol does and a drink lasts about twice as long as upstream
  - track alcohol tolerance and hangovers alongside the drunk timer
  - a very drunk body clears faster, so spaced drinks don't pile up into poisoning
  - was 15, raised since ethanol builds up further at the slower clearance
  - was 1, scaled to the slower clearance
  - was -1, scaled to the slower clearance
  - was 0.04, scaled to the slower clearance
  - was 12, raised since ethanol builds up further at the slower clearance
  - drunkenness follows the ethanol left in the blood
- [`Resources/Prototypes/Reagents/medicine.yml`](../../../Resources/Prototypes/Reagents/medicine.yml)
  - drunkenness follows the units in the blood
  - Dylovene flushes combat drugs, Redline and Anvil
  - only in an overdose, like its jitter
  - held while it is in the blood instead of piling up each tick
  - Psicodine calms empathogen and cannabis highs
  - Haloperidol brings down stimulant and psychedelic highs
- [`Resources/Prototypes/Reagents/narcotics.yml`](../../../Resources/Prototypes/Reagents/narcotics.yml)
  - crystal sells by grade
  - crystal stays in the blood for minutes, so per-tick numbers below are cut to match
  - was -1 a tick at 50x the clearance
  - was -0.5
  - was 0.75 a tick at 50x the clearance
  - was 2 a tick at 50x the clearance
  - was 2
  - the crystal high and its effects last while it stays in the blood
  - doses the Crystal profile for its overlay, dependence and crash
  - the speed is on the Crystal profile's tiers, so tolerance and the Burst twin get it
  - stun resistance is a trait of the Crystal profile's heavy tier
  - stamina-crit resistance and no damage slowdown are traits of the Crystal profile's heavy tier
  - clears with the rest of the crystal
  - builds the stimulant habit; it keeps its own speed, so it doesn't raise Crystal's level
  - a cannabis high lasts while the THC stays in the blood
  - doses the Cannabis profile
  - was -1 a tick at 25x the clearance
  - held while THC is in the blood instead of piling up 16 s a tick
  - nicotine builds up in the blood over a cigarette
  - doses the Nicotine profile, which is what builds the habit
  - was -0.2 a tick at 50x the clearance
  - was -0.1
  - clears slower so the high lasts as long as before
  - scaled to the slower clearance
  - held while it is in the blood instead of piling up each tick
  - drunkenness follows the units in the blood
  - held at the units left, as long as it used to pile up to
- [`Resources/Prototypes/Reagents/toxins.yml`](../../../Resources/Prototypes/Reagents/toxins.yml)
  - held while it is in the blood instead of piling up each tick
  - held at the units left, as long as it used to pile up to
  - clears slower so the high lasts as long as before
- [`Resources/Prototypes/Recipes/Lathes/Packs/engineering.yml`](../../../Resources/Prototypes/Recipes/Lathes/Packs/engineering.yml): blank data sticks print at the autolathe
- [`Resources/Prototypes/Recipes/Lathes/Packs/medical.yml`](../../../Resources/Prototypes/Recipes/Lathes/Packs/medical.yml): purity testers print with the chemistry kit
- [`Resources/Prototypes/Recipes/Reactions/chemicals.yml`](../../../Resources/Prototypes/Recipes/Reactions/chemicals.yml): Pax can no longer be obtained in play, so its reaction is gone
- [`Resources/Prototypes/Research/civilianservices.yml`](../../../Resources/Prototypes/Research/civilianservices.yml): unlocked with the reinforced jug
- [`Resources/Prototypes/XenoArch/effects.yml`](../../../Resources/Prototypes/XenoArch/effects.yml): Pax can no longer be obtained in play

<!-- WOLFGATE-GENERATED END -->
