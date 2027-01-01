# Drydock

Anvilhold Drydock, whose docks take visiting ships though it can't be piloted (`WGVisitorDocks`), is a POI station
(`WGDrydock`, `Resources/Maps/_WG/Drydock/drydock.yml`) that repairs and refits
ships parked in its five berths: North, South, Small North, Small South and the EVA dock's. A pilot either pulls up to a berth console or hails the
dockmaster from their helm (Hailing module) and books a berth. A ship sold with a mobile drydock console also works as one, paying in
materials instead of credits. A `WGDrydockRepairVoucher` on the payer, in hand, a worn slot, a wallet held or worn, or a cyborg's put-away gripper module, pays for one whole
repair at a console that takes credits; it is used up when the work starts and handed back if the job aborts
(`WGDrydockSystem.Vouchers.cs`). `IssueShipVouchers` (used by Reaver bounties) binds one to each helping ship, which it
alone can repair, and skips a ship that still holds an unused one. A helper's ship is the deeded ship their player
owns, or else the one they are aboard, and its owner holds the voucher when they are among the helpers.

Entry points: `WGDrydockSystem` (berths, quotes, payment; `.Job.cs` for jobs and cranes, `.Booking.cs` for the hail
service, bookings and guides, `.Materials.cs` for material bills), `WGShipRefitSystem` and `WGPartRefitSystem` (refit
tiers), and the client `WGDrydockCraneVisualSystem` (crane animation and rig) and `WGDrydockConsoleWindow` (the
console deck).

A repair credit card (`WGDrydockRepairCredit`, `WGRepairCreditComponent`, `WGDrydockSystem.Credit.cs`) holds thalers of
repairs to one ship, which a finished ship combat contract gives in place of its cash (Contracts module). A whole-repair
voucher is used before it. A repair takes what it costs off every card the payer carries for that ship, wallets included, and the rest from
their bank, and what is left stays on the card. Work skipped or cut short gives back each share where it came from: the
cash to the bank, the credit to a card. It isn't a voucher, so a card without a value and a ship is worth nothing; a copy
saved apart from its ship has no ship. Deposit boxes refuse it. Booking a repair counts the vouchers and credit the caller
carries.

## Berths and cranes

A berth is the set of cranes linked to a `WGComputerDrydock` with a multitool, from its sender port to their receiver
ports (`ports.yml`). A crane serves one console, so linking it elsewhere moves it. The work area is the union of the
cranes' reach, starting `BerthGap` tiles down each arm, and ships approach from the arms' direction. The ship in a
berth is the one with the most tiles in its area, so a hull bigger than the berth still counts; a booked ship has to
come in until the centre of its bounds is in the area.

