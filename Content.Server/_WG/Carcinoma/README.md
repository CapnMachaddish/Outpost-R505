# Carcinoma

What lives in the Gut, the cavern of the flesh world Carcinoma: the progenitor heart that crews harvest for ichor, its
defenders and Avatar, and roaming predators.

Follow the heartbeat in the Gut to a progenitor chamber. Touch the heart with an empty hand to grow an ichor bladder. Keep a living crew member within five metres and in sight. At 10u or more, touch it again with an empty hand to start a two-second extraction. Moving, taking damage or changing hands interrupts it. A successful pickup seals the heart for an hour. You keep the amount drawn so far, up to 500u. Carry the bladder to a powered personal deposit ATM and use it directly on the machine.

`WGProgenitorHeartSystem` starts a wave every 30 seconds of collection. Up to two chambers can be planned per cavern. The first minute yields 60u against groups of three and four. The next three minutes bring the total to 350u. Collection pauses at 400u until this heart's Avatar dies. Crews can harvest at the cap or hold the chamber for the final 100u. Main waves start with up to 18 base defenders, arriving 10–11 tiles from the heart and at least five tiles from nearby crew. Reinforcements arrive every 15 seconds between waves from wave three, every ten from wave six and every six from wave nine.

Each heart counts up to eight living players across the planet's non-orbital layers. Each passenger or pilot counts once at the vehicle's position. Heart defenders, including a player-controlled Avatar, are excluded. From wave three, each additional player adds two attackers to every wave and reinforcement group as space permits. The live limit rises from 32 to 46. The pump waits for the base wave to fit. Existing defenders stay when the limit falls.

The Avatar starts at 3,500 HP for a solo expedition and gains 1,750 HP per additional player up to 15,750 HP. Changes in population preserve its fraction of health. The crew within twelve metres still determines hazard targets and wipes.

Stepping away pauses collection. After harvest, the heart shrinks and goes quiet. A faint pulse returns after 30 minutes. At 60 minutes the old defenders clear and the heart is ready for another 500u draw. Examine it for the remaining time. The heart tracks participants out to twelve metres, including critical players and crew inside nearby vehicles. If the last participant dies before harvest, the heart reabsorbs the bladder, clears its living defenders and resets to 500u. Previously posted contracts stay posted. Armed hazards still resolve. After harvest the crew keeps its draw and must fight or evade survivors. At 350u the next wave brings the Avatar. A ghost can take it over. It can mark a three-by-three patch of acid or eight lines of tendrils around a target up to thirteen tiles away. Both erupt after 1.5 seconds.

The nearest living Avatar within 12 metres on the same grid gets a health bar with marks at 65% and 30%. `WGAvatarFightSystem` plays the existing combat track Vitae Mass (RudolVe, `WGCombatTrackVitamass`, see [CombatMusic credits](../../../Resources/Audio/_WG/CombatMusic/attributions.yml)) at the player's combat volume. Muting combat music leaves the bar visible. Use a knife on the fallen Avatar to recover one `WGAvatarCrest`.

## Machinery

Bone-field burrowers, hive spiders and the Gut's roaming predators can break down a mech or vehicle.
During collection, every heart defender can damage a chassis. Stalkers tear at wheels, Spitter bile
pits armour and Osteoclasts and the Avatar do the most damage per strike. The extra damage from
`WGChassisStrike` applies only to machinery. The existing ground eruptions still hit a hull once per tick.

## Roaming predators

The Gut can roll one den of each kind per cavern. Each has a weight of 0.75. Its Numob hunter roams within 24 tiles, prefers isolated prey and leaves one specimen. `WGApexPredatorSystem` handles the haul, the call and the drops. None count towards the heart's defender cap.

