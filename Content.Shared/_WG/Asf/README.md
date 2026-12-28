# Asf

The Astraeus Solar Federation (ASF): a noblebright, multispecies federation with a minor presence in the
sector. It coexists with the TSF rather than replacing or fighting it. Purple is its colour, and its doctrine is
good shields, lasers first and a few self-loading torpedoes.

Players join at ASF Lantern Post (`WGAsfLantern`, `Resources/Prototypes/_WG/Asf/lantern.yml`) as Envoy, Enforcer,
Field Researcher or Colonist. Their IDs are keyed to a crew record at the post, for ship doors, but they are left out of
the sector's records and the bounty board's list of targets. It is a base ship that spawns as a mobile POI (no ForceAnchor) with gyroscopes and a
station anchor. Its hull follows the Starsector Apogee at about Saturn size (35x74 tiles): a hammerhead bow, a narrow
spine, flared shoulders with the docks, a pinched waist and a wide engineering stern. From bow to stern:

- Command, private: the bridge in the forward dome, fire control (gunnery server and a second gunnery console) in the
  raised starboard sensor block, the shipyard hall in the port arm tip, and the envoy office behind the bridge with the
  envoy's cabin and the wardrobe room (`WGAsfDrobe`) off a port hall. The starboard arm holds the post and its armoury:
  three suit storage units (`WGAsfSuitStoragePathfinder`, ASF security access) each with a charged Pathfinder modsuit,
  a breath mask and tanks; a rifle rack (`WGAsfGunRackFilled`, three coil rifles), a sidearm rack
  (`WGAsfPistolRackFilled`, four coil pistols) and a table with four slug boxes and a box each of rifle and pistol
  magazines. Racks and suit units are in `Entities/armory.yml`.
- Crew, private, behind a transverse corridor: the colonists' bunk room with cryo and a lounge pod, washroom, EVA ready
  room, commons, galley with a freezer, and a chapel.
- The spine, public: consular office, library, and the Enforcer's and Field Researcher's cabins.
- The shoulders, public: the dock concourse runs out into a port docking arm (3 docks; a FuelVend and a FlatpackVend)
  and a starboard annex (2 docks). Below it are the clinic, an atrium garden on the spine, and the cargo bay: four
  sell pallets and a sale console, the ASF bounty console, the grant kiosk and a hand labeler, with an artifact vault.
- Aft, private: farm and stores, gyroscopes with the gravity generator and station anchor, engineering lockers, the R&D
  lab with a server room, a workshop, and an anomaly pair (an observation room looking through plasma glass into a test
  chamber with an artifact analyzer and an APE). The lab's material silo is mapped linked to all three lathes
  (protolathe, `WGAsfLathe`, circuit imprinter), so they share its materials.
- Stern: atmos, the SMES room, a sealed reactor chamber with two 200 kW bluespace reactors (`MachineOutpostCore`, as on
  Halcyon and Helios) around the shield generator, the engine bay and engine maintenance. LargeAPCs feed the shield,
  thrusters and science wing.
- Outside: nine large thrusters in three stern clusters, two reverse thrusters on the bow arms and two lateral
  thrusters on each flank (`WGAsfThrusterLarge`). Guns follow the Apogee's mounts: a TPC Scylla superheavy on the
  sensor block and a Cerberus heavy on the port arm, six Hummingbirds around the hull, six Flutters for point defence,
  and three self-recharging Serpent torpedo launchers, one of them on a heavy missile mount on the port shoulder
  (firepower 40 on the scale below).

- Disk drop (`Entities/disk_chute.yml`): a disk chute (`WGAsfDiskChute`) and its DISKS HERE sign (`WGAsfSignDisks`), for
  visitors to donate research. It takes research and technology disks only, so nobody rides it past the lab's doors. To
  map one, put a powered chute on a `DisposalTrunk` at each end of a run of disposal pipe, one in public under the sign
  and one by the research server. Not on Lantern Post yet. Checked by `AsfDiskChuteTest`.
