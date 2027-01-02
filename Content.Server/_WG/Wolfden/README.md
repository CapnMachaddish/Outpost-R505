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
- **Landing zones** (`Landings`, `landings.yml`): one wild zone for each planet, where those will come out who walk to Wolfden from that planet on Wolfgate. Everybody
  who comes that way is in the same one (`WGDenLandingSystem.Send`). After a restart there is another, and the last one goes like any wild zone. Staff go to one with `wgden land`. Nothing
  else leads there yet.
- **The deep wilderness** (`deep.yml`) lies around the landing zones. It has no iron gate, and one in seven arches leads out of it into the ordinary wild, so it takes about
  seven zones to come to one with a way to the hub. Thinking of people leads nowhere from here; a twin charm does.
- **The server** (`Server`, `server.yml`): set `config.presets = "_WG/Wolfden/wolfden"` in its config and nothing else has to be changed. The preset `WGWolfden` lets players in once
  there is a hub. New ones wake up by the stone, those who have a home in a bed or on a bench in town. Rounds don't end by themselves: plan a restart a day.
- **Pages for staff** (`Boards`): the hub with a preview of the next one, the shops, people and homes, and events to begin or plan. They are boards
  (module `Boards`), so the web panel draws them without knowing any of it. In the game staff have [the panel](#the-panel).

Both `wg.shards.enabled` and `wg.den.enabled` have to be on. `wg.den.hub_form`, `wg.den.hub_folk` and `wg.den.hub_number` fix what the next hub is; left alone, all three are random. The number counts only for the hub the server builds by itself.

## Adding to it

- A kind of place is a `wgHubForm` (module `PlanetCities`). One with things that stand about, such as the tent camp, can be built once there is a `wgDenSite` for each kind of thing. One with building lots, such as the
  dense and the empty city, needs a `wgDenLook` (road, pavement, lamps, who lives there) and a `wgDenSite` for each use without a building, such as `Park`. Its houses are the plots of `PlanetCities`.
- A `wgDenSite` is one way to furnish such a thing: what stands where, and who lives there.
- What stands in the middle is a `wgDenAnchor`. The Scion is a stand-in for whatever holds the place together.
- A new reason for the stone to stir is one call to `WGDenSystem.Stir`.

## The Panel

Staff's window in the game (`Panel`), laid out as Shipmaster is. It opens from the Wolfden button on the Wolfgate admin tab, with
`wolfden [here | hub | people | server | start of a zone's id]`, and from the Wolfden verb (Admin category) on anything in a zone: a person, the stone, or
whatever stands on the ground. The verb opens it on that zone; opened with no zone named, it starts on the one the admin is in. Where there is no
Wolfden the window only says so.

Big page buttons along the bottom switch between its three pages.

**Zones** lists every zone with its state and who is there, with a search, a filter and a sort. The arrow in a row jumps the admin there: a ghost
to the middle, a body to free ground near it. The right side shows the open zone in tabs:

- **Overview**: kind, owner, last visit and save, size, the last fault, who is there, and what making, saving and loading it last cost. Wake, Put to
  Sleep and Save Now.
- **Home**: what the owner could change themselves (name, door, code, keepers, members, requests and invitations), and giving the home away.
- **Land**: new land for a home. For the hub, what it is made of, a picture of another one, and building it.
- **The Stone** (hub only): mood, harm and causes, to stir and to calm.
- **Events**: what comes next by itself and what could, an event to begin or plan, a voice, the weather, and End Events.
- **Danger**: take everybody out to the hub, go back to an older file, delete. A zone is only deleted with nobody in it, asleep or not, and the hub not
  at all.

**People** lists everybody who is on, with their zone, homes, where the edge leads them and what they hold a thought of. Staff take them to the hub, home or
to another player, and make a home for somebody who has none.

**Server** shows load control and its limits, how many zones are awake, the settings that make things happen by themselves, events for every zone
somebody is in, what is planned, and the hub's shops.

The Player Panel has a **Wolfden** tab with the player's zone and homes, also while they are away (`WGDenPlayerPanelSection`). It isn't listed on a
server without Wolfden.

`WGDenPanelPermissions` is the one table of flags: the server checks it on every message and the window greys what the viewer may not do. They are the
flags of the commands that do the same. Server opens the panel and is enough for what `wgden` and the boards do. Whatever `wgshard` does to a zone
(jumping there, waking, sleeping, saving, going back, deleting) needs Mapping as well, and so does emptying one. Weather needs Fun as well, as
`wolfweather` does. What can't be undone asks for a second press, and the server refuses it without one. Every change is written to the admin log with the
admin and what was changed, and with the zone or the player where it is about one.

The panel holds no rules of its own. It calls the functions the boards and commands call, in the system that has the data: `WGDenHomeSystem.Staff.cs`,
`WGDenEventSystem.Planned.cs`, `WGDenSystem.Preview.cs`, `WGDenShopSystem` and `WGShardSystem`. An open panel is looked at every two seconds. Only the page that is
shown is built, lists send the rows that changed, and everything else is sent when it is different.

Entry points: `WGDenPanelSystem` (`Open`, `Run`), `WGDenPanelEui`, `WGDenPanelWindow`. A new action is a `WGDenPanelAction`, its flags, a case in
`WGDenPanelSystem.Actions.cs` and a button made with `WGDenPanelDesk.Button`.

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
- [`Content.Server/_WG/Wolfden/Landings/WGDenAwaySystem.cs`](Landings/WGDenAwaySystem.cs)
- [`Content.Server/_WG/Wolfden/Landings/WGDenLandingPrototype.cs`](Landings/WGDenLandingPrototype.cs)
- [`Content.Server/_WG/Wolfden/Landings/WGDenLandingSystem.cs`](Landings/WGDenLandingSystem.cs)
- [`Content.Server/_WG/Wolfden/Landings/WGDenSpotComponent.cs`](Landings/WGDenSpotComponent.cs)
- [`Content.Server/_WG/Wolfden/Panel/WGDenPanelCommand.cs`](Panel/WGDenPanelCommand.cs)
- [`Content.Server/_WG/Wolfden/Panel/WGDenPanelEui.cs`](Panel/WGDenPanelEui.cs)
- [`Content.Server/_WG/Wolfden/Panel/WGDenPanelSystem.Actions.cs`](Panel/WGDenPanelSystem.Actions.cs)
- [`Content.Server/_WG/Wolfden/Panel/WGDenPanelSystem.cs`](Panel/WGDenPanelSystem.cs)
- [`Content.Server/_WG/Wolfden/Panel/WGDenPanelSystem.Data.cs`](Panel/WGDenPanelSystem.Data.cs)
- [`Content.Server/_WG/Wolfden/Panel/WGDenPlayerPanelSection.cs`](Panel/WGDenPlayerPanelSection.cs)
- [`Content.Server/_WG/Wolfden/Server/WGDenRuleComponent.cs`](Server/WGDenRuleComponent.cs)
- [`Content.Server/_WG/Wolfden/Server/WGDenRuleSystem.cs`](Server/WGDenRuleSystem.cs)
- [`Content.Server/_WG/Wolfden/WGDenCommand.cs`](WGDenCommand.cs)
- [`Content.Server/_WG/Wolfden/WGDenHubComponent.cs`](WGDenHubComponent.cs)
- [`Content.Server/_WG/Wolfden/WGDenHubSource.City.cs`](WGDenHubSource.City.cs)
- [`Content.Server/_WG/Wolfden/WGDenHubSource.cs`](WGDenHubSource.cs)
- [`Content.Server/_WG/Wolfden/WGDenPrototypes.cs`](WGDenPrototypes.cs)
- [`Content.Server/_WG/Wolfden/WGDenShopSystem.cs`](WGDenShopSystem.cs)
- [`Content.Server/_WG/Wolfden/WGDenStoneComponent.cs`](WGDenStoneComponent.cs)
- [`Content.Server/_WG/Wolfden/WGDenSystem.cs`](WGDenSystem.cs)
- [`Content.Server/_WG/Wolfden/WGDenSystem.Gates.cs`](WGDenSystem.Gates.cs)
- [`Content.Server/_WG/Wolfden/WGDenSystem.Preview.cs`](WGDenSystem.Preview.cs)
- [`Content.Server/_WG/Wolfden/WGDenSystem.Stone.cs`](WGDenSystem.Stone.cs)

### Shared

- [`Content.Shared/_WG/Wolfden/Homes/WGDenDoor.cs`](../../../Content.Shared/_WG/Wolfden/Homes/WGDenDoor.cs)
- [`Content.Shared/_WG/Wolfden/Homes/WGDenHomesMessages.cs`](../../../Content.Shared/_WG/Wolfden/Homes/WGDenHomesMessages.cs)
- [`Content.Shared/_WG/Wolfden/Homes/WGDenLandMessages.cs`](../../../Content.Shared/_WG/Wolfden/Homes/WGDenLandMessages.cs)
- [`Content.Shared/_WG/Wolfden/Panel/WGDenPanelMessages.cs`](../../../Content.Shared/_WG/Wolfden/Panel/WGDenPanelMessages.cs)
- [`Content.Shared/_WG/Wolfden/Panel/WGDenPanelPermissions.cs`](../../../Content.Shared/_WG/Wolfden/Panel/WGDenPanelPermissions.cs)
- [`Content.Shared/_WG/Wolfden/Panel/WGDenPanelTypes.cs`](../../../Content.Shared/_WG/Wolfden/Panel/WGDenPanelTypes.cs)
- [`Content.Shared/_WG/Wolfden/Panel/WGDenPlayerPanelData.cs`](../../../Content.Shared/_WG/Wolfden/Panel/WGDenPlayerPanelData.cs)
- [`Content.Shared/_WG/Wolfden/WGDenCVars.cs`](../../../Content.Shared/_WG/Wolfden/WGDenCVars.cs)
- [`Content.Shared/_WG/Wolfden/WGDenLimits.cs`](../../../Content.Shared/_WG/Wolfden/WGDenLimits.cs)
- [`Content.Shared/_WG/Wolfden/WGDenRespectComponent.cs`](../../../Content.Shared/_WG/Wolfden/WGDenRespectComponent.cs)
- [`Content.Shared/_WG/Wolfden/WGDenRespectSystem.cs`](../../../Content.Shared/_WG/Wolfden/WGDenRespectSystem.cs)
- [`Content.Shared/_WG/Wolfden/WGDenStone.cs`](../../../Content.Shared/_WG/Wolfden/WGDenStone.cs)
- [`Content.Shared/_WG/Wolfden/WGDenVisitorComponent.cs`](../../../Content.Shared/_WG/Wolfden/WGDenVisitorComponent.cs)

### Client

- [`Content.Client/_WG/Wolfden/Homes/WGDenHomesEui.cs`](../../../Content.Client/_WG/Wolfden/Homes/WGDenHomesEui.cs)
- [`Content.Client/_WG/Wolfden/Homes/WGDenHomesWindow.cs`](../../../Content.Client/_WG/Wolfden/Homes/WGDenHomesWindow.cs)
- [`Content.Client/_WG/Wolfden/Homes/WGDenLandEui.cs`](../../../Content.Client/_WG/Wolfden/Homes/WGDenLandEui.cs)
- [`Content.Client/_WG/Wolfden/Panel/Tabs/WGDenDangerTab.cs`](../../../Content.Client/_WG/Wolfden/Panel/Tabs/WGDenDangerTab.cs)
- [`Content.Client/_WG/Wolfden/Panel/Tabs/WGDenEventsTab.cs`](../../../Content.Client/_WG/Wolfden/Panel/Tabs/WGDenEventsTab.cs)
- [`Content.Client/_WG/Wolfden/Panel/Tabs/WGDenHomeTab.cs`](../../../Content.Client/_WG/Wolfden/Panel/Tabs/WGDenHomeTab.cs)
- [`Content.Client/_WG/Wolfden/Panel/Tabs/WGDenLandTab.cs`](../../../Content.Client/_WG/Wolfden/Panel/Tabs/WGDenLandTab.cs)
- [`Content.Client/_WG/Wolfden/Panel/Tabs/WGDenOverviewTab.cs`](../../../Content.Client/_WG/Wolfden/Panel/Tabs/WGDenOverviewTab.cs)
- [`Content.Client/_WG/Wolfden/Panel/Tabs/WGDenStoneTab.cs`](../../../Content.Client/_WG/Wolfden/Panel/Tabs/WGDenStoneTab.cs)
- [`Content.Client/_WG/Wolfden/Panel/Tabs/WGDenZoneTab.cs`](../../../Content.Client/_WG/Wolfden/Panel/Tabs/WGDenZoneTab.cs)
- [`Content.Client/_WG/Wolfden/Panel/WGDenEventsPart.cs`](../../../Content.Client/_WG/Wolfden/Panel/WGDenEventsPart.cs)
- [`Content.Client/_WG/Wolfden/Panel/WGDenPanelDesk.cs`](../../../Content.Client/_WG/Wolfden/Panel/WGDenPanelDesk.cs)
- [`Content.Client/_WG/Wolfden/Panel/WGDenPanelEui.cs`](../../../Content.Client/_WG/Wolfden/Panel/WGDenPanelEui.cs)
- [`Content.Client/_WG/Wolfden/Panel/WGDenPanelList.cs`](../../../Content.Client/_WG/Wolfden/Panel/WGDenPanelList.cs)
- [`Content.Client/_WG/Wolfden/Panel/WGDenPanelText.cs`](../../../Content.Client/_WG/Wolfden/Panel/WGDenPanelText.cs)
- [`Content.Client/_WG/Wolfden/Panel/WGDenPanelWindow.cs`](../../../Content.Client/_WG/Wolfden/Panel/WGDenPanelWindow.cs)
- [`Content.Client/_WG/Wolfden/Panel/WGDenPeoplePage.cs`](../../../Content.Client/_WG/Wolfden/Panel/WGDenPeoplePage.cs)
- [`Content.Client/_WG/Wolfden/Panel/WGDenPlanView.cs`](../../../Content.Client/_WG/Wolfden/Panel/WGDenPlanView.cs)
- [`Content.Client/_WG/Wolfden/Panel/WGDenPlayerPanelControl.cs`](../../../Content.Client/_WG/Wolfden/Panel/WGDenPlayerPanelControl.cs)
- [`Content.Client/_WG/Wolfden/Panel/WGDenPlayerPicker.cs`](../../../Content.Client/_WG/Wolfden/Panel/WGDenPlayerPicker.cs)
- [`Content.Client/_WG/Wolfden/Panel/WGDenServerPage.cs`](../../../Content.Client/_WG/Wolfden/Panel/WGDenServerPage.cs)
- [`Content.Client/_WG/Wolfden/Panel/WGDenZonesPage.cs`](../../../Content.Client/_WG/Wolfden/Panel/WGDenZonesPage.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Wolfden/DenBoardTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Wolfden/DenBoardTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Wolfden/DenEventTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Wolfden/DenEventTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Wolfden/DenHomeRulesTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Wolfden/DenHomeRulesTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Wolfden/DenHomeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Wolfden/DenHomeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Wolfden/DenHubTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Wolfden/DenHubTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Wolfden/DenLandingTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Wolfden/DenLandingTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Wolfden/DenPanelTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Wolfden/DenPanelTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Wolfden/DenServerTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Wolfden/DenServerTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Wolfden/camp.yml`](../../../Resources/Prototypes/_WG/Wolfden/camp.yml)
- [`Resources/Prototypes/_WG/Wolfden/city.yml`](../../../Resources/Prototypes/_WG/Wolfden/city.yml)
- [`Resources/Prototypes/_WG/Wolfden/deep.yml`](../../../Resources/Prototypes/_WG/Wolfden/deep.yml)
- [`Resources/Prototypes/_WG/Wolfden/events.yml`](../../../Resources/Prototypes/_WG/Wolfden/events.yml)
- [`Resources/Prototypes/_WG/Wolfden/homes.yml`](../../../Resources/Prototypes/_WG/Wolfden/homes.yml)
- [`Resources/Prototypes/_WG/Wolfden/hub.yml`](../../../Resources/Prototypes/_WG/Wolfden/hub.yml)
- [`Resources/Prototypes/_WG/Wolfden/landings.yml`](../../../Resources/Prototypes/_WG/Wolfden/landings.yml)
- [`Resources/Prototypes/_WG/Wolfden/server.yml`](../../../Resources/Prototypes/_WG/Wolfden/server.yml)
- [`Resources/Prototypes/_WG/Wolfden/shops.yml`](../../../Resources/Prototypes/_WG/Wolfden/shops.yml)
- [`Resources/Prototypes/_WG/Wolfden/twin.yml`](../../../Resources/Prototypes/_WG/Wolfden/twin.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Wolfden/boards.ftl`](../../../Resources/Locale/en-US/_WG/Wolfden/boards.ftl)
- [`Resources/Locale/en-US/_WG/Wolfden/commands.ftl`](../../../Resources/Locale/en-US/_WG/Wolfden/commands.ftl)
- [`Resources/Locale/en-US/_WG/Wolfden/events.ftl`](../../../Resources/Locale/en-US/_WG/Wolfden/events.ftl)
- [`Resources/Locale/en-US/_WG/Wolfden/homes.ftl`](../../../Resources/Locale/en-US/_WG/Wolfden/homes.ftl)
- [`Resources/Locale/en-US/_WG/Wolfden/hub.ftl`](../../../Resources/Locale/en-US/_WG/Wolfden/hub.ftl)
- [`Resources/Locale/en-US/_WG/Wolfden/landings.ftl`](../../../Resources/Locale/en-US/_WG/Wolfden/landings.ftl)
- [`Resources/Locale/en-US/_WG/Wolfden/panel.ftl`](../../../Resources/Locale/en-US/_WG/Wolfden/panel.ftl)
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
