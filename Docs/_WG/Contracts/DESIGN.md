# Contracts: overhaul design

Status: direction agreed, building started on branch `Contract-Overhaul`. The questions at the end
are still open, and the build order is a proposal.

**Built so far** (see the module README for how each works):

- The map board (section 1), in the board window and the PDA app: the sector chart with Kyphrus, its worlds, the
  stations and each offer drawn where its work is. The band edges are traced from the live field, so a lost anchor
  pulls them in. Offers in the Coda have garbled titles. The rail filters by group, career (by contract category:
  Hauler, Prospector, Salvager, Surveyor, Marshal), band, tier and contractor. The PDA app has the same look in a
  pocket: tabs, career chips, compact rows, the chart, and the same contract page.
- Depth inside a contract (section 5), all but what needs arrests (capture or kill, a surrender with a bribe, a patrol
  inspection, a ransom), which waits until that work is fully merged:
  - bonus objectives graded at hand-in: a fast finish, no crew deaths, every parcel undamaged (fragile parcels now
    take damage when thrown);
  - complications rolled in secret on accepting: the target's friends, a rival salvage crew, a trapped wreck, an
    ambush at the drop-off;
  - a rival buyer who pays more for the cargo, at a cost in the client's standing (the Anomalous Lab and MMC,
    Camelot and the Halcyon);
  - clues instead of waypoints on tier 4 and 5 bounties: a search circle that narrows with each sighting;
  - staged contracts (`WGContractStages`), each stage with its own site, waypoint and share of the pay, and three of
    them to start.