- Fleet (`fleet.yml`; civilian hulls are "ASF", armed ones "ASFN" like the TSF's "TSFN"), sold at `WGAsfComputerShipyard` in the shipyard hall (a purple recolour of the USSP
  shipyard screen). Prices and loadouts were set against other factions' hulls of similar tile count, scoring
  firepower by hardpoint size (light 1, medium 2, heavy 4):

  | Hull | Tiles | Firepower | Shield | Price |
  |---|---|---|---|---|
  | Gleaner (mining pod) | 33 | - | - | 25k |
  | Lamplighter (survey, research bay) | 131 | - | - | 38k |
  | Porter (hauler) | 130 | - | - | 40k |
  | Vigil (escort fighter) | 64 | 3: Hummingbird, Flutter | - | 40k |
  | Bulwark (gunship) | 99 | 4: Hummingbird, Serpent | small | 75k |
  | Guardian (corvette) | 237 | 12: Apollo, 2 Hummingbird, 2 Tarnyx | small | 123k |
  | Revelation (research, drone hunter) | 313 | 6: 2 Hummingbird, 2 Flutter | small | 162k |
  | Surveyor (mining) | 189 | 2: Flutter | small | 86k |
  | Lodestar (flagship frigate) | 479 | 22: 2 Apollo, 4 Hummingbird, 2 Serpent, 2 Flutter | MS-250 Aegis | 250k, voucher only |

  Peers at those sizes: QJ340/Bazalt (fighters), QJ270/Strayk/Reaver (gunships), Paladin/Kite/Shiv (corvettes),
  Calypso/Senkusha/Neptune (voucher frigates). Each hull's gunnery server is sized to its guns.
- Purple LPCs redeem only at the ASF console: civilian (Gleaner, Porter, Lamplighter), escort (Vigil, Bulwark) and
  Lodestar. Only the Envoy starts with one (escort), like the VG Commander's Wolf voucher. The rest are earned like
  other factions' LPCs: research `WGAsfLPCCivilian`, `WGAsfLPCEscort` and `WGAsfLPCLodestar` (tier 2) on the lab's
  `WGAsfResearchServer` (its own `WGAsf` discipline), then print them at `WGAsfLathe` (`research.yml`). The
  fabricator also prints universal shipgun ammo.
- Astraeus Reward Grants (ARG, `grants.yml`, `bounties.yml`): the cargo bay's bounty console offers only ASF
  bounties, which pay ARG tickets (`WGAsfRewardGrant`, a purple recolour of the MMC ticket) instead of cash. They ask
  for monolithic crystals by size (tagged `WGMonolithicCrystal*` in Mono's `loot.yml`; about 1.25 ARG per 1,000 of
  sale value), for artifact fragments (six, a little over the four that craft an artifact) or for alien artifacts, either
  any artifact or one with a lasting effect (holds liquid, wanders, speed, drill, multitool, lamp, rainbow lamp,
  radiation, gravity well, stealth). Like other bounties, items handed in are
  paid by the reward only. ASF crew spend ARG at the grant kiosk (`WGAsfGrantKiosk`, the MMC requisition kiosk in
  purple): hull vouchers (civilian 30, escort 60, Lodestar 250), coil arms and ammo, both modsuits and
  xenoarchaeology tools. ARG has no cash payout. Checked by `AsfGrantsTest`.
