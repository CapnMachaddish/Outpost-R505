# Billiards

Playable billiards for up to eight players, ported from OmuStation (ProjectOmu/OmuStation#2300 by Natch, code MIT;
art CC-BY-SA-3.0 by Yuuni). It replaced Wolfgate's two-player Pool module. Using a table, or clicking it with a cue, opens
the game window; anyone at the table can watch. A player with a billiards cue (`WGBilliardsCue`, taken from the table's
rack, crafted from three wood planks or bought) in a hand picks a game, joins it and shoots on their turn. To shoot,
press on the felt and drag the way the ball should go, further for more power, and let go; right click puts the shot
down. With ball in hand, the player places the cue ball first. Without a cue, the
game menu says to pick one up. A three-tile or six-piece table seen upside down on screen has its balls and cue
turned half round in the window too, so they match the table in the world, while the power meter and the pocketed-ball
tube stay upright; seen sideways, the window stays unturned.

Every playable table has a rack of eight cues (`WGBilliardsCueRack`): right-click it to take one or put one back. A
multi-piece table's pieces all reach the rack of the piece holding the game; of the six-piece table's pieces, only the
bottom left one comes with cues. A table built by hand starts with an empty rack (`WGEmptyCueRack` in its construction
graph, or `BilliardsCueRackSystem` when a frame becomes a table), so rebuilding one can't mint cues. Prying up or
breaking a table drops its racked cues (`WGDropRackedCues` for tables taken apart in one step). The `?` in the window's
corner lists the controls.

Games: Free play (anyone shoots, no score), Casual (a point per ball sunk), Solids & Stripes (8-ball for two), Killer
(sink a ball each turn or lose one of three lives; a scratch costs a life even if a ball went down, and a break that
sinks nothing costs none; a rack with nobody alive seated waits for a player with lives to come back) and Fewest shots
(solo; a scratch ends it). A seated player can skip
the turn of one who has walked off, gone down or gone SSD. After two idle minutes anyone with a cue may start over.

Tables: `WGBilliardsTable` (three tiles wide; built from ten planks and four green carpet tiles, or unpacked from
`WGBilliardsTableFlatpack`), which draws the balls on its own art, and the decor billiards tables (`CoyoteTableSnooker`
and its five other pieces, unpacked together from `WGBilliardsTableLargeFlatpack` by `BilliardsKitSystem`;
`DarkPackTableWoodBilliard`, `RMCTablePoolTableBlack`, `N14TableCasinoPool`). On a decor table the client fits a balls
layer over the felt its `felt` box names, or on the six-piece table over all its pieces less `feltInsetMin` and `feltInsetMax`, drawn from
the piece holding the game. The flatpacks are sold by the Wolfgate vendor and John Wolfgate, both flatpack vendors and
Marcus Delgado, and the Booze-O-Mat.

Entry points: `SharedBilliardsTableSystem` (opening, seats, aiming and shots, predicted), the server's
`BilliardsTableSystem` (resolves each shot and scores it by mode), `BilliardsSimulation` (ball physics), and the
client's `BilliardsTableSystem` (replays shots and draws balls with the `WGBilliardsBalls` shader) and
`BilliardsWindow`.

A table's art is taller than its footprint, so the client's `BilliardsDrawOrderSystem` draws people behind or beside
one under it while each frame is drawn. People in front of it or on it, and things on the felt, stay on top.

The server runs each shot to its end when it is taken, to know when the balls stop, and settles the table then.
Clients replay the shot with the same simulation from the table before it and the cue ball's velocity. A table built
from several pieces keeps its game on one of them (`GetRoot`), and its window stays open for anyone within `range` of
any piece.

Differences from the Omu original: Wolfgate IDs and namespaces; the window's panel styles are built in code
(`BilliardsStyles`) since Wolfgate's StyleNano has no sheetlets; tables without a balls layer still replay shots for
the window, which always draws the billiards table art; and using a table without a cue opens it to watch.

Additions over the Omu original:
- **Fouls in Solids & Stripes.** After the break, hitting nothing or hitting another group's ball first (or the 8
  before your group is down) gives the opponent ball in hand. Sinking the 8 on a foul loses.
- **Rematches.** The last winner breaks the next rack.
- **Seating and restarts.** Whoever starts a game takes the first seat. A seated player can't restart a game in
  progress unless they are the only one playing.
- **Examining a table** shows the game, whose shot it is, and the scores.
- **Fine aim.** While dragging, the mouse wheel turns the aim half a degree at a time.
- **Wheel power.** With **Wheel** checked in the window (`wg.billiards.wheel_power`, off by default) the wheel sets the
  power in steps of 5% instead, kept from shot to shot, and dragging only aims.
