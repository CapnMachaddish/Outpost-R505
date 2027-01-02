# Moyo

The Moyo, a playable species from the abyssal plains of an ocean world, with a body, blood and medicine of its own.

> **Advanced species.** A Moyo breaks most of the habits other species teach, and a player who has not read the
> guidebook page runs a real risk of dying early and easily, veterans included: a hardsuit other than the abyssal one
> cooks them unless they wear the cold suit under it, water is
> spent by the void, by running and by their own core, the bare body takes more from blades, bullets, lasers, shocks
> and flashes, and only deep-blue refills their deep-blue outside of natural regeneration: a deep-blue pack, or
> deep-blue hung on a drip. No blood pack does, and copper only helps a living body rebuild it.
> The guidebook page opens with the same warning; keep the two in step when the mechanics change.

A playable species from the abyssal plains of an ocean world. Pick it in character setup like any other; the
guidebook page under Species says what the body does, and the page under Medical (Treating a Moyo) says what a medic
needs. In short: Moyo do not breathe and ignores pressure; in
vacuum their membrane seals and they spend water instead of heat, freezing only once Parched and never overheating;
they cannot slip;
deep-blue runs through them instead of blood and poisons anyone else it gets into; cold barely touches them while
heat, lasers, shocks and blades hurt more, and a hardsuit other than the abyssal one cooks them unless a cold suit is
under it; plasma and uranium feed them. A vent on their back
clears radiation on its own, sheds the body's heat into the air once it runs hot, and gives them the Purge
action, which dumps their radiation and toxin load on everyone in a 3 tile radius and fires by itself in a toxic coma. The
membrane knits its own wounds for water but not when bleeding, and a lost arm, leg, hand or foot grows back. The antennae are a weak torch
on the action bar, and the antennae and tail are coloured per layer in the creator; the torch takes the antenna tips'
colour, and speech in light shows as a short pulse of it. A Moyo is issued the abyssal survival kit in place of a
breather box. The tail is the default but can be
taken off, as for every species. The body is matched to the human female's (a male Moyo's head and torso to the human
male's), so a Moyo wears every undergarment a human can and takes the default anatomy preset.

Four things help new players and the people around them. **Sense** also reads the Moyo's own water, heat and deep-blue,
with the time left, and the body speaks up when a suit that will cook it goes on (**Feel** below). Anyone can water and
cool a Moyo by pouring or spraying water on its bare membrane (**Just add water**). A Moyo right-clicks itself to pick
one of five moods for its lights (**Mood of the lights**). The free Shelf-Born trait makes ordinary hardsuits and
running safe, and takes the void, battery charging and regrowth away (**Shelf-Born**).

The body is the Moyo's own art, copied from the art project's game-ready masters. `Mobs/Species/moyo_parts.rsi`
holds the ten greyscale parts on the human female outline without ears (so every jumpsuit, the `jumpsuit-female`
displacement map and the held-item positions fit as they do a human) and the `full` icon; the game tints the parts
with the skin colour. A male profile wears `head_m` and `torso_m`, the human male head and torso reshaded the same way
(Kiki, 2026-12-06; no male clothing variants are promised), and every other profile the `_f` pair: the Head and Chest
layers look up a `Male`/`Female` variant of their base sprite by name, with no fallback, so `species.yml` declares both. `Mobs/Customization/moyo_markings.rsi` holds the sixteen body markings as white masters split per body part,
and `Markings/moyo.yml` makes one marking prototype per part, so each draws on its own limb's layer and goes with the
limb; the player picks a marking per part, as a lizard's stripes work. The defaults are the art project's colours.
Every body marking is `unshaded`: the body is bioluminescent, so they show in the dark (the creator's Glow switch is
therefore absent on them). The antennae and tail are lit like the skin they grow from and only their tips glow:
`layerShaders`, a per-sprite shader this module adds to `MarkingPrototype` (marked edits there and in the client's
`HumanoidAppearanceSystem`), puts `unshaded` on the tip states alone. With no marking-wide shader the two get the Glow
switch, which lights the whole of either (playtest of 2026-12-03; until then both glowed whole). By default the tips
are a bright cyan (`#5ae2ff`) and the rest takes the skin colour, and the antenna tips are redrawn with opaque pixels,
since their faint fade read as a smudge once the stalk stopped glowing (Kiki, 2026-12-06). The parts, wounds and meat are Moyo's own (see **Parts and
wounds** below). The antennae, tail and the five pieces of Abyss clothing
(suit, gloves, thigh-highs, formal dress, scout armour) are the commissioned Equinox SS13 art, converted by
`Tools/_WG/Moyo/dmi_to_rsi.py` from the `.dmi` files; run it again to refresh the RSIs when the art changes. A
marking draws every facing at one depth, and facing south the tail is behind the body with only its tips showing,
which the top-most Tail layer put on the chest and on whatever anatomy the profile adds; so the converter splits each
tail state's south frame into a `_BEHIND` state that the marking maps to the `TailBehind` layer, under the body, and
leaves the other facings in a `_FRONT` state, with `colorLinks` giving each half the same colour, the way the
Genitals module splits every tail.
The clothing is offered in character setup to every species (Kiki, 2026-12-03; Moyo only before), in every
jumpsuit, gloves, outer-clothing and shoes
loadout group that carries the Meridian clothing, which is every job's: `Tools/_WG/Moyo/loadouts.py` writes those
marked blocks, adds a new piece to every block that fills its slot, a hand-written one too, and strips the block from a
group whose subgroup carries it (the loadout window lists both, so the Pilot and Mercenary tabs would show each piece
twice) and from a hidden group no window shows, such as a role's badge or boots picked by default; run it again after
an upstream merge brings new groups. A commented-out line in a `subgroups` list no longer ends the list for the script,
which had left the Mercenary jumpsuit and outer-clothing tabs showing each piece twice. Two kinds of group it does not
reach were filled by hand (playtest of 2026-11-30): `ContractorJumpsuit`, which has no Meridian jumpsuit block, so the
Pilot and Mercenary jumpsuit groups now take the suit from it as a subgroup; and the twelve `WGShipCrew*OuterClothing`
groups in `_WG/RoundSetup/loadout_groups.yml`, copies of the jobs' outer groups that have to be kept in step by hand.
`Tools/_WG/Moyo/gen_moyo_icons.py` draws the module's alert and action icons, the
Still Antennae toggle among them.

