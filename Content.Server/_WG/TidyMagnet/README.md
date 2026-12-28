# TidyMagnet

Machines that pick up loose items and bring them to one place, with the ore magnet's arc and flight.

- **Tidy magnet** (`WGTidyMagnet`): a wall unit for stations. It clears the floor of its own grid in a circle or a
  rectangle. Two hang by the cryotubes on Caelestinus Central, one for the hallway and the northern dressing rooms and
  one for the southern ones. Both fill the rack at the end of that hallway. It has no board or recipe: staff map it or
  place it from the right-click menu.
- **Hull tidy magnet** (`WGHullTidyMagnet`): a machine for ships. It clears the outside of its own ship into one pile.
  The board is printed at a circuit imprinter; flatpack vendors sell it ready made.

Clicking a magnet opens its settings. While the window is open, its area, drop-off and disposal unit are marked in the world. A multitool used on the magnet and then
on a rack, table, crate, bag, disposal unit or floor tile links the target. With no link, things go on the tile in front.
Only staff open or change the station unit (`staffOnly`): an active admin with the Spawn or Mapping flag, as a ghost or in a
body. It takes no damage and can't be unanchored or taken apart. The ship unit takes whoever the ship's access list admits.

A full pile sends its least valuable item to a disposal unit, so the next one has room. The unit is the nearest to the pile,
or the one linked by using the multitool on the magnet twice and then on the unit. The station unit also destroys real
trash with a laser where it lies: empty wrappers, bottles, peels and butts.

Entry points: `WGTidyMagnetSystem`, in parts: the walk, scans and holds; `Rules` (what is done with an item); `Targets`
(where it goes and whether there is room); `Pile` (the pile and its overflow); `Laser`; `Hull` (the outside of a ship); `Ui`
(the window, linking and picking); `Staff` (the admin verbs). On the client, `WGTidyMagnetPickSystem` does the picking in the
world. `WGTidyMagnetRulesPrototype` holds the rules.

The laser's sound is `Resources/Audio/_WG/TidyMagnet/levy_laser.ogg`, a short clip from a chess video meme; its
author and license are not known. Every sprite and other sound belongs to another part of the game: the ore magnet for
both units, the red laser's beam and a smoke puff. All are named in
`Resources/Prototypes/_WG/TidyMagnet/tidy_magnet.yml`.

## Settings

| Setting | Where | Default (station / ship) | What it does |
|---|---|---|---|
| Rules | `rules.yml`, named by `rules` on the component | `WGTidyMagnetRules` | What happens to which item: Leave, Pile, Dispose or Laser |
| Unpriced things | `unpricedOverflow` in `rules.yml` | no | Whether a full pile may send away things nothing gives a price, after all the priced ones |
| Switched On, Start by Itself | window | on / off | Works without being told to |
| Reach; Shape and its four sides | window | 6 m / 30 m, circle | The area it clears |
| Through Walls | window | off / always | Takes what it can't see |
| Lying Time | window; `wg.tidy_magnet.lying_time` | 60 s / 30 s | Time an item lies untouched first |
| Wait Between Items | window; `wg.tidy_magnet.wait` | 2 s | Time between two pickups or shots |
| Ship Still For | window | 60 s | Ships only: time the ship stands still first |
| Largest Pile | window; `wg.tidy_magnet.pile_limit` | 200 / 30 | Items at which a pile is full |
| Send Overflow to Disposal | window; `wg.tidy_magnet.overflow` | on / off | Makes room on a full pile |
| Laser Trash | window; `wg.tidy_magnet.laser` | on / off | Uses the Laser rules at all |
| Price limit of the laser | `maxPrice` in the rule; `wg.tidy_magnet.laser_max_price` | 10 thalers | Nothing dearer is destroyed |
| What to Take | window | everything | Kinds it takes at all |
| Time between looks | `scanInterval` on the component; `wg.tidy_magnet.scan_interval` | 5 s / 6 s | Doubled while there is nothing to wait for |
| Items at once, range around people, reach of links | `maxPulls`, `peopleRange`, `targetRange` on the component | 3, 2 m, 16 m / 2, 5 m, 60 m | |
| Sound and beams | `laserSound`, `laserMuzzle`, `laserBeam`, `laserHit`, `laserPuff` on the component | see the prototype | What the laser looks and sounds like |
| Every magnet of a kind | `wg.tidy_magnet.station`, `wg.tidy_magnet.hull` | on | Off, they stand still |

A cvar at its default (0, or -1 for the two switches and the price) leaves each magnet to its own setting. Any other value is
used in place of it on every magnet, and the window says that the server sets some values. The cvars don't change what is
saved.

## Setting One Up in a Round

For admins with the Spawn or Mapping flag, as a ghost or in a body:

1. Right-click a wall and choose Admin, Place Tidy Magnet Here. The magnet faces the wall's open side nearest to you. On
   a floor tile, right-click yourself instead, and it goes on the nearest wall beside your tile.
2. The window opens and waits for the drop-off. Click a floor tile, rack, table, crate or bag within 16 metres. The outline
   under the pointer is green if it fits and red if not, with the reason. A right-click or Escape cancels. The magnet
   does nothing until it has a drop-off.
3. Press Set Disposal Unit and click a unit, or leave it at the nearest one.
4. Change the area and times, and press Apply.

Without a cable in reach, a magnet placed this way runs without wiring, like the contract boards. If there is a cable but its
APC is dead, the popup says so, and the magnet waits for power. It is gone when the round ends, unless a mapper saves the map.
The copy of a sold ship leaves station magnets out (`WGHullCopyEvent`) and keeps hull magnets.

If the wall behind a station magnet goes, it stays anchored to the floor there and works on. If the tile itself becomes
space, the magnet comes off the grid and floats where it was, switched off. Nobody can pick it up, pull it or anchor it
again; an admin removes it with the verb.

 Remove Tidy Magnet, in the same menu, deletes a station magnet and
leaves its pile. Placing, removing and every change write an admin log line with who and where. The multitool works too.

## Mapping

Place `WGTidyMagnet` on a wall, rotated like other wall units, within reach of an APC. Set these on the component:

- `target`: the uid of the rack, crate or disposal unit, or `targetTile` for a floor tile
- `overflowUnit`: the uid of the disposal unit for a full pile, if it shouldn't be the nearest one
- `rules`: another set of rules
- `settings`: any field of `WGTidyMagnetSettings`. `rectangle: True` uses `north`, `south`, `west` and `east`, counted in
  tiles from the magnet's own tile along the grid
- `blacklist`: more items to leave alone

Anything loose that was mapped on the floor in the area is moved too. Put it on a table or outside the area.

## How It Works

Every `scanInterval` a magnet that is on and powered looks up the items in its area once. It keeps where each was first
seen and since when; moving it, or a person or body within `peopleRange`, starts the time again. Items that lay long
enough are put to the rules, 16 a scan, and the answer is kept until the item is touched or a setting changes. What the
rules want is readied nearest first and held one after another. A hold is the ore magnet's `WGOreMagnetPulledComponent`, so
clients draw the arc from one component state, and no ore magnet or second tidy magnet takes the same item. Magnets can
share a target: they share the count of its pile, so together they never pass the limit.

A pile is counted once per scan and the number kept up to date in between, so for a few seconds it doesn't know what people
put there or took away. What people put on it counts at once, but goes to disposal only after the lying time. An
item nothing gives a price, such as a demag or a written note, stays on the pile: its worth is unknown, not nothing. Only a
price component that says 0 means 0, or a rule with `unpricedIsZero`: blank paper, loose playing cards, floor tiles and
empty magazines. Nothing leaves the pile while somebody stands within `peopleRange` of it.

`KindsOf` sorts items for the "What to Take" list and the rules. An item can be several kinds, such as an envelope, which is a paper and
trash, and is only taken if all of them are on. Trash is whatever a trash bag picks up, sealed boxes and bottles included.

An item doesn't move while it is held. When the hold comes due, everything is checked again and the item is moved in one
step. If the power fails, the machine breaks, the ship jumps or somebody picks the item up, it is still where it lay.

A ship's outside is found by filling in from empty tiles around the hull. Walls, windows and doors stop the fill, open
doors too. A tile that was ever closed in stays inside (`Inside`), so a breach doesn't open a room to the magnet. A
magnet first powered up on a ship that is already breached can't know better, and treats the open rooms as outside.

Each magnet writes one admin log line a minute with what it moved, threw away and destroyed, counted by prototype.

`TidyMagnetTest.BenchmarkFullPile`, run by hand, prints what a magnet with 200 items on its pile and 100 around it costs.

## What Is Saved

Settings and the links are saved with a map, and with the resale copy of a ship. Holds and lying times aren't.