Cranes come in three sizes, `WGDrydockCrane` (36-tile arm), `WGDrydockCraneLarge` (60) and `WGDrydockCraneHuge` (80,
the station's), each with a `Mirrored` variant. They are 2x2 HV machines whose speed scales with the power they get.
Below 25% a crane stalls. A job starts on the cranes that have at least half their power and leaves the others parked; it
needs one. A job whose cranes all stay stalled for `powerAbortTime` (60 s) aborts and refunds its unfinished work.

Each arm lane is scanned every 2 s, gap included. A solid entity there (walls, windows, machines; not cables, pipes
or decals) blocks the crane: it takes no work, and stalls its slot if it blocks mid-job. The boom also stops short of
a solid entity on its row, so items beyond it are out of reach.

## Bookings and jobs

The dockmaster, Hammer Ironstrike (`WGDrydockDockmaster`, a dwarf with HailResponder), mans
`WGComputerDrydockTraffic` and answers hails. His booking window is a per-caller hail service (`WGDrydockOperator`),
which can sit on a console instead, as on the Lupercal's dockmaster's desk, so it stays when he is gone.
A booking and a job keep the character who pays, not only the body, since an AI core can change hands and a player can
go on as someone else: with another player or character in the body a booking lapses, and a refund goes to the character
who paid. A refund is lost if that character is gone, its player is offline or deposits are off. While the bank is saving
a V.NET payment of that player it takes no deposit, so the refund waits and is tried again every second. The job's
closing message counts only what is paid, and names what waits or is lost.

A booking takes the smallest free berth that fits the ship, for 5 minutes, and gives the ship a guide frame and
approach lights (`WGDrydockGuideComponent`, drawn by `WGDrydockGuideOverlay`). Work starts once the ship has held
still in the berth for 2 s and is paid then; a booking that lapses or is cancelled costs nothing. Walk-in consoles
sell work on the ship in their berth directly, and their berth lights button shows the same guide for
`BerthLightsTime` seconds.

A job restores missing hull tiles and entities and heals damage, from the ship's repair snapshot
(`ShipRepairDataComponent`). A machine of the ship's own lying unbolted on its floor is moved back to its place with all
it holds and bolted down, for the labor alone (`WGDrydockSystem.Loose.cs`); damage on it is healed in the same
job, once it is back in its place. One being pulled, carried, in a container or with someone strapped to it is left. One
that is gone or can't be put back by the time its crane is done is refunded, not rebuilt. Cranes take the nearest item and skip any they can't reach within 10 s, refunding it. At
full power a repair takes at most 6 minutes (`maxDuration`) and a refit 2 (`maxRefitDuration`), crane deploy and
travel included; longer work is sped up to fit, and lost power adds the time it costs. When a job ends, the console
announces it at the console and to a payer elsewhere; it can also use a radio channel (`noticeChannel`), which no
console sets. A rebuilt gun mounts on its hardpoint and rejoins the ship's fire control at the next hardpoint
refresh, within a minute. A part whose spot now holds something else, such as a gun swapped onto its hardpoint, isn't
rebuilt or charged, the same check the ship repair tool makes. A machine frame left where a snapshot machine stood (a
thruster broken down to its frame, or a machine whose board or parts were taken out) doesn't count: the job deletes the
frame, with whatever is in it, and rebuilds the machine. Frames of every size count; a frame on the spot of anything
that isn't a machine, such as a pipe, still blocks it.

## Pricing

A credit console also offers Clean Drift when the berthed hull has soaked up Drift in the Coda (Lattice module): it
scrubs it at once for `cleanDriftPrice` a point (150 thlr), no cranes needed.

A hull tile costs 120 cr. Rebuilding an entity costs 60 cr labor plus the more of twice its estimated price and 35% of
its construction materials' value (`WGDrydockSystem.Construction.cs`), so a plastitanium wall, priced low but built
from four 600 cr sheets, comes to about 960 cr. A machine's construction materials include its board's sheets, and a
structure with no recipe can have a build-cost graph in `construction.yml`, as the Z-pinch reactor and IRE controller
do; IRE shielding's cost is an edge on its own graph. Healing
costs the rebuild price times the share of health lost. Work is capped at 50% of the ship's shipyard price
(`VesselComponent`), or 40% of its full rebuild price for ships not bought at one. A fee of 2.5% of that value (at least 1,500 cr) comes on top and is never refunded.

## Recording a fit

A repair rebuilds what the ship's snapshot holds, which is the ship as it was bought. Record current fit, at a berth
console or terminal that takes credits, takes the snapshot again as the ship stands (`WGDrydockSystem.Record.cs`). The
ship has to be berthed, still and undamaged, and a ship with a deed has to be recorded by whoever carries it or is
registered as the owner (`WGShipAccessSystem.IsOwner`), not by a namesake. The first press quotes
the price and lists what would change; a second within 30 s pays it, if the price is still the same.

Rebuilding is much cheaper than buying: the ship repair tool rebuilds a 30,000 thlr gun for about 100 charges, a repair
is capped at half the ship's price, and a part with no listed price costs 60. So an added part pays its cover price
when it is recorded, and that buys one rebuild (`WgOnce` on its snapshot entry), after which it is off the record until
it is recorded again. The rebuilt part keeps its place (`WGPaidRebuildComponent`), so parts of the ship it overlaps can
still be rebuilt. The cover price (`CoverPrice`) is 60 thlr plus the largest of twice its listed price, its
construction materials in full and its dearest flatpack, vending price included. An ore magnet comes to 10,060 and a
Parasol to 30,060. Parts already on the record stay on it for nothing, and moving or turning one costs only the fee to record. An added tile costs
the tile price, and only flooring the ship's record already has, or plating, is taken. On top comes the repair fee.
Commanded ships' price rules don't apply.

Vending machines, filled storage and parts with nothing to price them by, such as fission reactors and gravity
generators, can't be covered. Cable can, at 60.

## Refits

A ship owns refits (`WGShipRefitsComponent`, saved with it): a tier of a refit line (`wgShipRefit`, `refits.yml`) and
the units it paid for there. A line's `effect` is its kind, and a server system implements each kind by handling its
survey, prospect and apply events (`WGShipRefitEffect`); `WGShipRefitSystem` holds ownership and pricing. New kinds,
such as action modules or armor, are a new effect and its system. The thruster, gyroscope and power lines are
`WGPartRatingRefit` (`WGPartRefitSystem`): each tier swaps the line's machine parts for higher-rated stock parts, priced
per part: 1,000 cr for Mk II, 4,000 for Mk III and 10,000 for Mk IV.

The atmospheric thruster line is `WGLandingThrusterRefit` (`WGLandingThrusterRefitSystem`): one tier that converts
every linear thruster the way a landing thruster kit does (Planets module), at 800 cr per thruster. A converted
thruster keeps full thrust and its normal power draw below orbit, where an unconverted one gives half thrust for
three times the power, so a fully converted ship hovers on the power it already flies on. It keeps the thruster's
parts, so it stacks with the thruster line. A single-tier line can name its tier with `mark` (the keys' "to Mk II")
and `lamp` (the lamp's numeral).

Fixed and mobile drydocks offer two single-tier plating upgrades (`WGHullPlatingRefit`, `WGHullPlatingRefitSystem`).
Reinforced walls replace solid walls at 1,000 cr per wall to keep recovered plasteel from undercutting cargo.
Durasteel plating requires existing plastitanium walls. The reinforced-to-plastitanium refit (`WGRefitPlastitanium`)
is still defined in `refits.yml` but disabled in `consoles.yml`.

Either upgrade can be bought for the whole ship or for its front, back, left or right as seen from the helm
(`WGRefitSideOrder`, `WGDrydockSystem.Sides.cs`): the hull is cut corner to corner, so each wall is on one side, and a
side costs what its walls cost. The order travels as a refit id, `<line>@<side>`. A ship doesn't own a plating line
(`WGShipRefitEffect.Owned`): the line reads the walls as they stand, so sides can be bought one after another and
repairs never plate a wall on their own.

Durasteel plating replaces every
plastitanium wall in place with its durasteel wall (ShipArmor module), at 1,000 cr per wall, or 15 plasteel and 5
plastitanium units per wall at a mobile drydock (about 20 plastitanium sheets for a Luda). It is the only way to get durasteel. Each swap is recorded in the
ship's repair snapshot, so the ship repair tool and drydock repairs rebuild durasteel, with no refit charge.

Any other refit buys the next tier any unit falls short of, for every unit of the line, and is recorded once its job
finishes. If the cranes skipped something, the ship owns the highest tier every unit reaches, never less than it owned
before.

Clicking a mark lamp on the console picks a higher tier instead: the cost line and the key follow the pick, and the job
takes every unit straight to it, paying each tier's step on the way. At a mobile drydock, a stock part of the picked tier
taken from the parts silo covers its unit's materials for every step. A pick is dropped when another ship takes the berth.
The console state lists each buyable tier's price, bill and parts (`WGDrydockUpgradeEntry.Steps`), and for a plating line
each tier's walls, price and bill by side (`WGDrydockRefitStep.Sides`). The upgrade message and a booking carry the tier
beside the refit id or side order, 0 meaning the next.

A repair brings each owned line back to tier, rebuilt machines included: units the ship paid
for cost `refitRepairShare` (20%) of their tiers, and units past that coverage, such as machines added later, pay in
full. Refit costs sit outside the repair cap. The ship repair tool rebuilds machines stock.

Admins can bring any ship's refit line to a tier, free, with `shiprefit <grid | here> <refit> <tier>` (ShipAdmin), the
console form of Shipmaster's refit.

## Ship modules

Every drydock that sells refits also fits ship modules (ShipModules module) into a ship's three module slots
(`WGDrydockSystem.Modules.cs`). The refits panel ends in a Ship modules row with a key per slot, showing what is
fitted; a slot's key opens a drawer beside the column that lists every `wgShipModule` with its icon, name,
description and price, and a key to fit it to that slot. A fitting is a refit-kind crane job worked at the ship's
helm: its work order travels the console, terminal and booking paths as a refit id built by `WGShipModuleFitting`
(`wg-module:<slot>:<module>`), it is priced at the module's `price` (or billed its `materials` at a mobile drydock)
times the yard's service price, and the module goes in when the item is done. A slot must be empty to be fitted, and a
ship carries one module of each kind. The drawer's free Empty slot key, at a berth console or terminal
only, takes a module out at once; on a ship with a deed, only the deed holder may.

## Console

The console window is an instrument deck in the cockpit style (CombatConsole's instrument kit). A live berth plot
(`WGDrydockBerthPlot`) draws the bay, the station around it, the ship's hull, the work left on it (missing hull red,
missing parts as red diamonds, damage amber) and each crane as the client animates it. A ship outside the plot gets
an edge pointer with its range. Open consoles refresh once a second.

## Terminal

The drydock terminal (`WGComputerDrydockTerminal`, `WGDrydockSystem.Terminal.cs`) works every berth console
multitool-linked to it on its own grid (`WGDrydockBerthSender` to `WGDrydockBerthReceiver`, range 100) from one
seat. Its window lists the berths with their ship and what they are doing; Open shows a berth's own console window,
whose buttons send the console's messages stamped with the berth (`WGDrydockBerthMessage.Berth`). The terminal hands
each message to that console's own handler, so the work, its price and its payer are as at the console, and several
berths can work at once.

A berth can be locked (`WGDrydockConsoleComponent.Locked`): its console refuses walk-in work and berth lights, says
so on its screen, and dockmaster bookings pass it over (bookings already held are kept, and stay in the caller's
booking window with any job running, to be watched and cancelled). Only a linked terminal works
it. Aboard a commanded ship (ShipCommand) officers and up work the terminal and lock berths, and whoever configures
the ship sets the drydock price, which is the ship's `drydock` price rule (everyone, drydock work, x0 to x10);
elsewhere anyone works it and active admins lock berths. Lock changes are admin-logged. An open terminal refreshes when a
berth, the price rule, or a viewer's standing or prices change.

## Chop-Shop

Blackanvil Chop-Shop (`WGChopShop`, `Resources/Maps/_WG/Drydock/chopshop.yml`) is an illegal drydock on Anvilhold's
layout, farther out (11 to 13 km). Its berth consoles (`WGComputerChopShop`, `chopshop.yml`) only break ships: they
refuse repairs and refits, and nobody there books berths, so it's walk-in only. Its fence, Kord Blackanvil
(`WGDrydockFence`), answers hails and explains the rules.

A chop-shop console (`WGDrydockChopShopComponent`, `WGDrydockSystem.ChopShop.cs`) pays in thalers, not materials, and
stores nothing in its cranes. When a break starts it fixes the payout at `valueShare` (80%) of the ship's value: its
shipyard price, from the ship's `VesselComponent` or its vessel station, else what the grid appraises at. Each tile
lifted prints its share by the console, weighted by its work time (what was stripped off it), onto the stack already
lying there; the last tile of the hull prints whatever is left. An abort or a destroyed console keeps what was printed
and pays no more. The console shows the payout before the break. The payout covers the fittings too, so a chop shop
hands out no stripped boards, parts or guns.

A faction's ship (its `CompanyComponent`, from the voucher or the buyer's ID) can't be broken by a member of that
faction, at a chop shop or a mobile drydock, so a faction can't strip its own hulls for their plastitanium
(`FactionBreakRefusal`). Its navy, civilian arm and high command count as one faction (`WGCompanyFamily`). The player a
voucher ship is registered to can't break it either, whatever their company. Other factions and factionless breakers can
break it, as with any captured ship.

Breaking lawful property puts a warrant (`warrantReward`, 15,000) on the breaker, posted on the bounty board's warrant
list (`WGShipbreakerWarrantSystem`). Lawful property is a ship registered to another player (`ShipOwnershipComponent`; an unregistered deed goes by
the owner's name), or a live
encounter ship whose faction isn't in `outlawFactions` (pirates, the ADS, the Reavers) and isn't a derelict. A ship
freed from its encounter with its deed is anyone's. Each further lawful break adds its reward to the same warrant.
When the breaker dies, the players who hurt them in person share it equally; if none did, it stands, and it comes off
the board unpaid if their body is deleted. A warrant posted while the board was down is posted on the next break.

## Mobile drydock

`WGComputerMobileDrydock` (board `WGComputerMobileDrydockCircuitboard`) and `WGMobileDrydockCrane` (board
`WGMobileDrydockCraneMachineCircuitboard`, MV power, at stock parts a 26-tile berth starting 3 tiles past the machine, 13 tiles
across). The console board can't be printed: a mobile drydock console comes with the ship that carries one, bonded to
that hull (HullBond module). The crane board prints at the circuit imprinter after Shuttlecraft research, so such a ship
can add cranes; a new crane bonds to the first hull it is bolted to. The crane builds in a 2x2 machine
frame, from 20 steel, 10 plasteel, 10 MV cable, 4 motors and 4 armor plates on top of its parts, and can be pulled
while unbolted. To mirror a mobile crane, unbolt it,
open its panel and cut with wirecutters for 2 s (`WGDrydockCraneMirrorSystem`). It works walk-in only and never on its
own grid.

The mobile console charges no fee and pays in materials (`WGDrydockMaterialPaymentComponent`), from its cranes' own
storage or their linked material silo, with no work cap (`capFraction` 0). A wall (the `Wall` tag) or hull tile bills
`structureRepairFactor` (1.3) times what breaking it pays: 2.6% of the wall's construction materials, 3 steel units
a tile. Anything else bills `repairShare` (100%) of its construction materials, a heal that times the share of health
lost, a refit its tier's `materials`, and work with no construction materials, such as a gun, its price times `rates`.
Refunds go back into the job's first crane. A repair short of materials does what the stock covers, in work order; once a tile
is left out, so are the parts. A refit is all or nothing.

A mobile crane also links a parts silo and a chemical silo (Lathe module), from the silo's window like a lathe, and
parts silos then take any machine part and machine or computer board (`parts` on its `FabricationSiloClient`). A refit unit billed in full takes the
stock part it installs from the parts silo, if there is one, instead of its tier materials
(`WGDrydockSystem.Supplies.cs`). Only that exact prototype counts, so trade goods that are machine parts, such as
`CapacitorEconomy2`, are never spent. Units restored at the repair share pay in materials, so a spare part isn't spent
on a 20% bill. Unfinished work's parts go back to the silo, or onto the nearest free floor beside the crane, never past a wall. The console
lists everything the parts silos hold and the chemicals in the chemical silos; nothing uses chemicals yet. Bills (the
repair quote, the salvage preview and each refit's cost) list one row per material, red where the cranes hold too
little.

Bolting down a mobile crane or console links it to the only unlinked partner on the same ship
(`WGDrydockAutoLinkSystem`). With no such partner, or more than one, it waits for a multitool, which always works.

### Hull breaking

Over the salvage bill the console says whose ship it is (a player, a player company, a faction by name or nobody) and
when a player was last aboard, noted every 5 seconds while someone is (`WGDrydockSystem.Visits.cs`).

A mobile console also breaks up the ship in its berth for materials (`WGDrydockSystem.Break.cs`), behind a confirm on
its Break hull key. Anything but a station can be broken: outposts and POIs (station members with no `ShuttleDeed` whose
station isn't a vessel's, as `ExtraShuttleInformation` marks it) and the drydock's own grid are refused, and so is a
grid with an indestructible wall, window or door, such as a vault or monolith fragment. The console says why in place
of the salvage bill, wrapped under the readout. Bluespace event grids (VGroids, UIVs) and the pieces split off them are
refused too while they have no deed, so event loot stays with the event; an event rule carrying
`WGBreakableEventGrids`, such as the scrap derelicts of `BluespaceSalvage`, doesn't mark its grids, so they break up. Player ships, admin-spawned ships with or without an owner and
encounter ships are fair game. Breaking a crewed
ship is an attack on it, reported on start and with every tile through `WGCrewAlertSystem.ReportBreaking`, so its
crew, escorts and allies respond. The attack is blamed on the breaker's vessel, the console's own grid when that is a
ship, else the nearest ship registered to the breaker's player, else the ship on their ID's deed, and on the breaker in
person, whom those crews turn hostile to. Nobody aboard stops the job.

The hull is peeled tile by tile from its edges inward: each crane takes the nearest tile it reaches that has an open
side and whose loss leaves the hull in one piece, so the grid never splits. Tiles out of reach are skipped, and only
tiles that are the last link between parts out of reach are left with them. A hull being broken only has to overlap
the berth, since peeling moves its centre. A crane strips everything anchored on the tile, 0.45 s per repairable entity plus 0.1 s for the tile,
divided by crane speed and capped at 10 minutes (`maxBreakDuration`), so a Caracara is about 3 crane-minutes of work. Signs, wall lockers and buttons
hung on the tile go with it, and a wall locker's contents drift off. People and loose things drift off as their tiles
go, mobs are taken out of stripped containers, and anything still aboard is set adrift before the last tile, which
takes the grid with it.

Each finished tile credits the slot's crane silo or crane (`breakDefaultYield`, `breakYield` and `breakTileYield` on
the payment component): 50% of the materials in the parts it strips (5% of plastitanium and composite), 2% of a
wall's (`structureYield`), and per tile 2 steel and 2 scrap chunks (`breakTileSalvage`). An abort pays nothing more.

A stripped machine's board and parts, and a computer's board, go to the crane's parts silo, or onto the nearest free
floor beside the crane when the silo doesn't take them; its board's sheets are paid in the yield. Guns on hardpoints
come off whole as a `WGSalvagedFlatpack`, put
in the parts silo or left at the crane the same way. It unpacks at half the damage that would destroy the gun and sells
for a quarter of its price. The unpacked gun carries a `WGBargainComponent` for the rest, so it resells for no more than
its flatpack would have; repairs still go by its full price.

The hull keeps its repair snapshot, so a repair can rebuild what was broken. An encounter leaves a hull alone for 5
minutes after its last broken tile (`WGHulkComponent`).

### Crane upgrades

A mobile crane takes machine part upgrades (`WGDrydockCraneUpgradesComponent`, applied in `WGDrydockSystem.Upgrades.cs`
on `RefreshPartsEvent`). Each part type sets one axis by its tier, as the drydock refits count them (Mk I stock, Mk II at
rating 3, Mk III at 4, Mk IV at 6): manipulators set speed, matter bins set reach and capacitors trim the draw. Speed
scales crane travel and work time and adds to power; a crane at half power still works at half its upgraded speed.

| Tier | Speed | Berth (length x width) | Speed and reach draw | Capacitor | Full set |
|---|---|---|---|---|---|
| Mk I | 1x | 26 x 13 | 1x each | 1x | 6 kW |
| Mk II | 1.5x | 34 x 17 | 1.9x each | 0.9x | 19.5 kW |
| Mk III | 2.25x | 44 x 21 | 3.1x each | 0.85x | 49 kW |
| Mk IV | 3x | 60 x 26 | 5x each | 0.8x | 120 kW |

The draw is pegged to ship generation. Small ships run one Super PACMAN (30 kW) and medium ships two PACMANs, a
CR-Pinch or a one-core AME (60 to 120 kW), so a pair of Mk II cranes browns out a small ship and a Mk III pair strains
most medium ones. A Mk IV pair (240 kW) needs a two-core AME or better and a second substation, since a substation passes
150 kW; a Mk IV crane without its Mk IV capacitor draws that much on its own. Mixed parts only pay for the axes upgraded:
Mk IV manipulators on stock bins draw 30 kW.

On a commanded ship (ShipCommand), repairs, refits and drift cleaning cost what its price rules say
(`WGShipServiceSystem.Quote`, the Drydock service): a free job charges nothing, a booking checks the quoted price,
refunds of unfinished items are scaled by the share paid (`WGDrydockJobComponent.RefundScale`), and each paid or
free start is recorded as service use. Elsewhere the quote is the usual price. The console's shared state carries the
usual prices, and each viewer is sent their own (`WGDrydockQuoteMessage`); a terminal's rows and a dockmaster's booking
window are built per viewer and carry theirs in the state (`WGDrydockConsoleState.Quote`). A chop shop values a ship
bought at a bargain less its discount, as a shipyard does.

A ship bought with a voucher breaks for `voucherShare` (40%) of what its voucher's materials are worth, if that is less
than its usual share, whoever breaks it (`WGDrydockSystem.VoucherShips.cs`). A voucher good for several ships counts a
share of its cost for each, the cheapest printed voucher for the ship counts, and a ship no lathe prints a voucher for
pays nothing. The share stays under half, because a faction can move plastitanium into its stock by buying and reselling
it at a loss of half its value. A mobile drydock pays in materials from the parts themselves and has no such rule.

A ship that breaks up has one payout between its hull and its pieces, divided by their tiles at each split
(`WGChopShareComponent`, `WGDrydockSystem.ChopShares.cs`). Tiles shot off a hull don't lower its pay, and a piece that is
destroyed or joined back on gives its share back to the hull, as does every piece once a drydock finishes repairing the
hull. Pieces of a voucher ship, and of a hull a chop shop has started on, get none of it, and the hull keeps it all. Two
berths breaking one hull print out of the same payout.

What chop shops paid for a ship or its pieces comes off what a shipyard pays for the rest of it (`WGLessBroken`), and a
sold ship's pieces have nothing left to claim. A ship off a used lot breaks for its share of the lot's price at most
(`WGChopShareComponent.LotPrice`), whatever it was bought with before.

A console that charges materials also shows a credit estimate for the same repair ("Repair estimate") and for each
refit tier ("Refit estimate"), as a reference (#1291). The figure is what Anvilhold would charge, but the UI doesn't
name it. `WGDrydockSystem.Anvilhold.cs` prices the work with an Anvilhold berth
console's own settings (a credits console on the unbreakable drydock station) and the yard's live service price, and
keeps each ship's quote for 10 s while its damage stays the same. With no Anvilhold in the sector the line is hidden.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Drydock/WGBluespaceEventGridComponent.cs`](WGBluespaceEventGridComponent.cs)
- [`Content.Server/_WG/Drydock/WGBreakableEventGridsComponent.cs`](WGBreakableEventGridsComponent.cs)
- [`Content.Server/_WG/Drydock/WGChopShareComponent.cs`](WGChopShareComponent.cs)
- [`Content.Server/_WG/Drydock/WGDrydockAutoLinkSystem.cs`](WGDrydockAutoLinkSystem.cs)
- [`Content.Server/_WG/Drydock/WGDrydockBerth.cs`](WGDrydockBerth.cs)
- [`Content.Server/_WG/Drydock/WGDrydockBookingComponent.cs`](WGDrydockBookingComponent.cs)
- [`Content.Server/_WG/Drydock/WGDrydockChopShopComponent.cs`](WGDrydockChopShopComponent.cs)
- [`Content.Server/_WG/Drydock/WGDrydockCraneUpgradesComponent.cs`](WGDrydockCraneUpgradesComponent.cs)
- [`Content.Server/_WG/Drydock/WGDrydockJobComponent.cs`](WGDrydockJobComponent.cs)
- [`Content.Server/_WG/Drydock/WGDrydockRepairVoucherComponent.cs`](WGDrydockRepairVoucherComponent.cs)
- [`Content.Server/_WG/Drydock/WGDrydockSystem.Anvilhold.cs`](WGDrydockSystem.Anvilhold.cs)
- [`Content.Server/_WG/Drydock/WGDrydockSystem.BerthLights.cs`](WGDrydockSystem.BerthLights.cs)
- [`Content.Server/_WG/Drydock/WGDrydockSystem.Blockers.cs`](WGDrydockSystem.Blockers.cs)
- [`Content.Server/_WG/Drydock/WGDrydockSystem.Booking.cs`](WGDrydockSystem.Booking.cs)
- [`Content.Server/_WG/Drydock/WGDrydockSystem.Break.cs`](WGDrydockSystem.Break.cs)
- [`Content.Server/_WG/Drydock/WGDrydockSystem.ChopShares.cs`](WGDrydockSystem.ChopShares.cs)
- [`Content.Server/_WG/Drydock/WGDrydockSystem.ChopShop.cs`](WGDrydockSystem.ChopShop.cs)
- [`Content.Server/_WG/Drydock/WGDrydockSystem.Construction.cs`](WGDrydockSystem.Construction.cs)
- [`Content.Server/_WG/Drydock/WGDrydockSystem.Credit.cs`](WGDrydockSystem.Credit.cs)
- [`Content.Server/_WG/Drydock/WGDrydockSystem.cs`](WGDrydockSystem.cs)
- [`Content.Server/_WG/Drydock/WGDrydockSystem.Job.cs`](WGDrydockSystem.Job.cs)
- [`Content.Server/_WG/Drydock/WGDrydockSystem.Linking.cs`](WGDrydockSystem.Linking.cs)
- [`Content.Server/_WG/Drydock/WGDrydockSystem.Loose.cs`](WGDrydockSystem.Loose.cs)
- [`Content.Server/_WG/Drydock/WGDrydockSystem.Materials.cs`](WGDrydockSystem.Materials.cs)
- [`Content.Server/_WG/Drydock/WGDrydockSystem.Modules.cs`](WGDrydockSystem.Modules.cs)
- [`Content.Server/_WG/Drydock/WGDrydockSystem.Payer.cs`](WGDrydockSystem.Payer.cs)
- [`Content.Server/_WG/Drydock/WGDrydockSystem.Record.cs`](WGDrydockSystem.Record.cs)
- [`Content.Server/_WG/Drydock/WGDrydockSystem.Refits.cs`](WGDrydockSystem.Refits.cs)
- [`Content.Server/_WG/Drydock/WGDrydockSystem.Sides.cs`](WGDrydockSystem.Sides.cs)
- [`Content.Server/_WG/Drydock/WGDrydockSystem.Supplies.cs`](WGDrydockSystem.Supplies.cs)
- [`Content.Server/_WG/Drydock/WGDrydockSystem.Terminal.cs`](WGDrydockSystem.Terminal.cs)
- [`Content.Server/_WG/Drydock/WGDrydockSystem.Upgrades.cs`](WGDrydockSystem.Upgrades.cs)
- [`Content.Server/_WG/Drydock/WGDrydockSystem.Visits.cs`](WGDrydockSystem.Visits.cs)
- [`Content.Server/_WG/Drydock/WGDrydockSystem.Vouchers.cs`](WGDrydockSystem.Vouchers.cs)
- [`Content.Server/_WG/Drydock/WGDrydockSystem.VoucherShips.cs`](WGDrydockSystem.VoucherShips.cs)
- [`Content.Server/_WG/Drydock/WGDrydockSystem.WallMounts.cs`](WGDrydockSystem.WallMounts.cs)
- [`Content.Server/_WG/Drydock/WGDrydockUnbreakableComponent.cs`](WGDrydockUnbreakableComponent.cs)
- [`Content.Server/_WG/Drydock/WGDrydockWorkItem.cs`](WGDrydockWorkItem.cs)
- [`Content.Server/_WG/Drydock/WGHulkComponent.cs`](WGHulkComponent.cs)
- [`Content.Server/_WG/Drydock/WGHullPlatingRefitSystem.cs`](WGHullPlatingRefitSystem.cs)
- [`Content.Server/_WG/Drydock/WGLandingThrusterRefitSystem.cs`](WGLandingThrusterRefitSystem.cs)
- [`Content.Server/_WG/Drydock/WGPartRefitSystem.cs`](WGPartRefitSystem.cs)
- [`Content.Server/_WG/Drydock/WGRepairCreditComponent.cs`](WGRepairCreditComponent.cs)
- [`Content.Server/_WG/Drydock/WGSalvagedHardwareComponent.cs`](WGSalvagedHardwareComponent.cs)
- [`Content.Server/_WG/Drydock/WGShipbreakerWarrantComponent.cs`](WGShipbreakerWarrantComponent.cs)
- [`Content.Server/_WG/Drydock/WGShipbreakerWarrantSystem.cs`](WGShipbreakerWarrantSystem.cs)
- [`Content.Server/_WG/Drydock/WGShipRefitsComponent.cs`](WGShipRefitsComponent.cs)
- [`Content.Server/_WG/Drydock/WGShipRefitSystem.cs`](WGShipRefitSystem.cs)
- [`Content.Server/_WG/Drydock/WGShipVisitedComponent.cs`](WGShipVisitedComponent.cs)
- [`Content.Server/_WG/Drydock/WGVisitorDocksComponent.cs`](WGVisitorDocksComponent.cs)

### Shared

- [`Content.Shared/_WG/Drydock/SharedFlatpackSystem.Salvage.cs`](../../../Content.Shared/_WG/Drydock/SharedFlatpackSystem.Salvage.cs)
- [`Content.Shared/_WG/Drydock/WGDrydockConsoleComponent.cs`](../../../Content.Shared/_WG/Drydock/WGDrydockConsoleComponent.cs)
- [`Content.Shared/_WG/Drydock/WGDrydockConsoleUi.cs`](../../../Content.Shared/_WG/Drydock/WGDrydockConsoleUi.cs)
- [`Content.Shared/_WG/Drydock/WGDrydockCraneComponent.cs`](../../../Content.Shared/_WG/Drydock/WGDrydockCraneComponent.cs)
- [`Content.Shared/_WG/Drydock/WGDrydockCraneExamineSystem.cs`](../../../Content.Shared/_WG/Drydock/WGDrydockCraneExamineSystem.cs)
- [`Content.Shared/_WG/Drydock/WGDrydockCraneMirrorDoAfterEvent.cs`](../../../Content.Shared/_WG/Drydock/WGDrydockCraneMirrorDoAfterEvent.cs)
- [`Content.Shared/_WG/Drydock/WGDrydockCraneMirrorSystem.cs`](../../../Content.Shared/_WG/Drydock/WGDrydockCraneMirrorSystem.cs)
- [`Content.Shared/_WG/Drydock/WGDrydockGuideComponent.cs`](../../../Content.Shared/_WG/Drydock/WGDrydockGuideComponent.cs)
- [`Content.Shared/_WG/Drydock/WGDrydockMaterialPaymentComponent.cs`](../../../Content.Shared/_WG/Drydock/WGDrydockMaterialPaymentComponent.cs)
- [`Content.Shared/_WG/Drydock/WGDrydockOperatorComponent.cs`](../../../Content.Shared/_WG/Drydock/WGDrydockOperatorComponent.cs)
- [`Content.Shared/_WG/Drydock/WGDrydockTerminalComponent.cs`](../../../Content.Shared/_WG/Drydock/WGDrydockTerminalComponent.cs)
- [`Content.Shared/_WG/Drydock/WGDrydockTerminalUi.cs`](../../../Content.Shared/_WG/Drydock/WGDrydockTerminalUi.cs)
- [`Content.Shared/_WG/Drydock/WGFlatpackUnpackedEvent.cs`](../../../Content.Shared/_WG/Drydock/WGFlatpackUnpackedEvent.cs)
- [`Content.Shared/_WG/Drydock/WGHullPlatingRefit.cs`](../../../Content.Shared/_WG/Drydock/WGHullPlatingRefit.cs)
- [`Content.Shared/_WG/Drydock/WGLandingThrusterRefit.cs`](../../../Content.Shared/_WG/Drydock/WGLandingThrusterRefit.cs)
- [`Content.Shared/_WG/Drydock/WGPartRatingRefit.cs`](../../../Content.Shared/_WG/Drydock/WGPartRatingRefit.cs)
- [`Content.Shared/_WG/Drydock/WGRefitSide.cs`](../../../Content.Shared/_WG/Drydock/WGRefitSide.cs)
- [`Content.Shared/_WG/Drydock/WGShipRefitEffect.cs`](../../../Content.Shared/_WG/Drydock/WGShipRefitEffect.cs)
- [`Content.Shared/_WG/Drydock/WGShipRefitPrototype.cs`](../../../Content.Shared/_WG/Drydock/WGShipRefitPrototype.cs)

### Client

- [`Content.Client/_WG/Drydock/WGDrydockBerthPlot.cs`](../../../Content.Client/_WG/Drydock/WGDrydockBerthPlot.cs)
- [`Content.Client/_WG/Drydock/WGDrydockConsoleBoundUserInterface.cs`](../../../Content.Client/_WG/Drydock/WGDrydockConsoleBoundUserInterface.cs)
- [`Content.Client/_WG/Drydock/WGDrydockConsoleWindow.Modules.cs`](../../../Content.Client/_WG/Drydock/WGDrydockConsoleWindow.Modules.cs)
- [`Content.Client/_WG/Drydock/WGDrydockConsoleWindow.Sides.cs`](../../../Content.Client/_WG/Drydock/WGDrydockConsoleWindow.Sides.cs)
- [`Content.Client/_WG/Drydock/WGDrydockConsoleWindow.xaml`](../../../Content.Client/_WG/Drydock/WGDrydockConsoleWindow.xaml)
- [`Content.Client/_WG/Drydock/WGDrydockConsoleWindow.xaml.cs`](../../../Content.Client/_WG/Drydock/WGDrydockConsoleWindow.xaml.cs)
- [`Content.Client/_WG/Drydock/WGDrydockCraneVisualSystem.cs`](../../../Content.Client/_WG/Drydock/WGDrydockCraneVisualSystem.cs)
- [`Content.Client/_WG/Drydock/WGDrydockGuideOverlay.cs`](../../../Content.Client/_WG/Drydock/WGDrydockGuideOverlay.cs)
- [`Content.Client/_WG/Drydock/WGDrydockGuideSystem.cs`](../../../Content.Client/_WG/Drydock/WGDrydockGuideSystem.cs)
- [`Content.Client/_WG/Drydock/WGDrydockReadout.cs`](../../../Content.Client/_WG/Drydock/WGDrydockReadout.cs)
- [`Content.Client/_WG/Drydock/WGDrydockTerminalBoundUserInterface.cs`](../../../Content.Client/_WG/Drydock/WGDrydockTerminalBoundUserInterface.cs)
- [`Content.Client/_WG/Drydock/WGDrydockTerminalWindow.cs`](../../../Content.Client/_WG/Drydock/WGDrydockTerminalWindow.cs)
- [`Content.Client/_WG/Drydock/WGDrydockTierPips.cs`](../../../Content.Client/_WG/Drydock/WGDrydockTierPips.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Drydock/ChopShopTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Drydock/ChopShopTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Drydock/DrydockDurasteelTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Drydock/DrydockDurasteelTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Drydock/DrydockHailTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Drydock/DrydockHailTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Drydock/DrydockMachineFrameTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Drydock/DrydockMachineFrameTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Drydock/DrydockTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Drydock/DrydockTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Drydock/LupercalDockmasterTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Drydock/LupercalDockmasterTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Drydock/MobileDrydockAutoLinkTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Drydock/MobileDrydockAutoLinkTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Drydock/MobileDrydockBerthTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Drydock/MobileDrydockBerthTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Drydock/MobileDrydockBreakTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Drydock/MobileDrydockBreakTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Drydock/MobileDrydockClientTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Drydock/MobileDrydockClientTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Drydock/MobileDrydockSiloTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Drydock/MobileDrydockSiloTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Drydock/MobileDrydockTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Drydock/MobileDrydockTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Drydock/MobileDrydockUpgradeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Drydock/MobileDrydockUpgradeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Drydock/RecordFitTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Drydock/RecordFitTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Drydock/RepairCreditTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Drydock/RepairCreditTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Drydock/ShipbreakerWarrantTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Drydock/ShipbreakerWarrantTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Drydock/WalletVoucherTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Drydock/WalletVoucherTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Drydock/WGDrydockConsoleWindowTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Drydock/WGDrydockConsoleWindowTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Drydock/WGDrydockTerminalTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Drydock/WGDrydockTerminalTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Drydock/WGSalvagedFlatpackPriceTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Drydock/WGSalvagedFlatpackPriceTest.cs)

### Unit tests

- [`Content.Tests/_WG/Drydock/WGRefitSideTest.cs`](../../../Content.Tests/_WG/Drydock/WGRefitSideTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Drydock/chopshop.yml`](../../../Resources/Prototypes/_WG/Drydock/chopshop.yml)
- [`Resources/Prototypes/_WG/Drydock/consoles.yml`](../../../Resources/Prototypes/_WG/Drydock/consoles.yml)
- [`Resources/Prototypes/_WG/Drydock/construction.yml`](../../../Resources/Prototypes/_WG/Drydock/construction.yml)
- [`Resources/Prototypes/_WG/Drydock/cranes.yml`](../../../Resources/Prototypes/_WG/Drydock/cranes.yml)
- [`Resources/Prototypes/_WG/Drydock/dockmaster.yml`](../../../Resources/Prototypes/_WG/Drydock/dockmaster.yml)
- [`Resources/Prototypes/_WG/Drydock/lathe_recipes.yml`](../../../Resources/Prototypes/_WG/Drydock/lathe_recipes.yml)
- [`Resources/Prototypes/_WG/Drydock/mobile.yml`](../../../Resources/Prototypes/_WG/Drydock/mobile.yml)
- [`Resources/Prototypes/_WG/Drydock/poi.yml`](../../../Resources/Prototypes/_WG/Drydock/poi.yml)
- [`Resources/Prototypes/_WG/Drydock/ports.yml`](../../../Resources/Prototypes/_WG/Drydock/ports.yml)
- [`Resources/Prototypes/_WG/Drydock/refits.yml`](../../../Resources/Prototypes/_WG/Drydock/refits.yml)
- [`Resources/Prototypes/_WG/Drydock/salvage.yml`](../../../Resources/Prototypes/_WG/Drydock/salvage.yml)
- [`Resources/Prototypes/_WG/Drydock/sounds.yml`](../../../Resources/Prototypes/_WG/Drydock/sounds.yml)
- [`Resources/Prototypes/_WG/Drydock/terminal.yml`](../../../Resources/Prototypes/_WG/Drydock/terminal.yml)
- [`Resources/Prototypes/_WG/Drydock/vouchers.yml`](../../../Resources/Prototypes/_WG/Drydock/vouchers.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Drydock/drydock-booking.ftl`](../../../Resources/Locale/en-US/_WG/Drydock/drydock-booking.ftl)
- [`Resources/Locale/en-US/_WG/Drydock/drydock-chopshop.ftl`](../../../Resources/Locale/en-US/_WG/Drydock/drydock-chopshop.ftl)
- [`Resources/Locale/en-US/_WG/Drydock/drydock-console-ui.ftl`](../../../Resources/Locale/en-US/_WG/Drydock/drydock-console-ui.ftl)
- [`Resources/Locale/en-US/_WG/Drydock/drydock-console.ftl`](../../../Resources/Locale/en-US/_WG/Drydock/drydock-console.ftl)
- [`Resources/Locale/en-US/_WG/Drydock/drydock-crane.ftl`](../../../Resources/Locale/en-US/_WG/Drydock/drydock-crane.ftl)
- [`Resources/Locale/en-US/_WG/Drydock/drydock-dockmaster.ftl`](../../../Resources/Locale/en-US/_WG/Drydock/drydock-dockmaster.ftl)
- [`Resources/Locale/en-US/_WG/Drydock/drydock-terminal.ftl`](../../../Resources/Locale/en-US/_WG/Drydock/drydock-terminal.ftl)
- [`Resources/Locale/en-US/_WG/Drydock/hull-steps.ftl`](../../../Resources/Locale/en-US/_WG/Drydock/hull-steps.ftl)
- [`Resources/Locale/en-US/_WG/Drydock/repair-credit.ftl`](../../../Resources/Locale/en-US/_WG/Drydock/repair-credit.ftl)

### Textures

- [`Resources/Textures/_WG/Drydock/crane.rsi/`](../../../Resources/Textures/_WG/Drydock/crane.rsi/)
- [`Resources/Textures/_WG/Drydock/crane_machine.rsi/`](../../../Resources/Textures/_WG/Drydock/crane_machine.rsi/)

### Maps

- [`Resources/Maps/_WG/Drydock/chopshop.yml`](../../../Resources/Maps/_WG/Drydock/chopshop.yml)
- [`Resources/Maps/_WG/Drydock/drydock.yml`](../../../Resources/Maps/_WG/Drydock/drydock.yml)

## Non-modular edits

- [`Content.Client/_Mono/NaniteOverlay/NaniteOverlaySystem.cs`](../../../Content.Client/_Mono/NaniteOverlay/NaniteOverlaySystem.cs)
  - a repaired entity drops out of the query, so its tint is undone here
  - the condition was inverted, so a repaired entity kept its damage tint
  - an entity deleted while tinted has no sprite to restore
  - gives an entity back its own colour, once
- [`Content.Server/_Crescent/Hardpoint/HardpointSystem.cs`](../../_Crescent/Hardpoint/HardpointSystem.cs): a queued grid with no fire control (a station, debris) returned instead of skipping,
- [`Content.Server/_NF/Shipyard/Systems/ShipyardSystem.Consoles.cs`](../../_NF/Shipyard/Systems/ShipyardSystem.Consoles.cs): less what a chop shop paid for parts of the ship
- [`Content.Server/_NF/StationEvents/Events/BluespaceErrorRule.cs`](../../_NF/StationEvents/Events/BluespaceErrorRule.cs)
  - scrap derelict events stay breakable
  - drydocks refuse to break event grids and their pieces
- [`Content.Server/Shuttles/Systems/DockingSystem.cs`](../../Shuttles/Systems/DockingSystem.cs): the drydocks can't be piloted, but take visitors
- [`Content.Shared/_Crescent/Hardpoints/SharedHardpointSystem.cs`](../../../Content.Shared/_Crescent/Hardpoints/SharedHardpointSystem.cs): a destroyed gun leaves a dead entry behind, which blocked rebuilt guns
- [`Content.Shared/_Mono/ShipRepair/SharedShipRepairSystem.cs`](../../../Content.Shared/_Mono/ShipRepair/SharedShipRepairSystem.cs): a price quote takes a snapshot it doesn't keep
- [`Content.Shared/Construction/SharedFlatpackSystem.cs`](../../../Content.Shared/Construction/SharedFlatpackSystem.cs): salvaged hardware unpacks damaged
- [`Resources/Prototypes/_Mono/Entities/Objects/Devices/ship_vouchers.yml`](../../../Resources/Prototypes/_Mono/Entities/Objects/Devices/ship_vouchers.yml): single use, so a drydock repair undercuts printing another card
- [`Resources/Prototypes/_Mono/Entities/Structures/Power/apc.yml`](../../../Resources/Prototypes/_Mono/Entities/Structures/Power/apc.yml): a drydock or repair tool rebuilds a destroyed LAPC like any APC
- [`Resources/Prototypes/_Mono/Entities/Structures/Power/Generators/generators.yml`](../../../Resources/Prototypes/_Mono/Entities/Structures/Power/Generators/generators.yml): build cost the drydock prices the reactor's rebuild and salvage from
- [`Resources/Prototypes/_NF/Entities/Clothing/Wallet/base_wallet.yml`](../../../Resources/Prototypes/_NF/Entities/Clothing/Wallet/base_wallet.yml)
  - repair vouchers and repair credit go in wallets
  - repair vouchers show as paper, as ship vouchers do
- [`Resources/Prototypes/_NF/Events/nf_bluespace_salvage_events.yml`](../../../Resources/Prototypes/_NF/Events/nf_bluespace_salvage_events.yml): scrap derelicts are salvage, so drydocks may break them up
- [`Resources/Prototypes/Catalog/Cargo/cargo_engines.yml`](../../../Resources/Prototypes/Catalog/Cargo/cargo_engines.yml): above the ~10k a drydock break pays for the controller, mostly its fissile; was 6000
- [`Resources/Prototypes/Entities/Structures/Power/apc.yml`](../../../Resources/Prototypes/Entities/Structures/Power/apc.yml): an APC built by hand or RCD is recorded and rebuilt like the basic APC
- [`Resources/Prototypes/Entities/Structures/Power/Generation/ame.yml`](../../../Resources/Prototypes/Entities/Structures/Power/Generation/ame.yml): build cost the drydock prices the controller's rebuild and salvage from
- [`Resources/Prototypes/Entities/Structures/Power/substation.yml`](../../../Resources/Prototypes/Entities/Structures/Power/substation.yml): a wall substation built by hand is recorded and rebuilt like the basic one
- [`Resources/Prototypes/Recipes/Construction/Graphs/utilities/ame_shielding.yml`](../../../Resources/Prototypes/Recipes/Construction/Graphs/utilities/ame_shielding.yml): build cost the drydock prices the shielding's rebuild and salvage from; no recipe uses it
- [`Resources/Prototypes/Recipes/Lathes/Packs/science.yml`](../../../Resources/Prototypes/Recipes/Lathes/Packs/science.yml): extra cranes for ships sold with a mobile drydock
- [`Resources/Prototypes/Research/industrial.yml`](../../../Resources/Prototypes/Research/industrial.yml): extra cranes for ships sold with a mobile drydock

<!-- WOLFGATE-GENERATED END -->