The Moyo clothing, the Abyss pieces above and the outfits below, is recolourable since 2026-12-12 (Kiki: "greyscale
as a straight conversion"): the art project split each sprite into one to three grey colour layers
(`<state>-<n>-c<N>`, as the Gags module reads them), and each item's `WGGags` default colours rebuild today's look,
within a few levels on most pixels (the scout armour's highlights shift most). Players pick colours in the loadout
window and at the ClothesMate. The hooded cloak's hood follows the cloak's material once it is recoloured
(`WGGagsParts`). The layered RSIs are the art project's, not the converters': running `dmi_to_rsi.py` or
`outfits_to_rsi.py` again would put the single-colour sprites back.

Six more outfits come from the Moyo art project (Kiki, 2026-12-07; `Entities/Clothing/outfits.yml`): four
jumpsuits (basic and commoner bodysuits, cartel suit, sailor uniform), the cartel overcoat as outer clothing, and a
hooded cloak for the neck whose hood toggles up as the stock hooded cloaks' do and hides hair and antennae. They are
plain clothing for any species, with no armour, warmth or speed. Since 2026-12-12 they are in character setup too:
`loadouts.py` gives every group that offers a slot they fill a "Moyo outfits" block of its own, ahead of the Meridian
one, and the overcoat is in the twelve ship crew groups by hand. The ClothesMate sells them and the five Abyss pieces
above (a marked block in `clothesmate.yml`), and the PMC liberation station the laminar blade below, beside the machete
(`weaponryworks.yml`); `MoyoStockTest` fails for a piece with a Moyo sprite that no Contractor can pick or no vendor
sells. The holo suit, royal suit, cartel royal suit and royal gown were
packed with them and taken out again the same day: they wait for another art pass. The art is pixel art
drawn with Claude and approved by Kiki, the cartel overcoat hand-drawn by Kiki, after the RimWorld mod "Moyo - From
the Depth" by Nemonian (used with permission) and Kiki's reference images, CC-BY-SA-3.0.
`Tools/_WG/Moyo/outfits_to_rsi.py` packs the art project's worn sheets into the RSIs and makes each icon from the
south facing, since no icons were drawn; run it again when a sheet changes.

Six rhinophore and seven tail variants come from the art project too (Kiki, 2026-12-11; handoff
`HANDOFF-tails-rhinophores.md` in the art folder): `moyo_rhinophores.rsi` (48x48), `moyo_tails.rsi` and
`moyo_tail_ribbon.rsi` (64x32), and thirteen markings in `Markings/moyo.yml` built like the antennae and tail. They are
not tied to a species, so they carry no `speciesRestriction`; a species takes them where its marking limits give
`HeadTop` or `Tail` a point, and on one `HeadTop` point they replace the ears. A species whose limits set
`onlyWhitelisted` (Avali, Vox, arachnids and six more) is the exception: it takes only markings that name it, so the
variants are not offered there. Each tail's south frame is drawn
in its `_BEHIND` states already. The frilled tail is built on the commissioned Equinox tail; the other twelve are
original, drawn by script for the art project and approved by Kiki, CC-BY-SA-3.0.

Three additions of 2026-12-09:

- **Digitigrade legs** (`leg_style.yml`, the LegStyle module's toggle). `Mobs/Species/digitigrade_moyo.rsi` is the
  Moyo's own greyscale on the human digitigrade outline pixel for pixel, so the human suit, female jumpsuit and shoe
  maps fit and the style copies the human one. The fourteen leg and foot markings are redrawn for these legs in
  `Mobs/Customization/moyo_markings_digi.rsi` under the same state names (Kiki chose redrawn art over LegStyle's
  automatic reshape, which broke the thin rings and seams in side views); the style's `markingSwaps` draws them in
  place of the plantigrade ones and leaves them unreshaped. Kiki's ruling of 2026-12-01 stands: no taller shoe map,
  so the Abyss thigh-highs are cut at the knee on these legs.
- **The abyssal hardsuit** (`Entities/Clothing/hardsuit.yml`, Kiki's art from `aseprite/moyo_armor_1.png` and
  `moyo_helmet_1.png`, packed by `outfits_to_rsi.py`). Since 2026-12-11 a child of the basic hardsuit and helmet, so
  its armour, speed and prices are theirs; before that it had half their protection. `WGLoadoutMoyoAbyssHardsuit` sits
  beside the basic hardsuit in every group that offers it, for every species, behind the same `ContractorT1` gate.
  AstroVend, the EVA vendor, sells it beside the spatio hardsuit at the basic one's price (a marked line in
  `astrovend.yml`): five in a station machine, and no limit at Otho Kessler's shop, which stocks from the POI machine.
  It has no insulation of its own (`TemperatureProtection` at 1). `WGMoyoWaterFeedSystem` (`WGMoyoWaterFeedComponent`
  on the suit) does that work instead:
  - Heat out: all that a body has over its normal temperature, so the suit does not cook a Moyo, and a thousandth of
    the rest, so space does not freeze one. It holds pressure, so the membrane stays open inside; before 2026-12-11 the
    cold came straight in, and putting the helmet on in space (as internals need) took the skin from 310 to 209 K in
    five seconds.
  - Water: while a Moyo's internals draw on a tank with water vapour in it, wherever that tank is, the suit tops thirst
    up to the Okay line, at most 2 thirst a second, at 144 thirst a mole (a mole of water is 18 u, and a unit drunk is
    8 thirst). A tank that is not connected is left alone. Any other gas does nothing for a Moyo.
  - Cooling: while that water flows, a thousandth of the heat outside gets in, the body is cooled to 1 K over normal
    (6 kW at most, 0.0014 mol a kilojoule, the vent's own price), an overheated core follows, and running sheds its
    heat as steam (`WGMoyoExertionSystem` asks `IsCooled`). Measured in the air of Fervidus, at 100 C and in its
    caverns at 140 C: the skin holds at 311.2 K, against 373 K without.
  The tanks are DeltaV's `WaterVaporTank` family (the Feroxi's), sold by the tank dispenser. A filled standard tank
  holds 2.05 mol: about 49 minutes standing on Fervidus, 12 of running without a stop there, or an hour in station air.
  The EVA vendor sells this suit as it is. `WGClothingOuterHardsuitAbyssRecolour` and its helmet are the same suit in
  the art project's grey layers (2026-12-12), and it is the one the loadout gives, so its colours can be picked there;
  the helmet's shell follows the suit's trim and its lights the suit's lights once those are recoloured.
- **The laminar cartel blade** (`Entities/Objects/Weapons/laminar_blade.yml`, `WGMoyoLaminarBlade`; the art project's
  sword handover of 2026-12-09, after Nemonian's `LMR_CBlade`). The machete's numbers (Slash 32, `DisarmMalus`, back or
  suit storage), and 7 more slash when held in two hands. Its glow is a greyscale `-glow-c1` partner of
  every state, drawn unshaded and recoloured as `WGGags` colour 1 (`#a855f7` by default); the Gags module's
  `WGGlowPartnerLayers` adds the partners in hand and on the back, and loadout colours now reach an item packed into
  storage. Its melee marks take the glow (`WGMeleeTintFromGags`) and a slash leaves a crescent echo
  (`WGMeleeEcho`, `Effects/laminar_blade_echo.rsi`), both in the MeleeCombat module. Bodies have no layer for suit
  storage, so an item there draws over everything, tails included; `WGClothingLayer` (`layer: back`) draws the blade at
  the back slot's place in either slot, under the hair, neck slots and tail. `WGLoadoutMoyoLaminarBlade` sits
  beside the machete in `ContractorFirearm` and the mercenary weapon group, for every species, at the machete's price.

Heat gear for the Hot exped tier, 2026-12-12 (Kiki's rulings: a cold suit and a cooling field, both open to every
species, and no stronger Moyo suits; `Entities/Clothing/heat_gear.yml`, the art project's art). In 50 C air a Moyo
in a jumpsuit passes its heat damage line within a minute; with either piece it stays under the Hot alert, running
or not, and 200 C air (Burning) overwhelms both. The warming field, for the cold, came later:

- **The cold suit** (`WGClothingUniformMoyoColdSuit`, jumpsuit slot), a body glove with coolant lines, built on the
  stock greyscale jumpsuit so it fits every body that one does. It carries the hardsuit's `WGMoyoWaterFeed` from the
  jumpsuit slot (`slot`), without the insulation (`insulates: false`): it lets heat out freely, and while the water
  flows it takes the air's heat into the water as it arrives and cools the body as the hardsuit does, both from the
  same 6 kW. So it works in open air and under any hardsuit or modsuit, and running sheds as steam. A body runs one
  feed: the abyssal hardsuit's (`priority` 1) over the cold suit's. On anything without the sealed membrane it is
  only clothing. Measured in 50 C air: the skin peaks at 311.2 K, with the Hot alert at 311.8 K; a filled tank
  lasts about 8 1/2 minutes in that air in the open, longer under a hardsuit. 100 C open air overwhelms it.
- **The cooling field** (`WGClothingNeckMoyoCoolingField`, neck slot, `WGMoyoCoolingFieldSystem`), a pendant on a
  small cell (0.5 W, about 12 minutes on the cell it comes with), toggled by its action. Running, it holds off 95 %
  of the heat the air brings in, up to 3 kW, and cools the body to 1 K over normal, up to 2 kW; inside it running
  sheds as steam (`WGMoyoExertionSystem`). It covers air up to about 70 C and gives way above. It will not form
  inside a suit that holds pressure (`PressureProtection` on the outer suit) or beside a running energy shield, and
  a running one goes out when either arrives, with a popup: a body has three neck slots, so the shared slot alone
  would not keep the two apart. It lights in its third colour, its gem
  turns unshaded, and the client draws a faint rim in the field colour around the wearer
  (`WGMoyoCoolingFieldVisualsSystem`, the EnergyShield module's skin shader with no cells); an examine line says so.
- **The warming field** (`WGClothingNeckMoyoWarmingField`), the cooling field's twin for the cold, 2026-12-31, made for
  cold-blooded crew: the same component with `warms: true`, the same sprite in warm colours, the same cell and refusals.
  It holds in 95 % of the heat the air takes, up to 3 kW, and warms the body to 1 K under normal, up to 2 kW. A body at or
  over its normal temperature cools as it would without the field. Measured with nothing else on, after 90 seconds: a
  lizard keeps 35 C in 20 C air (22 C without) and 31 C in the Cold tier's 2 C (4 C without), over the 25 C where it
  starts to slow; in the Tundra tier's -10 C it settles near 19 C, a little slow, and a human keeps 33 C. The Frozen tier
  overwhelms it. A cooling and a warming field do not run together.

The ClothesMate sells all three, and `loadouts.py` puts the cold suit in every jumpsuit group and the fields (at their
price, 400 each) in every neck group that carries the Meridian clothing, except the hidden ones. A body wearing two
fields of a kind is in the field while either runs.

Entry points: `WGMoyo` (species), `WGMobMoyo` (the mob, where every number sits), `WGDeepBlue` (the blood),
`WGDeepBluePack` (the medic's pack for it), `WGMoyan` (the language), `WGOrganMoyoMacrochondria` and `WGOrganMoyoVent`
(the two organs that matter). The mob
skips `BaseMobSpeciesOrganic` so it never gets a Respirator, and copies the organic pieces it wants from
`base.yml`; keep that list in step when upstream changes it.

## How the body works

- **Parts and wounds** (`Body/parts.yml`, `Wounds/`). Ten parts named for a Moyo (`WGPartMoyoTorso`, `WGPartMoyoHead`,
  the limbs), each carrying `WGMoyoBodyPartProfile`: the slime profile's numbers (bleeding x1.15, no fractures, no
  scars, the slime's Blunt/Slash/Piercing/Burn behaviours) under four Moyo wounds, `WGMoyoBluntWound`,
  `WGMoyoSlashWound`, `WGMoyoPiercingWound` and `WGMoyoBurnWound`, which the analyzer lists as moyo deformation,
  laceration, puncture and burn. Each has its treatment procedure, its examine look (a membrane that leaks
  deep-blue) and its place in Wolfmed's execution lists; the treatment matrix test carries their rows. The burn is
  pain only, as the slime's is: heat kills a Moyo through the deep-core, not through weeping burns. The head keeps
  `vital: true` because the deep-core sits in it. `WGPartMoyoWoundable` stays first in the parent list for the same
  reason Wolfmed's species abstracts do. A butchered Moyo leaves `WGFoodMeatMoyo`; a ground part gives fat and
  deep-blue.
  A slow cook under Platelet Factories used to pile stored Heat on the analyzer's doll with an empty wounds tab;
  Wolfmed's reagent mend now takes the stored damage off with the wounds it closes (Wolfmed DECISIONS, 2026-11-24).
- **Sealed membrane** (`WGSealedMembraneSystem`, `WGSealedMembraneComponent` on the mob). Under 20 kPa of felt
  pressure, read the way `BarotraumaSystem` reads it, the membrane seals: the heat exchanged with the surroundings
  is cut to 2 % and the body loses 1 thirst a second. Once Parched the exchange is 25 % and the Moyo cools; the
  normal thirst decay still runs. A suit that holds pressure keeps the membrane open. The macrochondria holds
  the seal: impaired doubles the water cost, failed or missing leaves the membrane open. Alert `WGMoyoMembrane`
  shows while sealed, severity 1 when parched. Metabolic heat bypasses the exchange event, so the regulator
  keeps working inside the seal.
  Sealed and watered, the membrane is a radiator too (`radiatedWatts` 3000, `coreRadiateSeconds` 10): every second it
  takes up to 3 kJ of whatever the skin is over the regulator's normal and pulls an overheated core down with a 10 s
  time constant, for no water beyond the seal's own. The regulator leaves 2100 J/s in the band, so a sealed Moyo in
  the void settles at normal instead of climbing; in air the vent does this work. Playtest 2026-11-25: a Moyo beside a
  breached room overheated with its vent firing and freezing it, because a mutable near-empty tile exchanges nothing
  (`MinimumHeatCapacity`) where true space pulls 1.27 kJ/s through the seal, and the round-11 vacuum vent then fired
  every second with its cold bite. Both are gone: the membrane radiates and the vent keeps quiet in vacuum.
- **Heat.** `ThermalRegulator` runs 3000 J/s of metabolic heat, 400 radiated, with the human 500 implicit and
  2000 sweat; the band is 1 K because 2 K sweats at 312.15 K, past the Hot alert and Wolfmed's 312.09 K
  heat-exhaustion line. Open air carries off the 100 J/s the regulator cannot; inside a hardsuit and helmet
  (0.001 together) the body climbs about 0.03 K/s: Hot alert in half a minute, the 315 K burn line at two
  minutes, Wolfmed's heat exhaustion and then heat stroke at about five, because its core follows the skin
  with a 240 s time constant and lags it by four minutes (measured on the playtest server: Hot at 25 s, burns at
  two and a half minutes, Downed and then out near five; the burns only outrun the platelet regen past 328 K).
  That is the point: an unadapted suit is a slow cooker, the Abyss clothing has no insulation and is safe.
  Shivering is 3000 so a leaky softsuit in space settles near 250 K (a level-1 Cold alert, no slowdown)
  instead of 209 K; shivering never runs above normal, so the hardsuit case is unchanged. A Moyo does not sweat:
  `WGWarmth` on the mob names Moyo strings (`wg-moyo-warmth-*`) for the Warmth module's first warning, its
  signs and the popup others see, through the fields the Warmth module exposes for that. Clothing that lets less than
  half the heat through (`ownHeatBelow`, the banked fire's `openShare`) tells a Moyo on examine "Holds your own heat
  in: you will cook in this." in place of "Shields you from heat" (Kiki, 2026-12-06), since running in it cooks one.
- **Heat death.** A Moyo does not breathe, so heat stroke has no oxygen to drain: the deep-core
  (`WGOrganMoyoDeepCore`) sets `WolfmedBrain.heatStrokeDrains: false`, and Wolfmed cooks the organ itself at
  0.05 health a second instead (`heatStrokeDamageRate`), 15 health in five minutes past the heat line, with no
  oxygenation clock and no cardiac arrest from heat. Cooling stops it where it is; the damage stays until a brain
  mend (mannitol), a destroyed deep-core is death as a destroyed brain is, and the analyzer's brain-death estimate
  counts the cooking. Wolfmed carries the hook (`WolfmedBrainComponent.HeatStrokeDrains`, default on, so no
  other species changes).
- **Cold.** Temperature damage ignores the `WGMoyo` modifier set, so the resistance is `coldDamageThreshold`
  200 K and `coldDamage` Cold 0.03 (a human: 260 K and 0.1). Wolfmed's hypothermia lines follow the threshold:
  Downed at 230 K, out at 215 K, arrest at 202 K. `TemperatureSpeed` slows at the same lines.
- **Diet.** Plasma (`gases.yml`) and uranium (`elements.yml`, which Radium inherits) carry marked edits: the
  `SatiateHunger` effect runs for the `WGMoyo` metabolizer type and the `HealthChange` is skipped for it. The
  macrochondria and the vent carry the type, so a transplant moves the diet with the organs. Plasma has two
  metabolism groups and both carry the edits: the macrochondria takes its share through `Poison` and the vent takes
  the rest through `Gas`, 0.5 u a second each, and either way a unit is 1.5 hunger, with no Poison and no Toxins alert.
  Until the playtest of 2026-11-30 the `Gas` block had no Moyo conditions, so the vent poisoned a Moyo with every unit
  it handled and fed it nothing. Ten units, a sheet or a plasma ration, is 15 hunger, about 56 minutes of a Moyo's
  slow hunger. A plasma sheet is food to a Moyo too (playtest of 2026-12-03; only liquid plasma was before): a marked
  block gives `SheetPlasma` a `Food` that eats its 10 u `plasma` solution, one whole sheet a bite (`transferAmount`
  10, so a bite never wastes half a sheet off a stack), with `requiresSpecialDigestion`, and tags it `WGMoyoEdible`,
  which the Deep-Blue sac's `specialDigestible` whitelist takes, beside everything a human stomach takes. Every other
  stomach refuses it. Eating works as any food's does, so a held stack goes bite by bite until the sac is full. Raw
  `PlasmaOre` (and its `PlasmaOre1` and `PlasmaOre5` stacks) is food the same way since 2026-12-09, a marked block in
  `ore.yml` eating its 10 u `plasmaore` solution one ore a bite; its `Tag` keeps `Ore` for the ore bags.
  The fuel-grade plasma rods ships stock are not food: they hold no plasma solution. Fauna that eat loose food
  (`FaunaCorpseEater` with `food`) take loose sheets as they take any food. Tritium is left harmful on purpose (Kiki, 2026-12-01): its `Poison` block irradiates every species and
  its `Gas` block now reaches a Moyo through the vent, about 35 Radiation for 10 u by the prototypes, which counts
  toward the Purge. Nitrous oxide and carbon dioxide act on a Moyo through the vent too, when injected.
- **Organs** (`Body/organs.yml`, `Body/prototype.yml`). Five: the deep-core (brain slot), the abyssal eyes, the
  macrochondria (heart slot), the deep-blue sac (`WGOrganMoyoStomach`, stomach slot, the `Stomach` component eating
  and drinking look for, named on the analyzer's vitals line through `WolfmedOrgan name`) and the vent. No lungs,
  liver or kidneys. The liver's work moved: toxin clearance to the vent (`WolfmedOrgan clearsToxins`, which
  `WolfmedToxinSystem` reads wherever it read a `Liver` organ, so Shitmed's liver and kidney surgeries find nothing
  to take out and nothing to put a liver into), alcohol to the macrochondria's metabolizer; the kidneys'
  `removeEmpty` stopgap went to the macrochondria too. With toxin in the body and no vent, the analyzer says "No
  filtration organ" (`wolfmed-vitals-item-clearance-missing-vent`) where a human reads "No liver"; the generic
  toxin help and the Downed toxin alert still say "liver" to everyone. `WGOrganMoyoLiver` and
  `WGOrganMoyoKidneys` are gone (`migration.yml`). All five wear the art project's organ art
  (`Textures/_WG/Moyo/Mobs/Species/moyo_organs.rsi`): the deep-core pulses, the macrochondria beats, and the light
  pixels of those two and of the eyes sit on a second `unshaded` layer so they glow in the dark. The in-hands are in the
  same RSI under the held prefixes the organs inherit from their human parents. The deep-core and the macrochondria
  carry `WGMoyoLivingOrgan`: `WGMoyoOrganVisualsSystem` sets `WGMoyoOrganVisuals.Alive` on the organ's appearance (and
  its point light) when it enters or leaves a body and when any body it sits in changes mob state, and a
  `GenericVisualizer` swaps the base layer to `deep_core_dead` / `macrochondria-off` and hides the glow layer, so a
  core on a tray or in a corpse is inert and lights up again when its body does. Every Moyo organ and part carries
  `WGMoyoTissue` (see **Tissue** below).
- **Macrochondria** (`WGOrganMoyoMacrochondria`, marker `WGMoyoMacrochondria`). The heart's Wolfmed data at 35
  health (five torso organs now share the hits and this one stands for three of them),
  a metabolizer with the heart's groups, the liver's `Alcohol` at 0.1 and `removeEmpty` over three reagents
  a tick, the Moyo metabolizer type, a glow, a 9000 price and a 30 u plasma `fuel` solution for the grinder. It sits in
  the `heart` slot, so every heart augment blacklists `WGMoyo` (`_WG/Augments/augments.yml`, since 2026-12-11): one took
  the membrane's seal and the plasma diet with no warning. Surgery in a round can still swap it.
- **Vent** (`WGOrganMoyoVent`, `WGMoyoVentComponent`, `WGMoyoVentSystem`). Torso slot `vent`, 20 organ health,
  internal bleeding when destroyed. Clears 0.5 systemic Radiation a second, half that impaired, nothing failed
  or disabled, in any torso with a `vent` slot, which only the Moyo torso declares. It is the clearing organ too
  (`clearsToxins`, `impairedClearanceFactor` 0.5): `wolfmed.toxin_clearance` (0.1) Poison a second through
  `WolfmedToxinSystem`, half impaired, nothing failed or out of the body. It is also the exhaust: once
  the skin or the core is 1.5 K over normal (`exhaustAbove`, just under the Hot alert) it sheds up to 6000 J/s
  of skin heat (`exhaustWatts`) into the air on the body's tile and pulls the core toward the skin with a 10 s
  time constant (`coreExhaustSeconds`, through `WolfmedBodyTemperatureSystem.CoolCore`), and every joule shed
  goes into that air (`AtmosphereSystem.AddHeat`), so a hot Moyo warms the room: the heat of a hardsuit spell is
  about 50 kJ, a few kelvin on a small room. It sheds through whatever covers the back: a probe
  `ModifyChangedTemperatureEvent` reads the clothing's cooling coefficient, so open air and the Abyss clothing
  let all of it out and a hardsuit with helmet (0.001) holds it in and still cooks. Nothing is shed into air
  already hotter than the skin or past equalising with the tile. In vacuum (under 0.5 mol) there is no air to shed
  into and the vent keeps quiet, no popup and no water: the sealed membrane radiates the surplus there (see **Sealed
  membrane**). A hardsuit holds the membrane open and the heat in, as in air. One popup a spell, open or blocked, with
  0.5 K of hysteresis; impaired halves every rate. The vent's metabolizer carries the `Gas` group for the `WGMoyo` type,
  so inhaled-style gas reagents (a Moyo takes none in, but a syringe can) leave the body at all. Its `onAdd` grants
  `WGMoyoPurge` to the body (`- type: OrganEffect` is declared on the organ so the grant cannot lose the body-init
  race).
  `WGSurgeryHealVent`, `RemoveVent` and `InsertVent` follow the Wolfmed kidney surgeries; the autodoc lists are
  not touched.
- **Purge** (`WGMoyoPurgeSystem`, `WGActionMoyoPurge`, event `WGMoyoPurgeActionEvent` in Shared). The action is
  disabled until Radiation or Poison reaches 40. Using it removes all the Radiation and half the Poison, spawns
  `WGMoyoPurgeBurst` (a `RadiationPulse` with intensity load/20 clamped to 2..10, so 2 at the threshold, 5 at
  100 and 10 from 200; slope intensity/3, 4 s; about 13 Radiation to a bare neighbour one tile away at 5) and a
  `WGMoyoInkCloud` of inert `WGMoyoInk`, and takes the body's `RadiationReceiver` away for the burst so it does
  not dose itself; the component's shutdown gives the receiver back if the vent goes mid-burst. A purge with
  under 1 point to vent is not handled and starts no cooldown. Cooldown 60 s. A body in a toxic coma cannot use
  an action, so while the load is over the threshold and the Moyo is in one the vent fires the purge by reflex
  (`wg-moyo-purge-reflex`), on the same cooldown; nothing fires while the Moyo is awake.

- **Fragile outside armour** (`Damage/modifier_sets.yml`). Blunt 0.9, Slash 1.2, Piercing 1.2, Heat 1.3, Cold 0.5,
  Shock 1.25: a blow spreads through gel, a cut or a hole in the taut membrane runs. The bare body is meant to be
  punishing, so armour is a need for a Moyo and not a bonus.
- **Conductive** (`WGMoyoConductiveSystem`, `WGMoyoConductiveComponent` on the mob). Stamina damage dealt with a
  `Stunbaton` or by a projectile that carries no Blunt, Slash or Piercing (a disabler bolt, not a rubber round) is
  multiplied by 1.5 through `BeforeStaminaDamageEvent`; a stun-on-contact hit (the taser bolt's `StunOnCollide`)
  stuns and knocks down 1.5 times as long, through `WGContactStunModifyEvent`, which `StunOnCollideSystem` raises on
  its target in a marked edit; an electrocution deals 40 stamina damage times its siemens coefficient on top of the
  shock.
- **Abyssal sight** (`WGMoyoAbyssalSightSystem`, `WGMoyoAbyssalSightComponent`, `NightVision` on the mob). A flash
  that lands has its Flashed and SlowedDown time stretched by 1.5 after the fact (`AfterFlashedEvent`; Goob's
  `FlashDurationMultiplierEvent` is never raised in this fork), once per flash: the component remembers where the last
  stretch left the effect's end, so a second flash that does not outlast the first adds nothing, and a self-flash,
  whose event reaches the body as target and again as user, is stretched once. The other side is the upstream night
  vision toggle in the antennae's blue.
- **The banked fire** (`WGMoyoExertionSystem`, `WGMoyoExertionComponent`). Once a second a Moyo that holds a
  direction at sprint, alive, free to move, under gravity and on its own legs is running. Where the heat can leave,
  it leaves as steam for 0.3 thirst a second (`thirstPerSecond`, on top of the 0.1 everyone loses) and the body
  stays as it was; air at 283.15 K or colder (`freeBelow`) takes it for nothing. It can leave when the membrane is
  sealed (vacuum: the steam sublimes), or when what the body wears lets at least half the heat through (the vent's
  probe of `ModifyChangedTemperatureEvent`) and the air is not hotter than the skin. Where it cannot (a hardsuit, hot
  air, a Parched body) the body gains 3000 J a second (`sprintWatts`), a kelvin a second in a hardsuit. The cost
  is a flat rule, not the thermal model: measured in 20 C air, the regulator's sweat term soaks up 1500 J/s unseen
  and at 3000 the vent shed only a trickle, so heat alone never made running cost anything. Walking, drifting,
  being carried and riding cost nothing. Melee swings are not counted: nothing raises a per-swing event on the
  attacker. Separately, the vent's exhaust now costs 0.2 thirst a kilojoule of skin heat it sheds
  (`WGMoyoVent thirstPerKilojoule`, about ten thirst to cool off after a hardsuit), and a Parched body's exhaust
  runs at a quarter (`parchedFactor`) and pays nothing.
- **Regrowth** (`WGMoyoRegrowthSystem`, `WGMoyoRegrowthComponent`). Once a second, on a live Moyo, the first empty
  limb slot of the body prototype whose parent part is present (arms and legs 360 s, hands and feet 180 s; never the
  head) gains a second of growth if the blood level is at least 0.95, and 0.3 u of deep-blue is taken out of the
  bloodstream for it, unspilled; the body makes 0.33 u a second, so a growing Moyo barely refills. The finished part
  is spawned from the prototype and attached (`TryCreatePartSlotAndAttach`, which closes the stump wound as a
  reattachment does), and one `AmputationConsequenceWound` is taken off the parent.
  The body says so (`wg-moyo-regrowth-*`): when a part starts, with the fixed minutes it takes; when growth stalls, or
  cannot start, for want of deep-blue (once a stall; playtest 2026-11-25: a Moyo that had bled saw nothing happen and
  took the growth for broken); when it resumes; and when the part is done, so the player knows the arm is finished and
  the hand has begun. Before anything grows the membrane seals every stump whose bleeding has stopped:
  `WolfmedSealedWoundComponent` on the `DismembermentWound` (a Wolfmed hook, DECISIONS 2026-11-25) keeps
  `WolfmedInfectionSystem` off it, drops any infection it carried and makes contamination a no-op, with one popup.
  A regrown part wears the markings the lost one did: once a second the system records, per layer whose part is
  present, the body's markings for that layer (`Markings`; a part grown from its prototype knows nothing of the body,
  and the lost part took its `BodyPartAppearance` with it); `Finish` writes the record onto the new part and into the
  body's `MarkingSet` at alpha 0, forced, and `Fade` brings the colours up over 60 s (`markingFadeSeconds`).
  A Moyo part put on by hand where one was lost, with no markings of its own, is dressed the same way but at once and
  on a dead body too (`Dress`, from `BodyPartRemovedEvent` and `BodyPartAddedEvent` on the component): this is the
  hollow head below. For the head the record covers every layer drawn on one (`Sublayers`: the antennae on `HeadTop`,
  hair, snout), and the eyes are drawn again, which losing a head hides and nothing upstream shows again for a part
  that brings no eye colour. A part that brings markings of its own, the Moyo's own head sewn back or another Moyo's
  limb, keeps them; a bio-synthetic part is anyone's and is left bare.
- **Regeneration** (`WGMoyoRegenerationSystem`, `WGMoyoRegenerationComponent`). The membrane knits itself: once a
  second a live Moyo heals 0.1 Brute and 0.1 Burn (`groups`), spread over the damage of each group it has
  (`WolfmedDamageableSystem.HealEvenly`), and closes the flesh wounds behind them
  (`WolfmedReagentWoundMendSystem.Mend`, `mendCapabilities` Biological), for 0.5 thirst a point that comes off
  (`thirstPerPoint`). The wounds outlast the damage: the mend takes stored damage off faster than it closes severity,
  and removed damage only closes 0.15 of a wound. So there is no check for damage, as there is none under Platelet
  Factories: the knitting goes on at zero damage, 0.2 severity a second on the worst wound first, until the last wound
  it can close has closed, and once no damage comes off it is the closed severity that costs the 0.5 thirst a point
  (`Mend` returns what it closed). Until the playtest of 2026-11-30 it stopped at zero damage and left Minor wounds on
  every limb. A wound that refuses treatment (a lodged round) stays, and costs nothing. Nothing knits while the body bleeds (`WolfmedLifeSystem.GetBleedRate` over zero) or once it is
  Parched, and deep-blue never comes back this way: the Bloodloss of a deep-blue gap is the pack's and the body's own
  making to heal. It is less than Platelet Factories (0.15 and 0.15, no water, no bleeding rule), and a Moyo cannot
  take that trait on top: `speciesBlacklist: WGMoyo` on the trait (a marked edit; the editor enforces the species
  blacklist on the client) and, for a profile that slipped past it, the system takes `PlateletFactoriesComponent` off
  a body with the component at the trait's startup.

- **Hunger** (`Hunger baseDecayRate` on the mob). 0.0045, a quarter of the usual 0.018: the deep-core feeds the body
  and food is for building it.
- **Deep-blue** (`WGMoyoDeepBlueSystem`, `WGMoyoDeepBlueComponent`). The body makes a flat 0.33 u a second while it
  is not dead, whatever its organs, radiation or metabolism say, and no blood product adds any: a marked early return
  in `BloodstreamSystem.TryModifyBloodLevel` refuses every positive amount for a body with the component, which covers
  blood packs, the IV, the fluid pack, the autodoc, iron, saline and the bloodstream's own refill in one place. A pack
  used on a Moyo is still used up; nothing tells the medic it did nothing. Every road in goes through
  `Refill(uid, amount)`, which also heals the Bloodloss the gap stood for, a unit for a unit: the bloodstream only heals
  Bloodloss above its own threshold, and a body that fills from inside at 0.33 u a second sat at 200 Bloodloss with
  three quarters of its blood back (playtest). Four roads besides the body's own: the **deep-blue pack**
  (`WGDeepBluePack`, `WGMoyoDeepBluePackComponent`, stack `WGDeepBluePack`, beside the blood packs in the NanoMed
  Plus, 3, the wall NanoMed, 2, and the CiviMed, unlimited as its blood packs are; `WGDeepBluePack1` is a single one),
  a three-second do-after on a Moyo in reach or on oneself that puts 30 u in and spends one pack, refused with a
  popup on anyone without the component ("a poison to anyone but a Moyo") and on a full Moyo; the reagent itself,
  whose `WGMoyoDeepBlueRefill` effect runs for the `WGMoyo` metabolizer type, so deep-blue tasted, drunk or injected
  comes back as blood (Kiki: self-dosing is fine); **deep-blue hung on an IV drip**, drawn from a donor Moyo by the
  drip's take mode or a syringe, which `WolfmedIvDripSystem.InjectSolution` hands to `TryGive` once the bloodstream
  has refused it (bug report 2026-12-01: the drip sorted a Moyo's own blood out of the beaker, offered it to
  `TryModifyBloodLevel`, and left it hanging there; the drip's five units a second now go in); and **copper**
  (`elements.yml`, two marked edits), the substitute asked for in the same report and what deep-blue is built on:
  the same effect with `amount: 0.4` gives a living Moyo 0.4 u a second while a dose lasts, the figure copper gives
  an arachnid and iron a human, and copper's Poison is conditioned off the `WGMoyo` type. The metabolizer takes a
  reagent at the rate of the last of the organ's groups that handles it, the Poison group's 0.1 u a second here as
  for iron in a human heart, so a unit of copper lasts ten seconds and makes 4 u of deep-blue. Kiki 2026-12-01: copper
  at 0.4, and no replacement blood type. **A dead Moyo** takes the pack and the drip, neither of which asks whether
  the body lives; injected deep-blue and copper are used up for nothing in it (Kiki 2026-12-01: leave it), though
  copper refills an arachnid's corpse: `WGMoyoDeepBlueRefill` with an `amount` skips a dead body. A blood pack hung on a drip still gives a Moyo nothing;
  the drip opens one and holds it. The pack's icon is the medical set's blue blood pack until the art project draws
  one; held, it shows the art project's teal in-hands (`Objects/Medical/deep_blue_pack.rsi`, `heldPrefix:
  deep-blue`), not the ointment tube every healing item inherits. Rejuvenation refills through the system.
- **Lungless words** (`WolfmedConsciousness words: moyo` on the mob). Wolfmed reads the analyzer's and the explanation
  card's strings through `WolfmedVitalsText.Worded`, which prefers a `-moyo` key where the locale has one: the arrest
  a Moyo falls into from blood loss reads "Deep-Blue starved" where a human reads "no oxygen", the transfuse aid says
  "transfuse Deep-Blue", and "Not breathing" is left out (an empty `-moyo` string hides the line). Alerts and the
  client's brain line still say "oxygenation": the alert prototypes are shared by every species and the brain line
  is the deep-core's deep-blue supply, which is what the word means for a Moyo.
- **Tissue** (`WGMoyoTissueComponent` on every Moyo part and organ, `WGMoyoRejectionSystem`,
  `WGMoyoRejectionComponent` on the host). Moyo tissue only lives in deep-blue, and deep-blue only lives with Moyo
  tissue. Once a second, a Moyo part or organ in a body without `WGMoyoDeepBlue` poisons that body for as long as it
  stays (1 Poison a second a limb, 2 an organ, `poisonPerSecond`), and a part or organ of another species' flesh in a
  Moyo does the same to the Moyo, by the same rates. A part is another's when `BodyPart.Species` is set and not
  `WGMoyo`. An organ names no species, so its metabolism stands in: `Metabolizer.metabolizerTypes` without `WGMoyo`
  is another's, and an organ that metabolises nothing is another's only if it was last in a body without deep-blue
  (`Organ.OriginalBody`, written when an organ leaves a body). Cybernetics (`CyberneticsComponent`), species-less
  parts and organs with neither mark (what the body's own profile or traits built: an anatomy organ, a tumour, an
  implant) are spared; nothing poisons a dead body. The host gets a popup and the marker when the load starts and
  another when the last foreign piece is out. The Moyo side was the playtest's exploit (a human with a transplanted
  macrochondria eats plasma and uranium for free); the reverse is the same rule read the other way, so a Moyo with a
  human arm is a sick Moyo until it regrows its own. Playtest 2026-11-25: the first reading took every organ without
  Moyo tissue for another's, so the breasts organ a Moyo's own anatomy profile built poisoned it from the first
  second, 2 Poison a second, down inside a minute. Bio-synthetic parts and organs (Shitmed's `BioSynth*` and
  Wolfmed's `WGBioSynthKidneys` and `WGBioSynthStomach`) are for every species: they carry
  `WolfmedBioSyntheticComponent` (a Wolfmed marker, DECISIONS 2026-11-25) and the rejection spares them as it spares
  cybernetics; the Avali module's own `WGBioSynthAvali*` are an Avali shape and stay as they are. Playtest
  2026-11-25: a bio-synthetic limb sewn on poisoned the Moyo like a human one.
- **Senses** (`WGMoyoSensesSystem`, `WGMoyoSensesComponent`). Once a second the body's `RadiationReceiver` field
  strength (radiation, never heat) becomes a Geiger danger level and the `WGMoyoRadiationSense` alert shows it,
  severity 1 to 4. Words come only on a band change that has held for `holdSeconds` (3): one popup when the level
  settles in a new band (faint, strong, dangerous, overwhelming; rising, with the direction of the source that weighs
  most, intensity over distance, 20 tiles), one when it falls to a lower band and one when it is gone, so an engineer
  at the engine reads a line on arrival and a line on leaving, where the round-11 popups repeated every second as a
  reactor's field flickered across levels (playtest 2026-11-25). The Still Antennae action (`WGActionMoyoAntennae`, a
  toggle, `Reporting`) mutes the words and never the alert; the announced level is tracked while muted, so unmuting
  never dumps a stale message. The
  Sense action (`WGActionMoyoSense`) pops up the pressure and temperature of the air on the body's tile, never the
  gases, as "the air feels {band} at {kPa} kPa and {band} at {C} C": the pressure bands (`PressureBand`: empty,
  sparse, thin, steady, heavy, crushing) turn at 1, 20, 50, 120 and 550 kPa and the temperature bands
  (`TemperatureBand`: biting, cold, cool, neutral, warm, hot, searing) at -73, 0, 13, 23, 30 and 42 C, the Moyo's own
  cold and heat lines at the ends; the void has its own line. For an artifact within three tiles it adds how many
  nodes are open, the deepest depth and whether it is unlocking. The price: when an artifact finishes unlocking a
  node (`ArtifactUnlockingFinishedEvent`; the system
  records no user, so it is everyone close), each live Moyo within three tiles rolls 5 % plus 3 for every node
  already open plus 5 for every level of the node's depth, 60 at most, for a flare: three seconds paralysed and
  20 kJ into the body, about seven kelvin, past the burn line; the vent takes it back out for water.
- **Feel** (`WGMoyoFeelSystem`, `WGMoyoFeelComponent`, `WGMoyoHeatForecast`). The Sense action also reads the body
  itself, a line each:
  - Water: the time until Parched, from what `ThirstSystem` takes in each band of thirst plus what the other systems
    spend now: the seal (`WGSealedMembraneSystem.GetDrain`), the vent's steam, running, knitting and the open core. In a
    suit whose water flows it names no time, since the tank decides it.
  - Heat: the skin, the burn line and the time until one reaches the other. `WGMoyoHeatForecast` steps the regulator,
    the air, the vent and any cooling a second at a time, as their systems run, with the shares of heat read off what the
    body wears now. It looks 15 minutes ahead. Change one of those systems and change its step here; `MoyoFeelTest` puts
    a Moyo in a hardsuit and waits for it to burn when told.
  - Deep-blue, in percent.
  Times are "about", to the half minute, and hold for what the body does at that moment: a Moyo that starts to run
  spends more. Half a second after something is put on the body judges it, and a suit that lets out less than half its
  heat and will burn it gets a large popup with the time, or one that says it is cooking now if the skin is past the
  burn line already. It says so once until that suit comes off, so opening the
  helmet doesn't repeat it, and not at all while the antennae are stilled. The abyssal hardsuit lets the heat out, and a
  cold suit with water under a hardsuit carries it off, so neither is spoken of.
- **Just add water** (`WGMoyoDouseSystem`, `WGMoyoDouseComponent`). Water that lands on the body (`WGSurfaceTouchEvent`)
  gives 4 thirst a unit, half of a drink's 8, up to the Okay line, and takes 1 kJ of skin heat a unit, down to
  1 K over normal, with an overheated core pulled after it. A full splash is 20 units: 80 thirst and about 7 K. Water
  hotter than that line cools nothing. A suit and helmet that both hold pressure keep it out, vacuum boils it off, and a
  dead body gains nothing.
  Where the water comes from: a splash, a swung bucket and a spray bottle or extinguisher take their dose out of the
  container. A shower takes it out of its tank but touches with twice what it sprayed, and a vapour touches everyone it
  passes, so the membrane takes in 40 units at once and 2 a second after that (`mostUnits`, `unitsPerSecond`). Rain and
  clean pools and seas never raise a touch. Dirty ones do, every 2 s and never used up, so the system passes over a
  touch raised while `WGSeaSpillSystem.Sampling` is set. A dose of any size poured on a wading Moyo counts: the weakest
  bottle sprays one unit. Smoke and foam aren't used up by who they touch either. They react without a
  `WGSurfaceTouchEvent`, which is what this system listens to. Puddles only touch who slips, and a Moyo doesn't.
- **Cold water swimming** (`WGSwimThermal` on the mob, from the Liquids module; Kiki, 2026-12-23). In deep water a
  Moyo's swimming speed and effort follow the water's temperature: 1.3 and 0.5 at 4 °C or colder, 1.2 and 0.65 at
  12 °C, 1 from 22 to 26 °C (Neris's surface sea, 25 °C), 0.85 and 1.25 at 32 °C, 0.7 and 1.5 at
  38 °C or warmer. On Neris that is about 1.1 diving over a channel and 1.3 in a trench. Lakes are too shallow to swim in,
  so they give nothing. It stacks with fins and the cap at land speed, and a sealed suit keeps it at 1. Examining oneself
  while swimming says when the water helps or hinders. Shelf-Born keeps the same curve.
- **Open Core** (`WGMoyoCoreChargeSystem`, `WGMoyoCoreChargeComponent`, action `WGActionMoyoCharge`, a toggle). While
  on, once a second, whatever the active hand holds that has a battery (a cell, or a device with a cell slot or a
  battery of its own, guns included) gains up to 15 charge times the throttle; each unit leaves 600 J in the body
  and costs 0.05 thirst. The throttle is 1 at half a kelvin under the body's normal temperature and 0 a kelvin
  over it, so the surroundings set the pace by how fast they take the heat: measured over half a minute, 145 charge
  in 20 C air (about 5 a second, the body held near 311.6 K) and 435 at -43 C (the full 15). It stops on its own
  with nothing to charge, a full battery, a Parched body or one that is not awake. Nothing in the game is water to
  stand in yet; when the ocean module comes, immersion only has to cool the body and the same rule gives the rate.
- **Taste** (`WGMoyoTasteSystem`, `WGMoyoTasteComponent`). An innate Taste verb on anything in reach that can be
  poured from: after a 1.5 s do-after (`delay`; moving or being hurt breaks it) it lists the contents as chemistry
  goggles do, and one unit of them goes into the Moyo's chemical stream, poison included. A sealed can or bottle has
  to be opened first (`OpenableSystem.IsClosed`, checked both where the verb is offered and where it acts).
- **Clothing cut for a Moyo** (`WGSpeciesWearComponent`, `WGSpeciesWearSystem` in Shared). An item with the
  component lists the species that can wear it and refuses the `BeingEquippedAttemptEvent` of anyone else with a
  popup. Nothing carries it now: the Abyss scout armour did, since at 1.1 speed it is faster than any stock armour,
  until the wardrobe opened to every species (Kiki, 2026-12-03: keep the speed, take it back if players metagame it).
  Its price and loadout are an open balance note. It recycles as 300 durathread and 100 steel, not the
  armour vest's plasteel plates, so it never scraps for more than its light protection sells for. The Abyss thigh-highs lost their `NoSlip`: the mob
  already carries it, and shoes that carried it were a free pair of galoshes for everyone else.
- **Surgery and death** (marked edits under `WOLFGATE(Wolfmed)`, Wolfmed DECISIONS 2026-11-24). A fresh deep-core,
  or any brain, put into a debrained body now clears `Debrained` and `DelayedDeath`, so the defibrillator finds its
  vital organ and the Moyo comes back (`BrainSystem.CheckOtherBrains` skips the brain just added, on a
  debrained body only); and the defibrillator's return-to-body prompt is only offered when the heart restarted, so a
  shock that Wolfmed's revival roll refused no longer drops the player into a body still in arrest.
- **Light-speech** (language `WGMoyoLight`, `ChatSystem.Moyo.cs`). A second language every Moyo knows, prefix
  `^lux`: no voice needed, so it works muted, among the deaf and in vacuum, and never over radio. A marked line in
  `ChatSystem.SendInVoiceRange` drops any listener who is blind or has no unoccluded line to the speaker within
  voice range; ghosts still see it. Those who do not know it see the flashing and no words. A whisper in light goes
  through the same check, from a second marked line in `ChatSystem.SendEntityWhisper`.
- **Glow** (`WGMoyoGlowSystem`, `WGMoyoGlowComponent` on the mob). The antenna torch takes the colour the player gave
  the antenna tips: on `ProfileLoadFinishedEvent` the system reads colour layer 1 of the first of `markings` the body
  wears (`WGMoyoAntennae` or one of the six rhinophore variants, all with their tips second) and sets the torch's `PointLight` to it, opaque, with a dark pick's brightness (HSV value) raised to 0.6
  (`minimumBrightness`) and its hue kept, so near-black tips still make a torch. The tips default to a bright cyan
  (`#5ae2ff`, Kiki, 2026-12-06), so an untouched character's torch is that cyan. A bare spawn loads the species'
  default profile, as every humanoid does, so its torch is its default tips' colour too; a body without the
  marking keeps the prototype's cyan. The emag's random colour still lands on top. The colour follows the profile
  at spawn only; markings changed mid-round would need their own event. Speech in light shows: on `EntitySpokeEvent`
  in `WGMoyoLight` the system spawns `WGMoyoLightSpeechFlash` on the speaker, a 0.4 s fading light of radius 1.5 in
  the torch's current colour, radius 1 for a whisper, at most one every half second (`flashCooldown`), and none from
  inside a container. Bystanders see it whether or not they can read the words, so light-speech in the dark gives the
  speaker away. `ChatSystem` is not edited for it. The macrochondria's light and the night-vision tint stay cyan (Kiki:
  internals stay the same).
- **Mood of the lights** (`WGMoyoMoodGlowComponent`, `WGMoyoMoodPattern`, `WGMoyoMoodLight` and `WGMoyoMoodSystem` in Shared,
  `WGMoyoMoodGlowSystem` on the server, `WGMoyoMoodGlowVisualsSystem` on the client). A Moyo right-clicks itself and
  picks one of five moods, or Steady, from the Glow mood menu: no button on the action bar. The server keeps and sends
  only the choice. Each client sets the torch's energy every frame (`WGMoyoMoodLight`), so a pulse costs no traffic.
  Pulses are at least 0.6 s apart in every pattern. A mood can change once a second, and however often it does the
  client waits for a fast pulse to finish and then fades to the new mood for a second before its pulses start, so a
  switch can't bring two pulses closer together either. Darken Bright Flashes (`wg.dark_flash`) leaves 30 % of each pulse. The mood shows, in light and on
  examine, only while the torch is on and the Moyo is alive. A cloaked Moyo's torch is not drawn at all, mood or none.
  The markings' own glow doesn't pulse.
- **Shelf-Born** (`Traits/shelf_born.yml`, `WGMoyoShelfBornComponent`, `WGMoyoShelfBornSystem`). A free trait for Moyo
  only, for people trying the race. The trait adds one component, and its startup changes the body:
  - Lost: `WGSealedMembrane` and `PressureImmunity`, so vacuum hurts as it hurts a human (0.5 Blunt and 0.1 Heat before
    scaling, where the mob's own `Barotrauma` has 0.15 Blunt) and the skin freezes; the abyss's
    cold resistance, for a human's damage line (260 K), damage (0.1 Cold) and slowdown, which Wolfmed's hypothermia
    lines, the warmth warnings and the Sense bands follow; `WGMoyoCoreCharge` with its action;
    and every slot `WGMoyoRegrowth` grows. That component stays with no slots, since it also gives a hollow head its
    eyes and markings and seals a stump. Without the membrane the abyssal and cold suits' water feed does nothing.
  - Gained: no `WGMoyoExertion`, so running is free, and 2000 J/s of metabolic heat in place of 3000. In a
    sealed suit the regulator is all that sheds heat, 2900 J/s at most. That leaves a full Moyo 100 J/s that cooks it,
    and a Shelf-Born one nothing. Examining a hardsuit no longer says it will cook the wearer.
  The rest of the race stays, its weakness to blades, bullets and lasers included. The component goes over to a clone,
  whose fresh body loses the same parts. It isn't offered to a synthetic body, and no other trait works on the parts it
  takes: Platelet Factories stays closed to every Moyo, as the membrane still knits.
- **Survival kit** (`Entities/Objects/Survival/survival_kit.yml`, `Loadouts/survival.yml`). A Moyo was in neither
  breather list and spawned with no survival box. `WGBoxSurvivalMoyo`, the abyssal survival kit, is the Mono box with
  the air swapped for what a Moyo runs out of: two water bottles, one Deep-Blue pack, a plasma ration
  (`WGFoodMoyoPlasmaRation`, a sealed 10 u pouch of liquid plasma, poison to anyone else), the emergency medipen, a
  green signal flare, the flare gun, the pocket crowbar and the mass scanner. That fills the fifteen cells; the hand
  flare was left out for room, since the antennae are a torch, and the space medipen because its leporazine cancels
  the hardsuit's heat. The deep-blue pack carries the `SurvivalBox` tag to get in, since its component is server-only
  and a whitelist on it would be refused on the client. `WGEmergencyMoyo` sits in the seven `Survival` groups and
  `WGContractorBoxSurvivalMoyo`, with a hidden gate, in `ContractorBoxSurvival` and `NfsdBoxSurvival`, each beside the
  synthetic box and gated on the species. A prisoner gets a bare tank and no box, so a Moyo prisoner gets the Moyo
  equivalent, `WGPrisonerWaterMoyo`: a water bottle in the tank's pocket and one in hand. The kit is the stock box
  with the art project's abyss-wave label (`Objects/Storage/abyssal_kit.rsi`), and the ration is the art project's
  pouch (`Objects/Consumable/plasma_ration.rsi`), torn open once opened through `OpenableVisuals`, with four-facing
  in-hands (playtest of 2026-12-03; both wore stock sprites before).

- **Grown in the biofabricator** (`Body/grown.yml`, `Recipes/biofabricator.yml`, a marked block in the
  `MedicalSynthLimbsStatic` pack). Asked for by a medic on 2026-12-02: no organ grows back and neither does the head,
  a bio-synthetic heart keeps a Moyo alive but is no macrochondria (no seal in vacuum, no Moyo metabolism), and nothing
  stood in for a vent. The medical biofabricator grows the macrochondria, the vent, the deep-blue sac and the eyes at
  the bio-synthetic organs' price (7 biomass) and a hollow Moyo head at the hollow heads' (5). They are the real
  organs, Moyo tissue, so the rejection rule keeps them out of every other species. The grown macrochondria
  (`WGOrganMoyoMacrochondriaGrown`) has an empty `fuel` solution, or a grinder would turn 7 biomass into 30 u of
  plasma; the biofabricator's `productValueModifier` already cuts what a grown organ sells for. The hollow head
  (`WGPartMoyoHeadHollow`) is the Moyo head under its own name: a part spawned loose has no organs, and the patient's
  deep-core and a pair of eyes go in by surgery. No limbs (they grow back, and a bio-synthetic one serves meanwhile),
  no torso (it is the body) and no deep-core (it is the patient).
- **The medic's page** (`Guidebook/medical.yml`, `ServerInfo/_WG/Moyo/Guidebook/Medical/TreatingAMoyo.md`). A child
  of the Medical guide, as the synthetic repair guide is, with what a medic has to know and nothing else: the purge,
  deep-blue, the wounds, heat, the five organs, regrowth, rejection, death and cloning. `GuideHelp` on the mob and on
  the deep-blue pack offers it from an examine. Keep it in step with the mechanics, as the species page is.

## Not done yet

- Sprites for the typing indicator, the meat and the Deep-Blue pack's icon, which still wear Slime or medical art, and the
  heavy armour and rifle art (drawn, game-ready, not yet in the fork). The voice is the slime's too.
- Gradual pressure adaptation (they are simply immune for now).
- The Octopus and Red subspecies from the design notes, as marking and colour sets.
- A hydration pack for a Moyo outside the abyssal hardsuit: the suit's water feed only runs while it is worn.
- In-hand sprites for the abyssal hardsuit and helmet, and an unshaded layer for their light strips.
- Sprites for the sidebar abilities are placeholders still.

## Verification

`MoyoFeelTest` puts a Moyo in a basic hardsuit and checks that it burns within half a minute of the time it was told,
that the suit is spoken of once while it is on and again once it is put on anew, that stilled antennae and the abyssal
hardsuit keep it quiet, that a Moyo burning already is told so, and that water in the void lasts as long as the body says.

`MoyoDouseTest` pours water on a Moyo and checks the half worth, the Okay line, the cooling line, the 40 units, and that
a sealed suit, vacuum and death stop it. Water smoke and a dirty pool give nothing, and the smallest puff of spray in
that pool does.

`MoyoMoodGlowTest` samples every pattern for a minute and fails on two pulses within half a second, and does the
same for every three moods switched as fast as allowed and faster. It checks that Darken Bright Flashes softens them, that the mood needs lit lights and no cloak to show, that it stays, that it can't be
changed twice in a moment or while down, and that a mood set on
the server dims, blinks and hides that Moyo's torch on a client.

`MoyoShelfBornTest` applies the trait as a spawn does, to a Moyo and to a human, who doesn't get it; checks that the
parts are gone, that cold and pressure do to it what they do to a human, and that a clone is the same; and keeps a Shelf-Born Moyo in a basic hardsuit for two minutes in air and
one in vacuum, unharmed, and bare in vacuum, where it is hurt and freezes.

`MoyoFabricatorTest` checks that the biofabricator has a recipe for every organ of the Moyo body prototype but the
deep-core, that everything it grows for a Moyo is Moyo tissue, that the grown macrochondria holds no plasma, that a
grown vent and macrochondria take in a Moyo, and that a hollow head sewn onto a headless Moyo wears the antennae and
markings the lost one did at once, with the eyes drawn, takes the deep-core and the eyes, and brings the Moyo back,
while a bio-synthetic head stays bare. `MoyoCloningTest` scans a Moyo, deletes the body and clones it from the
record: a Moyo with deep-blue, ten parts and five organs.

The Wolfmed range map (`Resources/Maps/_WG/Wolfmed/wolfmed_range.yml`) carries one mob per playable species, so it was
regenerated with `WolfmedRangeMapGenerator` once Moyo joined the round-start species; `WolfmedRangeMapTest` checks it.

`MoyoArtTest` loads, on a client, every base sprite of the species with the `Male`/`Female` variants the head and torso
look up, every Moyo marking, the unrestricted `WGMoyo` variants included (checking its category has points and its `layerShaders` name its own states), every Moyo
part's sprite, every Moyo organ's sprite with its in-hand states, and the kit, ration and Deep-Blue pack art with the
opened pouch and the ration's and the pack's in-hands (the kit is held as the stock box is), and fails on a state the RSI lacks, which nothing server-side would notice. `MoyoSpeciesTest` spawns the mob and checks the no-breathing, no-slip, pressure, blood, five-organ body (no
liver or kidneys, the sac in the stomach slot), membrane, vent
and purge setup, that every part is a Moyo part on the Moyo profile and a burn on one is a Moyo burn the analyzer
lists by that name, that deep-blue poisons a human but not a Moyo, and that every clothing prototype, the meat, a
part, the deep-blue pack and the creator dummy spawn. `MoyoStationTest` covers the senses, the Sense bands and their
strings among them, that a radiation band is spoken only once it has held and once per change, and that Still
Antennae mutes the words and not the alert. `MoyoMedicineTest` bleeds a Moyo, checks that the pack refuses a human, fills a Moyo by 30 u and
heals 30 Bloodloss for one pack, and refuses a full one; has a medic click a pack onto a dead Moyo and checks the
same 30 u and 30 Bloodloss; hangs 50 u of deep-blue on a drip for a living and a dead Moyo that make none of their
own and checks that all of it arrives with its Bloodloss, and that a hung blood pack gives nothing; doses a living
and a dead Moyo with copper and checks 0.4 u a second and no Poison in the first and nothing in the second; then stops a Moyo's and a human's hearts for blood and checks
the analyzer's lines and the card read "Deep-Blue starved" and nothing about breathing for the Moyo and "oxygen" and
"Not breathing" for the human. It also knits a bruised and burnt Moyo for half a minute and checks that Brute and
Burn come off and Bloodloss does not, that the water is paid, that nothing knits while the body bleeds or is Parched,
and that Platelet Factories is refused to the species and taken off a Moyo given it. Its second knitting case
bruises and burns three parts, knits until the damage is gone, adds a bruise with no damage behind it, and checks that
every wound then closes for half a point of water each and that a whole Moyo pays nothing. `MoyoTransplantTest` puts a fresh deep-core into a debrained Moyo and a debrained
human and defibrillates both (the Moyo clean, the human poisoned by the core), gives a Moyo a human arm and checks
the poison and the marker come and go with it, gives it a bio-synthetic arm and checks it costs no toxin (and that
every Shitmed and Wolfmed bio-synthetic part and organ carries the marker), and checks the deep-core and macrochondria
art follows life: alive in
a live body, inert out of it, in a corpse and in a dead body it is put into, alive again on rejuvenation.
`MoyoPlayerSpawnTest` spawns a Moyo the way a player is spawned, from a profile with a job, once plain and once as
the playtest character (Organic biotype, three traits, a breasts organ built from the anatomy profile), and checks
that neither rejects its own body or carries toxin; then it checks that a human liver, and human eyes taken out of a
human head, still poison a Moyo at 2 a second. `MoyoMembraneTest` puts a Moyo in vacuum and checks that thirst falls while the temperature
holds, that a parched Moyo cools, and that air leaves the membrane open, and seals a Moyo at 326 K on an emptied
walled tile to check it radiates back to normal with its vent quiet, spending no more water than the seal's own and
taking no cold. `MoyoVentTest` feeds uranium to a Moyo
and a human, feeds both 10 u of plasma and checks the Moyo gains about 15 hunger with no Poison and no Toxins alert
while the human is poisoned, has a Moyo eat off a stack of plasma sheets (10 u in the sac for each sheet gone) that a
human refuses, while the Moyo can still eat bread, checks the vent's radiation and toxin clearance rates (the toxin one whole, impaired and with the vent
out of the body, when the analyzer reads "No filtration organ"), fires a purge next to a human, checks that a toxic coma fires it
by reflex (and that 100 Poison while awake does not), seals two Moyo at 326 K on one walled tile, one with its
exhaust switched off, and checks that the air warms and the vented core falls faster than the control's, and runs a
minute of heat stroke on a Moyo and a human to check that only the human's oxygenation drains and only the Moyo's
core cooks. `MoyoFrailtyTest`'s running case runs a watered Moyo and a Parched one with its exhaust off for a minute
beside one at rest and checks the watered runner pays 18 thirst and warms no more than the one at rest, while the
Parched one warms over a kelvin more. It holds each body against its own mean before running, over every tick of
whole seconds: the regulator and the air exchange land on different ticks (the air's set by the entity id), so the
skin saws by 0.9 K and two bodies doing the same can sit 0.8 K apart. Its regrowth case also checks that the stump keeps its infection risk while it bleeds and
loses it for good once the bleeding is stopped and the membrane seals it, and that the marking the lost arm wore goes
with the arm and comes back clear on the regrown one, fading in over a minute. `MoyoGlowTest` loads a profile with
orange antenna tips and one with near-black tips and checks the torch's colour, brightness and hue, then speaks in
Moyan (no pulse), in light (one pulse in the torch's colour, a second message held back by the cooldown, gone within a
second) and whispers in light (the small pulse); on a client doll it checks every layer of the antennae and tail, and of a rhinophore and tail variant: only the tips are
unshaded, and the whole of both once the Glow switch is on. It also loads lure rhinophores with orange tips and checks
the torch, and that every marking the torch reads has its tips as layer 1. `MoyoLightSpeechTest` joins a client to a
Moyo spawned as a player and checks that it knows speech in light on the server and in its language menu, reads
another Moyo's light, and sees its own by `^lux` and with the language picked; it also has a Moyo speak and whisper in
every language with a chat wrap of its own and builds the speech bubble for each. `MoyoOutfitsTest` checks that the ClothesMate
sells each outfit, that each has a name, a description, its slot, an icon and four worn facings, and that the cloak
worn on the neck puts its hood up. `MoyoSurvivalKitTest` spawns a Moyo and a human as a Passenger and as
a Contractor, the plain and the hidden survival group, and checks the Moyo carries one kit packed as listed and the
human none, then spawns both as prisoners and checks the Moyo's two bottles of water. `MoyoVentTest`'s food case runs
for plasma ore as well as sheets. `MoyoDigitigradeTest` loads a digitigrade profile on a client and checks that the
legs and feet are drawn from `digitigrade_moyo.rsi`, that the knee rings and stockings fade come from the redrawn set
with no displacement, no leg mask and still unshaded, and that all of it goes back on plantigrade legs; it also checks
that each of the fourteen leg and foot marking states has its redrawn twin. `MoyoHardsuitTest` dresses a Moyo in the
abyssal hardsuit and helmet with a tank on its internals and checks: from the Thirsty line, 14 to 23 thirst and 0.10 to
0.17 mol of vapour in ten seconds, from the tank storage and from the suit storage slot; that a Moyo at the Okay line
stays there for under 0.02 mol; that an empty tank, and a full one that is not connected, give nothing, and a human gets
nothing; that two minutes at 100 and at 140 C, half of them at a run, leave skin and core under the vent's line and no
heat damage, while the same suit with its tank closed heats up; that a minute in space, on oxygen or water, freezes
neither a Moyo nor a human; that the same minute with no tank is as harmless with the helmet on or off, Parched or not,
and with or without a macrochondria; that armour, explosion resistance and speed are the basic suit's; that a warm Moyo's
heat all gets out and a cool one's does not; and that both AstroVends sell it, priced like the basic suit.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Moyo/ChatSystem.Moyo.cs`](ChatSystem.Moyo.cs)
- [`Content.Server/_WG/Moyo/WGMoyoAbyssalSightComponent.cs`](WGMoyoAbyssalSightComponent.cs)
- [`Content.Server/_WG/Moyo/WGMoyoAbyssalSightSystem.cs`](WGMoyoAbyssalSightSystem.cs)
- [`Content.Server/_WG/Moyo/WGMoyoConductiveComponent.cs`](WGMoyoConductiveComponent.cs)
- [`Content.Server/_WG/Moyo/WGMoyoConductiveSystem.cs`](WGMoyoConductiveSystem.cs)
- [`Content.Server/_WG/Moyo/WGMoyoCoolingFieldSystem.cs`](WGMoyoCoolingFieldSystem.cs)
- [`Content.Server/_WG/Moyo/WGMoyoCoreChargeComponent.cs`](WGMoyoCoreChargeComponent.cs)
- [`Content.Server/_WG/Moyo/WGMoyoCoreChargeSystem.cs`](WGMoyoCoreChargeSystem.cs)
- [`Content.Server/_WG/Moyo/WGMoyoDeepBlueComponent.cs`](WGMoyoDeepBlueComponent.cs)
- [`Content.Server/_WG/Moyo/WGMoyoDeepBluePackComponent.cs`](WGMoyoDeepBluePackComponent.cs)
- [`Content.Server/_WG/Moyo/WGMoyoDeepBlueRefill.cs`](WGMoyoDeepBlueRefill.cs)
- [`Content.Server/_WG/Moyo/WGMoyoDeepBlueSystem.cs`](WGMoyoDeepBlueSystem.cs)
- [`Content.Server/_WG/Moyo/WGMoyoDouseComponent.cs`](WGMoyoDouseComponent.cs)
- [`Content.Server/_WG/Moyo/WGMoyoDouseSystem.cs`](WGMoyoDouseSystem.cs)
- [`Content.Server/_WG/Moyo/WGMoyoExertionComponent.cs`](WGMoyoExertionComponent.cs)
- [`Content.Server/_WG/Moyo/WGMoyoExertionSystem.cs`](WGMoyoExertionSystem.cs)
- [`Content.Server/_WG/Moyo/WGMoyoFeelComponent.cs`](WGMoyoFeelComponent.cs)
- [`Content.Server/_WG/Moyo/WGMoyoFeelSystem.cs`](WGMoyoFeelSystem.cs)
- [`Content.Server/_WG/Moyo/WGMoyoGlowComponent.cs`](WGMoyoGlowComponent.cs)
- [`Content.Server/_WG/Moyo/WGMoyoGlowSystem.cs`](WGMoyoGlowSystem.cs)
- [`Content.Server/_WG/Moyo/WGMoyoHeatForecast.cs`](WGMoyoHeatForecast.cs)
- [`Content.Server/_WG/Moyo/WGMoyoMoodGlowSystem.cs`](WGMoyoMoodGlowSystem.cs)
- [`Content.Server/_WG/Moyo/WGMoyoOrganVisualsSystem.cs`](WGMoyoOrganVisualsSystem.cs)
- [`Content.Server/_WG/Moyo/WGMoyoPurgeComponent.cs`](WGMoyoPurgeComponent.cs)
- [`Content.Server/_WG/Moyo/WGMoyoPurgeSystem.cs`](WGMoyoPurgeSystem.cs)
- [`Content.Server/_WG/Moyo/WGMoyoRegenerationComponent.cs`](WGMoyoRegenerationComponent.cs)
- [`Content.Server/_WG/Moyo/WGMoyoRegenerationSystem.cs`](WGMoyoRegenerationSystem.cs)
- [`Content.Server/_WG/Moyo/WGMoyoRegrowthComponent.cs`](WGMoyoRegrowthComponent.cs)
- [`Content.Server/_WG/Moyo/WGMoyoRegrowthSystem.cs`](WGMoyoRegrowthSystem.cs)
- [`Content.Server/_WG/Moyo/WGMoyoRejectionComponent.cs`](WGMoyoRejectionComponent.cs)
- [`Content.Server/_WG/Moyo/WGMoyoRejectionSystem.cs`](WGMoyoRejectionSystem.cs)
- [`Content.Server/_WG/Moyo/WGMoyoSensesComponent.cs`](WGMoyoSensesComponent.cs)
- [`Content.Server/_WG/Moyo/WGMoyoSensesSystem.cs`](WGMoyoSensesSystem.cs)
- [`Content.Server/_WG/Moyo/WGMoyoShelfBornComponent.cs`](WGMoyoShelfBornComponent.cs)
- [`Content.Server/_WG/Moyo/WGMoyoShelfBornSystem.cs`](WGMoyoShelfBornSystem.cs)
- [`Content.Server/_WG/Moyo/WGMoyoTasteComponent.cs`](WGMoyoTasteComponent.cs)
- [`Content.Server/_WG/Moyo/WGMoyoTasteSystem.cs`](WGMoyoTasteSystem.cs)
- [`Content.Server/_WG/Moyo/WGMoyoVentSystem.cs`](WGMoyoVentSystem.cs)
- [`Content.Server/_WG/Moyo/WGMoyoWaterFeedComponent.cs`](WGMoyoWaterFeedComponent.cs)
- [`Content.Server/_WG/Moyo/WGMoyoWaterFeedSystem.cs`](WGMoyoWaterFeedSystem.cs)
- [`Content.Server/_WG/Moyo/WGSealedMembraneComponent.cs`](WGSealedMembraneComponent.cs)
- [`Content.Server/_WG/Moyo/WGSealedMembraneSystem.cs`](WGSealedMembraneSystem.cs)

### Shared

- [`Content.Shared/_WG/Moyo/SharedTemperatureSystem.Moyo.cs`](../../../Content.Shared/_WG/Moyo/SharedTemperatureSystem.Moyo.cs)
- [`Content.Shared/_WG/Moyo/WGMoyoCoolingFieldComponent.cs`](../../../Content.Shared/_WG/Moyo/WGMoyoCoolingFieldComponent.cs)
- [`Content.Shared/_WG/Moyo/WGMoyoEvents.cs`](../../../Content.Shared/_WG/Moyo/WGMoyoEvents.cs)
- [`Content.Shared/_WG/Moyo/WGMoyoMacrochondriaComponent.cs`](../../../Content.Shared/_WG/Moyo/WGMoyoMacrochondriaComponent.cs)
- [`Content.Shared/_WG/Moyo/WGMoyoMoodGlowComponent.cs`](../../../Content.Shared/_WG/Moyo/WGMoyoMoodGlowComponent.cs)
- [`Content.Shared/_WG/Moyo/WGMoyoMoodLight.cs`](../../../Content.Shared/_WG/Moyo/WGMoyoMoodLight.cs)
- [`Content.Shared/_WG/Moyo/WGMoyoMoodPattern.cs`](../../../Content.Shared/_WG/Moyo/WGMoyoMoodPattern.cs)
- [`Content.Shared/_WG/Moyo/WGMoyoMoodSystem.cs`](../../../Content.Shared/_WG/Moyo/WGMoyoMoodSystem.cs)
- [`Content.Shared/_WG/Moyo/WGMoyoOrganVisuals.cs`](../../../Content.Shared/_WG/Moyo/WGMoyoOrganVisuals.cs)
- [`Content.Shared/_WG/Moyo/WGMoyoTissueComponent.cs`](../../../Content.Shared/_WG/Moyo/WGMoyoTissueComponent.cs)
- [`Content.Shared/_WG/Moyo/WGMoyoVentComponent.cs`](../../../Content.Shared/_WG/Moyo/WGMoyoVentComponent.cs)
- [`Content.Shared/_WG/Moyo/WGSpeciesWearComponent.cs`](../../../Content.Shared/_WG/Moyo/WGSpeciesWearComponent.cs)
- [`Content.Shared/_WG/Moyo/WGSpeciesWearSystem.cs`](../../../Content.Shared/_WG/Moyo/WGSpeciesWearSystem.cs)

### Client

- [`Content.Client/_WG/Moyo/WGMoyoCoolingFieldVisualsSystem.cs`](../../../Content.Client/_WG/Moyo/WGMoyoCoolingFieldVisualsSystem.cs)
- [`Content.Client/_WG/Moyo/WGMoyoMoodGlowVisualsSystem.cs`](../../../Content.Client/_WG/Moyo/WGMoyoMoodGlowVisualsSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Moyo/MoyoArtTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Moyo/MoyoArtTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Moyo/MoyoCloningTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Moyo/MoyoCloningTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Moyo/MoyoDigitigradeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Moyo/MoyoDigitigradeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Moyo/MoyoDouseTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Moyo/MoyoDouseTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Moyo/MoyoFabricatorTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Moyo/MoyoFabricatorTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Moyo/MoyoFeelTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Moyo/MoyoFeelTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Moyo/MoyoFrailtyTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Moyo/MoyoFrailtyTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Moyo/MoyoGlowTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Moyo/MoyoGlowTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Moyo/MoyoHardsuitTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Moyo/MoyoHardsuitTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Moyo/MoyoHeatGearTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Moyo/MoyoHeatGearTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Moyo/MoyoLaminarBladeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Moyo/MoyoLaminarBladeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Moyo/MoyoLightSpeechTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Moyo/MoyoLightSpeechTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Moyo/MoyoMedicineTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Moyo/MoyoMedicineTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Moyo/MoyoMembraneTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Moyo/MoyoMembraneTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Moyo/MoyoMoodGlowTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Moyo/MoyoMoodGlowTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Moyo/MoyoOutfitsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Moyo/MoyoOutfitsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Moyo/MoyoPlayerSpawnTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Moyo/MoyoPlayerSpawnTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Moyo/MoyoRevivalTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Moyo/MoyoRevivalTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Moyo/MoyoShelfBornTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Moyo/MoyoShelfBornTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Moyo/MoyoSpeciesTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Moyo/MoyoSpeciesTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Moyo/MoyoStationTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Moyo/MoyoStationTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Moyo/MoyoStockTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Moyo/MoyoStockTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Moyo/MoyoSurvivalKitTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Moyo/MoyoSurvivalKitTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Moyo/MoyoSwimTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Moyo/MoyoSwimTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Moyo/MoyoTransplantTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Moyo/MoyoTransplantTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Moyo/MoyoVentTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Moyo/MoyoVentTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Moyo/WarmingFieldTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Moyo/WarmingFieldTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Moyo/Actions/purge.yml`](../../../Resources/Prototypes/_WG/Moyo/Actions/purge.yml)
- [`Resources/Prototypes/_WG/Moyo/Alerts/alerts.yml`](../../../Resources/Prototypes/_WG/Moyo/Alerts/alerts.yml)
- [`Resources/Prototypes/_WG/Moyo/Body/grown.yml`](../../../Resources/Prototypes/_WG/Moyo/Body/grown.yml)
- [`Resources/Prototypes/_WG/Moyo/Body/organs.yml`](../../../Resources/Prototypes/_WG/Moyo/Body/organs.yml)
- [`Resources/Prototypes/_WG/Moyo/Body/parts.yml`](../../../Resources/Prototypes/_WG/Moyo/Body/parts.yml)
- [`Resources/Prototypes/_WG/Moyo/Body/prototype.yml`](../../../Resources/Prototypes/_WG/Moyo/Body/prototype.yml)
- [`Resources/Prototypes/_WG/Moyo/Chemistry/metabolizer_types.yml`](../../../Resources/Prototypes/_WG/Moyo/Chemistry/metabolizer_types.yml)
- [`Resources/Prototypes/_WG/Moyo/Chemistry/reagents.yml`](../../../Resources/Prototypes/_WG/Moyo/Chemistry/reagents.yml)
- [`Resources/Prototypes/_WG/Moyo/Damage/modifier_sets.yml`](../../../Resources/Prototypes/_WG/Moyo/Damage/modifier_sets.yml)
- [`Resources/Prototypes/_WG/Moyo/Datasets/names.yml`](../../../Resources/Prototypes/_WG/Moyo/Datasets/names.yml)
- [`Resources/Prototypes/_WG/Moyo/Entities/Clothing/abyss.yml`](../../../Resources/Prototypes/_WG/Moyo/Entities/Clothing/abyss.yml)
- [`Resources/Prototypes/_WG/Moyo/Entities/Clothing/hardsuit.yml`](../../../Resources/Prototypes/_WG/Moyo/Entities/Clothing/hardsuit.yml)
- [`Resources/Prototypes/_WG/Moyo/Entities/Clothing/heat_gear.yml`](../../../Resources/Prototypes/_WG/Moyo/Entities/Clothing/heat_gear.yml)
- [`Resources/Prototypes/_WG/Moyo/Entities/Clothing/outfits.yml`](../../../Resources/Prototypes/_WG/Moyo/Entities/Clothing/outfits.yml)
- [`Resources/Prototypes/_WG/Moyo/Entities/Effects/light_speech.yml`](../../../Resources/Prototypes/_WG/Moyo/Entities/Effects/light_speech.yml)
- [`Resources/Prototypes/_WG/Moyo/Entities/Effects/purge.yml`](../../../Resources/Prototypes/_WG/Moyo/Entities/Effects/purge.yml)
- [`Resources/Prototypes/_WG/Moyo/Entities/Food/meat.yml`](../../../Resources/Prototypes/_WG/Moyo/Entities/Food/meat.yml)
- [`Resources/Prototypes/_WG/Moyo/Entities/Food/plasma_ration.yml`](../../../Resources/Prototypes/_WG/Moyo/Entities/Food/plasma_ration.yml)
- [`Resources/Prototypes/_WG/Moyo/Entities/Mobs/Customization/Markings/moyo.yml`](../../../Resources/Prototypes/_WG/Moyo/Entities/Mobs/Customization/Markings/moyo.yml)
- [`Resources/Prototypes/_WG/Moyo/Entities/Mobs/Species/moyo.yml`](../../../Resources/Prototypes/_WG/Moyo/Entities/Mobs/Species/moyo.yml)
- [`Resources/Prototypes/_WG/Moyo/Entities/Objects/Medical/deep_blue_pack.yml`](../../../Resources/Prototypes/_WG/Moyo/Entities/Objects/Medical/deep_blue_pack.yml)
- [`Resources/Prototypes/_WG/Moyo/Entities/Objects/Survival/survival_kit.yml`](../../../Resources/Prototypes/_WG/Moyo/Entities/Objects/Survival/survival_kit.yml)
- [`Resources/Prototypes/_WG/Moyo/Entities/Objects/Weapons/laminar_blade.yml`](../../../Resources/Prototypes/_WG/Moyo/Entities/Objects/Weapons/laminar_blade.yml)
- [`Resources/Prototypes/_WG/Moyo/Guidebook/medical.yml`](../../../Resources/Prototypes/_WG/Moyo/Guidebook/medical.yml)
- [`Resources/Prototypes/_WG/Moyo/Guidebook/species.yml`](../../../Resources/Prototypes/_WG/Moyo/Guidebook/species.yml)
- [`Resources/Prototypes/_WG/Moyo/Language/moyan.yml`](../../../Resources/Prototypes/_WG/Moyo/Language/moyan.yml)
- [`Resources/Prototypes/_WG/Moyo/leg_style.yml`](../../../Resources/Prototypes/_WG/Moyo/leg_style.yml)
- [`Resources/Prototypes/_WG/Moyo/Loadouts/moyo.yml`](../../../Resources/Prototypes/_WG/Moyo/Loadouts/moyo.yml)
- [`Resources/Prototypes/_WG/Moyo/Loadouts/survival.yml`](../../../Resources/Prototypes/_WG/Moyo/Loadouts/survival.yml)
- [`Resources/Prototypes/_WG/Moyo/Recipes/biofabricator.yml`](../../../Resources/Prototypes/_WG/Moyo/Recipes/biofabricator.yml)
- [`Resources/Prototypes/_WG/Moyo/species.yml`](../../../Resources/Prototypes/_WG/Moyo/species.yml)
- [`Resources/Prototypes/_WG/Moyo/Stacks/stacks.yml`](../../../Resources/Prototypes/_WG/Moyo/Stacks/stacks.yml)
- [`Resources/Prototypes/_WG/Moyo/Surgery/surgeries.yml`](../../../Resources/Prototypes/_WG/Moyo/Surgery/surgeries.yml)
- [`Resources/Prototypes/_WG/Moyo/tags.yml`](../../../Resources/Prototypes/_WG/Moyo/tags.yml)
- [`Resources/Prototypes/_WG/Moyo/Traits/shelf_born.yml`](../../../Resources/Prototypes/_WG/Moyo/Traits/shelf_born.yml)
- [`Resources/Prototypes/_WG/Moyo/Wounds/look.yml`](../../../Resources/Prototypes/_WG/Moyo/Wounds/look.yml)
- [`Resources/Prototypes/_WG/Moyo/Wounds/treatment_procedures.yml`](../../../Resources/Prototypes/_WG/Moyo/Wounds/treatment_procedures.yml)
- [`Resources/Prototypes/_WG/Moyo/Wounds/wounds.yml`](../../../Resources/Prototypes/_WG/Moyo/Wounds/wounds.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Moyo/moyo.ftl`](../../../Resources/Locale/en-US/_WG/Moyo/moyo.ftl)

### Textures

- [`Resources/Textures/_WG/Moyo/Clothing/Hands/abyss_gloves.rsi/`](../../../Resources/Textures/_WG/Moyo/Clothing/Hands/abyss_gloves.rsi/)
- [`Resources/Textures/_WG/Moyo/Clothing/Head/abyss_hardsuit_helmet.rsi/`](../../../Resources/Textures/_WG/Moyo/Clothing/Head/abyss_hardsuit_helmet.rsi/)
- [`Resources/Textures/_WG/Moyo/Clothing/Head/abyss_hardsuit_helmet_recolour.rsi/`](../../../Resources/Textures/_WG/Moyo/Clothing/Head/abyss_hardsuit_helmet_recolour.rsi/)
- [`Resources/Textures/_WG/Moyo/Clothing/Head/cloak_hood.rsi/`](../../../Resources/Textures/_WG/Moyo/Clothing/Head/cloak_hood.rsi/)
- [`Resources/Textures/_WG/Moyo/Clothing/Neck/cooling_field_emitter.rsi/`](../../../Resources/Textures/_WG/Moyo/Clothing/Neck/cooling_field_emitter.rsi/)
- [`Resources/Textures/_WG/Moyo/Clothing/Neck/hooded_cloak.rsi/`](../../../Resources/Textures/_WG/Moyo/Clothing/Neck/hooded_cloak.rsi/)
- [`Resources/Textures/_WG/Moyo/Clothing/OuterClothing/abyss_formal.rsi/`](../../../Resources/Textures/_WG/Moyo/Clothing/OuterClothing/abyss_formal.rsi/)
- [`Resources/Textures/_WG/Moyo/Clothing/OuterClothing/abyss_hardsuit.rsi/`](../../../Resources/Textures/_WG/Moyo/Clothing/OuterClothing/abyss_hardsuit.rsi/)
- [`Resources/Textures/_WG/Moyo/Clothing/OuterClothing/abyss_hardsuit_recolour.rsi/`](../../../Resources/Textures/_WG/Moyo/Clothing/OuterClothing/abyss_hardsuit_recolour.rsi/)
- [`Resources/Textures/_WG/Moyo/Clothing/OuterClothing/abyss_scout_armour.rsi/`](../../../Resources/Textures/_WG/Moyo/Clothing/OuterClothing/abyss_scout_armour.rsi/)
- [`Resources/Textures/_WG/Moyo/Clothing/OuterClothing/cartel_overcoat.rsi/`](../../../Resources/Textures/_WG/Moyo/Clothing/OuterClothing/cartel_overcoat.rsi/)
- [`Resources/Textures/_WG/Moyo/Clothing/Shoes/abyss_thighhighs.rsi/`](../../../Resources/Textures/_WG/Moyo/Clothing/Shoes/abyss_thighhighs.rsi/)
- [`Resources/Textures/_WG/Moyo/Clothing/Uniforms/abyss_suit.rsi/`](../../../Resources/Textures/_WG/Moyo/Clothing/Uniforms/abyss_suit.rsi/)
- [`Resources/Textures/_WG/Moyo/Clothing/Uniforms/basic_suit.rsi/`](../../../Resources/Textures/_WG/Moyo/Clothing/Uniforms/basic_suit.rsi/)
- [`Resources/Textures/_WG/Moyo/Clothing/Uniforms/cartel_suit.rsi/`](../../../Resources/Textures/_WG/Moyo/Clothing/Uniforms/cartel_suit.rsi/)
- [`Resources/Textures/_WG/Moyo/Clothing/Uniforms/cold_suit.rsi/`](../../../Resources/Textures/_WG/Moyo/Clothing/Uniforms/cold_suit.rsi/)
- [`Resources/Textures/_WG/Moyo/Clothing/Uniforms/commoner_bodysuit.rsi/`](../../../Resources/Textures/_WG/Moyo/Clothing/Uniforms/commoner_bodysuit.rsi/)
- [`Resources/Textures/_WG/Moyo/Clothing/Uniforms/sailor_uniform.rsi/`](../../../Resources/Textures/_WG/Moyo/Clothing/Uniforms/sailor_uniform.rsi/)
- [`Resources/Textures/_WG/Moyo/Effects/laminar_blade_echo.rsi/`](../../../Resources/Textures/_WG/Moyo/Effects/laminar_blade_echo.rsi/)
- [`Resources/Textures/_WG/Moyo/Interface/Actions/antennae.rsi/`](../../../Resources/Textures/_WG/Moyo/Interface/Actions/antennae.rsi/)
- [`Resources/Textures/_WG/Moyo/Interface/Actions/charge.rsi/`](../../../Resources/Textures/_WG/Moyo/Interface/Actions/charge.rsi/)
- [`Resources/Textures/_WG/Moyo/Interface/Actions/purge.rsi/`](../../../Resources/Textures/_WG/Moyo/Interface/Actions/purge.rsi/)
- [`Resources/Textures/_WG/Moyo/Interface/Actions/sense.rsi/`](../../../Resources/Textures/_WG/Moyo/Interface/Actions/sense.rsi/)
- [`Resources/Textures/_WG/Moyo/Interface/Alerts/membrane.rsi/`](../../../Resources/Textures/_WG/Moyo/Interface/Alerts/membrane.rsi/)
- [`Resources/Textures/_WG/Moyo/Interface/Alerts/radiation.rsi/`](../../../Resources/Textures/_WG/Moyo/Interface/Alerts/radiation.rsi/)
- [`Resources/Textures/_WG/Moyo/Mobs/Customization/moyo_antennae.rsi/`](../../../Resources/Textures/_WG/Moyo/Mobs/Customization/moyo_antennae.rsi/)
- [`Resources/Textures/_WG/Moyo/Mobs/Customization/moyo_markings.rsi/`](../../../Resources/Textures/_WG/Moyo/Mobs/Customization/moyo_markings.rsi/)
- [`Resources/Textures/_WG/Moyo/Mobs/Customization/moyo_markings_digi.rsi/`](../../../Resources/Textures/_WG/Moyo/Mobs/Customization/moyo_markings_digi.rsi/)
- [`Resources/Textures/_WG/Moyo/Mobs/Customization/moyo_rhinophores.rsi/`](../../../Resources/Textures/_WG/Moyo/Mobs/Customization/moyo_rhinophores.rsi/)
- [`Resources/Textures/_WG/Moyo/Mobs/Customization/moyo_tail.rsi/`](../../../Resources/Textures/_WG/Moyo/Mobs/Customization/moyo_tail.rsi/)
- [`Resources/Textures/_WG/Moyo/Mobs/Customization/moyo_tail_ribbon.rsi/`](../../../Resources/Textures/_WG/Moyo/Mobs/Customization/moyo_tail_ribbon.rsi/)
- [`Resources/Textures/_WG/Moyo/Mobs/Customization/moyo_tails.rsi/`](../../../Resources/Textures/_WG/Moyo/Mobs/Customization/moyo_tails.rsi/)
- [`Resources/Textures/_WG/Moyo/Mobs/Species/digitigrade_moyo.rsi/`](../../../Resources/Textures/_WG/Moyo/Mobs/Species/digitigrade_moyo.rsi/)
- [`Resources/Textures/_WG/Moyo/Mobs/Species/moyo_organs.rsi/`](../../../Resources/Textures/_WG/Moyo/Mobs/Species/moyo_organs.rsi/)
- [`Resources/Textures/_WG/Moyo/Mobs/Species/moyo_parts.rsi/`](../../../Resources/Textures/_WG/Moyo/Mobs/Species/moyo_parts.rsi/)
- [`Resources/Textures/_WG/Moyo/Objects/Consumable/plasma_ration.rsi/`](../../../Resources/Textures/_WG/Moyo/Objects/Consumable/plasma_ration.rsi/)
- [`Resources/Textures/_WG/Moyo/Objects/Medical/deep_blue_pack.rsi/`](../../../Resources/Textures/_WG/Moyo/Objects/Medical/deep_blue_pack.rsi/)
- [`Resources/Textures/_WG/Moyo/Objects/Storage/abyssal_kit.rsi/`](../../../Resources/Textures/_WG/Moyo/Objects/Storage/abyssal_kit.rsi/)
- [`Resources/Textures/_WG/Moyo/Objects/Weapons/Melee/laminar_blade.rsi/`](../../../Resources/Textures/_WG/Moyo/Objects/Weapons/Melee/laminar_blade.rsi/)

### Guidebook

- [`Resources/ServerInfo/_WG/Moyo/Guidebook/Medical/TreatingAMoyo.md`](../../../Resources/ServerInfo/_WG/Moyo/Guidebook/Medical/TreatingAMoyo.md)
- [`Resources/ServerInfo/_WG/Moyo/Guidebook/Mobs/Moyo.md`](../../../Resources/ServerInfo/_WG/Moyo/Guidebook/Mobs/Moyo.md)

### Tools

- [`Tools/_WG/Moyo/dmi_to_rsi.py`](../../../Tools/_WG/Moyo/dmi_to_rsi.py)
- [`Tools/_WG/Moyo/gen_moyo_icons.py`](../../../Tools/_WG/Moyo/gen_moyo_icons.py)
- [`Tools/_WG/Moyo/loadouts.py`](../../../Tools/_WG/Moyo/loadouts.py)
- [`Tools/_WG/Moyo/outfits_to_rsi.py`](../../../Tools/_WG/Moyo/outfits_to_rsi.py)

## Non-modular edits

- [`Content.Client/Humanoid/HumanoidAppearanceSystem.cs`](../../../Content.Client/Humanoid/HumanoidAppearanceSystem.cs): a sprite's own shader, as the Moyo antennae and tail tips have
- [`Content.Server/Body/Systems/BloodstreamSystem.cs`](../../Body/Systems/BloodstreamSystem.cs): a Moyo makes its own deep-blue at a flat rate (WGMoyoDeepBlueSystem) and takes none from outside
- [`Content.Server/Chat/Systems/ChatSystem.cs`](../../Chat/Systems/ChatSystem.cs)
  - a whisper in light needs a line of sight too
  - speech in light needs a line of sight
- [`Content.Server/Stunnable/Systems/StunOnCollideSystem.cs`](../../Stunnable/Systems/StunOnCollideSystem.cs): the target may scale the stun and knockdown it takes; a conductive body takes longer
- [`Content.Shared/Humanoid/Markings/MarkingPrototype.cs`](../../../Content.Shared/Humanoid/Markings/MarkingPrototype.cs): a shader per sprite, so only part of a marking glows
- [`Resources/migration.yml`](../../../Resources/migration.yml): the Moyo gave its liver and kidneys up to the vent and the macrochondria
- [`Resources/Prototypes/_Mono/Loadouts/ColonialOutpost/security_guard.yml`](../../../Resources/Prototypes/_Mono/Loadouts/ColonialOutpost/security_guard.yml)
  - the Moyo outfits, for every species
  - the Moyo wardrobe, for every species
- [`Resources/Prototypes/_Mono/Loadouts/Contractor/gun.yml`](../../../Resources/Prototypes/_Mono/Loadouts/Contractor/gun.yml): the laminar cartel blade, beside the machete
- [`Resources/Prototypes/_Mono/Loadouts/Crocus/dockworker_groups.yml`](../../../Resources/Prototypes/_Mono/Loadouts/Crocus/dockworker_groups.yml)
  - the Moyo outfits, for every species
  - the Moyo wardrobe, for every species
- [`Resources/Prototypes/_Mono/Loadouts/MedicalDispatch/universal_groups.yml`](../../../Resources/Prototypes/_Mono/Loadouts/MedicalDispatch/universal_groups.yml)
  - the Moyo outfits, for every species
  - the Moyo wardrobe, for every species
- [`Resources/Prototypes/_Mono/Loadouts/Mercenary/gun.yml`](../../../Resources/Prototypes/_Mono/Loadouts/Mercenary/gun.yml): the laminar cartel blade, beside the machete
- [`Resources/Prototypes/_Mono/Loadouts/Underground/universal_groups.yml`](../../../Resources/Prototypes/_Mono/Loadouts/Underground/universal_groups.yml)
  - the Moyo outfits, for every species
  - the Moyo wardrobe, for every species
- [`Resources/Prototypes/_NF/Catalog/VendingMachines/Inventories/astrovend.yml`](../../../Resources/Prototypes/_NF/Catalog/VendingMachines/Inventories/astrovend.yml)
  - the Moyo's hardsuit beside the spatio
  - Infinite, the Moyo's hardsuit beside the spatio
- [`Resources/Prototypes/_NF/Catalog/VendingMachines/Inventories/civimed.yml`](../../../Resources/Prototypes/_NF/Catalog/VendingMachines/Inventories/civimed.yml): Infinite, the Moyo's blood pack beside the blood packs
- [`Resources/Prototypes/_NF/Catalog/VendingMachines/Inventories/weaponryworks.yml`](../../../Resources/Prototypes/_NF/Catalog/VendingMachines/Inventories/weaponryworks.yml): Infinite, the laminar cartel blade beside the machete
- [`Resources/Prototypes/_NF/Loadouts/contractor_loadout_groups.yml`](../../../Resources/Prototypes/_NF/Loadouts/contractor_loadout_groups.yml)
  - the Moyo outfits, for every species
  - the Moyo wardrobe, for every species
  - the abyssal hardsuit, beside the basic one
  - a Moyo's kit, in place of the breather boxes
- [`Resources/Prototypes/_NF/Loadouts/doc_loadout_groups.yml`](../../../Resources/Prototypes/_NF/Loadouts/doc_loadout_groups.yml)
  - the Moyo outfits, for every species
  - the Moyo wardrobe, for every species
- [`Resources/Prototypes/_NF/Loadouts/janitor_loadout_groups.yml`](../../../Resources/Prototypes/_NF/Loadouts/janitor_loadout_groups.yml)
  - the Moyo outfits, for every species
  - the Moyo wardrobe, for every species
- [`Resources/Prototypes/_NF/Loadouts/mail_carrier_loadout_groups.yml`](../../../Resources/Prototypes/_NF/Loadouts/mail_carrier_loadout_groups.yml)
  - the Moyo outfits, for every species
  - the Moyo wardrobe, for every species
- [`Resources/Prototypes/_NF/Loadouts/nfdetective_loadout_groups.yml`](../../../Resources/Prototypes/_NF/Loadouts/nfdetective_loadout_groups.yml)
  - the Moyo outfits, for every species
  - the Moyo wardrobe, for every species
- [`Resources/Prototypes/_NF/Loadouts/nfsd_loadout_groups.yml`](../../../Resources/Prototypes/_NF/Loadouts/nfsd_loadout_groups.yml)
  - the Moyo wardrobe, for every species
  - a Moyo's kit, in place of the breather boxes
- [`Resources/Prototypes/_NF/Loadouts/pal_loadout_groups.yml`](../../../Resources/Prototypes/_NF/Loadouts/pal_loadout_groups.yml)
  - the Moyo outfits, for every species
  - the Moyo wardrobe, for every species
- [`Resources/Prototypes/_NF/Loadouts/prisoner_loadout_groups.yml`](../../../Resources/Prototypes/_NF/Loadouts/prisoner_loadout_groups.yml)
  - the Moyo outfits, for every species
  - the Moyo wardrobe, for every species
  - water for a Moyo, in place of the tank it cannot use
- [`Resources/Prototypes/_NF/Loadouts/security_guard_groups.yml`](../../../Resources/Prototypes/_NF/Loadouts/security_guard_groups.yml): the Moyo wardrobe, for every species
- [`Resources/Prototypes/_NF/Loadouts/valet_loadout_groups.yml`](../../../Resources/Prototypes/_NF/Loadouts/valet_loadout_groups.yml)
  - the Moyo outfits, for every species
  - the Moyo wardrobe, for every species
- [`Resources/Prototypes/_RMC14/Entities/Mobs/Customization/Markings/undershirt.yml`](../../../Resources/Prototypes/_RMC14/Entities/Mobs/Customization/Markings/undershirt.yml): a Moyo wears every undergarment a human can
- [`Resources/Prototypes/_RMC14/Entities/Mobs/Customization/Markings/underwear.yml`](../../../Resources/Prototypes/_RMC14/Entities/Mobs/Customization/Markings/underwear.yml): a Moyo wears every undergarment a human can
- [`Resources/Prototypes/Catalog/VendingMachines/Inventories/clothesmate.yml`](../../../Resources/Prototypes/Catalog/VendingMachines/Inventories/clothesmate.yml): the Moyo art project's Abyss outfits and heat gear
- [`Resources/Prototypes/Catalog/VendingMachines/Inventories/medical.yml`](../../../Resources/Prototypes/Catalog/VendingMachines/Inventories/medical.yml): the Moyo's blood pack; a blood pack does nothing for one
- [`Resources/Prototypes/Catalog/VendingMachines/Inventories/wallmed.yml`](../../../Resources/Prototypes/Catalog/VendingMachines/Inventories/wallmed.yml): the Moyo's blood pack, beside the blood packs; a blood pack does nothing for one
- [`Resources/Prototypes/Entities/Mobs/Customization/Markings/undergarments.yml`](../../../Resources/Prototypes/Entities/Mobs/Customization/Markings/undergarments.yml): a Moyo wears every undergarment a human can
- [`Resources/Prototypes/Entities/Objects/Materials/ore.yml`](../../../Resources/Prototypes/Entities/Objects/Materials/ore.yml): a Moyo eats raw plasma ore as it eats plasma sheets, one ore a bite; others refuse it
- [`Resources/Prototypes/Entities/Objects/Materials/Sheets/other.yml`](../../../Resources/Prototypes/Entities/Objects/Materials/Sheets/other.yml)
  - a Moyo eats plasma sheets, one sheet a bite, and other species refuse them
  - the Deep-Blue sac's whitelist
- [`Resources/Prototypes/Guidebook/medical.yml`](../../../Resources/Prototypes/Guidebook/medical.yml): what a medic needs to know about a Moyo
- [`Resources/Prototypes/Guidebook/species.yml`](../../../Resources/Prototypes/Guidebook/species.yml)
- [`Resources/Prototypes/Loadouts/loadout_groups.yml`](../../../Resources/Prototypes/Loadouts/loadout_groups.yml)
  - a Moyo's kit, in place of the breather boxes
  - the Moyo outfits, for every species
  - the Moyo wardrobe, for every species
- [`Resources/Prototypes/Reagents/elements.yml`](../../../Resources/Prototypes/Reagents/elements.yml)
  - copper is what a Moyo builds deep-blue from, and no poison to one
  - copper rebuilds a living Moyo's deep-blue, at the rate it rebuilds an arachnid's blood
  - uranium is food to a Moyo, and does not irradiate one; Radium inherits this
  - uranium does not irradiate a Moyo
- [`Resources/Prototypes/Reagents/gases.yml`](../../../Resources/Prototypes/Reagents/gases.yml)
  - plasma is food to a Moyo
  - plasma does not poison a Moyo
  - the vent's share of plasma feeds a Moyo, as the macrochondria's share does
  - plasma does not poison a Moyo through the vent either
  - plasma is food to a Moyo, so the vent raises no toxin alert
- [`Resources/Prototypes/Recipes/Lathes/Packs/medical.yml`](../../../Resources/Prototypes/Recipes/Lathes/Packs/medical.yml): Moyo organs and a hollow Moyo head
- [`Resources/Prototypes/Species/species_weights.yml`](../../../Resources/Prototypes/Species/species_weights.yml): Wolfgate's own species

<!-- WOLFGATE-GENERATED END -->
