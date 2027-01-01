# Contracts

A contract board. Stations post offers on the public board at the crossing of Caelestinus
Central's plaza; any character, Vagrants included, takes one there, pays its deposit if it has one, and has until its
deadline. Faction boards on the Halcyon (TSF), Camelot (USSP and the Viper Group), Helios (PDV), the Stellar
Blessing (TSF civilians), the ASF Lantern Post and MMC Hokkaido post work for their own members, paid in faction
credits on top.
Vagrants and Mercenaries sign private work in person at the [Filthy Grail](../Underground/README.md). One signature covers the crew, who share pay,
standing, heat and PDA tracking. Rook uses the shared standing table and NPC bounty encounters. Each player has one private slot.
The Bench keeps the existing `WGContractorCaelMarshals` standing. Responses use public crew slots and share
targets with private jobs. Only one side can collect. `WGContractSystem.Dispatch` gives Judges and the Overseer
60 seconds to claim a response. It opens immediately when no eligible officer remains. Civilian responders
can protect ships or recover property. The Bench retains enforcement powers.
Supply orders can require an exact item variant or minimum reagent quantities in a named solution.
The parcel checks these requirements when packing and at turn-in.

Planetside work runs at sites on the sector's worlds, never Carcinoma. A hunt (`WGContractHunt`) binds no site: it picks a quarry already in the world that carries its component and no other contract holds, asks its worth (`WGContractHuntWorthEvent`, at least `minWorth`), pays per point of worth times the hazard pay of the world the quarry stands on, follows the worth while offered and fixes it when taken, and completes when the quarry is gone. The Contracts PDA app (on every PDA) is the board
in a pocket: every offer the viewer may take (faction boards only for members), the crew's contracts with objectives,
the clock, where to go and coordinates, history and standing, in two layers (a list page, then the picked contract's
page with Accept or Abandon). An offer taken from the PDA hands its cargo out at a board that posts it: the nearest one
on the station the taker stands on, else the one nearest the middle of its station (Central's plaza, not a dock arm).
Accepting names the station the cargo was left at, which way it lies and its coordinates; the app page and the waypoint
point at it until it is picked up. The board and app list planetside work under Planetary as well as its own category. The search box finds
contracts by title or contractor in both.

Entry points: `WGContractSystem` (offers, accepting, payouts; partials for objectives, stations, crews, standing
persistence, markers and UI), `WGContractPrototype`, `WGContractorPrototype` and `WGContractFactionPrototype`
(`wgContract`, `wgContractor`, `wgContractFaction`), `WGContractBoardWindow` and `ContractsUi` on the client, and the
admin tools (below). Content is in `Resources/Prototypes/_WG/Contracts`: `contractors.yml`,
a file of contracts per contractor under `Contracts/` (faction boards in `factions.yml`), `targets.yml` (bounty and
escort encounters, their hulls drawn from pools of a dozen or so by size and make), `world_fauna.yml` (each world's hostiles for planetside work), `factions.yml` (sides) and
`entities.yml` (boards, cartridge, cargo, kits). The planned overhaul (map board, early game, storylines, the Lattice as
the ladder) is in [the design](../../../Docs/_WG/Contracts/DESIGN.md).

The board window opens on a sector chart: Kyphrus, its worlds, the Lattice bands and the contractors' stations, with
each offer drawn where its work is (a circle posted with it, a route, or a world). Its rail filters offers by group,
career (`wgContractCareer` in `careers.yml`, a line of work grouping contract categories, plus Other for odd jobs and
story chapters), band, tier and contractor, and its No ship needed switch shows only work done on foot. The Contracts
app has the same career chips and switch (`WGContractFilters`, shared by both for the session). An offer reserved for the
viewer is listed first and shown whatever the filters. Each tier button's
tooltip names the least standing rank that takes it, from the standing table.

Depth inside a contract (`WGContractSystem.Depth.cs`, `WGContractSystem.Stages.cs`): a template may list `bonuses`
(graded extras paid at hand-in), `twists` (one complication rolled in secret on accepting, paying extra if it fires; after one fires, the crew's next three contracts roll none, whoever signs them),
a `rival` buyer who pays more for its single delivery, set down at the rival's station, at a cost in the client's
standing, and `clues` (a search circle that narrows with each sighting instead of a waypoint; the offer shows one as
wide as the first). A drop-off ambush waits for crew coming in, not crew already aboard a station, and comes in
clear of reality anchors; a crew member's death loses the no-deaths bonus as it happens. A `WGContractStages` objective runs several objectives in turn,
each paying its share as it is done (a stage with `sameArea` is worked in the circle the stage before it was, so a
claim is held where its buoys went); everything that runs an objective reads `Objective(contract)`, the current stage's.

The Filthy Grail's private ledger uses [Underground](../Underground/README.md). The signer's crew shares its jobs. Its offers
never appear on the PDA. The loader carries a sequence number and the server sends the matching page directly to
the carrier. The client joins the two through `WGContractInbox`.

## How it works

- **Contractors** (`wgContractor`) name the game maps they work from (`stations`, matched to the round's stations by the
  name the round gives them, the point of interest's or the map's). One whose station is not in the round posts
  nothing. Each keeps `offers` offers up; after one leaves the board it waits 90 s before posting again. Offers stay up
  20 to 35 minutes. Nothing is posted unless the public board stands on a station.
- **Boards**: a `WGContractBoard` shows the offers of contractors whose `board` matches its own (`Central`, `TSF`,
  `USSP`, `PDV`, `Colony`, `ASF`, `VG`, `MMC`). A contractor with `companies` only deals with members of those companies. Central has a board at the
  plaza and one per dock arm, and Zeta Node a copy of it; the Halcyon, Camelot and Helios have theirs by their docks (Helios also in the cargo bay),
  as do the Stellar Blessing (`Colony`, TSF civilians) and the ASF Lantern Post (`ASF`, paid in reward grants too).
  The Viper Group's board (`VG`) is in their Camelot office hall; its work costs no standing with anyone and pays ship
  component crates on top, the parts their ship vouchers are printed from. MMC Hokkaido Operations (`MMC`, Mieyo staff)
  has its board at Hokkaido's central junction and pays MMC industrial credits on top.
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
  The deposit comes from the bank, unless the taker's rank with the contractor waives it.
- **Ending**: done splits the reward evenly among the holder and their crewmates in the round, never fewer than
  `minCrew` ways (`Shares`: a crew that shrank after taking the job leaves the missing shares unpaid), less each member's
  company cut (taken only from pay that lands, never from the deposit), each member's share grown by what their own rank
  with the contractor adds. It returns the deposit and any faction `credits` to the holder, raises each one's standing
  by the tier's gain and lowers it with every contractor in `harms`. Failing (deadline, cargo or escort lost, target
  escaped) or abandoning forfeits the deposit and costs the holder the table's `loss`. A contract called off through no fault of its holder (the target vanished, an admin
  ended the encounter) returns the deposit. Pay that cannot reach a bank is owed and paid when they next open a board
  or the app, with any story items earned while away; pay still owed when the shift ends is banked into the saved
  character (`SettleOwed`), and items still owed are admin-logged.
  An Ironman's pay is always owed: a board hands it over in cash when they open it (`WGContractSystem.Cash.cs`), with any
  bounty share `WGEncounterBountySystem.Deposit` held for them.
- **Searching a site** (`WGContractSystem.Search.cs`): when one den, find or anomaly of several is left, or once a crew
  has spent ten minutes at the site, the contract's page in the app gives the direction and distance from the viewer to
  the nearest one left, like an errand's pad. The time counts only while a crewmate is at the site, checked every 2 s.
- **Repairs in place of pay** (`WGContractSystem.Repairs.cs`): for 20 minutes after a bounty, escort or picket pays out,
  each of its crew paid at least 1,000 thalers may hand their share back from the bank for repair credit worth a
  fifth more (Drydock module), bound to the ship they own or are aboard. The key is on the finished contract's page
  under History, where a crewmate sees it too. The rate stays close to 1: a repair is capped at half the
  ship's price, so a ship stripped bare is rebuilt for less than its parts, and a high rate would make that pay.
- **Standing** is stored per character (player and character name) and contractor in `wolfgate_contract_standing`,
  loaded whenever a mind is put in a body (`MindAddedMessage`): a station spawn, a crew ship, a ghost role, a clone or
  an admin's transfer alike. A player is attached to a new body before its mind is set, so `PlayerAttachedEvent`
  alone finds no character there; it covers a return to a body, as from a ghost. Opening a board loads the viewer
  too, and a change made before the stored row arrives is added to it, never written over it. A character is its slot
  in the character editor: renaming it moves its rows to the new name (`ProfileSaved`, a marked line in
  `ServerPreferencesManager.SetProfile`), and this round's memory and the body still in the round under the old name
  follow, the body by an alias on its mind, so a new character later given the old name is not taken for it; deleting
  it sets the rows aside under a marked name (`CharacterDeleted`), so a new character given the name
  starts afresh; renaming it onto a name another of the player's slots uses sets its own rows aside the same way. The
  move is one transaction, tried three times. Two slots sharing a name share one record, which stays with the one
  keeping the name. Players never see a set-aside mark (`ShownName`). The first time it loads in a round, standing below 0 recovers toward 0 by the
  contractor's `drift` (100); standing above 0 is kept. The `wgContractStanding` table (`standing.yml`) counts the rest:
  - Ranks hold from their points: Hostile below -500 won't deal at all, Distrusted (-500) offers tier 1 only, Applicant
    (0) tier 2, Junior (250) tier 3, Contractor (750) tier 4, Experienced (1,750) tier 5, Senior (3,500) and Partner
    (6,000). Ranks pay 4%, 8%, 12%, 16% and 20% more from Junior to Partner; Contractor and up waive deposits; Senior and Partner see a refilled
    offer two minutes before anyone else (`firstLookSeconds`; the opening board and follow-ups are open to all).
  - A finished job gains 50, 100, 200, 350 or 500 by tier, a tenth more per bonus met, and a quarter of that for work
    two tiers or more beneath what the rank opens. Failing or abandoning loses 100 and a
    rival sale the client's `cost` (200). Standing stays between -2,000 and 10,000.
  - Each contractor's card on the Standing tab shows the rank and what it opens, progress to the next rank and what
    that adds, and the last five changes this round with their reasons. Other modules pass a reason to
    `GrantStanding` for the card.
  - Migration `WolfgateStandingScale` moved stored points onto this scale, keeping each character's rank.
  - **Prices** (`WGContractSystem.Prices.cs`): off a commanded ship, ShipCommand's `WGShipServiceSystem.Quote` and
    `Refuses(service, customer, kind)` raise `WGServiceTermsEvent`, which this answers. A contractor's `homeServices`
    are priced by rank at its home station, its `tradeServices` anywhere; a members-only contractor counts only for
    its members. The best rank `discount` wins (2% at Junior to 10% at Partner). With none, the station's own
    contractors decide: no change if any stands the customer neutral or better, else the mildest surcharge
    (Distrusted pays 10% more), and refusal (`refused`, Hostile) only once all of them refuse. A contractor with
    `refuses: false` (the Port Authority, so Central) charges a refused rank its surcharge instead (Hostile 25%). Ships
    are never discounted. Vending, trader counters, the drydock, the vehicle shop and deposit boxes already quote through
    `Quote`; vending and trader counters check `Refuses` with their kind, and a vend's popup names the rate
    (`Notify`). Goods sold below list price are already marked so they can't be resold at a profit.
  - **Runs**: jobs finished in a row for one contractor this round add `streakStep` (10%) standing each, up to
    `streakSteps` (3). From `regularAt` (3) in a row the contractor pays `regularPay` (5%) more (`RankPay`), and every
    `streakFavourEvery` (5) earns a favour. Any loss of standing with it (fail, abandon, harm, interference) ends the
    run. In memory only.
  - **Favours** (`WGContractSystem.Favours.cs`): stored with standing (`favours`, and `peak`, the most ever held;
    migration `WolfgateContractFavours` set `peak` from existing points so ranks already held earn nothing). Earned
    the first time standing passes each rank above Applicant, from runs, and from `favour: true` work that pays
    little; at most `maxFavours` (3); all lost when standing falls below `favoursFrom` (0). Spent with
    `WGContractFavourMessage` (or the app's): `Reroll` swaps an open offer for one of another template
    (`RollOffer`'s `except`; nothing is spent when none rolls), `Hold` keeps an offer for the caller for
    `holdMinutes` (`HeldFor`, which `Locked` checks), `Extend` adds `extendMinutes` once per contract, `LetOff` voids a
    live contract, and `Word` turns a favour into `wordStanding` with another contractor that isn't a rival (rivals
    are worked out from `harms` and rival buyers).
  - **Mentors**: a rank flagged `mentor` (Senior, Partner) earns `mentorGain` (100) more for a job with another
    player in the crew who is a newcomer (`IsNewcomer`: a `newcomer` rank, Applicant, held by a player still under
    the newbie playtime `wg.newbie.hours`), read before anyone's standing moves (`Mentee`).
  - **The Favours tab** (`WGContractSystem.CallIns.cs`, `favours.yml`): `wgContractCallIn` prototypes, what each
    contractor will do for `favours`, `standing` (never spent below neutral, and it doesn't end a run) or both, from a
    rank's points (`from`), `perShift` times. Effects: `Give` items (each lent for `loanMinutes` or kept; a loan gets
    `WGContractLoanComponent` and `TimedDespawn`, and a lent flatpack's machine is lent for what time was left),
    `Pay` thalers, `DropPod` a pod of supplies beside a caller on a world's ground, `Post` new work held for the
    caller, `Raise` a live contract's pay once, `Commend` on the cargo channel, `HiddenMarket` a look at the hidden
    markets in the Market app (the Vipers for a favour, Sevastopol for standing), refused to anyone who already sees them. Everything handed over is marked to
    resell for nothing. A call-in that can't be carried out costs nothing, and thalers paid for it go back. "Put in a
    word" lives on the same tab. Call-ins with `thalers` are the counter: stock sold for thalers, less the caller's
    rank discount, often from a rank (a tow kit, a jetpack, a drill, a scanner, medkits, a relay anchor). Further
    effects: `Exchange` faction scrip in hand for another's (Sevastopol, five for three), `Escort` a TSF or PDV wing
    (`WGFavourEscortTsf`/`Pdv` in `encounters.yml`, escorting `@player` for twenty minutes) to a ship in open space,
    `MarketTip` (the Market app's best sales, `WGMarketCartridgeSystem.BestSales`), `ImportLicence` (a bigger luxury
    cap for the shift, `WGTradeMarketSystem.GrantBuyerCapBonus`), `Warrants` (every open warrant on the caller's world
    marked and listed, `WGPlanetWarrantSystem.RevealOn`). Given items can be renamed and described with `$contractor`
    (commendation ribbons from Senior, loyalty cards at Partner), and a recall beacon
    (`WGContractRecallBeaconComponent`) brings whoever sets it off to the giver's station after fifteen seconds if they
    still hold it. A lent vehicle beacon lends its vehicle (`WGVehicleBeaconOpenedEvent`).
  - **Shops** (`WGContractSystem.Shops.cs`, `shops.yml`): a shop chit (`WGContractChitComponent`) held in hand takes
    a fifth off one purchase, up to 7,500, at its contractor's station shops, and is spent when
    `WGShipServiceSystem.Record` raises `WGServiceChargedEvent`. Each round one public contractor with station shops
    is short of hands (announced on the cargo channel); anyone who finishes a job for it gets
    `shortHandedDiscount` (15%) off there for the rest of the round. `WGContractRankCondition` hides scrip-store stock
    below a rank: a shop chit from Junior, a drydock voucher from Experienced and a Drift stabiliser from Senior, in
    the TSF, PDV, MMC and ASF stores. Chits generalise: `kinds` and `anywhere` make a note for a kind of service
    anywhere (1,000,000 off a deposit box, 15,000 of drydock work, 5,000 at any counter, refuelling included), `reusable` and a
    bound holder make a Partner's loyalty card (a tenth off at its station, kept, and taken on top of the best other
    discount where a chit only replaces it). Each round a second public contractor's station holds a sale day
    (`saleDiscount`, 20% off its vending machines for everyone). Ranks with `buyBack` (Contractor 2%, Experienced 5%,
    Senior 8%, Partner 12%) are paid that share on top of what their pallet sales at the
    contractor's station fetch for goods other than trade crates (`WGPalletSaleEvent`). `hulls` on a contractor
    sells a vessel only to those with that standing with it (`ShipyardSystem.Contracts.cs`, a marked line in the
    purchase). Vouchers skip it, so it only gates hulls sold outright; the faction flagships are voucher-only and
    list none.
  - **Pay and early game**: ranks with `retainer` are paid it once a shift, once their standing is read and they are
    in the round (Experienced 5,000, Senior 15,000, Partner 30,000), never to a character an admin only looks up.
    Only `retainerContractors` (1) pay, the largest first, so high rank with many contractors doesn't stack; the
    standing card lists the retainer among a rank's perks.
    The figures are sized against the work: a tier-3 job pays 75,000 to 90,000. A run's regular rate is 8% and a
    fourth job in a row leaves a favour owed. A newcomer's first finished contract each shift pays `newcomerPay`
    (50%) more. A world's hazard
    pay also multiplies the standing its work earns. Pest control (`WGContractPests`) lets vermin loose about the
    station of the board it is taken at, on floor walked to from the board through doors that ask for no access; it needs no pads, so every board can post one. Range qualification and
    gunnery drills are `WGContractClear` jobs on practice targets. The Port Authority ferry (`WGEncounterFerry`) is a
    freight-schedule encounter that calls at three or four stations and welcomes passengers aboard. A loaner
    (`WGContractCallInLoaner`, the Port Authority's Guppy) is bought through `ShipyardSystem.TryPurchaseShuttle`,
    docked at the caller's station with no deed, and taken back (`WGContractLoanerComponent`) once its 90 minutes are
    up and nobody is aboard. Hokkaido, the Stellar Blessing and the Lantern Post each have a second pickup pad, and
    their boards post errands.
  - **Stories**: the story content is back from the shelf (`stories.yml`, `Contracts/stories.yml`,
    `Contracts/faction_stories.yml`, `faction_stories.ftl`): First steps, Dead letters, and members' stories for
    the TSF, the PDV, the Union, the ASF, the settlers, the Viper Group and the MMC. Each ends with 25,000 to 50,000
    thalers, a favour owed and standing with its contractor.
  - **Favour costs** follow worth (`favours.yml` header): favours, which are few, buy what changes a shift (escorts,
    supply pods, recalls, raises of a fifth, credit notes, a vehicle, a commendation); standing buys everyday help
    (kit lent for a job, food, chits, first pick, an advance of 30,000); thalers buy the counter's stock.
  - **Escort wings** (`WGFavourEscortTsf`, `WGFavourEscortPdv`) fly as the `WGFavourEscort` NPC faction and list
    `foes` (`WGAds`, `WGAshfallReavers`): the build puts `WGCrewFoesComponent` on their grids, and
    `WGCrewAlertSystem.IsFoe` lets them fire only on a ship with a listed faction aboard and no players. Their
    turrets fire on NPCs only, and they neither board nor dock.
- **Claims**: a bounty's ships and a salvage wreck carry `[claimed: crew or holder]` in their name on every radar. The
  holder's crew get a waypoint for the target (or cargo to collect) on any player ship they are aboard, moved as it
  moves; one they delete is not put back. On a planet, a repair, download or inspection's waypoint and app point at
  its device, not the middle of the site, and the waypoint's name says surface or cavern. Each ship's waypoint is placed for the map that ship is on (`MarkerOnMap`):
  on any layer of the target's world at the target's position (layers share x and y), and out on the sector map at
  the world's sector body, so a crew in open space sees where its planetside work is. `SiteShips(ground, site)` gives
  the crew ships with a waypoint for the live contract holding a site; PlanetSignals marks the site for those ships
  only. Firing on another crew's claimed target costs no standing: contract ships fire on passers-by, who must be free
  to shoot back. Contracts and pay owed last the round.
- **Stories** (`wgContractStory`, `stories.yml`) are runs of chapters, each a `wgContract` template with weight 0 in
  `Contracts/stories.yml`. A character's next chapter of every story open to them waits on the board for that character
  alone (`ReservedCharacter`, not their crew), with no 15-minute window. A failed, abandoned or expired chapter is
  posted again; a finished one moves the story on (`AdvanceStory`) and, after the last, pays the story's `reward`. How
  many chapters each character has finished is stored in `wolfgate_contract_story`, read when the character spawns
  (`LoadStories`). A story with `newcomerHours` is offered only to players under that playtime until they start it, and
  one whose contractor serves only some companies only to their members; a character who leaves keeps their place. The
  Stories tab on the board and in the app lists each story's chapters and ending, and offers show their story and
  chapter. A card whose current chapter is posted or taken opens it when clicked, clearing any filter that hides it. A chapter's `debrief`, a short passage of lore, is sent to the holder when it is done and kept under the
  chapter on the Stories tab, never before. The Stories tab says "Coming soon." while there are none.
- **Building on stories** (`WGContractStoryPrototype`): the foundation for story-driven events.
  - `rewards` on a story (at the end) or a chapter (when done): `standing` by contractor, `favours` its contractor
    owes, `items` handed over (as a call-in's) and `thalers`, each told to the character and noted on their card.
  - `requires`: `from` (standing with the contractor) and `after` (stories to finish first) hold a story back.
  - `admin: true` opens a story only when an admin grants it (`contractstory <id> 0 <player> <character>`), for an
    event's own thread.
  - A call-in's `story` opens it only to those who finished that story, so a story can unlock a favour for good.
  - `WGContractStoryChapterDoneEvent` and `WGContractStoryFinishedEvent` are raised after each chapter and story, with
    the character and their body, for other systems to hang consequences on.
  - **Sector events** (`sector: true`, `WGContractSystem.SectorStories.cs`) are the whole round's, run by admins:
    each chapter goes up on every board in `copies`, open to anyone; once `needed` are done the spares come down,
    the cargo channel says so (`done`, or a default line), and the next chapter goes up with its `announce` line.
    Copies that run out are topped up. Everyone who finished a copy shares the story's `reward` and `rewards` at the
    end; a copy finished just after its chapter closed still earns its own part. A copy is open to anyone the
    contractor deals with whatever its tier, though members-only boards, crew sizes and needed items still apply. If
    the shift ends first, those who took part are paid the reward's share for the chapters closed and the round-end
    summary says how far it got. A run resumed at a later chapter pays the reward only for the chapters it runs. The Stories tab shows a running event first, with how far the chapter is.
    `WGContractSectorStoryEvent` is raised as each chapter closes.
- **Admin tools**: the Contracts window (Admin > Wolfgate, or `wg_contracts`; `WGContractAdminSystem`, admin flag)
  lists the characters in the round with their standing, favours, runs and stories, and any looked up by player and
  name who are away (read as stored: their bad standing recovers once they come in), and sets or moves standing, sets favours and story chapters; posts any template, with the
  admin's own title, briefing, pay, time and copies if written (`PostCustom`, for an event's one-off work) and kept
  for the picked character if asked, and takes offers down;
  picks the shift's short-handed contractor and sale day; and starts, moves on or stops sector events. Console:
  `contractstanding <player> <character|-> [<contractor> <set|add> <points>]` and `contractfavours` work for
  characters not in the round too, `contractstory <story> <chapters> [<player> <character|->]`,
  `contractpost <template> [<player> <character|->]`,
  `contractcustom <template> <pay> <minutes> <copies> "<title>" "<briefing>" [<player> <character|->]`,
  `contractsector list|start|advance|stop`, `contractshift`,
  and `contractlist`. Setting a value waits for the stored row; every change is admin-logged and noted on the
  character's card as an adjustment from the board's office.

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
  relays), `latticeClearance` (3.5 km) outside the Lattice's ring of primary anchors (`WGLatticeSystem.NearRing`) and
  clear of planet wells; a crowded band is tried again wider (to 1.6 times its far edge at most), never closer to a
  station, and a bounty or picket is only posted while such a site exists. It is done when the encounter resolves Destroyed; expired or
  flown off fails it. The target shows on the sector radar like any encounter and leaves a claimable deed.
  Bounties are placed by tier: 5 to 8 km out at tier 1, 6 to 9.5, 7.5 to 12, 9 to 14, and 11 to 17 km at tier 5. A
  posted circle's middle keeps the Lattice clearance plus half its radius, so most of the circle is usable.
- **Room between sites** (`WGContractSystem.Areas.cs`): a bounty, picket or wreck site keeps `SiteSpacing` (3 km) from
  every other live contract's site and sweep or buoy points and from every encounter's ships other than freight and round-long patrols, and
  `AreaSpacing` (2 km) from the middle of every other posted offer's area (`NearOtherWork`). That is asked for on the
  first tries only and given up before the band is widened, so a busy sector still gets its site, and in its band. Escort rendezvous and sweep and buoy points don't ask it.
- **Contract ships and other NPCs**: every ship in `targets.yml` has `playerTargetsOnly`, so a contract's quarry and
  the ships of other encounters leave each other's zones alone and take none of each other's stray fire for an attack
  (Encounters, NpcCrew); a favour's escort wing still fights the Reavers among them. A target's friends (an ambush with
  `friends: true` on a bounty) are allied to it (`WGEncounterSystem.Ally`) and fight as one formation with it. Every
  ambush names its own encounter, never one the bounty may roll as its target, so a copy of the target never turns up
  beside it (`ContractPrototypeTest`).
- **Bystanders**: an ambush or a picket's raiders come in at least `BystanderClearance` (1 km) from any living player
  who isn't one of the crew or aboard a grid one of them stands on (`BystanderNear`). With no clear side, an ambush
  tries again at the next check and a picket at its next retry.
- **Group fights** (`Contracts/squadrons.yml`, text in `squadrons.ftl`): targets that come as a three-ship pack, a
  heavy ship with a screen of two, a blockade pair that holds its station (`platform`), wreckers, an armed freighter,
  Union deserters, a mercenary band, navy squadrons and a tier 5 warband, with a liner escort, a convoy escort through
  a pack, a pack picket, a prize tow and a boarding. The ShipTactics module has them fight together, each by its
  crew's ship doctrine: a numob trait from its crew profile or the ship's own `traits` in `targets.yml`. Staged ones
  (`staged.yml`): a nest raid (download, then the pack), a blockade broken and relief delivered, and an MMC claim
  marked with buoys and held.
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
- `WGContractErrand` (Errand), on foot: packages handed out at the board are bound, when taken, for another contract
  pad on the board's own station at least `minDistance` away, named by its compass point from the station's middle.
  Each counts once set down within `range` of the pad, not while carried. It is rolled for the contractor's own
  station (Central, the Halcyon, Helios), which needs at least two pads.
- `WGContractLaunch`: a first flight, done once the holder or a crewmate is aboard a ship with a shuttle console that is
  no contractor's station, at least `distance` from the board's station.
- `WGContractLanding`: a first landing, done once the holder or a crewmate stands on the ground of a world contracts go
  to.
- `WGContractPicket` (Bounty): one spot in open space, 5 to 8.5 km out and `latticeClearance` outside the Lattice's
  ring as a bounty is; the first time the holder or a living crewmate comes within
  `range`, one of `encounters` is sent in `raiderDistance` out. Done after `duration` spent in range (paused while no one
  is), or once the raiders are destroyed; whatever is left of them withdraws when the contract ends.
- `WGContractClear` (Bounty): a wreck with `targets` (carp nests, which keep spawning carp) and `infestation`; done once
  every target is destroyed. On a planet the targets are creature dens (`WGContractDen`): while a player is within
  `range`, a den lets out one of its world's `light` fauna beside it every `interval` seconds, up to `cap` of its own
  alive. They join the contract's spawned hostiles. Dens and nests are set down with clear floor beside them, not in a
  closet nothing could come out of.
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
  `Contracts/caverns.yml`: Bench nest clears at tiers 3 and 4, an Anomalous Lab relic core at tier 3 and a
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
  hours and 940,000 to 1,030,000 in base pay all told, paid link by link: stake the claim (beacon kits), clear the ground (dens), power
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
- [`Content.Server/_WG/Contracts/ShipyardSystem.Contracts.cs`](ShipyardSystem.Contracts.cs)
- [`Content.Server/_WG/Contracts/WGContract.cs`](WGContract.cs)
- [`Content.Server/_WG/Contracts/WGContractAdminCommands.cs`](WGContractAdminCommands.cs)
- [`Content.Server/_WG/Contracts/WGContractAdminSystem.cs`](WGContractAdminSystem.cs)
- [`Content.Server/_WG/Contracts/WGContractCommands.cs`](WGContractCommands.cs)
- [`Content.Server/_WG/Contracts/WGContractComponents.cs`](WGContractComponents.cs)
- [`Content.Server/_WG/Contracts/WGContractHuntWorthEvent.cs`](WGContractHuntWorthEvent.cs)
- [`Content.Server/_WG/Contracts/WGContractRankCondition.cs`](WGContractRankCondition.cs)
- [`Content.Server/_WG/Contracts/WGContractStoryEvents.cs`](WGContractStoryEvents.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Admin.cs`](WGContractSystem.Admin.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Api.cs`](WGContractSystem.Api.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Areas.cs`](WGContractSystem.Areas.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Blackwire.cs`](WGContractSystem.Blackwire.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.BlackwireSettlement.cs`](WGContractSystem.BlackwireSettlement.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.CallIns.cs`](WGContractSystem.CallIns.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Cash.cs`](WGContractSystem.Cash.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Caverns.cs`](WGContractSystem.Caverns.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Contacts.cs`](WGContractSystem.Contacts.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Crew.cs`](WGContractSystem.Crew.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.cs`](WGContractSystem.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.DeadDrops.cs`](WGContractSystem.DeadDrops.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Depth.cs`](WGContractSystem.Depth.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Dispatch.cs`](WGContractSystem.Dispatch.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.DropPods.cs`](WGContractSystem.DropPods.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Errands.cs`](WGContractSystem.Errands.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Evidence.cs`](WGContractSystem.Evidence.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Favours.cs`](WGContractSystem.Favours.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Fence.cs`](WGContractSystem.Fence.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Field.cs`](WGContractSystem.Field.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.FollowUps.cs`](WGContractSystem.FollowUps.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Markers.cs`](WGContractSystem.Markers.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Objectives.cs`](WGContractSystem.Objectives.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Operations.cs`](WGContractSystem.Operations.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Opportunities.cs`](WGContractSystem.Opportunities.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Owed.cs`](WGContractSystem.Owed.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Parcels.cs`](WGContractSystem.Parcels.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Persistence.cs`](WGContractSystem.Persistence.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Planets.cs`](WGContractSystem.Planets.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Prices.cs`](WGContractSystem.Prices.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Renames.cs`](WGContractSystem.Renames.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Repairs.cs`](WGContractSystem.Repairs.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Requirements.cs`](WGContractSystem.Requirements.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Responses.cs`](WGContractSystem.Responses.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Roads.cs`](WGContractSystem.Roads.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.RookStanding.cs`](WGContractSystem.RookStanding.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Search.cs`](WGContractSystem.Search.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.SectorStories.cs`](WGContractSystem.SectorStories.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Shops.cs`](WGContractSystem.Shops.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Stages.cs`](WGContractSystem.Stages.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Standing.cs`](WGContractSystem.Standing.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Stations.cs`](WGContractSystem.Stations.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Stories.cs`](WGContractSystem.Stories.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Ui.cs`](WGContractSystem.Ui.cs)
- [`Content.Server/_WG/Contracts/WGContractSystem.Underground.cs`](WGContractSystem.Underground.cs)

### Shared

- [`Content.Shared/_WG/Contracts/WGBlackwireEvents.cs`](../../../Content.Shared/_WG/Contracts/WGBlackwireEvents.cs)
- [`Content.Shared/_WG/Contracts/WGContractAdminMessages.cs`](../../../Content.Shared/_WG/Contracts/WGContractAdminMessages.cs)
- [`Content.Shared/_WG/Contracts/WGContractCallInPrototype.cs`](../../../Content.Shared/_WG/Contracts/WGContractCallInPrototype.cs)
- [`Content.Shared/_WG/Contracts/WGContractCareerPrototype.cs`](../../../Content.Shared/_WG/Contracts/WGContractCareerPrototype.cs)
- [`Content.Shared/_WG/Contracts/WGContractCVars.cs`](../../../Content.Shared/_WG/Contracts/WGContractCVars.cs)
- [`Content.Shared/_WG/Contracts/WGContractDepth.cs`](../../../Content.Shared/_WG/Contracts/WGContractDepth.cs)
- [`Content.Shared/_WG/Contracts/WGContractObjectives.cs`](../../../Content.Shared/_WG/Contracts/WGContractObjectives.cs)
- [`Content.Shared/_WG/Contracts/WGContractPlanet.cs`](../../../Content.Shared/_WG/Contracts/WGContractPlanet.cs)
- [`Content.Shared/_WG/Contracts/WGContractPrototype.cs`](../../../Content.Shared/_WG/Contracts/WGContractPrototype.cs)
- [`Content.Shared/_WG/Contracts/WGContractReceiving.cs`](../../../Content.Shared/_WG/Contracts/WGContractReceiving.cs)
- [`Content.Shared/_WG/Contracts/WGContractStandingPrototype.cs`](../../../Content.Shared/_WG/Contracts/WGContractStandingPrototype.cs)
- [`Content.Shared/_WG/Contracts/WGContractStoryPrototype.cs`](../../../Content.Shared/_WG/Contracts/WGContractStoryPrototype.cs)
- [`Content.Shared/_WG/Contracts/WGContractUi.cs`](../../../Content.Shared/_WG/Contracts/WGContractUi.cs)

### Client

- [`Content.Client/_WG/Contracts/Admin/WGContractAdminClientSystem.cs`](../../../Content.Client/_WG/Contracts/Admin/WGContractAdminClientSystem.cs)
- [`Content.Client/_WG/Contracts/Admin/WGContractAdminWindow.cs`](../../../Content.Client/_WG/Contracts/Admin/WGContractAdminWindow.cs)
- [`Content.Client/_WG/Contracts/ContractsUi.cs`](../../../Content.Client/_WG/Contracts/ContractsUi.cs)
- [`Content.Client/_WG/Contracts/ShipyardConsoleMenu.Contracts.cs`](../../../Content.Client/_WG/Contracts/ShipyardConsoleMenu.Contracts.cs)
- [`Content.Client/_WG/Contracts/WGContractBoardBoundUserInterface.cs`](../../../Content.Client/_WG/Contracts/WGContractBoardBoundUserInterface.cs)
- [`Content.Client/_WG/Contracts/WGContractBoardWindow.cs`](../../../Content.Client/_WG/Contracts/WGContractBoardWindow.cs)
- [`Content.Client/_WG/Contracts/WGContractCoda.cs`](../../../Content.Client/_WG/Contracts/WGContractCoda.cs)
- [`Content.Client/_WG/Contracts/WGContractControls.cs`](../../../Content.Client/_WG/Contracts/WGContractControls.cs)
- [`Content.Client/_WG/Contracts/WGContractFilters.cs`](../../../Content.Client/_WG/Contracts/WGContractFilters.cs)
- [`Content.Client/_WG/Contracts/WGContractFrames.cs`](../../../Content.Client/_WG/Contracts/WGContractFrames.cs)
- [`Content.Client/_WG/Contracts/WGContractInbox.cs`](../../../Content.Client/_WG/Contracts/WGContractInbox.cs)
- [`Content.Client/_WG/Contracts/WGContractLayout.cs`](../../../Content.Client/_WG/Contracts/WGContractLayout.cs)
- [`Content.Client/_WG/Contracts/WGContractMapControl.cs`](../../../Content.Client/_WG/Contracts/WGContractMapControl.cs)
- [`Content.Client/_WG/Contracts/WGContractMapPreviewCommand.cs`](../../../Content.Client/_WG/Contracts/WGContractMapPreviewCommand.cs)
- [`Content.Client/_WG/Contracts/WGContractPanels.cs`](../../../Content.Client/_WG/Contracts/WGContractPanels.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Contracts/ContractAdminLayoutTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Contracts/ContractAdminLayoutTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Contracts/ContractAnchorClearanceTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Contracts/ContractAnchorClearanceTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Contracts/ContractCallInTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Contracts/ContractCallInTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Contracts/ContractCashTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Contracts/ContractCashTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Contracts/ContractDepthTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Contracts/ContractDepthTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Contracts/ContractEscortTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Contracts/ContractEscortTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Contracts/ContractFavourWorthTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Contracts/ContractFavourWorthTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Contracts/ContractFlatpackGoodsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Contracts/ContractFlatpackGoodsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Contracts/ContractFlowTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Contracts/ContractFlowTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Contracts/ContractMapTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Contracts/ContractMapTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Contracts/ContractOperationsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Contracts/ContractOperationsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Contracts/ContractPadsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Contracts/ContractPadsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Contracts/ContractPlanetTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Contracts/ContractPlanetTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Contracts/ContractPrototypeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Contracts/ContractPrototypeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Contracts/ContractPushTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Contracts/ContractPushTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Contracts/ContractReputationTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Contracts/ContractReputationTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Contracts/ContractRewardCeilingTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Contracts/ContractRewardCeilingTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Contracts/ContractRoadSweepTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Contracts/ContractRoadSweepTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Contracts/ContractSignalsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Contracts/ContractSignalsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Contracts/ContractsPdaTabsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Contracts/ContractsPdaTabsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Contracts/ContractStandingTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Contracts/ContractStandingTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Contracts/ContractStasisTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Contracts/ContractStasisTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Contracts/ContractStoryTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Contracts/ContractStoryTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Contracts/ShipDirectionTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Contracts/ShipDirectionTest.cs)

### Unit tests

- [`Content.Tests/_WG/Contracts/WGContractDenRoomTest.cs`](../../../Content.Tests/_WG/Contracts/WGContractDenRoomTest.cs)
- [`Content.Tests/_WG/Contracts/WGContractFiltersTest.cs`](../../../Content.Tests/_WG/Contracts/WGContractFiltersTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Contracts/ai_factions.yml`](../../../Resources/Prototypes/_WG/Contracts/ai_factions.yml)
- [`Resources/Prototypes/_WG/Contracts/careers.yml`](../../../Resources/Prototypes/_WG/Contracts/careers.yml)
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
- [`Resources/Prototypes/_WG/Contracts/Contracts/faction_stories.yml`](../../../Resources/Prototypes/_WG/Contracts/Contracts/faction_stories.yml)
- [`Resources/Prototypes/_WG/Contracts/Contracts/factions.yml`](../../../Resources/Prototypes/_WG/Contracts/Contracts/factions.yml)
- [`Resources/Prototypes/_WG/Contracts/Contracts/first_work.yml`](../../../Resources/Prototypes/_WG/Contracts/Contracts/first_work.yml)
- [`Resources/Prototypes/_WG/Contracts/Contracts/halcyon.yml`](../../../Resources/Prototypes/_WG/Contracts/Contracts/halcyon.yml)
- [`Resources/Prototypes/_WG/Contracts/Contracts/hokkaido.yml`](../../../Resources/Prototypes/_WG/Contracts/Contracts/hokkaido.yml)
- [`Resources/Prototypes/_WG/Contracts/Contracts/mmc.yml`](../../../Resources/Prototypes/_WG/Contracts/Contracts/mmc.yml)
- [`Resources/Prototypes/_WG/Contracts/Contracts/roads.yml`](../../../Resources/Prototypes/_WG/Contracts/Contracts/roads.yml)
- [`Resources/Prototypes/_WG/Contracts/Contracts/sevastopol.yml`](../../../Resources/Prototypes/_WG/Contracts/Contracts/sevastopol.yml)
- [`Resources/Prototypes/_WG/Contracts/Contracts/squadrons.yml`](../../../Resources/Prototypes/_WG/Contracts/Contracts/squadrons.yml)
- [`Resources/Prototypes/_WG/Contracts/Contracts/staged.yml`](../../../Resources/Prototypes/_WG/Contracts/Contracts/staged.yml)
- [`Resources/Prototypes/_WG/Contracts/Contracts/stellar_blessing.yml`](../../../Resources/Prototypes/_WG/Contracts/Contracts/stellar_blessing.yml)
- [`Resources/Prototypes/_WG/Contracts/Contracts/stories.yml`](../../../Resources/Prototypes/_WG/Contracts/Contracts/stories.yml)
- [`Resources/Prototypes/_WG/Contracts/Contracts/viper_group.yml`](../../../Resources/Prototypes/_WG/Contracts/Contracts/viper_group.yml)
- [`Resources/Prototypes/_WG/Contracts/encounters.yml`](../../../Resources/Prototypes/_WG/Contracts/encounters.yml)
- [`Resources/Prototypes/_WG/Contracts/entities.yml`](../../../Resources/Prototypes/_WG/Contracts/entities.yml)
- [`Resources/Prototypes/_WG/Contracts/factions.yml`](../../../Resources/Prototypes/_WG/Contracts/factions.yml)
- [`Resources/Prototypes/_WG/Contracts/favours.yml`](../../../Resources/Prototypes/_WG/Contracts/favours.yml)
- [`Resources/Prototypes/_WG/Contracts/guidebook.yml`](../../../Resources/Prototypes/_WG/Contracts/guidebook.yml)
- [`Resources/Prototypes/_WG/Contracts/shops.yml`](../../../Resources/Prototypes/_WG/Contracts/shops.yml)
- [`Resources/Prototypes/_WG/Contracts/standing.yml`](../../../Resources/Prototypes/_WG/Contracts/standing.yml)
- [`Resources/Prototypes/_WG/Contracts/stories.yml`](../../../Resources/Prototypes/_WG/Contracts/stories.yml)
- [`Resources/Prototypes/_WG/Contracts/story_items.yml`](../../../Resources/Prototypes/_WG/Contracts/story_items.yml)
- [`Resources/Prototypes/_WG/Contracts/tags.yml`](../../../Resources/Prototypes/_WG/Contracts/tags.yml)
- [`Resources/Prototypes/_WG/Contracts/targets.yml`](../../../Resources/Prototypes/_WG/Contracts/targets.yml)
- [`Resources/Prototypes/_WG/Contracts/world_fauna.yml`](../../../Resources/Prototypes/_WG/Contracts/world_fauna.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Contracts/admin.ftl`](../../../Resources/Locale/en-US/_WG/Contracts/admin.ftl)
- [`Resources/Locale/en-US/_WG/Contracts/careers.ftl`](../../../Resources/Locale/en-US/_WG/Contracts/careers.ftl)
- [`Resources/Locale/en-US/_WG/Contracts/caverns.ftl`](../../../Resources/Locale/en-US/_WG/Contracts/caverns.ftl)
- [`Resources/Locale/en-US/_WG/Contracts/content.ftl`](../../../Resources/Locale/en-US/_WG/Contracts/content.ftl)
- [`Resources/Locale/en-US/_WG/Contracts/contracts.ftl`](../../../Resources/Locale/en-US/_WG/Contracts/contracts.ftl)
- [`Resources/Locale/en-US/_WG/Contracts/depth.ftl`](../../../Resources/Locale/en-US/_WG/Contracts/depth.ftl)
- [`Resources/Locale/en-US/_WG/Contracts/faction_stories.ftl`](../../../Resources/Locale/en-US/_WG/Contracts/faction_stories.ftl)
- [`Resources/Locale/en-US/_WG/Contracts/favours.ftl`](../../../Resources/Locale/en-US/_WG/Contracts/favours.ftl)
- [`Resources/Locale/en-US/_WG/Contracts/first_work.ftl`](../../../Resources/Locale/en-US/_WG/Contracts/first_work.ftl)
- [`Resources/Locale/en-US/_WG/Contracts/map.ftl`](../../../Resources/Locale/en-US/_WG/Contracts/map.ftl)
- [`Resources/Locale/en-US/_WG/Contracts/mmc.ftl`](../../../Resources/Locale/en-US/_WG/Contracts/mmc.ftl)
- [`Resources/Locale/en-US/_WG/Contracts/repairs.ftl`](../../../Resources/Locale/en-US/_WG/Contracts/repairs.ftl)
- [`Resources/Locale/en-US/_WG/Contracts/roads.ftl`](../../../Resources/Locale/en-US/_WG/Contracts/roads.ftl)
- [`Resources/Locale/en-US/_WG/Contracts/search.ftl`](../../../Resources/Locale/en-US/_WG/Contracts/search.ftl)
- [`Resources/Locale/en-US/_WG/Contracts/squadrons.ftl`](../../../Resources/Locale/en-US/_WG/Contracts/squadrons.ftl)
- [`Resources/Locale/en-US/_WG/Contracts/staged.ftl`](../../../Resources/Locale/en-US/_WG/Contracts/staged.ftl)
- [`Resources/Locale/en-US/_WG/Contracts/stories.ftl`](../../../Resources/Locale/en-US/_WG/Contracts/stories.ftl)

### Textures

- [`Resources/Textures/_WG/Contracts/Map/aerumna.png`](../../../Resources/Textures/_WG/Contracts/Map/aerumna.png)
- [`Resources/Textures/_WG/Contracts/Map/attributions.yml`](../../../Resources/Textures/_WG/Contracts/Map/attributions.yml)
- [`Resources/Textures/_WG/Contracts/Map/carcinoma.png`](../../../Resources/Textures/_WG/Contracts/Map/carcinoma.png)
- [`Resources/Textures/_WG/Contracts/Map/coda_static.png`](../../../Resources/Textures/_WG/Contracts/Map/coda_static.png)
- [`Resources/Textures/_WG/Contracts/Map/coda_static.png.yml`](../../../Resources/Textures/_WG/Contracts/Map/coda_static.png.yml)
- [`Resources/Textures/_WG/Contracts/Map/fervidus.png`](../../../Resources/Textures/_WG/Contracts/Map/fervidus.png)
- [`Resources/Textures/_WG/Contracts/Map/kyphrus.png`](../../../Resources/Textures/_WG/Contracts/Map/kyphrus.png)
- [`Resources/Textures/_WG/Contracts/Map/merak.png`](../../../Resources/Textures/_WG/Contracts/Map/merak.png)
- [`Resources/Textures/_WG/Contracts/Map/starfield.png`](../../../Resources/Textures/_WG/Contracts/Map/starfield.png)
- [`Resources/Textures/_WG/Contracts/Map/thrascias.png`](../../../Resources/Textures/_WG/Contracts/Map/thrascias.png)
- [`Resources/Textures/_WG/Contracts/Map/verda.png`](../../../Resources/Textures/_WG/Contracts/Map/verda.png)

### Guidebook

- [`Resources/ServerInfo/_WG/Contracts/Guidebook/Contracts.md`](../../../Resources/ServerInfo/_WG/Contracts/Guidebook/Contracts.md)

### Docs

- [`Docs/_WG/Contracts/DESIGN.md`](../../../Docs/_WG/Contracts/DESIGN.md)

## Non-modular edits

- [`Content.Client/_NF/Shipyard/BUI/ShipyardConsoleBoundUserInterface.cs`](../../../Content.Client/_NF/Shipyard/BUI/ShipyardConsoleBoundUserInterface.cs)
  - request the viewer's standing after the window opens
  - standing is private to the buyer
- [`Content.Client/_NF/Shipyard/UI/ShipyardConsoleMenu.xaml.cs`](../../../Content.Client/_NF/Shipyard/UI/ShipyardConsoleMenu.xaml.cs): show Rook's standing requirement
- [`Content.Server.Database/Model.cs`](../../../Content.Server.Database/Model.cs)
  - standing with contractors
  - how far each character is through each story
  - one standing per character and contractor
  - one place in each story per character
  - a character's standing with one contractor of the contract board
  - how many chapters of one contract story a character has finished
- [`Content.Server/_Mono/Shipyard/ShipyardDirectionSystem.cs`](../../_Mono/Shipyard/ShipyardDirectionSystem.cs): the grid they are on, as someone seated has the chair for a parent
- [`Content.Server/_NF/Shipyard/Systems/ShipyardSystem.Consoles.cs`](../../_NF/Shipyard/Systems/ShipyardSystem.Consoles.cs)
- [`Content.Server/Preferences/Managers/ServerPreferencesManager.cs`](../../Preferences/Managers/ServerPreferencesManager.cs)
  - standing and stories follow a renamed character
  - a failed save moves the contract record back to the name the slot keeps
  - a deleted character's record is set aside, not inherited by a namesake
  - a failed deletion moves the contract record back to the character still saved
- [`Resources/Maps/_Mono/Outpost/caelestinus_central.yml`](../../../Resources/Maps/_Mono/Outpost/caelestinus_central.yml): Contract boards with pickup pads at the central plaza and beside each of the six dock arms.
- [`Resources/Maps/_Mono/POI/camelot.yml`](../../../Resources/Maps/_Mono/POI/camelot.yml): USSP contract boards with pickup pads in the public shipyard lobby, in place of two benches, and in the USSP shipyard at dock three, and the Viper Group board in their office hall.
- [`Resources/Maps/_Mono/POI/hokkaido.yml`](../../../Resources/Maps/_Mono/POI/hokkaido.yml): The MMC operations board and its pickup pad at the central junction, in place of a drinks and a snacks machine, and a second pad by the east lounge's machines for errands.
- [`Resources/Maps/_Mono/POI/pdvhelios.yml`](../../../Resources/Maps/_Mono/POI/pdvhelios.yml): PDV faction contract boards with pickup pads in the civilian arm by the west docks and in the cargo bay.
- [`Resources/Maps/_Mono/POI/tsfmc_industry.yml`](../../../Resources/Maps/_Mono/POI/tsfmc_industry.yml): The settlers' council contract board and pickup pad in the east hall, by the market and cargo consoles, and a second pad in the fabrication room for errands.
- [`Resources/Maps/_Mono/POI/tsfmchalcyon.yml`](../../../Resources/Maps/_Mono/POI/tsfmchalcyon.yml): TSF faction contract boards with pickup pads in the arrival hall, by both west public docks and the navy dock hall.
- [`Resources/Prototypes/_Mono/Entities/Objects/Weapons/Guns/Ammunition/Projectiles/12_gauge.yml`](../../../Resources/Prototypes/_Mono/Entities/Objects/Weapons/Guns/Ammunition/Projectiles/12_gauge.yml): ammunition contracts refuse beanbags
- [`Resources/Prototypes/_Mono/Entities/Objects/Weapons/Guns/Ammunition/Projectiles/4_gauge.yml`](../../../Resources/Prototypes/_Mono/Entities/Objects/Weapons/Guns/Ammunition/Projectiles/4_gauge.yml): ammunition contracts refuse beanbags
- [`Resources/Prototypes/_NF/Entities/Clothing/Wallet/base_wallet.yml`](../../../Resources/Prototypes/_NF/Entities/Clothing/Wallet/base_wallet.yml): shop chits, credit notes and loyalty cards go in wallets
- [`Resources/Prototypes/Entities/Objects/Weapons/Guns/Projectiles/projectiles.yml`](../../../Resources/Prototypes/Entities/Objects/Weapons/Guns/Projectiles/projectiles.yml)
  - ammunition contracts refuse practice rounds
  - ammunition contracts refuse rubber rounds

<!-- WOLFGATE-GENERATED END -->