- Coda survey fittings (`coda_survey.yml`, `coda_survey.ftl`): the Federation's own answers to the Coda, built on
  bluespace crystal where the sector's take exotic matter, so the post can outfit an expedition from a mining run in
  safe space. They are weaker than the exotic matter versions on purpose, so those stay worth bringing home.
  - `WGAsfCodaShelter` (tier 1): the lantern-pattern stabiliser (`WGAsfLatticeStabiliser`: keeps 60% of Drift gain and
    hull soak off its ship for 9 kW, against the exotic matter stabiliser's 100% for 6 kW), the lantern pendant
    (`WGAsfLatticePendant`: 35% off its wearer, against the anchor charm's 50%) and lodestar pens (`WGAsfLodestarPen`).
  - `WGAsfCodaHardening` (tier 2): the surge bus (`WGAsfSurgeBus`: no tripped breakers and no flicker), the watch lamp
    (`WGAsfWatchLamp`: nothing boards within 5 tiles of it, and it sounds when something boards elsewhere) and the
    hull scrubber (`WGAsfHullScrubber`: a point of soaked-in Drift a minute, once the ship is out of the Coda).
  - The survey array (`WGAsfSurveyArray`: scopes read clear for 1.5 km round the ship, and no blind wedges) is never
    researched. Its plans (`WGAsfBlueprintSurveyArray`) lie on each piece of Fallowstone (CodaSites), and only
    `WGAsfLathe` takes them.
  - The machines print as flatpacks, so anyone can be handed or sold one; only the ASF can make them. What each does
    is in the Lattice module (`WGCodaGearSystem`), tested by `WGCodaGearTest`. Their sprites are existing ones
    recoloured, standing in until they are drawn.
  - `WGAsfBountyFallowstone` pays 40 ARG for one record of Fallowstone (LostWorlds), what three of any other earn.
- Lantern Post clears drones within 1.5 km and keeps world-gen debris out of 800 m, like Hokkaido and Camelot.
- Access (`faction.yml`): every role has `WGAsf` (private rooms), all but the Colonist have `WGAsfBridge`, the
  Enforcer and Envoy have `WGAsfSecurity` (the post and its lockers), and only the Envoy has `WGAsfCommand` (the
  envoy office, and the job slots at the station records console). The shipyard console checks the ASF company, not ID
  access, since the buyer's ID sits in its slot; `AsfAccessTest` covers this.
- Each role has a purple PDA with its own trim and an ID card whose symbol copies its job icon.
- Official clothing: `WGAsfClothingUniformService`, `WGAsfClothingHeadBeret`, `WGAsfClothingOuterGreatcoat`.
  `Entities/clothing_wardrobe.yml` adds 19 more pieces, including the backpack, satchel and duffel the drobe sells.
- Coilguns (`Entities/weapons.yml`): the Type-3 coil rifle (`WGAsfWeaponRifleCoil`) and Type-2 coil pistol
  (`WGAsfWeaponPistolCoil`), white frames after the Star Trek Type-3B phaser rifle. They are ballistic, but they fire
  caseless 4mm ferrite slugs from a coil barrel: nothing is ejected (`deleteOnSpawn`) and there is no bolt
  (`boltClosed: null`). Both share one slug (20 piercing, 0.15 AP). The rifle's longer coil gives x1.4 damage (28), speed 70,
  semi or fast 3-round bursts (about 210 dps sustained against the TSF Lecter's 192), 24 rounds; the pistol gives x1.1
  (22) at 5 shots a second, 15 rounds (about 110 dps against the TSF Mk58's 100). Faction gear tier 2 and 1, allowed for the ASF
  department. Research `WGAsfCoilArms` and print guns and magazines at `WGAsfLathe`. The Enforcer starts with a pistol
  and a spare magazine.
  Loose slugs come in 60-round boxes (`WGAsfBoxCoilSlug`), printed under the same research.
- Field modsuits (`Entities/modsuit.yml`), recolours of Goob's Minerva (RD) modsuit with a visor
  added (the Minerva's face is a plain plate). The Pathfinder
  (`WGAsfClothingModsuitField`, research `WGAsfFieldModsuit`, tier 1) is dark plating with bright violet trim and has the
  TSF M82c's armour (0.65 blunt and slash, 0.6 piercing, 0.95 speed) with better radiation cover; its chestplate takes no
  armour plates (Monolith#4845 removed them from every modsuit), and it covers harpy and IPC wings (`HarpyHideWings`) as hardsuits do. Both helmets have dual-tube night vision (lilac phosphor, toggled by action) and both boots are
  voidboots (`Magboots` with `requiresGrid: false`), so the magboots action holds them in place even off a hull. The sprites
  are repainted by colour role from the old recolour, with lower contrast and interior rivets folded into the plates,
  which had made them noisy; the silhouette edge stays a dark rim (as on the Minerva) so the suit reads against the
  floor. The Aegis (`WGAsfClothingModsuitAegis`, `WGAsfAegisModsuit`, tier 2) is grey plating
  with violet trim and a lit visor, keeps that armour and adds an M86 Mk.4-class personal shield (250
  charge, violet). The shield sits on the control unit (back slot), not the chestplate: a chestplate's item toggle also
  drives its seal, so toggling a shield there would drop the suit's pressure protection. `ShieldRequiresSeal`
  (`ShieldRequiresSealSystem`, the module's only C#) keeps the shield down until the suit is sealed and drops it when
  the suit unseals.

## Ported from Hullrot: Eclipsion

The wardrobe sprites and the seven hulls come from
[Eclipsion](https://github.com/eclipsion-team/eclipsion)'s DSM faction, renamed and rewritten for the ASF.

- Only assets whose `meta.json` gives an open licence (CC-BY-SA-3.0, Shiptest, tgstation and Baystation derived)
  were taken. Anything marked "all rights reserved" or under the Eclipsion Restricted Asset License was left out;
  don't port those without written permission from their team.
- The hulls (DSM Peasant, Impel, Gnosis, Redemptor, Imparator, Dragoon and Praxis; AGPL-3.0) were converted with
  prototypes Wolfgate lacks swapped for local ones and each DSM mount armed.
- The converted hulls were then fixed by hand: diagonal corners
  turned to fit the hull (Eclipsion's corner-specific diagonals all came in unrotated), cable nets pruned to loop-free
  trees that still reach every machine, and air supply added where the DSM layouts had none or too little (Porter,
  Bulwark, Lodestar, Guardian's gun bay, Lamplighter's engine room). Vigil and Gleaner stay without vents, like
  other fighters and pods their size. The Lamplighter also gained a research bay between the bridge corridor and the
  engine room (R&D server, protolathe, circuit imprinter, R&D and analysis consoles, an artifact analyzer pad and two
  extra APCs for the pad's 12 kW). The Bulwark's Serpent and the Guardian's Apollo sat on DSM mounts inside the
  hull behind blast doors, where ship rounds hit their own hull; they were moved to the Bulwark's starboard pad (3,2)
  and the Guardian's bow tip (8,20).
- The DSM thruster sprite was dropped: its fore and aft frames are 3/4 views, so no plume could leave the nozzle.
  `WGAsfThruster` and `WGAsfThrusterLarge` are the plan-view vanilla (Baystation) and Mono large thrusters recoloured
  to the ASF palette.

## Lore

- The ASF spans the solar system and a collection of alien species. Humanity is one member, not the driver.
- The moth fleet ended a human conflict and let humanity join.
- The ASF comes from our SS13 server, so its history overlaps the TSF's. In-game the two are not rivals.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Shared

- [`Content.Shared/_WG/Asf/ShieldRequiresSealComponent.cs`](ShieldRequiresSealComponent.cs)
- [`Content.Shared/_WG/Asf/ShieldRequiresSealSystem.cs`](ShieldRequiresSealSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Asf/AsfAccessTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Asf/AsfAccessTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Asf/AsfCoilgunTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Asf/AsfCoilgunTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Asf/AsfDiskChuteTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Asf/AsfDiskChuteTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Asf/AsfFleetTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Asf/AsfFleetTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Asf/AsfGrantsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Asf/AsfGrantsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Asf/AsfLanternTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Asf/AsfLanternTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Asf/AsfModsuitTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Asf/AsfModsuitTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Asf/AsfRolesTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Asf/AsfRolesTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Asf/AsfShipWeaponsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Asf/AsfShipWeaponsTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Asf/bounties.yml`](../../../Resources/Prototypes/_WG/Asf/bounties.yml)
- [`Resources/Prototypes/_WG/Asf/coda_survey.yml`](../../../Resources/Prototypes/_WG/Asf/coda_survey.yml)
- [`Resources/Prototypes/_WG/Asf/Entities/armory.yml`](../../../Resources/Prototypes/_WG/Asf/Entities/armory.yml)
- [`Resources/Prototypes/_WG/Asf/Entities/banners.yml`](../../../Resources/Prototypes/_WG/Asf/Entities/banners.yml)
- [`Resources/Prototypes/_WG/Asf/Entities/clothing.yml`](../../../Resources/Prototypes/_WG/Asf/Entities/clothing.yml)
- [`Resources/Prototypes/_WG/Asf/Entities/clothing_wardrobe.yml`](../../../Resources/Prototypes/_WG/Asf/Entities/clothing_wardrobe.yml)
- [`Resources/Prototypes/_WG/Asf/Entities/devices.yml`](../../../Resources/Prototypes/_WG/Asf/Entities/devices.yml)
- [`Resources/Prototypes/_WG/Asf/Entities/disk_chute.yml`](../../../Resources/Prototypes/_WG/Asf/Entities/disk_chute.yml)
- [`Resources/Prototypes/_WG/Asf/Entities/drobe.yml`](../../../Resources/Prototypes/_WG/Asf/Entities/drobe.yml)
- [`Resources/Prototypes/_WG/Asf/Entities/modsuit.yml`](../../../Resources/Prototypes/_WG/Asf/Entities/modsuit.yml)
- [`Resources/Prototypes/_WG/Asf/Entities/ship_weapons.yml`](../../../Resources/Prototypes/_WG/Asf/Entities/ship_weapons.yml)
- [`Resources/Prototypes/_WG/Asf/Entities/vouchers.yml`](../../../Resources/Prototypes/_WG/Asf/Entities/vouchers.yml)
- [`Resources/Prototypes/_WG/Asf/Entities/weapons.yml`](../../../Resources/Prototypes/_WG/Asf/Entities/weapons.yml)
- [`Resources/Prototypes/_WG/Asf/faction.yml`](../../../Resources/Prototypes/_WG/Asf/faction.yml)
- [`Resources/Prototypes/_WG/Asf/fleet.yml`](../../../Resources/Prototypes/_WG/Asf/fleet.yml)
- [`Resources/Prototypes/_WG/Asf/grants.yml`](../../../Resources/Prototypes/_WG/Asf/grants.yml)
- [`Resources/Prototypes/_WG/Asf/guidebook.yml`](../../../Resources/Prototypes/_WG/Asf/guidebook.yml)
- [`Resources/Prototypes/_WG/Asf/lantern.yml`](../../../Resources/Prototypes/_WG/Asf/lantern.yml)
- [`Resources/Prototypes/_WG/Asf/research.yml`](../../../Resources/Prototypes/_WG/Asf/research.yml)
- [`Resources/Prototypes/_WG/Asf/Roles/jobs.yml`](../../../Resources/Prototypes/_WG/Asf/Roles/jobs.yml)
- [`Resources/Prototypes/_WG/Asf/Roles/loadouts.yml`](../../../Resources/Prototypes/_WG/Asf/Roles/loadouts.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Asf/coda_survey.ftl`](../../../Resources/Locale/en-US/_WG/Asf/coda_survey.ftl)
- [`Resources/Locale/en-US/_WG/Asf/disk_chute.ftl`](../../../Resources/Locale/en-US/_WG/Asf/disk_chute.ftl)
- [`Resources/Locale/en-US/_WG/Asf/faction.ftl`](../../../Resources/Locale/en-US/_WG/Asf/faction.ftl)
- [`Resources/Locale/en-US/_WG/Asf/grants.ftl`](../../../Resources/Locale/en-US/_WG/Asf/grants.ftl)
- [`Resources/Locale/en-US/_WG/Asf/modsuit.ftl`](../../../Resources/Locale/en-US/_WG/Asf/modsuit.ftl)
- [`Resources/Locale/en-US/_WG/Asf/roles.ftl`](../../../Resources/Locale/en-US/_WG/Asf/roles.ftl)
- [`Resources/Locale/en-US/_WG/Asf/wardrobe.ftl`](../../../Resources/Locale/en-US/_WG/Asf/wardrobe.ftl)
- [`Resources/Locale/en-US/_WG/Asf/weapons.ftl`](../../../Resources/Locale/en-US/_WG/Asf/weapons.ftl)

### Textures

- [`Resources/Textures/_WG/Asf/Clothing/Back/backpack.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Back/backpack.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Back/duffel.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Back/duffel.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Back/modsuit.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Back/modsuit.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Back/modsuit_aegis.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Back/modsuit_aegis.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Back/satchel.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Back/satchel.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Hands/gloves.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Hands/gloves.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Hands/modsuit.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Hands/modsuit.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Hands/modsuit_aegis.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Hands/modsuit_aegis.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Head/beret.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Head/beret.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Head/beret_plumed.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Head/beret_plumed.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Head/cap.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Head/cap.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Head/conductor_cap.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Head/conductor_cap.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Head/eva.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Head/eva.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Head/hat.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Head/hat.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Head/modsuit.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Head/modsuit.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Head/modsuit_aegis.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Head/modsuit_aegis.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Neck/cape.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Neck/cape.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Neck/capelet.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Neck/capelet.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Neck/envoy_shroud.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Neck/envoy_shroud.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Neck/researcher_shroud.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Neck/researcher_shroud.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/OuterClothing/eva.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/OuterClothing/eva.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/OuterClothing/explorer_labcoat.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/OuterClothing/explorer_labcoat.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/OuterClothing/greatcoat.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/OuterClothing/greatcoat.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/OuterClothing/haori.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/OuterClothing/haori.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/OuterClothing/labcoat.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/OuterClothing/labcoat.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/OuterClothing/modsuit.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/OuterClothing/modsuit.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/OuterClothing/modsuit_aegis.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/OuterClothing/modsuit_aegis.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/OuterClothing/parade.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/OuterClothing/parade.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/OuterClothing/robe.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/OuterClothing/robe.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Shoes/boots.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Shoes/boots.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Shoes/modsuit.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Shoes/modsuit.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Shoes/modsuit_aegis.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Shoes/modsuit_aegis.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Uniforms/casual.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Uniforms/casual.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Uniforms/colonist.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Uniforms/colonist.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Uniforms/formal.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Uniforms/formal.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Uniforms/medic.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Uniforms/medic.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Uniforms/researcher.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Uniforms/researcher.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Uniforms/service.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Uniforms/service.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Uniforms/starfleet_jumpskirt.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Uniforms/starfleet_jumpskirt.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Uniforms/starfleet_jumpskirt_black.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Uniforms/starfleet_jumpskirt_black.rsi/)
- [`Resources/Textures/_WG/Asf/Effects/ship_beams.rsi/`](../../../Resources/Textures/_WG/Asf/Effects/ship_beams.rsi/)
- [`Resources/Textures/_WG/Asf/Interface/job_icons.rsi/`](../../../Resources/Textures/_WG/Asf/Interface/job_icons.rsi/)
- [`Resources/Textures/_WG/Asf/Interface/research_disciplines.rsi/`](../../../Resources/Textures/_WG/Asf/Interface/research_disciplines.rsi/)
- [`Resources/Textures/_WG/Asf/Objects/Devices/pda.rsi/`](../../../Resources/Textures/_WG/Asf/Objects/Devices/pda.rsi/)
- [`Resources/Textures/_WG/Asf/Objects/grant_ticket.rsi/`](../../../Resources/Textures/_WG/Asf/Objects/grant_ticket.rsi/)
- [`Resources/Textures/_WG/Asf/Objects/Misc/id_cards.rsi/`](../../../Resources/Textures/_WG/Asf/Objects/Misc/id_cards.rsi/)
- [`Resources/Textures/_WG/Asf/Objects/ShuttleWeapons/flutter.rsi/`](../../../Resources/Textures/_WG/Asf/Objects/ShuttleWeapons/flutter.rsi/)
- [`Resources/Textures/_WG/Asf/Objects/ShuttleWeapons/hummingbird.rsi/`](../../../Resources/Textures/_WG/Asf/Objects/ShuttleWeapons/hummingbird.rsi/)
- [`Resources/Textures/_WG/Asf/Objects/Weapons/Guns/Ammunition/coil_pistol_mag.rsi/`](../../../Resources/Textures/_WG/Asf/Objects/Weapons/Guns/Ammunition/coil_pistol_mag.rsi/)
- [`Resources/Textures/_WG/Asf/Objects/Weapons/Guns/Ammunition/coil_rifle_mag.rsi/`](../../../Resources/Textures/_WG/Asf/Objects/Weapons/Guns/Ammunition/coil_rifle_mag.rsi/)
- [`Resources/Textures/_WG/Asf/Objects/Weapons/Guns/Ammunition/coil_slug.rsi/`](../../../Resources/Textures/_WG/Asf/Objects/Weapons/Guns/Ammunition/coil_slug.rsi/)
- [`Resources/Textures/_WG/Asf/Objects/Weapons/Guns/Ammunition/coil_slug_box.rsi/`](../../../Resources/Textures/_WG/Asf/Objects/Weapons/Guns/Ammunition/coil_slug_box.rsi/)
- [`Resources/Textures/_WG/Asf/Objects/Weapons/Guns/coil_pistol.rsi/`](../../../Resources/Textures/_WG/Asf/Objects/Weapons/Guns/coil_pistol.rsi/)
- [`Resources/Textures/_WG/Asf/Objects/Weapons/Guns/coil_rifle.rsi/`](../../../Resources/Textures/_WG/Asf/Objects/Weapons/Guns/coil_rifle.rsi/)
- [`Resources/Textures/_WG/Asf/Objects/Weapons/Guns/coil_rifle_inhands_32x.rsi/`](../../../Resources/Textures/_WG/Asf/Objects/Weapons/Guns/coil_rifle_inhands_32x.rsi/)
- [`Resources/Textures/_WG/Asf/Structures/Banners/federation.rsi/`](../../../Resources/Textures/_WG/Asf/Structures/Banners/federation.rsi/)
- [`Resources/Textures/_WG/Asf/Structures/Banners/marine.rsi/`](../../../Resources/Textures/_WG/Asf/Structures/Banners/marine.rsi/)
- [`Resources/Textures/_WG/Asf/Structures/drobe.rsi/`](../../../Resources/Textures/_WG/Asf/Structures/drobe.rsi/)
- [`Resources/Textures/_WG/Asf/Structures/fabricator.rsi/`](../../../Resources/Textures/_WG/Asf/Structures/fabricator.rsi/)
- [`Resources/Textures/_WG/Asf/Structures/grant_kiosk.rsi/`](../../../Resources/Textures/_WG/Asf/Structures/grant_kiosk.rsi/)
- [`Resources/Textures/_WG/Asf/Structures/Piping/asf_disposal.rsi/`](../../../Resources/Textures/_WG/Asf/Structures/Piping/asf_disposal.rsi/)
- [`Resources/Textures/_WG/Asf/Structures/shipyard_screen.rsi/`](../../../Resources/Textures/_WG/Asf/Structures/shipyard_screen.rsi/)
- [`Resources/Textures/_WG/Asf/Structures/thruster.rsi/`](../../../Resources/Textures/_WG/Asf/Structures/thruster.rsi/)
- [`Resources/Textures/_WG/Asf/Structures/thruster_large.rsi/`](../../../Resources/Textures/_WG/Asf/Structures/thruster_large.rsi/)
- [`Resources/Textures/_WG/Asf/Structures/Wallmounts/asf_disk_sign.rsi/`](../../../Resources/Textures/_WG/Asf/Structures/Wallmounts/asf_disk_sign.rsi/)

### Maps

- [`Resources/Maps/_WG/Asf/lantern.yml`](../../../Resources/Maps/_WG/Asf/lantern.yml)

### Shared maps

- [`Resources/SharedMaps/_WG/Asf/bulwark.yml`](../../../Resources/SharedMaps/_WG/Asf/bulwark.yml)
- [`Resources/SharedMaps/_WG/Asf/gleaner.yml`](../../../Resources/SharedMaps/_WG/Asf/gleaner.yml)
- [`Resources/SharedMaps/_WG/Asf/guardian.yml`](../../../Resources/SharedMaps/_WG/Asf/guardian.yml)
- [`Resources/SharedMaps/_WG/Asf/lamplighter.yml`](../../../Resources/SharedMaps/_WG/Asf/lamplighter.yml)
- [`Resources/SharedMaps/_WG/Asf/lodestar.yml`](../../../Resources/SharedMaps/_WG/Asf/lodestar.yml)
- [`Resources/SharedMaps/_WG/Asf/porter.yml`](../../../Resources/SharedMaps/_WG/Asf/porter.yml)
- [`Resources/SharedMaps/_WG/Asf/revelation.yml`](../../../Resources/SharedMaps/_WG/Asf/revelation.yml)
- [`Resources/SharedMaps/_WG/Asf/surveyor.yml`](../../../Resources/SharedMaps/_WG/Asf/surveyor.yml)
- [`Resources/SharedMaps/_WG/Asf/vigil.yml`](../../../Resources/SharedMaps/_WG/Asf/vigil.yml)

### Guidebook

- [`Resources/ServerInfo/_WG/Asf/Guidebook/Factions/Asf.md`](../../../Resources/ServerInfo/_WG/Asf/Guidebook/Factions/Asf.md)
- [`Resources/ServerInfo/_WG/Asf/Guidebook/Shipyard/Revelation.md`](../../../Resources/ServerInfo/_WG/Asf/Guidebook/Shipyard/Revelation.md)
- [`Resources/ServerInfo/_WG/Asf/Guidebook/Shipyard/Surveyor.md`](../../../Resources/ServerInfo/_WG/Asf/Guidebook/Shipyard/Surveyor.md)

## Non-modular edits

- [`Content.Server/_NF/BountyContracts/BountyContractSystem.Ui.cs`](../../../Content.Server/_NF/BountyContracts/BountyContractSystem.Ui.cs)
  - whose crew can't be picked as a contract's target
  - ASF crew have a record at their station and on ships they buy, but aren't listed as targets
- [`Content.Shared/Disposal/Unit/SharedDisposalUnitSystem.cs`](../../Disposal/Unit/SharedDisposalUnitSystem.cs): a dumped bag keeps what the unit doesn't take
- [`Resources/Prototypes/_Mono/Entities/Objects/Misc/loot.yml`](../../../Resources/Prototypes/_Mono/Entities/Objects/Misc/loot.yml): ASF crystal bounties
- [`Resources/Prototypes/_Mono/Guidebook/factions.yml`](../../../Resources/Prototypes/_Mono/Guidebook/factions.yml)
- [`Resources/Prototypes/_Mono/Guidebook/shipyard.yml`](../../../Resources/Prototypes/_Mono/Guidebook/shipyard.yml)

<!-- WOLFGATE-GENERATED END -->
