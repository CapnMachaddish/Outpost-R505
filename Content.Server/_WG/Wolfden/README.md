# Wolfden

The colony server's game mode: a hub everybody wakes up in, and homes behind its edge.

- **The hub** is a zone of the module `Shards` of which only the people are saved (`WGShardDenHub`). `WGHubPlanner` (module `PlanetCities`) plans it from two numbers: the season's gives the middle, the
  hub's own everything beyond. After a restart it is another place, and whoever was in the last one finds themselves on its road. `WGDenHubSource` builds the plan over many ticks: ground first, then the planet's own growth, then the stone and what stands about.
- **Another hub** while the server runs: `wgden renew`. The one there is stays until the new one is done. Then players find themselves on its road, with what they wear, carry and sit in. Anything
  left lying about is gone. `wgden renew` takes a random number; `wgden renew any any 1234` builds the hub of that one.
- **The way here** is the iron gate, which stands on an edge of every zone that has gates. It leads to the road around the stone and is lit at night.
- **A twin charm** (`WGDenTwin`) is made of a plank and comes apart in the hand. Whoever has one half on them is led by any arch to whoever has the other, if that one is in a zone that
  takes strangers in. The recipe is there only for who has been in a zone (`WGDenVisitor`), so nobody sees it on Wolfgate.
- **The stone** (`WGDenScion`) stands in the exact middle. It can be hurt and never breaks, it heals slowly (`wg.den.stone_heals`), and what was done to it stays for the season, across restarts
  (`data/wolfden/stone.json`). The admin log has an entry of its own for blows to the stone, with what it has taken by then. Whoever or whatever deals them, such as a turret, gets at most one in 20 seconds for each stone, so that is no list of every blow. What weapons log by themselves comes on top. Nobody can start a structure within seven tiles of it, by hand or with an RCD.
- **Its mood** is the sum of its causes, each with a name, a strength and an end: asleep, restless from 1, awake from 2. `wgden stir` and `wgden calm` set them; other systems call
  `WGDenSystem.Stir` and `Calm`.
- **City shops** (`shops.yml`): where people live, each shop building, tent or truck marked as a shop gets one of the `keepers` of the hub, behind a counter.
  They are traders with shelves and wants (module `Traders`). Nothing costs less than twice what it appraises for, and nobody pays more than
  half of that.
- **Homes** (`Homes`, `homes.yml`): a zone for each player, made the first time they walk up to the edge of the hub. Whoever walks over the edge comes home. The
  land has the outline of a `wgLandShape`; a `wgDenOutside` says what lies around it. Whose it is stands in the zone's note. Rollback: a home goes back
  with its zone.
- **Shared homes**: everybody can live in one beside their own, with up to 12 people. The owner sets the door (`WGDenDoor`) and who is a keeper; keepers let
  people in. `WGDenHomeRules` has all the rules. The window opens at the stone in the hub, and there one picks the home the edge leads to.
- **The reset**: after `wg.den.reset_hours` the land around the core of a home (36 by 36 tiles) is made anew, when somebody comes home and nobody is there.
  They choose its shape. The core stays where it is; whoever sleeps outside of it is laid at its edge, and everything else there goes. The home is saved
  before and after (`WGShardSystem.Renew`).
- **Events** (`Events`, `events.yml`): about every `wg.den.event_minutes` something calm or strange happens in a zone with people in it. A `wgDenEvent` lists what
  it does: things or animals that come, weather, a sound. What came with it goes again once nobody is near. Staff begin one with `wgden event`. A dangerous
  one never comes by itself: everybody there is asked first, and whoever doesn't say yes is led to the hub.
- **The server** (`Server`, `server.yml`): set `config.presets = "_WG/Wolfden/wolfden"` in its config and nothing else has to be changed. The preset `WGWolfden` lets players in once
  there is a hub. New ones wake up by the stone, those who have a home in a bed or on a bench in town. Rounds don't end by themselves: plan a restart a day.
- **Pages for staff** (`Boards`): the hub with a preview of the next one, the shops, people and homes, and events to begin or plan. They are boards
  (module `Boards`), so the panel draws them without knowing any of it.

Both `wg.shards.enabled` and `wg.den.enabled` have to be on. `wg.den.hub_form`, `wg.den.hub_folk` and `wg.den.hub_number` fix what the next hub is; left alone, all three are random. The number counts only for the hub the server builds by itself.

## Adding to it

- A kind of place is a `wgHubForm` (module `PlanetCities`). One with things that stand about, such as the tent camp, can be built once there is a `wgDenSite` for each kind of thing. One with building lots, such as the
  dense and the empty city, needs a `wgDenLook` (road, pavement, lamps, who lives there) and a `wgDenSite` for each use without a building, such as `Park`. Its houses are the plots of `PlanetCities`.