- **Ship impacts.** An impact jolts every table on the grid. `ShuttleSystem.Impact.cs` raises `WGGridJoltEvent` with
  the velocity it throws loose items at, and the balls roll with it. An impact while a shot rolls lands on the balls where they are at that moment (each impact is kept in `Jolts` with its time, so a second one lands the same way; blows a moment apart land as one, and past sixteen the balls ride further impacts out rather than settle early), and spoils the shot: it settles as a jolt and its shooter goes again. A jolt is nobody's shot: no turn passes and
  nothing scores. Pocketed balls stay down, a pocketed cue ball comes back in hand, an early 8 is spotted, and a cleared
  table is racked again.
- **Bonk.** The table bonks clumsy climbers like other tables, and the RMC pool table now does too.
- **Flatpack footprint.** `WGFlatpackFootprint` makes the flatpack check all three tiles before unpacking.
  `SharedFlatpackSystem` itself checks only the tile it lies on, and now respects an earlier refusal.

Construction reach: `ConstructionReachSystem` answers a `WGConstructionReachEvent` raised from a marked hook in
`ConstructionSystem.Initial.cs`, measuring reach to the nearest tile of a `TilesNotBlocked` footprint, so the
three-tile table can be built from either end.

Licensing: every Omu billiards file ported here carries `SPDX-License-Identifier: MIT`, and its textures are
CC-BY-SA-3.0 per their `meta.json`. Omu's own construction hook sat in an AGPL-3.0 file; the marked hook in
`ConstructionSystem.Initial.cs` was written for Wolfgate rather than copied from it.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Billiards/BilliardsCueRackSystem.cs`](BilliardsCueRackSystem.cs)
- [`Content.Server/_WG/Billiards/BilliardsKitSystem.cs`](BilliardsKitSystem.cs)
- [`Content.Server/_WG/Billiards/BilliardsTableSystem.cs`](BilliardsTableSystem.cs)
- [`Content.Server/_WG/Billiards/ConstructionReachSystem.cs`](ConstructionReachSystem.cs)
- [`Content.Server/_WG/Billiards/EmptyCueRack.cs`](EmptyCueRack.cs)
- [`Content.Server/_WG/Billiards/WGGridJoltEvent.cs`](WGGridJoltEvent.cs)

### Shared

- [`Content.Shared/_WG/Billiards/BilliardsSimulation.cs`](../../../Content.Shared/_WG/Billiards/BilliardsSimulation.cs)
- [`Content.Shared/_WG/Billiards/BilliardsUi.cs`](../../../Content.Shared/_WG/Billiards/BilliardsUi.cs)
- [`Content.Shared/_WG/Billiards/SharedBilliardsTableSystem.cs`](../../../Content.Shared/_WG/Billiards/SharedBilliardsTableSystem.cs)
- [`Content.Shared/_WG/Billiards/TilesNotBlocked.cs`](../../../Content.Shared/_WG/Billiards/TilesNotBlocked.cs)
- [`Content.Shared/_WG/Billiards/WGBilliardsCueRackSystem.cs`](../../../Content.Shared/_WG/Billiards/WGBilliardsCueRackSystem.cs)
- [`Content.Shared/_WG/Billiards/WGBilliardsCVars.cs`](../../../Content.Shared/_WG/Billiards/WGBilliardsCVars.cs)
- [`Content.Shared/_WG/Billiards/WGBilliardsKitComponent.cs`](../../../Content.Shared/_WG/Billiards/WGBilliardsKitComponent.cs)
- [`Content.Shared/_WG/Billiards/WGBilliardsTableComponent.cs`](../../../Content.Shared/_WG/Billiards/WGBilliardsTableComponent.cs)
- [`Content.Shared/_WG/Billiards/WGConstructionReachEvent.cs`](../../../Content.Shared/_WG/Billiards/WGConstructionReachEvent.cs)
- [`Content.Shared/_WG/Billiards/WGFlatpackFootprintSystem.cs`](../../../Content.Shared/_WG/Billiards/WGFlatpackFootprintSystem.cs)

### Client

- [`Content.Client/_WG/Billiards/BilliardsDrawOrderSystem.cs`](../../../Content.Client/_WG/Billiards/BilliardsDrawOrderSystem.cs)
- [`Content.Client/_WG/Billiards/BilliardsTableSystem.cs`](../../../Content.Client/_WG/Billiards/BilliardsTableSystem.cs)
- [`Content.Client/_WG/Billiards/UI/BilliardsBallRow.cs`](../../../Content.Client/_WG/Billiards/UI/BilliardsBallRow.cs)
- [`Content.Client/_WG/Billiards/UI/BilliardsBoundUserInterface.cs`](../../../Content.Client/_WG/Billiards/UI/BilliardsBoundUserInterface.cs)
- [`Content.Client/_WG/Billiards/UI/BilliardsPlate.cs`](../../../Content.Client/_WG/Billiards/UI/BilliardsPlate.cs)
- [`Content.Client/_WG/Billiards/UI/BilliardsPortrait.cs`](../../../Content.Client/_WG/Billiards/UI/BilliardsPortrait.cs)
- [`Content.Client/_WG/Billiards/UI/BilliardsStyles.cs`](../../../Content.Client/_WG/Billiards/UI/BilliardsStyles.cs)
- [`Content.Client/_WG/Billiards/UI/BilliardsTableControl.cs`](../../../Content.Client/_WG/Billiards/UI/BilliardsTableControl.cs)
- [`Content.Client/_WG/Billiards/UI/BilliardsWindow.xaml`](../../../Content.Client/_WG/Billiards/UI/BilliardsWindow.xaml)
- [`Content.Client/_WG/Billiards/UI/BilliardsWindow.xaml.cs`](../../../Content.Client/_WG/Billiards/UI/BilliardsWindow.xaml.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Billiards/BilliardsDrawOrderTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Billiards/BilliardsDrawOrderTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Billiards/BilliardsTableFlatpackTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Billiards/BilliardsTableFlatpackTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Billiards/BilliardsTableTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Billiards/BilliardsTableTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Billiards/BilliardsWindowTurnTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Billiards/BilliardsWindowTurnTest.cs)

### Unit tests

- [`Content.Tests/_WG/Billiards/BilliardsSimulationTest.cs`](../../../Content.Tests/_WG/Billiards/BilliardsSimulationTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Billiards/cue.yml`](../../../Resources/Prototypes/_WG/Billiards/cue.yml)
- [`Resources/Prototypes/_WG/Billiards/flatpack.yml`](../../../Resources/Prototypes/_WG/Billiards/flatpack.yml)
- [`Resources/Prototypes/_WG/Billiards/shaders.yml`](../../../Resources/Prototypes/_WG/Billiards/shaders.yml)
- [`Resources/Prototypes/_WG/Billiards/table.yml`](../../../Resources/Prototypes/_WG/Billiards/table.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Billiards/billiards.ftl`](../../../Resources/Locale/en-US/_WG/Billiards/billiards.ftl)

### Textures

- [`Resources/Textures/_WG/Billiards/billiards_cue.rsi/`](../../../Resources/Textures/_WG/Billiards/billiards_cue.rsi/)
- [`Resources/Textures/_WG/Billiards/billiards_table.rsi/`](../../../Resources/Textures/_WG/Billiards/billiards_table.rsi/)
- [`Resources/Textures/_WG/Billiards/Shaders/billiards_balls.swsl`](../../../Resources/Textures/_WG/Billiards/Shaders/billiards_balls.swsl)

## Non-modular edits

- [`Content.Server/Construction/ConstructionSystem.Initial.cs`](../../Construction/ConstructionSystem.Initial.cs): a multi-tile footprint is in reach from its nearest tile
- [`Content.Server/Shuttles/Systems/ShuttleSystem.Impact.cs`](../../Shuttles/Systems/ShuttleSystem.Impact.cs): anchored furniture with loose parts feels the jolt that throws loose items
- [`Content.Shared/Construction/SharedFlatpackSystem.cs`](../../../Content.Shared/Construction/SharedFlatpackSystem.cs): a multi-tile footprint check may have refused the unpack
- [`Resources/migration.yml`](../../../Resources/migration.yml): the Pool module gave way to Billiards
- [`Resources/Prototypes/_Mono/Catalogs/VendingMachines/Inventories/flatpackvendpremium.yml`](../../../Resources/Prototypes/_Mono/Catalogs/VendingMachines/Inventories/flatpackvendpremium.yml): billiards tables are furniture, and Marcus Delgado sells this list
- [`Resources/Prototypes/_NF/Catalog/VendingMachines/Inventories/flatpackvend.yml`](../../../Resources/Prototypes/_NF/Catalog/VendingMachines/Inventories/flatpackvend.yml): billiards tables are furniture
- [`Resources/Prototypes/_Nuclear14/Entities/Structures/Furniture/table.yml`](../../../Resources/Prototypes/_Nuclear14/Entities/Structures/Furniture/table.yml)
  - named and drawn as a playable billiards table, its balls on the felt
  - a balls layer over the felt
  - playable billiards
  - where its felt is
  - a rack of cues
- [`Resources/Prototypes/_RMC14/Entities/Structures/Furniture/Tables/tables_64x64.yml`](../../../Resources/Prototypes/_RMC14/Entities/Structures/Furniture/Tables/tables_64x64.yml)
  - a balls layer over the felt
  - playable billiards, and a clumsy vault bonks like other tables
  - where its felt is
  - a rack of cues
- [`Resources/Prototypes/Catalog/VendingMachines/Inventories/boozeomat.yml`](../../../Resources/Prototypes/Catalog/VendingMachines/Inventories/boozeomat.yml): a bar has a billiards table

<!-- WOLFGATE-GENERATED END -->