| Hunter | Attack | Specimen base value |
| --- | --- | --- |
| [Butcher](../../../Resources/Textures/_WG/Fauna/Mobs/Sojourn/render.rsi/meta.json) | Winds up for 1.5 seconds and hauls the first victim back four tiles. A wall stuns it. | [Hook](../../../Resources/Textures/_WG/Fauna/Objects/Sojourn/render_claw.rsi/meta.json), 18,000 thalers |
| [Choir](../../../Resources/Textures/_WG/Fauna/Mobs/Sojourn/psi_large.rsi/meta.json) | Screams once at half health. Kill it within two seconds or up to three blood leeches emerge nearby. | [Tongue](../../../Resources/Textures/_WG/Fauna/Objects/Sojourn/croaker_tongue.rsi/meta.json), 15,000 thalers |
| [Burrower](../../../Resources/Textures/_WG/Fauna/Mobs/Sojourn/tunneler.rsi/meta.json) | Digs for two seconds and bursts up beside its target. Regroup while it is underground. | [Tooth](../../../Resources/Textures/_WG/Fauna/Objects/Sojourn/helldiver_tooth.rsi/meta.json), 16,000 thalers |

The six sprites above and the [Choir's scream](../../../Resources/Audio/_WG/Fauna/Sojourn/attributions.yml) are existing Sojourn Station assets under CC BY-SA 3.0.

## Expedition orders

The first successful draw posts public proof-of-hunt orders through `WGContractSystem.PostOffer` once per heart. Missing offers retry every 15 seconds until the board and contractor stations are available, even after a wipe or harvest. Look for them in Contracts on the PDA. The board does not generate sites on quarantined Carcinoma. The orders use [Contracts](../Contracts/README.md) manifest parcels and accept matching specimens from any heart. Normal standing, crew shares and offer expiry apply.

- The Anomalous Lab offers 100,000 thalers before crew adjustments at tier III for one intact conductor ganglion and one broodmother sac. These defenders shed their specimens on death. A grinder instead yields 10u of puncturase from the ganglion or 10u of omnizine from the sac. The specimens have base values of 6,000 and 9,000 thalers.
- The Bench offers a tier IV bounty of 180,000 thalers before crew adjustments for a crew of at least two to deliver the Avatar's crest to Central. The crest has a base value of 30,000 thalers.

The existing CC BY-SA 3.0 art comes from [Polaris](../../../Resources/Textures/_WG/Fauna/Objects/Polaris/surgery.rsi/meta.json), [Virgo](../../../Resources/Textures/_WG/Fauna/Objects/Virgo/egg.rsi/meta.json) and [Sojourn](../../../Resources/Textures/_WG/Fauna/Objects/Sojourn/tahca_antler.rsi/meta.json).

## Chimera mutations

Open Augments → Bioaugments in the character editor. Arm Blade, Tendon Snatch, Tendon Rupture, Blinding Bile and Disorienting Shriek each cost 50/75/125u of ichor per stage. Rib Rampart and Predatory Metamorphosis cost 100/150/250u per stage. Saved stages use their original IDs.

Arm Blade costs 1u of serum to grow in an empty active hand and 1u every 15 seconds until retracted with Drop or a second cast. Tendon Snatch hooks a weapon up to 4/5/6 tiles away and checks both hands and the path again after half a second. Tendon Rupture marks the floor for 1.5 seconds before striking. Rib Rampart grows three breakable ribs across the line of fire for 4/6/8 seconds, skipping blocked sides.

Blinding Bile blinds on direct impact. Disorienting Shriek gives nearby listeners tunnel vision and a stutter, including allies. These and Pounce reuse existing CM-SS13 and Aleksh art under `_WG/Xenonids` (see each RSI's CC BY-SA 3.0 credits). The shriek uses [Sojourn Station audio](../../../Resources/Audio/_WG/Fauna/Sojourn/attributions.yml) under CC BY-SA 3.0.

Arm Blade deals 52/54/56 base slash at the energy sword's swing rate. Cycle attack modes (U by default) for Slash, Skewer or Sunder. Skewer extends reach by 60% and converts the edge to piercing damage with 25% armor penetration. Its narrow heavy arc, reduced damage and weaker clashes reward careful spacing.

At one, three and six total Chimera stages the host develops dark veins, chitinous arms and pulsing back limbs. Close examination describes the most pronounced change. Xenonid stages do not count.

Predatory Metamorphosis grants Pounce and a sprint bonus for 12 seconds. The host retains its wounds, items and identity. The visible form reuses the Avatar's Sojourn Station `dreaming_king` sprite ([source and CC BY-SA 3.0 credit](../../../Resources/Textures/_WG/Fauna/Mobs/Sojourn/psi_large.rsi/meta.json)). See [BioAugments](../BioAugments/README.md) for deployment, upkeep and loss rules.

The bladder buds on first contact and swells at 60u, 175u, 350u and 500u. The heart quickens at 50u, races at 350u and falls silent at 500u or on harvest. A detached `WGIchorBladder` beats faintly until drained. From 125u, groups of three to five pustules swell for 1.75 seconds, favouring crew positions. Step clear of their 2.75-metre bursts or shoot them from a distance.

Green crosses warn of eight seconds of acid dealing 30 caustic per second before protection. Red fissures warn of grasping tendrils. Both give 1.5 seconds to move. From 360u the heart raises tendrils every 10u. Catwalks protect walkers from acid. Struggle or deal 12 damage to free a grabbed player. `WGHeartHullStrikeSystem` applies eruption damage directly to chassis, once per tick across overlapping tiles. These hazards reuse the Gut's digestive acid, Carcinoma's surface pimple and tendon vine, and the Paradise goliath animation (CC BY-SA 3.0, see `Mobs/Aliens/Asteroid/goliath.rsi`).

A violet synaptic conductor speeds up other pack members from its own heart by 20% within six metres and line of sight. Kill it or take the pack around a corner to break the link. The bonus never stacks and excludes specialists. A broodmother releases up to three swarmers when killed, even after harvest. They share the heart's current defender limit. The swarmer uses Ketrai's DS13-2.0 animation in `_WG/Remade/Mobs/swarmer.rsi` (CC BY-SA 3.0).

`heart.yml` sets the cumulative yields and wave order. `defenders.yml` defines the Numob families, using the existing Fauna attacks and artwork from TauCeti and Sojourn. Rib Rampart uses the SS1984 ribs in `ADT/Structures/Decoration/Ancient_bones/ribs.rsi` over the TauCeti meatland lair. Arm Blade and Tendon Snatch use original sprites in `_WG/Carcinoma/body_weapons.rsi` and the BioAugments strand by Happyowl93 (CC BY-SA 3.0). The heart uses `_WG/Carcinoma/progenitor.rsi` with the growth stages from `_WG/Carcinoma/bladder.rsi` (original artwork, CC BY-SA 3.0). See the [Fauna credits](../Fauna/README.md) and each RSI's metadata for the original sources and CC BY-SA 3.0 credits.

For an admin test, use `cavernencounters Carcinoma` and `cavernencounters goto <number>` for a `WGProgenitorChamber`, or spawn `WGProgenitorHeart` on a clear floor with twelve tiles free on every side. Start with an empty hand and examine the heart to check the yield.

The placed assimilation sack (`AberrantFleshDigestiveSack`: the Fountain of Life, the ancient temple's lower floor and
flesh expeditions) births one or two newborns every four minutes (`WGAssimilationSackSystem`). It stops while three of
its own are alive, and while no living player is within 64 metres; ghosts don't count. The sacks that grow wild on
Carcinoma are `WGCarcinomaAssimilationSack` and follow the planet wildlife limits instead.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Carcinoma/WGApexPredatorComponent.cs`](WGApexPredatorComponent.cs)
- [`Content.Server/_WG/Carcinoma/WGApexPredatorSystem.cs`](WGApexPredatorSystem.cs)
- [`Content.Server/_WG/Carcinoma/WGAssimilationSackComponent.cs`](WGAssimilationSackComponent.cs)
- [`Content.Server/_WG/Carcinoma/WGAssimilationSackSystem.cs`](WGAssimilationSackSystem.cs)
- [`Content.Server/_WG/Carcinoma/WGHeartHullStrikeSystem.cs`](WGHeartHullStrikeSystem.cs)
- [`Content.Server/_WG/Carcinoma/WGProgenitorHeartComponent.cs`](WGProgenitorHeartComponent.cs)
- [`Content.Server/_WG/Carcinoma/WGProgenitorHeartSystem.cs`](WGProgenitorHeartSystem.cs)

### Shared

- [`Content.Shared/_WG/Carcinoma/WGHeartAvatarComponent.cs`](../../../Content.Shared/_WG/Carcinoma/WGHeartAvatarComponent.cs)

### Client

- [`Content.Client/_WG/Carcinoma/WGAvatarFightSystem.cs`](../../../Content.Client/_WG/Carcinoma/WGAvatarFightSystem.cs)
- [`Content.Client/_WG/Carcinoma/WGAvatarHealthOverlay.cs`](../../../Content.Client/_WG/Carcinoma/WGAvatarHealthOverlay.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Carcinoma/ApexPredatorTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Carcinoma/ApexPredatorTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Carcinoma/AssimilationSackLimitTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Carcinoma/AssimilationSackLimitTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Carcinoma/AvatarFightTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Carcinoma/AvatarFightTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Carcinoma/AvatarMoltTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Carcinoma/AvatarMoltTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Carcinoma/ChimeraAppearanceTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Carcinoma/ChimeraAppearanceTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Carcinoma/ChimeraMutationTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Carcinoma/ChimeraMutationTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Carcinoma/HeartExpeditionTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Carcinoma/HeartExpeditionTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Carcinoma/ProgenitorHeartTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Carcinoma/ProgenitorHeartTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Carcinoma/apex.yml`](../../../Resources/Prototypes/_WG/Carcinoma/apex.yml)
- [`Resources/Prototypes/_WG/Carcinoma/defenders.yml`](../../../Resources/Prototypes/_WG/Carcinoma/defenders.yml)
- [`Resources/Prototypes/_WG/Carcinoma/expedition.yml`](../../../Resources/Prototypes/_WG/Carcinoma/expedition.yml)
- [`Resources/Prototypes/_WG/Carcinoma/heart.yml`](../../../Resources/Prototypes/_WG/Carcinoma/heart.yml)
- [`Resources/Prototypes/_WG/Carcinoma/mutations.yml`](../../../Resources/Prototypes/_WG/Carcinoma/mutations.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Carcinoma/apex.ftl`](../../../Resources/Locale/en-US/_WG/Carcinoma/apex.ftl)
- [`Resources/Locale/en-US/_WG/Carcinoma/expedition.ftl`](../../../Resources/Locale/en-US/_WG/Carcinoma/expedition.ftl)
- [`Resources/Locale/en-US/_WG/Carcinoma/heart.ftl`](../../../Resources/Locale/en-US/_WG/Carcinoma/heart.ftl)
- [`Resources/Locale/en-US/_WG/Carcinoma/mutations.ftl`](../../../Resources/Locale/en-US/_WG/Carcinoma/mutations.ftl)

### Textures

- [`Resources/Textures/_WG/Carcinoma/bladder.rsi/`](../../../Resources/Textures/_WG/Carcinoma/bladder.rsi/)
- [`Resources/Textures/_WG/Carcinoma/body_weapons.rsi/`](../../../Resources/Textures/_WG/Carcinoma/body_weapons.rsi/)
- [`Resources/Textures/_WG/Carcinoma/progenitor.rsi/`](../../../Resources/Textures/_WG/Carcinoma/progenitor.rsi/)

## Non-modular edits

- [`Resources/migration.yml`](../../../Resources/migration.yml)
  - retire the Avatar nucleus now that the crest is its only trophy
  - replace the recoil and vault actions and retire their temporary effects
- [`Resources/Prototypes/_NF/Entities/Structures/Specific/aberrant_flesh.yml`](../../../Resources/Prototypes/_NF/Entities/Structures/Specific/aberrant_flesh.yml): was a TimedSpawner, which bred without end while nobody was there

<!-- WOLFGATE-GENERATED END -->