- A `wgDenSite` is one way to furnish such a thing: what stands where, and who lives there.
- What stands in the middle is a `wgDenAnchor`. The Scion is a stand-in for whatever holds the place together.
- A new reason for the stone to stir is one call to `WGDenSystem.Stir`.

## Limits

- Building near the stone is refused when a structure is started. Carrying something there and bolting it down is not.
- `stone.json` has no worth to anybody, so the panel's rollback doesn't cover it.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Wolfden/Boards/WGDenEventsBoardSystem.cs`](Boards/WGDenEventsBoardSystem.cs)
- [`Content.Server/_WG/Wolfden/Boards/WGDenHubBoardSystem.cs`](Boards/WGDenHubBoardSystem.cs)
- [`Content.Server/_WG/Wolfden/Boards/WGDenPeopleBoardSystem.cs`](Boards/WGDenPeopleBoardSystem.cs)
- [`Content.Server/_WG/Wolfden/Boards/WGDenTradeBoardSystem.cs`](Boards/WGDenTradeBoardSystem.cs)
- [`Content.Server/_WG/Wolfden/Events/WGDenEventPrototype.cs`](Events/WGDenEventPrototype.cs)
- [`Content.Server/_WG/Wolfden/Events/WGDenEventSystem.cs`](Events/WGDenEventSystem.cs)
- [`Content.Server/_WG/Wolfden/Events/WGDenEventSystem.Planned.cs`](Events/WGDenEventSystem.Planned.cs)
- [`Content.Server/_WG/Wolfden/Events/WGDenEventThingComponent.cs`](Events/WGDenEventThingComponent.cs)
- [`Content.Server/_WG/Wolfden/Homes/WGDenHome.cs`](Homes/WGDenHome.cs)
- [`Content.Server/_WG/Wolfden/Homes/WGDenHomeRules.cs`](Homes/WGDenHomeRules.cs)
- [`Content.Server/_WG/Wolfden/Homes/WGDenHomesEui.cs`](Homes/WGDenHomesEui.cs)
- [`Content.Server/_WG/Wolfden/Homes/WGDenHomeSource.cs`](Homes/WGDenHomeSource.cs)
- [`Content.Server/_WG/Wolfden/Homes/WGDenHomeSystem.cs`](Homes/WGDenHomeSystem.cs)
- [`Content.Server/_WG/Wolfden/Homes/WGDenHomeSystem.People.cs`](Homes/WGDenHomeSystem.People.cs)
- [`Content.Server/_WG/Wolfden/Homes/WGDenHomeSystem.Reset.cs`](Homes/WGDenHomeSystem.Reset.cs)
- [`Content.Server/_WG/Wolfden/Homes/WGDenHomeSystem.Staff.cs`](Homes/WGDenHomeSystem.Staff.cs)
- [`Content.Server/_WG/Wolfden/Homes/WGDenLandEui.cs`](Homes/WGDenLandEui.cs)
- [`Content.Server/_WG/Wolfden/Server/WGDenRuleComponent.cs`](Server/WGDenRuleComponent.cs)
- [`Content.Server/_WG/Wolfden/Server/WGDenRuleSystem.cs`](Server/WGDenRuleSystem.cs)
- [`Content.Server/_WG/Wolfden/WGDenCommand.cs`](WGDenCommand.cs)
- [`Content.Server/_WG/Wolfden/WGDenHubComponent.cs`](WGDenHubComponent.cs)
- [`Content.Server/_WG/Wolfden/WGDenHubSource.City.cs`](WGDenHubSource.City.cs)
- [`Content.Server/_WG/Wolfden/WGDenHubSource.cs`](WGDenHubSource.cs)
- [`Content.Server/_WG/Wolfden/WGDenPrototypes.cs`](WGDenPrototypes.cs)
- [`Content.Server/_WG/Wolfden/WGDenStoneComponent.cs`](WGDenStoneComponent.cs)
- [`Content.Server/_WG/Wolfden/WGDenSystem.cs`](WGDenSystem.cs)
- [`Content.Server/_WG/Wolfden/WGDenSystem.Gates.cs`](WGDenSystem.Gates.cs)
- [`Content.Server/_WG/Wolfden/WGDenSystem.Stone.cs`](WGDenSystem.Stone.cs)

### Shared

- [`Content.Shared/_WG/Wolfden/Homes/WGDenDoor.cs`](../../../Content.Shared/_WG/Wolfden/Homes/WGDenDoor.cs)
- [`Content.Shared/_WG/Wolfden/Homes/WGDenHomesMessages.cs`](../../../Content.Shared/_WG/Wolfden/Homes/WGDenHomesMessages.cs)
- [`Content.Shared/_WG/Wolfden/Homes/WGDenLandMessages.cs`](../../../Content.Shared/_WG/Wolfden/Homes/WGDenLandMessages.cs)
- [`Content.Shared/_WG/Wolfden/WGDenCVars.cs`](../../../Content.Shared/_WG/Wolfden/WGDenCVars.cs)
- [`Content.Shared/_WG/Wolfden/WGDenRespectComponent.cs`](../../../Content.Shared/_WG/Wolfden/WGDenRespectComponent.cs)
- [`Content.Shared/_WG/Wolfden/WGDenRespectSystem.cs`](../../../Content.Shared/_WG/Wolfden/WGDenRespectSystem.cs)
- [`Content.Shared/_WG/Wolfden/WGDenStone.cs`](../../../Content.Shared/_WG/Wolfden/WGDenStone.cs)
- [`Content.Shared/_WG/Wolfden/WGDenVisitorComponent.cs`](../../../Content.Shared/_WG/Wolfden/WGDenVisitorComponent.cs)

### Client

- [`Content.Client/_WG/Wolfden/Homes/WGDenHomesEui.cs`](../../../Content.Client/_WG/Wolfden/Homes/WGDenHomesEui.cs)
- [`Content.Client/_WG/Wolfden/Homes/WGDenHomesWindow.cs`](../../../Content.Client/_WG/Wolfden/Homes/WGDenHomesWindow.cs)
- [`Content.Client/_WG/Wolfden/Homes/WGDenLandEui.cs`](../../../Content.Client/_WG/Wolfden/Homes/WGDenLandEui.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Wolfden/DenBoardTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Wolfden/DenBoardTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Wolfden/DenEventTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Wolfden/DenEventTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Wolfden/DenHomeRulesTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Wolfden/DenHomeRulesTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Wolfden/DenHomeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Wolfden/DenHomeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Wolfden/DenHubTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Wolfden/DenHubTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Wolfden/DenServerTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Wolfden/DenServerTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Wolfden/camp.yml`](../../../Resources/Prototypes/_WG/Wolfden/camp.yml)
- [`Resources/Prototypes/_WG/Wolfden/city.yml`](../../../Resources/Prototypes/_WG/Wolfden/city.yml)
- [`Resources/Prototypes/_WG/Wolfden/events.yml`](../../../Resources/Prototypes/_WG/Wolfden/events.yml)
- [`Resources/Prototypes/_WG/Wolfden/homes.yml`](../../../Resources/Prototypes/_WG/Wolfden/homes.yml)
- [`Resources/Prototypes/_WG/Wolfden/hub.yml`](../../../Resources/Prototypes/_WG/Wolfden/hub.yml)
- [`Resources/Prototypes/_WG/Wolfden/server.yml`](../../../Resources/Prototypes/_WG/Wolfden/server.yml)
- [`Resources/Prototypes/_WG/Wolfden/shops.yml`](../../../Resources/Prototypes/_WG/Wolfden/shops.yml)
- [`Resources/Prototypes/_WG/Wolfden/twin.yml`](../../../Resources/Prototypes/_WG/Wolfden/twin.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Wolfden/boards.ftl`](../../../Resources/Locale/en-US/_WG/Wolfden/boards.ftl)
- [`Resources/Locale/en-US/_WG/Wolfden/commands.ftl`](../../../Resources/Locale/en-US/_WG/Wolfden/commands.ftl)
- [`Resources/Locale/en-US/_WG/Wolfden/events.ftl`](../../../Resources/Locale/en-US/_WG/Wolfden/events.ftl)
- [`Resources/Locale/en-US/_WG/Wolfden/homes.ftl`](../../../Resources/Locale/en-US/_WG/Wolfden/homes.ftl)
- [`Resources/Locale/en-US/_WG/Wolfden/hub.ftl`](../../../Resources/Locale/en-US/_WG/Wolfden/hub.ftl)
- [`Resources/Locale/en-US/_WG/Wolfden/server.ftl`](../../../Resources/Locale/en-US/_WG/Wolfden/server.ftl)
- [`Resources/Locale/en-US/_WG/Wolfden/shops.ftl`](../../../Resources/Locale/en-US/_WG/Wolfden/shops.ftl)
- [`Resources/Locale/en-US/_WG/Wolfden/twin.ftl`](../../../Resources/Locale/en-US/_WG/Wolfden/twin.ftl)

### Config presets

- [`Resources/ConfigPresets/_WG/Wolfden/wolfden.toml`](../../../Resources/ConfigPresets/_WG/Wolfden/wolfden.toml)

## Non-modular edits

- [`Content.Client/Entry/EntryPoint.cs`](../../../Content.Client/Entry/EntryPoint.cs): only the server builds hubs
- [`Content.Server/Construction/ConstructionSystem.Initial.cs`](../../Construction/ConstructionSystem.Initial.cs): some ground is not for building on
- [`Content.Shared/RCD/Systems/RCDSystem.cs`](../../../Content.Shared/RCD/Systems/RCDSystem.cs): some ground is not for building on

<!-- WOLFGATE-GENERATED END -->