Rollback: nothing of value is saved. Ships last one round, and a resale copy is made and sold within it.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/TidyMagnet/WGTidyMagnetComponents.cs`](WGTidyMagnetComponents.cs)
- [`Content.Server/_WG/TidyMagnet/WGTidyMagnetSystem.cs`](WGTidyMagnetSystem.cs)
- [`Content.Server/_WG/TidyMagnet/WGTidyMagnetSystem.Hull.cs`](WGTidyMagnetSystem.Hull.cs)
- [`Content.Server/_WG/TidyMagnet/WGTidyMagnetSystem.Laser.cs`](WGTidyMagnetSystem.Laser.cs)
- [`Content.Server/_WG/TidyMagnet/WGTidyMagnetSystem.Pile.cs`](WGTidyMagnetSystem.Pile.cs)
- [`Content.Server/_WG/TidyMagnet/WGTidyMagnetSystem.Rules.cs`](WGTidyMagnetSystem.Rules.cs)
- [`Content.Server/_WG/TidyMagnet/WGTidyMagnetSystem.Staff.cs`](WGTidyMagnetSystem.Staff.cs)
- [`Content.Server/_WG/TidyMagnet/WGTidyMagnetSystem.Targets.cs`](WGTidyMagnetSystem.Targets.cs)
- [`Content.Server/_WG/TidyMagnet/WGTidyMagnetSystem.Ui.cs`](WGTidyMagnetSystem.Ui.cs)

### Shared

- [`Content.Shared/_WG/TidyMagnet/WGTidyMagnetCVars.cs`](../../../Content.Shared/_WG/TidyMagnet/WGTidyMagnetCVars.cs)
- [`Content.Shared/_WG/TidyMagnet/WGTidyMagnetRulesPrototype.cs`](../../../Content.Shared/_WG/TidyMagnet/WGTidyMagnetRulesPrototype.cs)
- [`Content.Shared/_WG/TidyMagnet/WGTidyMagnetShared.cs`](../../../Content.Shared/_WG/TidyMagnet/WGTidyMagnetShared.cs)

### Client

- [`Content.Client/_WG/TidyMagnet/WGTidyMagnetAreaOverlay.cs`](../../../Content.Client/_WG/TidyMagnet/WGTidyMagnetAreaOverlay.cs)
- [`Content.Client/_WG/TidyMagnet/WGTidyMagnetBoundUserInterface.cs`](../../../Content.Client/_WG/TidyMagnet/WGTidyMagnetBoundUserInterface.cs)
- [`Content.Client/_WG/TidyMagnet/WGTidyMagnetPickSystem.cs`](../../../Content.Client/_WG/TidyMagnet/WGTidyMagnetPickSystem.cs)
- [`Content.Client/_WG/TidyMagnet/WGTidyMagnetWindow.xaml`](../../../Content.Client/_WG/TidyMagnet/WGTidyMagnetWindow.xaml)
- [`Content.Client/_WG/TidyMagnet/WGTidyMagnetWindow.xaml.cs`](../../../Content.Client/_WG/TidyMagnet/WGTidyMagnetWindow.xaml.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/TidyMagnet/TidyMagnetStaffTest.cs`](../../../Content.IntegrationTests/Tests/_WG/TidyMagnet/TidyMagnetStaffTest.cs)
- [`Content.IntegrationTests/Tests/_WG/TidyMagnet/TidyMagnetTest.cs`](../../../Content.IntegrationTests/Tests/_WG/TidyMagnet/TidyMagnetTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/TidyMagnet/rules.yml`](../../../Resources/Prototypes/_WG/TidyMagnet/rules.yml)
- [`Resources/Prototypes/_WG/TidyMagnet/tidy_magnet.yml`](../../../Resources/Prototypes/_WG/TidyMagnet/tidy_magnet.yml)

### Localization

- [`Resources/Locale/en-US/_WG/TidyMagnet/tidy_magnet.ftl`](../../../Resources/Locale/en-US/_WG/TidyMagnet/tidy_magnet.ftl)

### Audio

- [`Resources/Audio/_WG/TidyMagnet/attributions.yml`](../../../Resources/Audio/_WG/TidyMagnet/attributions.yml)
- [`Resources/Audio/_WG/TidyMagnet/levy_laser.ogg`](../../../Resources/Audio/_WG/TidyMagnet/levy_laser.ogg)

### Guidebook

- [`Resources/ServerInfo/_WG/TidyMagnet/TidyMagnet.md`](../../../Resources/ServerInfo/_WG/TidyMagnet/TidyMagnet.md)

## Non-modular edits

- [`Resources/Prototypes/_Mono/Catalogs/VendingMachines/Inventories/flatpackvendpremium.yml`](../../../Resources/Prototypes/_Mono/Catalogs/VendingMachines/Inventories/flatpackvendpremium.yml): hull tidy magnets for ships
- [`Resources/Prototypes/_NF/Catalog/VendingMachines/Inventories/flatpackvend.yml`](../../../Resources/Prototypes/_NF/Catalog/VendingMachines/Inventories/flatpackvend.yml): hull tidy magnets for ships
- [`Resources/Prototypes/Guidebook/service.yml`](../../../Resources/Prototypes/Guidebook/service.yml): the machine that tidies up for you
- [`Resources/Prototypes/Recipes/Lathes/Packs/engineering.yml`](../../../Resources/Prototypes/Recipes/Lathes/Packs/engineering.yml): hull tidy magnet board

<!-- WOLFGATE-GENERATED END -->