- Standing: good standing is kept between shifts; only bad standing drifts back toward neutral.
- Standing that pays (section 2), on a hundredfold scale in the `wgContractStanding` table: gain by tier and bonuses
  met, a quarter for work well beneath your rank, pay per rank from Junior, deposits waived from Contractor, a first
  look at refilled offers from Senior, a new Partner rank at 6,000, and each card showing the next rank's perks and
  the last five changes. On top of that:
  - prices by standing: 2% to 10% off at the contractor's station (vending machines, traders' counters) and on its
    trade anywhere (Port Authority deposit boxes, MMC drydock work, Colonial Development vehicles); the Distrusted pay
    10% more there and the Hostile are refused. Ships are never discounted;
  - runs: +10% standing per job in a row for one contractor, up to +30%, a regular's rate of 5% more pay from the
    third, and a favour every fifth;
  - favours, up to three per contractor, earned at each rank first reached, from runs and from work that pays little,
    and spent to swap or hold an offer, buy more time, be let off a job, or have a word put in with another
    contractor;
  - a mentor's share for Seniors and Partners who bring an Applicant along;
  - a Favours tab of call-ins, 44 across the contractors, paid in favours or banked standing: shop chits, gear kept or
    lent, an advance, a supply drop on a world, new work held for you, danger money, a commendation on the radio;
  - shops: tradeable shop chits, a contractor short of hands each shift, and scrip-store stock gated by rank (chit,
    drydock voucher, Drift stabiliser). Central charges its Hostile a quarter more rather than turning them away;
  - everything from the third list: the counter (stock for thalers at rank prices), credit notes (a deposit box,
    drydock work, a trader's counter), Partners' loyalty cards, commendation ribbons, a scrip exchange, a sale day,
    buy-backs on pallet sales, retainers, faction flagships gated by standing, recall beacons, vehicle and tug loans,
    a maintenance pass, escort wings, a market tip, an import licence, warrant intel, the hidden-market look and
    vending menus that show each customer's own price;
  - early game: the Port Authority ferry, pest control on every board, range qualification and gunnery drills, a
    newcomer's first-job bonus, second pickup pads (and errands) at Hokkaido, the Stellar Blessing and the Lantern;
  - hazard pay now multiplies standing as well as pay; the stories came back from the stash.
- First work for the contractors that had almost none at tier 1 (the PDV, the UN fleet, the Marshals, Colonial
  Development, the Halcyon and the Vipers): errands on foot where the station has the pads, easy beacon repairs,
  one-minute downloads and searches of empty hulls. A "No ship needed" switch on the board and chip in the app show
  only work on foot from where the viewer stands.
- The story engine: `wgContractStory`, chapters held for one character, progress stored per character
  (`wolfgate_contract_story`), the Stories tab on the board and in the app, and the `contractstory` admin command.
  Debriefs, a short passage of lore at the end of each chapter, kept on the Stories tab once the chapter is done.
- Errands on foot at Central (section 3's odd jobs): parcels and crates carried between the contract pads, and the
  first-flight and first-landing objectives the newcomer story uses.
- MMC Hokkaido Operations: a members-only board for Mieyo staff at Hokkaido's central junction, paid in MMC
  industrial credits on top, like the other faction boards.
- Camelot's USSP boards moved to the public shipyard lobby and the USSP shipyard at dock three.

**Back from the shelf**: the stories, restored from `contract-stories-stash`. First steps, Dead letters, and members'
stories for the TSF, the PDV, the Union, the ASF, the settlers, the Viper Group and the MMC, with their chapter
templates, debriefs and text.

Next: splitting this branch into pull requests, starting with the map board. Not built yet: clearances (and so band
clearance as a favour), Landfall, the arrest-related parts of section 5, and a hired NPC deckhand. How the module works today is in its
[README](../../../Content.Server/_WG/Contracts/README.md); this document only covers what changes.

## Goals

- New players have work from their first minutes, on foot, before they own a ship.
- Contracts are the road from the early game to the Coda. Each step teaches the next band and hands out what the next
  step needs.
- Pay is worth the risk, and a crew earns more together than its members would apart.
- Contracts tell stories, offer choices and leave results that last, instead of single errands.
- Players can see where the work is on a map, and see from day one that the outer rings pay more.

## Where things stand

Measured on 2026-12-12 at `bc7598199a`. These are the numbers to compare against after rebalancing.

| Fact | Value |
|---|---|
| Templates | 303, across 15 contractors and seven boards |
| Templates by tier | 60, 157, 65, 19, 2 |
| Median base pay by tier | 13k, 33k, 74k, 154k, 191k |
| Median deadline by tier | 50, 55, 65, 70, 98 minutes |
| Lowest median base pay | sweeps and mail runs 9k, deploys 16k, couriers 20k (before distance pay) |
| Per-head ceilings in `ContractRewardCeilingTest` | 52.5k, 105k, 175k, 245k, 350k |
| Station wages | mostly 10k to 16k an hour, up to 20k, for no risk |
| A new character's bank | 75k |
| Cheapest hulls | 12k to 25k |

What the numbers mean for players:

- **Every tier 1 contract needs a ship.** The 60 are supply runs (19, plus two ecology jobs on a world), couriers (10),
  sweeps (9), deploys (5), tows (5), mail runs (4), surveys (2) and one each of bounty, escort, repair and recovery.
  Nothing is done on foot, and there is no ferry, so a player without a ship can't reach the planets or the faction
  boards either.
- **Crews earn less each.** `CrewPool` adds only `crewBonus` (0.25 on bounties, salvage and escorts) per member past
  `minCrew`. A crew of four on an 80k bounty pools 140k and takes 35k a head.
- **The top end is thin.** Tier 4 has 19 templates and tier 5 has 2. (Standing past Experienced now pays more and sees
  new work first, and good standing no longer drifts.)
- **Nothing happens between accepting and finishing.** An offer fixes its pay, goods, ends and target when posted.
  The only choice inside a contract is extracting at 85%. There are three chains in all.
- **Contracts ignore the Lattice.** The bands are the sector's real difficulty curve: Unison to 20 km, Detune to 34,
  Dissonance to 50, Feedback to 66, then the Coda. Drift rises, FTL dies in Feedback and the Coda, and asteroid
  yields improve with depth. Space contracts are placed by distance from the contractor's station instead.
- **The Newbie module only tags players.** It shows a learner plate for the first 8 hours and changes nothing they can
  do.

### Why nobody runs the colony chain

The outpost chain for the Colonial Development Office is the closest thing to a storyline, and players skip it. This
is a reading of the templates, not of player data.

| Link | Tier | Deadline | Base pay |
|---|---|---|---|
| I: stake the claim | 2 | 30 min | 77k to 91k |
| II: clear the ground | 3 | 30 min | 119k to 133k |
| III: power | 3 | 35 min | 105k to 119k |
| IV: fabrication | 4 | 40 min | 147k to 161k |
| V: hold the outpost | 4 | 30 min | 161k to 175k |
| VI: commission | 4 | 40 min | 331k to 355k, plus the materials |

- **It is one sitting of over two hours.** The deadlines add up to 205 minutes, and each next link is offered for only
  15 minutes. A crewmate logging off, a long break or the round ending loses the rest.
- **A solo player can't start it.** Link I needs a crew of two, and later links need standing.
- **Nothing lasts.** The outpost goes at round end, and its kit buildings can't be sold or taken apart. The word
  "outpost" promises ownership, and it pays cash like anything else.
- **It reads as chores.** Kits, dens, kits, kits, wait, crate. It has no people, no choices and no mystery, and the
  links are numbered, not named.
- **The finale is a wall.** After two hours it asks for 120 to 150 steel, 60 to 80 glass and 20 to 30 plasteel in 40
  minutes.
- **It is hard to find.** It is one of two Colonial Development offers on a busy board, filed under Salvage, and
  nothing says it is a story or what waits at the end.

## 1. The map board

The board gains a map view: the sector with the Lattice bands drawn on it and every offer shown where it may be. A
player picks work by where they want to go, and sees the richer outer rings long before they can reach them.

### Where it appears

- A **Map** view in the Contracts PDA app and the board window, beside the list. The list stays; the two views share
  the same offers and the same contract page.
- A **Contracts** layer on the sector map window (Shift+N), so a pilot can check work without leaving the helm.
- Later, the same layer on the shuttle console's MAP tab.

It is built on `WGSectorMapControl` (SectorControl), which already draws the hex grid, callsigns, blips, zoom, pan and
hover cards. That control zooms from 1.5 km to 60 km either side of centre; the Coda begins at 66 km and its sites lie
at 92 to 130 km, so this view needs a wider zoom.

### What it shows

- **Kyphrus and the worlds.** Kyphrus sits at the centre, at the origin where the game places it, drawn by its own
  `WGBlackHole` shader. The six worlds sit on their orbits round it (`SystemKyphrus` in `systems.yml`), each drawn by
  its own planet shader and lit from Kyphrus, with its name and hazard pay.
- **The bands**, as rings named Unison, Detune, Dissonance, Feedback and the Coda, from the live field. A lost anchor
  pulls the rings in on its side, as on the radar.
- **Boards and contractor stations**, pinned in the contractor's colour (`WGContractorPrototype.Color`).
- **Each offer as the area it may be in:**

  | Work | Shape on the map |
  |---|---|
  | Courier, hauling, supply to another station | a line from where the cargo starts to where it goes |
  | Mail run | the route through its stops |
  | Bounty, salvage, survey, tow, picket, escort start | a soft circle the site will fall inside |
  | Sweep, deploy | the region its points fall in |
  | Planetside work | the world, with its hazard pay; zooming in shows the rough area, as warrants give it |
  | Caverns | the world, marked underground |
  | Story chapters | their own marker, with the story's name |
  | Sector goals | where the goal is, with its progress bar |

- **Locked offers**, dimmed, with the reason: standing, crew, clearance or tools. New players see what lies ahead and
  what it takes.
- **Your own contracts** with their exact waypoints, as the markers give them today.
- **Distortion deeper in.** Areas grow less certain with depth, and offers in the Coda have garbled labels, as the
  Coda's own name is garbled.

### Using it

- Hovering an offer shows its card: title, contractor, pay per head for your crew, band, distance and bearing from you,
  deadline, and what it needs (ship size, crew, tools).
- Clicking opens the contract page with Accept.
- Filters: tier, category, band, contractor, career, and "can take now".
- Shape shows the kind of work, and pips show the tier.

### What changes on the server

Offers fix most things when posted, but space sites are found only on accepting (between `minDistance` and
`maxDistance` of the contractor's station, clear of stations, anchors and planet wells, widened when crowded). To show
where an offer may be, the area is rolled at posting: a centre and a radius that hold enough valid space. Accepting
picks the exact spot inside it, and widens past it only if the area filled up in the meantime. Planetside offers
already pick their world at posting.

The areas travel in the contract UI state as a small shape per offer (kind, centre, radius, world, stations), sent when
the board or app opens and when offers change. A few dozen shapes are cheap.

## 2. Progression: the Lattice is the ladder

Each tier belongs to a band, and pay and danger rise together going out.

| Where | Tier | What it teaches | Rewards that open the next step |
|---|---|---|---|
| Central, on foot | 0 | the station, the app, the bank | a starter ship voucher |
| Unison | 1 | flying, docking, cargo, a first landing | Detune clearance, a tow kit |
| Detune | 2 | Drift, salvage, light combat | scrip, career rank |
| Dissonance | 3 | handling Drift, anomalies, caverns | a relay anchor kit, a loaned stabiliser |
| Feedback | 4 | no FTL, crew operations, relays | Coda clearance, the bluespace stabiliser |
| Coda | 5 | the endgame | exotic matter, Coda sites, hunts |

- **First contracts per band.** Each band's first contract teaches its mechanic: a first Drift, a first stretch where
  FTL dies, a first relay anchor bolted down.
- **Clearance.** The ASF issue a band clearance after it, and the clearance opens that band's work on every board.
  Reaching the Coda is earned, not only a long flight.
- **Space pay by depth.** Space work deeper in pays more, read from the Lattice field, as planetside work already pays
  each world's hazard pay.
- **The ladder is for space work.** Every world orbits Kyphrus within 14.5 km, and every station but Helios spawns
  within 13 km, so all of them lie inside Unison. Planetside work keeps its own ladder, each world's hazard pay, and
  its tier is gated by standing, not clearance. A first landing is Unison work.

### Careers

The work is grouped into careers, each with a rank ladder from on-foot jobs at Central to Coda work and its own gear at
each rank. Contractors stay as the employers. A new player picks a career instead of reading fifteen names. For
example:

| Career | Contractors |
|---|---|
| Hauler | Port Authority, Camelot Harbourmaster, Stellar Blessing Colony Board |
| Prospector | MMC Hokkaido |
| Salvager | Viper Group, Sevastopol Data Storage |
| Surveyor | Anomalous Lab, ASF Field Research |
| Marshal | Caelestinus Marshals, TSF, USSP and PDV boards |
| Builder | Colonial Development, the Settlers' Council |
| Rescue | the Settlers' Council, the Stellar Blessing |

### Scrip and contractor stores

Each contractor pays scrip on top of cash, spent at its own store, with stock gated by rank. Faction boards already pay
faction credits; this generalises that. Endgame tools come from here: Drift stabilisers (the ASF's bluespace one fits),
relay anchor kits, Coda charts and sealed-hull refits. Today you mostly have to be in the Coda already to get them.

### Standing that pays

Built: +3% pay per rank from Junior, deposits waived from Contractor, first look from Senior, good standing kept,
prices by standing at the contractor's station and on its trade, runs with a regular's rate, favours and a mentor's
share, a Favours tab of call-ins (vouchers, supply drops, gear on loan, advances), shop chits, a contractor short of
hands each shift, and rank-gated scrip stock. Still open: a loaned ship for a contract, a retainer each round at Senior
or Partner, wearable commendations, a Partner's commission, a look at a hidden market, and the other ideas listed with
the shops.

## 3. The early game

- **Arrival chain.** Offered to newbie-tagged characters with no contract history, and saved per character so it never
  repeats. Each link teaches one system and links its guidebook page:
  1. Deliver something across the plaza on foot.
  2. Buy a part from a vendor.
  3. Get a shuttle, bought or loaned.
  4. Fly a first courier run.
  5. Do a first salvage.
  6. Make a first landing.

  It pays well for its time and ends with a starter ship voucher.
- **Odd jobs at Central, no ship needed.** These repeat for as long as anyone wants them, and station job holders can
  take them too:
  - move crates between dock arms;
  - restock vendors;
  - fix a machine;
  - clear a pest outbreak in maintenance;
  - guard a dock;
  - help at the clinic.
- **Loaner hulls.** Tier 1 and 2 contracts can come with the contractor's own shuttle, on a deposit, returned when the
  job ends. Players learn to fly without losing a 60k ship on their first trip. A loaner can't be sold or taken apart,
  as contract kits can't. This pairs with the ship insurance in the Hideouts design.
- **A public ferry.** An NPC shuttle on a timetable between Central, the stations and the planet hubs, for a fare.
  Encounters ships already fly routes and dock at stops. It puts planets and the faction boards in reach of shipless
  players, and it is also something to escort or ambush.
- **Mentor pay.** Built as standing: a Senior or Partner who finishes a job with an Applicant in the crew earns more.
- **Hiring hall.** Crews post for hands, and new players sign on for a guaranteed share held in escrow.
- **Guidance in the app:**
  - a First steps tab;
  - each offer says what it needs (ship size, tools, crew);
  - a guidebook link on each objective;
  - offers suggested to fit your ship and standing.
- **A safe first band.** Unison tier 1 work never sends hostile ships, and a newbie's first failures cost no standing
  or deposit.

## 4. Storylines

### What makes a storyline get played

1. **Short chapters, saved progress.** A chapter takes 15 to 30 minutes. Progress is saved to the character, and the
   next chapter waits on a "Your stories" tab in any round, with no 15-minute window.
2. **A solo start and a crew finale.**
3. **Something lasts.** The world remembers what was done.
4. **People, not kits.** Named settlers, a contact who briefs you, survivors to rescue, letters home.
5. **Choices that change later chapters.**
6. **A visible arc.** The board shows the chapter list and what waits at the end before the first is taken.

Story text follows the lore book's voice and canon: the pages from the faction rewrite and the found records of the
Lost Worlds work.

### Landfall: the colony, reworked

The flagship story. A colony on one of the worlds that the whole server builds over many rounds.

1. Survey the road in. Solo.
2. Stake the claim.
3. Escort the settler ship in. The settlers land as NPCs and stay.
4. Clear the dens.
5. Power and fabrication.
6. The first siege: hold the colony.
7. Commission it, as a sector goal that everyone's deliveries count toward.

- **It persists.** The colony's stage is saved in the database and stamped onto its world each round, as fixed cities
  are. Damage isn't saved, so no grid is saved and the server side stays light.
- **It grows.** Later chapters add a clinic, a comms mast, a landing pad and a market. The Hideouts prefabs on the
  Player-Outposts branch (canteen, farm, garden, library and the rest) could be its buildings.
- **It feeds the early game.** A standing colony has a field board posting small on-foot jobs: forage, hunt pests,
  carry letters, guard the gate. Veterans build the colonies, and new players start their careers in them.
- **It has stakes.** A colony nobody defends in a Reaver raid can be knocked back a stage.

The current links become chapters 2 and 4 to 7, shortened: power and fabrication merge into chapter 5, and the
commission's materials are spread over the sector goal.

### The other stories

- **The ASF: finding what is lost.** The road to the Coda, one band per chapter: a black box in Unison, a signal in
  Detune, a lost survey ship in Dissonance, relays to reach a colony's last broadcast in Feedback, then Fallowstone in
  the Coda. Found papers and letters home are the rewards along the way; clearances and the bluespace stabiliser come
  at the right chapters.
- **Marshals: Ashfall.** Trace raids on the colonies, inspect cargo to find the Reavers' supply line, run a smuggler's
  route undercover, find the stronghold, then storm the citadel as a crew. Chapters weaken the live Reaver campaign in
  that round.
- **The Anomalous Lab.** Scan anomalies, recover the relic core (today's deep-survey chain becomes chapter 2), wear a
  prototype stabiliser in Dissonance and survive a set time, find a lab ship lost near the Coda, photograph the
  Pyramid. It ends with the Lab's stabiliser blueprint.
- **Viper Group: a ship of your own.** A salvage-heavy story gathering parts for a custom hull. The reward is a real
  ship voucher.
- **Faction stories** on the TSF and PDV boards, from lore that already stands: the Dynasty's lost outer worlds, the
  Helios II papers, what is left of the UN fleet.
- **Small stories.** Two or three links with a named client and a twist. These cost little more than writing: Fluent
  text and chained objectives that already exist.
  - A woman wants her husband's ship found, and it turns out to be a Reaver hulk. Do you tell her?
  - A mail run whose last stop has nobody left alive.
  - A stowaway turns up aboard mid-run.
  - Medicine that must arrive cold within 20 minutes.
- **A story for the round.** One headline story a round, such as a silent relay or a missing convoy. Its chapters open
  as everyone's contracts and sector goals progress, and it ends by how the round went.

### The foundation for story-driven events (built)

Stories are to be the server's main thread for run events, so the engine under them now carries what an event needs
without new code each time:

- **Rewards** on a story and on each chapter: standing by contractor, favours, items in hand and thalers, each told
  and noted on the character's card. The shipped stories end with 25,000 to 50,000, a favour and standing.
- **Gates**: `requires` (a rank with the contractor, stories finished first) and `admin: true` (opened only when an
  admin grants it to a character). A call-in's `story` opens a favour for good once a story is done, so a story can
  leave something behind.
- **Hooks**: `WGContractStoryChapterDoneEvent`, `WGContractStoryFinishedEvent` and `WGContractSectorStoryEvent` let
  any system hang a consequence on a chapter (spawn an encounter, open a site, change a faction's mood).
- **Sector events** (`sector: true`): the round's story. Each chapter is posted on every board in copies for anyone;
  enough done moves the whole sector on, with lines on the cargo channel; everyone who took part shares the reward.
  Admins start, move on and stop them from the Contracts admin window or `contractsector`.

- **Live work**: admins post any template under their own title, briefing, pay, time and copies, kept for one
  character if they like, from the admin window or `contractcustom`, so an event's one-off jobs need no YAML.

Next on this foundation: a first written sector event (the missing convoy fits), a chapter objective that waits on a
sector goal, and branching (a chapter's choice picking the next), which needs a `next` per outcome.

### Reputation follows the character

Standing is keyed by the character's name, so a rename in the editor moves the record and a deletion sets it aside
(a new character of the same name would otherwise inherit it). Standing loads whenever a mind is put in a body. The engine attaches a player to a new body before it sets the
body's mind, so a load hooked only on attaching found no character there: that is the likely cause of the old
reports that joining a crew ship lost standing. `ContractReputationTest` pins every way in (off-station bodies, new
bodies, ghosts, other characters and players, changes before loading, a round restart, retainers, admin changes).

## 5. Depth inside a contract

- **Staged contracts.** An ordered list of the existing objectives, each stage with its own site, waypoint and pay.
  Sweep to find, inspect to confirm, bounty to act, recovery to extract. `WGContractOperation` already does a fixed
  three-in-one version. Once stages exist, most new contract types are YAML.
- **Twists.** A hidden complication rolled when the job is taken, paying extra if it fires. The offer says
  complications are possible.
  - The escort ship breaks down and needs repairing.
  - The parcel is contraband, and a patrol wants to inspect it.
  - The target hails to surrender and offers a bribe.
  - A rival NPC crew arrives to contest the salvage.
  - The drop-off is an ambush.
  - The wreck is trapped.

  They are built from Encounters, Hailing, NpcIntents and JudgePatrol.
- **Bonus objectives**, optional and shown on the offer: bring the captain in alive, no deaths, finish in half the time,
  recover the black box, cargo undamaged. Pay is graded instead of pass or fail.
- **Choices at the end.** Deliver to the client, sell to their rival for more, or ransom the captive. This extends
  `harms`.
- **Clues instead of waypoints** at high tiers: a rough area as warrants give it, sightings from dockmasters over hail,
  pings that narrow over time. Skip-trace bounties on ships that move between stations.
- **Capture or kill.** More pay for a captain brought alive to the Bench.

## 6. New contract types

| Type | What you do | Built from |
|---|---|---|
| Search and rescue | reach a downed pilot or drifting pod on a life-support clock; paid by the patient's condition | Wolfmed, stasis bags |
| Prisoner transport | carry a restrained NPC whose gang tries to free him | escort, turned around |
| Smuggling | run contraband past patrol pickets; a scan confiscates it | JudgePatrol |
| Sector war | break a Reaver blockade, destroy a stronghold, retake a hex, run a convoy through contested space; pay follows the threat tier | SectorControl, ReaverCampaign, AdsIncursion |
| Lattice work | service a relay anchor far out, chart the bands, recover what is lost | Lattice, ASF |
| Photo contracts | bring back a picture of a leviathan, the Pyramid or a stronghold | Photography, with a hook that records what is in frame |
| Legendary hunts | Leviathan, Pyramid, Dweller | `WGContractHunt` |
| Defence | hold a dock or outpost, posted only when a raid is really coming | picket, Encounters |
| Salvage rights | crews bid on the board for a big derelict's claim | claims |
| Infrastructure | broken machines and comms masts, for players who don't fight | repair, PlanetComms |
| Cold war work | faction boards only, by war level | ColdWar (see the open questions) |
| Homestead orders | fish, pelts, prized cuts, crops | the homestead branch, once merged |

### Group fights (built)

Contract targets fight as groups now, and the ShipTactics module has them fight together: small hulls circle a
ship in rings that turn against each other and take turns at close runs, large hulls stand off with their broadside
to it, a pack agrees on one target and shoots for its engines, a hurt ship falls back while the others cover it, and
each of these is called on the radio. Targets and the contracts that use them (`Contracts/squadrons.yml`):

| Target | Ships | Boards |
|---|---|---|
| Raider trio | three light raiders | Marshals, Halcyon, TSF, PDV |
| Heavy raider and escorts | one line ship, two light raiders | Marshals, USSP |
| Lane blockade | two line ships that hold their station and don't chase | Marshals, Viper Group |
| Wreckers | two armed salvage boats | Marshals, Camelot, MMC, settlers |
| Armed freighter | a hauler with a gunship's guns and marines | Marshals, MMC |
| Union deserters | a gunboat and its tender | Marshals, Camelot, USSP |
| Mercenary band | a gunship and two fighters, veteran crews | Halcyon, Sevastopol, PDV, Viper Group |
| Navy squadron | three gunboats of the other navy | TSF, PDV |
| Warband | flagship, gunship and two light raiders | Marshals (tier 5) |

With them: a liner escort, a convoy escort through a pack, a pack picket, a prize hull to tow, a raider tender to
board, quarantine buoys, and three staged jobs (a nest raid, a blockade broken and relief delivered, an MMC claim
marked and held). Bounties moved out from the Lattice: by tier 5 to 8 km, 6 to 9.5, 7.5 to 12, 9 to 14 and 11 to
17 km from the contractor, always 3.5 km outside the ring of primary anchors and, while there is room, 3 km from any
other site or encounter.

More ideas, not built. Each needs a little code beyond new YAML:

| Idea | What you do | Needs |
|---|---|---|
| Interdiction | stop a runner before it docks at its buyer's station | a bounty whose target flies a route; docking fails it |
| Take it whole | beat a ship until it surrenders and hand it over undestroyed, for more pay | an objective that completes on `WGShipSurrenderSystem`'s surrender |
| Blockade run | carry cargo past a blockade without having to break it | a courier with an encounter placed on its route |
| Bait | fly a marked freighter down a lane to draw a pack out, and live for a set time | a picket that follows the holder's ship |
| Backup | reach an NPC patrol under attack in time; paid by how much of it survives | a bounty allied to a second encounter, pay by survivors |
| Tail | follow a courier unseen to its meeting, then scan the buyer | a range band to hold and a detection rule |
| Recon in force | a lane sweep where one point has a pack lying at it | a sweep point that springs an encounter |
| Hostage ship | free a prisoner from an abductor's cell | the Encounters abductor as a contract target |
| Cull | destroy any three Reaver ships in a band, the storyteller's included | a counter on encounter ships destroyed with the crew's help |
| Fleet action | a sector event: several crews against a warband, pay shared | the sector story foundation, already built |
| Duel | a named ace who answers only a single ship | a crew and ship cap on a contract |
| Minefield | lay or clear a field across a lane | a mine entity ships set off |

### Wider brainstorm (2026-12-17, not built)

The board is lopsided: 108 templates are filed under Bounty and 104 under Salvage, against 15 escorts, 18 mining jobs
and nothing a player without a ship or a gun can do past the errands. These are sorted by what they need.

New YAML only, from objectives that exist:

| Idea | What you do |
|---|---|
| Contested wreck | a recovery where a rival crew always turns up, paid above a plain one |
| Patrol circuit | three pickets in a row at three points, each paying its share |
| Customs sweep | three stopped ships to board and inspect, one after another |
| Plague ship | clear the nests aboard a hulk, then ring it with quarantine buoys |
| Relay line | string buoys outward from a station to the edge of Unison |
| Detune survey | a sweep or anomaly survey 22 to 30 km out, the first work that sends crews past the first band |
| Lane regatta | a timed run through marked points, the fast bonus worth most of the pay |
| Galley, fish and game orders | cooked meals, a named catch or cuts of game delivered to a station, if those items take a goods line |

A small hook into a module that exists (each module named is in the tree; its hooks were not read for this list):

| Idea | What you do | Leans on |
|---|---|---|
| Ferry flight | fly a yard's new hull to its buyer and dock it undamaged; no ship of your own needed | the loaner (`TryPurchaseShuttle`) |
| Ride-along | sign on as a gunner or deckhand for one NPC patrol run, paid if it comes home | NpcCrew authorization |
| Yard work | patch a damaged hull's sections while it sits at a dock; on foot | ShipRepair, Drydock |
| Papers served | carry a summons to a ship under way: hail it, come alongside, hand it over | Hailing, a courier bound for an encounter ship |
| Breakdown | tow a stranded freighter with its crew aboard to a station | Encounters `stranded`, Tugs |
| Platform move | tow a buoy platform to a marked point in open space | the tow objective with a point for its end |
| Charter | carry a named passenger to a station; some have people after them | NpcCrew passengers |
| Blood run | typed blood to a station on a short clock | BloodChemistry, Wolfmed |
| Live specimen | bring a wild slime of a named colour in alive | WildSlimes, Xenobiology |
| Vent readings | log the vents on a stretch of a world | PlanetVents |
| Camera fit | mount cameras at marked spots aboard a station or outpost | CameraNetworks |
| Lost papers | bring found records of the lost worlds to the Bench or the Lab | LostWorlds |
| Squatters | clear a claimed hull of the people living in it, paid more if nobody dies | ShipSquatters |

## 7. Pay

- **Crew pay that scales.** Combat and crew work pay close to the full rate per extra member, and the board leads with
  pay per head.
- **Standing that pays** (section 2).
- **Bonus objectives** (section 5).
- **Expenses.** An ammo crate or fuel chit on taking a tier 3+ job, or a repair voucher on finishing, good at Anvilhold
  Drydock.
- **Depth pay** for space work (section 2).
- **Real shortages.** TradeGoods' rush orders (`WGTradeRushSystem`) appear on the board, and supply pay follows the
  station's actual shortage.
- **A choice of reward at hand-in:** cash, or a voucher, blueprint or contractor item worth more than the cash.
- **Raise the floor and the top.** Lift sweeps, mail runs and deploys, raise tiers 3 to 5, and add rare 300k to 500k
  commissions for a full crew.

Tiers 1 to 3 sit well under the per-head ceilings, so most of this fits without moving `ContractRewardCeilingTest`.
Numbers live in the prototypes. Pay is checked against the TradeGoods economy design before it ships.

## 8. A board that lives

- **Offers posted by events.** A ship destroyed posts salvage on its wreck, and a raid posts a bounty on the raiders.
  Urgent offers announce on comms and expire fast.
- **Rival NPC crews** take offers off the board and sometimes race players to the same target.
- **Named contacts.** Each contractor has a person with a portrait who briefs and debriefs over hail, with lines that
  change with standing.
- **Sector goals.** Round-wide contracts with a shared progress bar and tiered payouts: restring a lost anchor, lay
  relays into Dissonance so the band is safer for everyone that round, starve the Reaver campaign. A newbie
  delivering twenty power cells counts beside a veteran crew.
- **Player and company postings.** Players post hauling, escort and supply work with the pay held in escrow, and
  companies get contracts paid into their account.
- **Risk readout.** Each offer shows expected hostiles, distance and a suggested crew and ship.
- **A round-end summary** of contract earnings (ShiftEnd).

## 9. What has to be built

| Piece | Notes |
|---|---|
| Story progress per character | database table: story, chapter, choice flags; copy the standing table's pattern; migration `Wolfgate<Change>` |
| Stories as prototypes | a `wgContractStory` listing chapters (existing `wgContract` templates) and their variants by flag |
| Choices | two options on the contract page or at hand-in; the flag picks the next chapter |
| Story NPCs | a contact at the board; people placed in objectives (settlers on an escort ship, a survivor in a wreck) |
| Journal | a PDA page holding found letters, logs and photos |
| Persistent world stages | colony stage saved and stamped each round; never claims sites the contract and expedition pool needs |
| Offer areas | rolled at posting, exact spot inside on accepting; shapes in the UI state |
| Map view | on `WGSectorMapControl`, wider zoom, bands, pins, shapes, cards, filters |
| Band tiers and clearance | tier per band, clearance per character, depth pay from the Lattice field |
| Scrip and stores | per contractor, gated by rank; faction credits are the model |
| On-foot objectives | deliver to a spot or person on the same station; restock; station repairs and pest clears |
| Loaner hulls | spawned at a dock for the contract, deposit, no resale or deconstruction, returned at the end |
| Ferry | an Encounters route on a timetable with fares |
| Stages, twists, bonus objectives | stages compose existing objectives; twists as `wgContractTwist` (chance, trigger, effect, extra pay) |
| Sector goals | shared progress, tiered payouts, round-wide |

## 10. Build order

1. **The map board.** The overhaul's debut and first pull request.
2. **Pay pass and text fixes.** YAML mostly, and a few lines in `CrewPool`. Measured against the table above.
3. **The early game.** Odd jobs at Central, the Arrival chain, loaner hulls, the First steps tab and the safe first
   band. This answers the complaints directly.
4. **The story engine and Landfall.** Saved progress, waiting chapters, choices and the journal, with the colony
   rework as the first story.
5. **The ladder.** Band tiers, clearances, depth pay, scrip and stores, and the ASF story as the road to the Coda.
6. **Depth.** Bonus objectives, twists and staged contracts.
7. **The living board.** Offers from events, sector goals, the ferry, rival crews, mentor pay and the hiring hall.
8. **Content waves.** New contract types, small stories and the other storylines, ongoing.

## Text to fix on the way

Both fixed in the lore pass of 2026-12-13, along with every other "Federation" that meant the UN fleet: the TSF board's
description now reads "Work for the UN fleet and its people", and the README and guidebook give the outpost chain's
current pay.

## Open questions

1. Do contracts stay PvE, or may they target players (player bounties, cold war sabotage)?
2. What should a crew member earn an hour on contracts, against a station wage?
3. Are player-posted contracts part of this, or later with Hideouts?
4. Does progress (the Arrival chain, stories, clearances, careers) persist per character across rounds? That means a
   migration.
5. Is the board organised by career, or do contractors stay and the ladder run through them?
6. Is free or cheap access through loaner hulls and a ferry acceptable for the economy?
7. Does the Coda need clearance before its contracts can be taken, or stay open to anyone who flies there?
8. Is the colony the whole server's, built by everyone, or owned by the crew or company that founded it? Owned, it
   overlaps Hideouts.
9. Have players said why they skip the colony chain?
10. Is rolling a space offer's area at posting acceptable, given it changes how sites are picked? Should other
    players see the areas of contracts already taken?

## Risks

- **Site pool.** Persistent colonies and held story sites must not starve planetside contracts and expeditions of
  free sites.
- **Money.** Higher pay, scrip and vouchers add money and goods to the sector. Ship prices and other sinks have to keep
  up; check against the TradeGoods design.
- **Loaner abuse.** A loaned hull must not be stripped, sold or kept: deposit, no resale, no deconstruction, removed
  when the contract ends.
- **Hidden twists feeling unfair.** Offers say complications are possible, and a twist pays extra.
- **Round length.** Stories and sector goals must survive a round ending mid-chapter; saved progress covers stories,
  and sector goals are sized to a round.
- **Merges.** All of this is new `_WG` code. The map view builds on `WGSectorMapControl`, which is already Wolfgate's.
