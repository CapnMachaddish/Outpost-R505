# Contracts

A contract board. Stations post offers on the public board at the crossing of Caelestinus
Central's plaza; any character, Vagrants included, takes one there, pays its deposit if it has one, and has until its
deadline. Faction boards on the Halcyon (TSF), Camelot (USSP and the Viper Group), Helios (PDV), the Stellar
Blessing (TSF civilians) and the ASF Lantern Post post work for their own members, paid in faction credits on top.
Planetside work runs at sites on the sector's worlds, never Carcinoma. A hunt (`WGContractHunt`) binds no site: it picks a quarry already in the world that carries its component and no other contract holds, asks its worth (`WGContractHuntWorthEvent`, at least `minWorth`), pays per point of worth times the hazard pay of the world the quarry stands on, follows the worth while offered and fixes it when taken, and completes when the quarry is gone. The Contracts PDA app (on every PDA) is the board
in a pocket: every offer the viewer may take (faction boards only for members), the crew's contracts with objectives,
the clock, where to go and coordinates, history and standing, in two layers (a list page, then the picked contract's
page with Accept or Abandon). An offer taken from the PDA hands its cargo out at a board that posts it: the nearest one
on the station the taker stands on, else the one nearest the middle of its station (Central's plaza, not a dock arm).
Accepting names the station the cargo was left at, and a courier's app page and waypoint point at it there. The
board and app list planetside work under Planetary as well as its own category.

Entry points: `WGContractSystem` (offers, accepting, payouts; partials for objectives, stations, crews, standing
persistence, markers and UI), `WGContractPrototype`, `WGContractorPrototype` and `WGContractFactionPrototype`
(`wgContract`, `wgContractor`, `wgContractFaction`), `WGContractBoardWindow` and `ContractsUi` on the client, and the
`contractpost` and `contractlist` admin commands. Content is in `Resources/Prototypes/_WG/Contracts`: `contractors.yml`,
a file of contracts per contractor under `Contracts/` (faction boards in `factions.yml`), `targets.yml` (bounty and
escort encounters), `world_fauna.yml` (each world's hostiles for planetside work), `factions.yml` (sides) and
`entities.yml` (boards, cartridge, cargo, kits).

## How it works

- **Contractors** (`wgContractor`) name the game maps they work from (`stations`, matched to the round's stations by the
  name the round gives them, the point of interest's or the map's). One whose station is not in the round posts
  nothing. Each keeps `offers` offers up; after one leaves the board it waits 90 s before posting again. Offers stay up
  20 to 35 minutes. Nothing is posted unless the public board stands on a station.
- **Boards**: a `WGContractBoard` shows the offers of contractors whose `board` matches its own (`Central`, `TSF`,
  `USSP`, `PDV`, `Colony`, `ASF`, `VG`). A contractor with `companies` only deals with members of those companies. Central has a board at the
  plaza and one per dock arm; the Halcyon, Camelot and Helios have theirs by their docks (Helios also in the cargo bay),
  as do the Stellar Blessing (`Colony`, TSF civilians) and the ASF Lantern Post (`ASF`, paid in reward grants too).
  The Viper Group's board (`VG`) is in their Camelot office hall; its work costs no standing with anyone and pays ship
  component crates on top, the parts their ship vouchers are printed from.
  Each has a `WGContractCargoPad` beside it. A station only faction-board contractors call home (Helios) is never the
  far end of another board's run (`OpenTo`).
- **Field boards**: a board tagged `Planetside` (`WGContractBoardPlanetside`, in every cargo hub's office and on the
  reception counter in Crocus) lists every contractor's planetside offers for the world it stands on, and an outpost
  chain's supply link for that world, and hands out their cargo there. A planetside offer taken from a PDA on its own
  world goes to the nearest field board there (`BoardFor`). Planetside recoveries and supplies are handed in at the
  contractor's station, on a cargo hub's site on their world, or within 3 m of a built outpost's pad
  (`WGContractTurnInPad`: an unfolded outpost beacon or colony fab core), all through `AtTurnIn`. The outpost chain's
  commission (`outpost: true`) is handed in only at its outpost or a hub on that world, not at Central.
- **Employer**: each contractor's `employer` names who the work is really for, shown above every briefing.
- **Requirements**: `requires` lists items the taker must carry to accept (tows need a load-bearing rope coil and a
  tether installer); `excludePresets` keeps a template off the board in those game presets (the pirate cull in
  Contested Sector).
- **Offers** are rolled from a `wgContract` template when posted: reward, counts, goods, destinations and target are
  fixed then, so the board shows exactly what will be asked. The same template appears twice only when nothing else
  fits.
- **Pay** is the template's base roll plus its objective's extras (per package, per kilometre up to 12 km, supply goods
  at their premium up to `goodsCap` or the top base pay, per anomaly), times the world's `hazardPay` for planetside work
  (`world_fauna.yml`: Asclepiu 1, Merak 1.1, Fervidus and Thrascias 1.25, Aerumna 1.4), rounded to 50. Deposits and
  faction credits are separate. `ContractRewardCeilingTest` keeps each tier's best case, on the hardest world it may
  roll for and shared by the contract's `minCrew`, under 52.5k, 105k, 175k, 245k and 350k a head.
- **Crew pay**: `crewBonus` adds that share of the pay for each paid crewmate past `minCrew` (default 1), at most four
  (`CrewPool`); mining has 0.5, bounty, salvage and escort 0.25. `minCrew` locks a contract until the taker's crew has
  that many in the round; crew work is priced for that many. The board shows the viewer's crew pool and share.
- **Crews** (Crew Setup) share contracts. A crew holds one contract, and one more each time it doubles: 1, 2, 4, 8 and
  16 members in the round give 1 to 5 slots. A player outside a crew is a crew of one. Crewmates see each other's
  contracts; only the holder can abandon one.
- **Accepting** needs a character (mind with a name, not a ghost), a free crew slot, the crew `minCrew` asks and the
  standing the tier needs.
  The deposit comes from the bank.
- **Ending**: done splits the reward evenly among the holder and their crewmates in the round, never fewer than
  `minCrew` ways (`Shares`: a crew that shrank after taking the job leaves the missing shares unpaid), less each member's
  company cut (taken only from pay that lands, never from the deposit), returns the deposit and
  any faction `credits` to the holder, raises each one's standing (1, or 2 from tier 3) and lowers it with every
  contractor in `harms`. Failing (deadline, cargo or escort lost, target escaped) or abandoning forfeits the deposit and
  costs the holder 1 standing. A contract called off through no fault of its holder (the target vanished, an admin
  ended the encounter) returns the deposit. Pay that cannot reach a bank is owed and paid when they next open a board
  or the app.
- **Standing** is stored per character (player and character name) and contractor in `wolfgate_contract_standing`,
  loaded when the character spawns. The first time it loads in a round it drifts toward 0 by the contractor's `drift`
  (1). Ranks: Hostile (-6 and below) won't deal at all, Distrusted (-5 to -1) offers tier 1 only, Applicant (0) tier 2,
  then Junior (1) tier 3, Contractor (3) tier 4 and Experienced (6) tier 5; Senior is 10. Standing stays between -20
  and 40.
- **Claims**: a bounty's ships and a salvage wreck carry `[claimed: crew or holder]` in their name on every radar. The
  holder's crew get a waypoint for the target (or cargo to collect) on any player ship they are aboard, moved as it
  moves; one they delete is not put back. On a planet, a repair, download or inspection's waypoint and app point at
  its device, not the middle of the site. Each ship's waypoint is placed for the map that ship is on (`MarkerOnMap`):
  on any layer of the target's world at the target's position (layers share x and y), and out on the sector map at
  the world's sector body, so a crew in open space sees where its planetside work is. `SiteShips(ground, site)` gives
  the crew ships with a waypoint for the live contract holding a site; PlanetSignals marks the site for those ships
  only. When a claimed bounty ends, every player outside the holder's crew whose ship
  hit it loses 2 standing with the contractor, unless they share a side with the holder or the contractor: a
  `wgContractFaction` (TSF, PDV or USSP and their civilians) or the same company. Contracts and pay owed last the
  round.

## Objectives

- **Cargo placement**: a board leaves cargo on the nearest `WGContractCargoPad` (a `WGContractDrop`) within 8 m on its
  grid, else in front of it. A station start end uses its drop, else its warp point, else its centre. From there the
  cargo goes on the nearest clear floor, walking out tile by tile without crossing walls in a fixed order, so the same
  place always gives the same tile; tables, machines, racks and crates count as blocked. All of a contract's packages
  share one tile. Wreck contents (finds, anomalies, mobs) go on random clear floor of the wreck.
- `WGContractCourier` (Delivery, Hauling): packages spawn at the start end (see cargo placement) and count as delivered the moment
  they are anywhere on the destination station's grids, carried or not. Ends are `Board`, `Contractor` or `Other`
  (another contractor's station, from `destinations` or any). Pay adds `perPackage` and `perKilometre`.
- `WGContractSupply` (Supply, Mining): a manifest parcel (`WGContractParcel`) is handed to the taker, else left at the
  board; the goods are rolled from `goods` (`pick` lines at random, or all). A line matches a stack type, an entity
  prototype or its children, a tag or a component. Goods used on the parcel, or the parcel used on goods, a bag, box or
  crate, go into it as far as the manifest still needs (stacks are split); it is collected once it is full on the
  contractor's station, and examining it shows progress. A failed parcel gives its goods back where it is. A template
  may still name a crate (`crate`), packed and closed by hand. Pay adds `premium` times the goods'
  market value. A crate from a failed contract is the holder's to keep. On a station a faction contractor calls home,
  the goods stay with the faction: into the station's material silo when it takes them, else into a receiving crate
  left at its cargo pad. Goods a member of the receiving faction delivers, as on every faction board, go only into the
  silo and the rest is used up: the pay is new money, and goods in a crate the deliverer can open could be delivered
  again for ever. Elsewhere the contractor keeps them and
  they are gone, except that a contractor with `stockSilo` (MMC for Hokkaido, Camelot) puts materials into its
  destination's silo first. A line with `ammo: true` takes any full magazine, speed loader or ammunition box, but not
  practice, rubber or beanbag rounds (projectiles tagged `WGNonLethalAmmo`). A supply with `planet` (ecology work,
  `Contracts/ecology.yml`) asks for produce only one world grows, picked wild there; it rolls a world but claims no
  site, and is handed in at the contractor's station or on a cargo hub's site or outpost pad on that world.
- `WGContractBounty` (Bounty): accepting starts one of `encounters` (Encounters module, `start: Manual`, no warrant)
  in open sector space `minDistance` to `maxDistance` from the contractor's station, at least `stationClearance`
  (2.5 km) from every station, 2 km from every Lattice reality anchor (`AnchorClearance`: primary cores, Central's and
  relays) and clear of planet wells; a crowded band is tried again wider (to 1.6 times its far edge at most), never closer to a
  station, and a bounty or picket is only posted while such a site exists. It is done when the encounter resolves Destroyed; expired or
  flown off fails it. The target shows on the sector radar like any encounter and leaves a claimable deed.
- `WGContractRecovery` (Salvage): accepting loads a wreck from `wrecks` in open space, placed as bounties are, and puts
  `count` of `item` (one by default) on free tiles, with any `infestation` mobs; bringing every one aboard the
  destination station completes it, as for rescues of several stasis bags. The wreck
  is removed when the contract ends unless a player is within 300 m.
- `WGContractSurvey` (Science): loads a wreck like a recovery with `count` anomalies from `anomalies` (started at
  severity 0.3 at most) and its `infestation`. Done once every anomaly is an anomaly scanner's `ScannedAnomaly`, read by
  polling so the scanner's own events stay upstream's; fails if one is gone unscanned. Pay adds `perAnomaly`.
- `WGContractTow` (Salvage): loads a wreck like a recovery; done when the hull's bounds come within `range` (150 m) of
  the contractor station's largest grid; fails if the hull is destroyed.
- `WGContractEscort` (Escort): accepting starts one of `encounters` 1.2 to 2 km out from the contractor's station with
  the destination station as its one stop. Its `ship` (a `flyRoute` ship) waits there until a player comes within the
  encounter's `startRadius`, then flies to the stop and away; raiders in the encounter lie hidden, hold a few minutes
  and attack it. Done once the ship has docked at the stop (no dock call left in its orders) or flown its route;
  failed if it is lost.
- `WGContractMailRun` (Delivery): `stops` stations (never the board's, never a faction-only station) each get one
  parcel addressed to them, all handed out at the board; a parcel counts only at its own station. Pay adds `perStop`
  and `perKilometre` over the whole route.
- `WGContractSweep` (Science): `points` spots in open space round the contractor's station, at least 800 m apart; one
  is logged when the holder or a crewmate comes within `range`. The next unlogged point is the crew's waypoint.
- `WGContractDeploy` (Delivery or Science): `points` open-space spots as for a sweep, and one `buoy` per point handed out
  at the board. A buoy counts once it floats free in open space (not carried, packed or on a grid) within `range` of an
  unlogged point. Losing a buoy fails the contract, as lost cargo does.
- `WGContractPicket` (Bounty): one spot in open space; the first time the holder or a living crewmate comes within
  `range`, one of `encounters` is sent in `raiderDistance` out. Done after `duration` spent in range (paused while no one
  is), or once the raiders are destroyed; whatever is left of them withdraws when the contract ends.
- `WGContractClear` (Bounty): a wreck with `targets` (carp nests, which keep spawning carp) and `infestation`; done once
  every target is destroyed. On a planet the targets are creature dens (`WGContractDen`): while a player is within
  `range`, a den lets out one of its world's `light` fauna beside it every `interval` seconds, up to `cap` of its own
  alive. They join the contract's spawned hostiles.
- `WGContractRepair` (Salvage): a wreck with a damaged `device` (the nav beacon); done once it is welded whole and has a
  power cell in `cell_slot`. The wreck is then deleted after `departure` (10 min) once no player is aboard.
- `WGContractDownload` (Salvage): a wreck with a `terminal`; progress banks every check while the holder or a crewmate
  is within `range`, and from the first moment someone is, `waves` spawn aboard every `waveInterval`.
- `WGContractInspect` (Bounty): a stopped ship (a wreck map) with hostile `crew` and suspect `cargo`; the holder's crew
  get an Inspect cargo verb on it, and examining it up close does the same; either completes the contract.
- `WGContractOperation` (Salvage): one wreck that needs all three: its anomalies scanned, its `item` brought aboard the
  contractor's station, and the hull towed within `range`.
- Surveys take `derelicts` (twin surveys load a second derelict 160 m away and spread the anomalies over both).
  Recoveries take `perUnlockedNode`, pay per unlocked node of a delivered xenoarchaeology artifact. A template's
  `followUp` is offered only to the crew that finished it, for 15 minutes; chain links have `weight: 0` and are never
  rolled on their own. `ForceAccept` gives an offer with no checks or deposit, for admins and tests.
- **Planetside**: a recovery, clear, repair, download, inspection or survey with `planet` runs at a site on one of the
  sector's worlds instead of a wreck. Posting picks a world with a `wgContractWorldFauna` pool and a free site (one an
  expedition may use, nobody holds and no city stands on; one an expedition cleared counts). While no site is free the
  offer stays on the board, locked with the reason, and a start that fails keeps it there too. Accepting claims a site there (`ContractClaim`, which
  expeditions skip), loads and holds the ground chunks under it so its terrain stands before anything is placed (let go
  when the site is), marks its orbit signal and places `hostiles` of the world's wildlife on it, mostly common ones,
  tougher ones from tier 2 and one boss from tier 4 (not on a construct site). A download's waves add `waveHostiles`
  more, never a boss. Everything is placed
  inside the site's bounds, on floor open to its edge (doors count as open; sealed rooms and rock pockets are skipped).
  Objectives take roofed floor first (the site's buildings), then floor within six tiles of a roof, then open ground;
  natives and waves land 6-16 tiles from the objective, or from the middle of the roofed floor before it is placed.
  Failed starts, failures (expiry included) and voids are admin-logged. Contract wrecks are `CleanupImmune` until their contract ends.
  Wreck contents go on the wreck's largest connected deck. When the contract ends the site is given back and what was
  left on it removed. If a living player is within 64 m it stays instead, in the site's `Leftovers`, and the next claim
  of the site removes it first (corpses stay). A clear's targets count once destroyed or dead. Carcinoma is in `ExcludedWorlds` and has no
  pool, so it never takes a contract.
- **Caverns**: with `planet: { cavern: true }` the site is a chamber in the world's cavern (`WGContractSystem.Caverns.cs`)
  instead of a surface site. Accepting holds the cavern's rock within 40 tiles of the world's gate mouth, walks from
  the gate's landing through open floor and picks a spot 12 to 30 steps away; the chamber is the 18-tile box round it
  (`CavernGrid`, `SiteBounds`), armed with the world's own `wgContractWorldFauna`, since a cavern's wildlife are
  spawner tables rather than pools. Releasing it lets the rock unload again and removes what was left unless a
  living player is near. Cavern nests (`WGContractCavernNest`) breed like surface dens. Templates are in
  `Contracts/caverns.yml`: Marshals nest clears at tiers 3 and 4, an Anomalous Lab relic core at tier 3 and a
  Colonial Development black box at tier 2, each paid above the surface work of its tier.
- **Road sweeps**: a `WGContractSweep` with `planet` sends the crew down one stretch of a world's roads instead of into
  open space (`WGContractSystem.Roads.cs`). Its `points`, `roadSpacing` tiles apart (shorter on a short road, never
  under 16), lie in order on the road's centreline, clear of sites and tunnels, the end nearer the landing zone first.
  Each is reached in turn by a crewmate on foot or a vehicle one drives, within `range`; only the next point's ground
  is held loaded. A reached point may set off an ambush (`ambushChance`: the template's `ambush` list, else the world's
  wildlife by `planet.hostiles` and tier) or turn up a `WGContractRoadsideCache` (`cacheChance`). What the points
  turned up goes with the contract unless a player is within 64 m. No site is claimed. Templates are in
  `Contracts/roads.yml`: a Marshals road patrol and highway clearance, and a Colonial Development road survey.
- `WGContractConstruct` (planetside only): `kits` are handed out at the board; a kit set down on the ground within six
  tiles of the site unfolds into its `WGContractKit` structure, anchored, and stays when the contract ends. A kit on a
  tile with something solid on it stays a kit and pops up once that it needs a clear tile. What unfolds sells for
  nothing (`WGNoResale`) and can't be taken apart (`NoDeconstruct`); the same machines bought or built are unaffected.
  A chain's next link, or one taken on its world with no field board nearer the taker than the site, gets its kits by
  drop pod (`WGContractDropPod`) instead, landed on clear ground 6 to 14 tiles from the site and announced to the crew
  with its coordinates (`WGContractSystem.DropPods.cs`).
- **Extraction**: a surface recovery (not a cavern one) comes with an extraction beacon (`WGContractExtractionBeacon`),
  put in the taker's hand, else left at the board with the rest of the gear. Used on a world's ground layer with every
  undelivered find within 2 m of it, it lifts them off and completes the contract at 85% of its pay, the deposit back
  whole, and tells the crew (`TryExtract`). It is removed when the contract ends.
- **Outpost chain**: six links on one site for Central's Colonial Development Office and the USSP alike, about two
  hours and around 600,000 in all, paid link by link: stake the claim (beacon kits), clear the ground (dens), power
  (generator and solar kits), fabrication (colony fab, ore processor and air miner kits), hold the outpost (a
  download at the fab core with the world's wildlife in waves) and commission (a supply crate of materials). A
  planetside link's follow-up is held to the same site (`PreferredSite`, claimed for it until taken or expired). It is
  posted for that site even when no other site on the world is free; a link that still can't be posted logs a warning.
  After a planetside road sweep the next link is held on the free site nearest where the sweep ended; a cavern link
  keeps only the world and lets the surface site go.
- **Short chains** (`Contracts/chains.yml`): Colonial Development's frontier recon (a road sweep, then a den clear on
  the site nearest its end, then a black box recovery on that site) and the Anomalous Lab's deep survey (a planetside
  survey, then a relic core in the same world's cavern).

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Contracts/ServerDbManager.Contracts.cs`](ServerDbManager.Contracts.cs)
- [`Content.Server/_WG/Contracts/WGContract.cs`](WGContract.cs)
- [`Content.Server/_WG/Contracts/WGContractCommands.cs`](WGContractCommands.cs)
- [`Content.Server/_WG/Contracts/WGContractComponents.cs`](WGContractComponents.cs)
- [`Content.Server/_WG/Contracts/WGContractHuntWorthEvent.cs`](WGContractHuntWorthEvent.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Api.cs`](WGContractSystem.Api.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Caverns.cs`](WGContractSystem.Caverns.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Crew.cs`](WGContractSystem.Crew.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.cs`](WGContractSystem.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.DropPods.cs`](WGContractSystem.DropPods.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Field.cs`](WGContractSystem.Field.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.FollowUps.cs`](WGContractSystem.FollowUps.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Markers.cs`](WGContractSystem.Markers.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Objectives.cs`](WGContractSystem.Objectives.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Operations.cs`](WGContractSystem.Operations.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Parcels.cs`](WGContractSystem.Parcels.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Persistence.cs`](WGContractSystem.Persistence.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Planets.cs`](WGContractSystem.Planets.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Requirements.cs`](WGContractSystem.Requirements.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Roads.cs`](WGContractSystem.Roads.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Stations.cs`](WGContractSystem.Stations.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Ui.cs`](WGContractSystem.Ui.cs)

### Shared

- [`Content.Shared/_WG/Contracts/WGContractObjectives.cs`](../../../Content.Shared/_WG/Contracts/WGContractObjectives.cs)
- [`Content.Shared/_WG/Contracts/WGContractPlanet.cs`](../../../Content.Shared/_WG/Contracts/WGContractPlanet.cs)
- [`Content.Shared/_WG/Contracts/WGContractPrototype.cs`](../../../Content.Shared/_WG/Contracts/WGContractPrototype.cs)
- [`Content.Shared/_WG/Contracts/WGContractReceiving.cs`](../../../Content.Shared/_WG/Contracts/WGContractReceiving.cs)
- [`Content.Shared/_WG/Contracts/WGContractUi.cs`](../../../Content.Shared/_WG/Contracts/WGContractUi.cs)

### Client

- [`Content.Client/_WG/Contracts/ContractsUi.cs`](../../../Content.Client/_WG/Contracts/ContractsUi.cs)
- [`Content.Client/_WG/Contracts/WGContractBoardBoundUserInterface.cs`](../../../Content.Client/_WG/Contracts/WGContractBoardBoundUserInterface.cs)
- [`Content.Client/_WG/Contracts/WGContractBoardWindow.cs`](../../../Content.Client/_WG/Contracts/WGContractBoardWindow.cs)
- [`Content.Client/_WG/Contracts/WGContractControls.cs`](../../../Content.Client/_WG/Contracts/WGContractControls.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Contracts/ContractAnchorClearanceTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Contracts/ContractAnchorClearanceTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Contracts/ContractFlatpackGoodsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Contracts/ContractFlatpackGoodsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Contracts/ContractFlowTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Contracts/ContractFlowTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Contracts/ContractOperationsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Contracts/ContractOperationsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Contracts/ContractPlanetTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Contracts/ContractPlanetTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Contracts/ContractPrototypeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Contracts/ContractPrototypeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Contracts/ContractRewardCeilingTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Contracts/ContractRewardCeilingTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Contracts/ContractRoadSweepTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Contracts/ContractRoadSweepTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Contracts/ContractSignalsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Contracts/ContractSignalsTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Contracts/cargo_products.yml`](../../../Resources/Prototypes/_WG/Contracts/cargo_products.yml)
- [`Resources/Prototypes/_WG/Contracts/contractors.yml`](../../../Resources/Prototypes/_WG/Contracts/contractors.yml)
- [`Resources/Prototypes/_WG/Contracts/Contracts/anomalous_lab.yml`](../../../Resources/Prototypes/_WG/Contracts/Contracts/anomalous_lab.yml)
- [`Resources/Prototypes/_WG/Contracts/Contracts/asf.yml`](../../../Resources/Prototypes/_WG/Contracts/Contracts/asf.yml)
- [`Resources/Prototypes/_WG/Contracts/Contracts/caelestinus.yml`](../../../Resources/Prototypes/_WG/Contracts/Contracts/caelestinus.yml)
- [`Resources/Prototypes/_WG/Contracts/Contracts/camelot.yml`](../../../Resources/Prototypes/_WG/Contracts/Contracts/camelot.yml)
- [`Resources/Prototypes/_WG/Contracts/Contracts/caverns.yml`](../../../Resources/Prototypes/_WG/Contracts/Contracts/caverns.yml)
- [`Resources/Prototypes/_WG/Contracts/Contracts/chains.yml`](../../../Resources/Prototypes/_WG/Contracts/Contracts/chains.yml)
- [`Resources/Prototypes/_WG/Contracts/Contracts/colony.yml`](../../../Resources/Prototypes/_WG/Contracts/Contracts/colony.yml)
- [`Resources/Prototypes/_WG/Contracts/Contracts/ecology.yml`](../../../Resources/Prototypes/_WG/Contracts/Contracts/ecology.yml)
- [`Resources/Prototypes/_WG/Contracts/Contracts/factions.yml`](../../../Resources/Prototypes/_WG/Contracts/Contracts/factions.yml)
- [`Resources/Prototypes/_WG/Contracts/Contracts/halcyon.yml`](../../../Resources/Prototypes/_WG/Contracts/Contracts/halcyon.yml)
- [`Resources/Prototypes/_WG/Contracts/Contracts/hokkaido.yml`](../../../Resources/Prototypes/_WG/Contracts/Contracts/hokkaido.yml)
- [`Resources/Prototypes/_WG/Contracts/Contracts/roads.yml`](../../../Resources/Prototypes/_WG/Contracts/Contracts/roads.yml)
- [`Resources/Prototypes/_WG/Contracts/Contracts/sevastopol.yml`](../../../Resources/Prototypes/_WG/Contracts/Contracts/sevastopol.yml)
- [`Resources/Prototypes/_WG/Contracts/Contracts/stellar_blessing.yml`](../../../Resources/Prototypes/_WG/Contracts/Contracts/stellar_blessing.yml)
- [`Resources/Prototypes/_WG/Contracts/Contracts/viper_group.yml`](../../../Resources/Prototypes/_WG/Contracts/Contracts/viper_group.yml)
- [`Resources/Prototypes/_WG/Contracts/entities.yml`](../../../Resources/Prototypes/_WG/Contracts/entities.yml)
- [`Resources/Prototypes/_WG/Contracts/factions.yml`](../../../Resources/Prototypes/_WG/Contracts/factions.yml)
- [`Resources/Prototypes/_WG/Contracts/guidebook.yml`](../../../Resources/Prototypes/_WG/Contracts/guidebook.yml)
- [`Resources/Prototypes/_WG/Contracts/tags.yml`](../../../Resources/Prototypes/_WG/Contracts/tags.yml)
- [`Resources/Prototypes/_WG/Contracts/targets.yml`](../../../Resources/Prototypes/_WG/Contracts/targets.yml)
- [`Resources/Prototypes/_WG/Contracts/world_fauna.yml`](../../../Resources/Prototypes/_WG/Contracts/world_fauna.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Contracts/caverns.ftl`](../../../Resources/Locale/en-US/_WG/Contracts/caverns.ftl)
- [`Resources/Locale/en-US/_WG/Contracts/content.ftl`](../../../Resources/Locale/en-US/_WG/Contracts/content.ftl)
- [`Resources/Locale/en-US/_WG/Contracts/contracts.ftl`](../../../Resources/Locale/en-US/_WG/Contracts/contracts.ftl)
- [`Resources/Locale/en-US/_WG/Contracts/roads.ftl`](../../../Resources/Locale/en-US/_WG/Contracts/roads.ftl)

### Guidebook

- [`Resources/ServerInfo/_WG/Contracts/Guidebook/Contracts.xml`](../../../Resources/ServerInfo/_WG/Contracts/Guidebook/Contracts.xml)

## Non-modular edits

- [`Content.Server.Database/Model.cs`](../../../Content.Server.Database/Model.cs)
  - standing with contractors
  - one standing per character and contractor
  - a character's standing with one contractor of the contract board
- [`Resources/Maps/_Mono/Outpost/caelestinus_central.yml`](../../../Resources/Maps/_Mono/Outpost/caelestinus_central.yml): Contract boards with pickup pads at the central plaza and beside each of the six dock arms.
- [`Resources/Maps/_Mono/POI/camelot.yml`](../../../Resources/Maps/_Mono/POI/camelot.yml): USSP contract boards with pickup pads off the warp corridor and by the north-west and south-west docks, and the Viper Group board in their office hall.
- [`Resources/Maps/_Mono/POI/pdvhelios.yml`](../../../Resources/Maps/_Mono/POI/pdvhelios.yml): PDV faction contract boards with pickup pads in the civilian arm by the west docks and in the cargo bay.
- [`Resources/Maps/_Mono/POI/tsfmc_industry.yml`](../../../Resources/Maps/_Mono/POI/tsfmc_industry.yml): The settlers' council contract board and pickup pad in the east hall, by the market and cargo consoles.
- [`Resources/Maps/_Mono/POI/tsfmchalcyon.yml`](../../../Resources/Maps/_Mono/POI/tsfmchalcyon.yml): TSF faction contract boards with pickup pads in the arrival hall, by both west public docks and the navy dock hall.
- [`Resources/Prototypes/_Mono/Entities/Objects/Weapons/Guns/Ammunition/Projectiles/12_gauge.yml`](../../../Resources/Prototypes/_Mono/Entities/Objects/Weapons/Guns/Ammunition/Projectiles/12_gauge.yml): ammunition contracts refuse beanbags
- [`Resources/Prototypes/_Mono/Entities/Objects/Weapons/Guns/Ammunition/Projectiles/4_gauge.yml`](../../../Resources/Prototypes/_Mono/Entities/Objects/Weapons/Guns/Ammunition/Projectiles/4_gauge.yml): ammunition contracts refuse beanbags
- [`Resources/Prototypes/_NF/Guidebook/nf14.yml`](../../../Resources/Prototypes/_NF/Guidebook/nf14.yml): contract board guide
- [`Resources/Prototypes/Entities/Objects/Weapons/Guns/Projectiles/projectiles.yml`](../../../Resources/Prototypes/Entities/Objects/Weapons/Guns/Projectiles/projectiles.yml)
  - ammunition contracts refuse practice rounds
  - ammunition contracts refuse rubber rounds

<!-- WOLFGATE-GENERATED END -->
