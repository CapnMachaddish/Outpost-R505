# Ghost

The ghost menu, in place of the upstream ghost warp window: a dock at the left edge that lists everything a ghost can
follow or warp to and leaves the game in view beside it. It stands right beside the action buttons, however many columns of them
there are, and keeps clear of the top bar, the chat, the alerts, the ghost buttons, the hands and inventory of a ghost with a
body, and the separate bar (`GhostOrbitRoom`). It follows them as they change until it is dragged, and then stays where it was put.
It is as wide as its top row of buttons needs at the text size in use, unless it was pulled to another width. The button beside
Close moves it into an OS window of its own (`WindowPopoutUIController`), which then sees to its place and size.
A running vote stays in view: the dock starts under it, or the vote goes over a dock that was dragged there or has no room below
(`GhostOrbitVotes`).

- **Tabs.** People & Ships has everybody, their ships, the live events, ghosts and NPCs. Places has the sector's stations,
  worlds and the like, a section for each kind. Pins and recent targets show in the tab they belong to, Next and Previous stay
  in the tab in use, and the menu remembers that tab for the round.
- **Groups.** By ship or station (the default), by faction, by status, or by player company, where a ship goes with its owner's
  if the list says whose it is. A station is a group here only while somebody is on
  it. A ship's group names its owner, with a way to them
  when they are elsewhere, and lists who is aboard, the owner first. The groups nearest the ghost come first; distances are
  worked out when the menu opens, on a regroup and on Refresh, since following somebody would reorder the list all the
  time. Above the groups are the live events, with the notices of the last ten minutes, and pinned and recent targets.
  Below them are ghosts and NPCs, both folded. The button at the end of the tabs folds every section of the tab, or opens them all
  when they are all folded; a search has them open without changing that.
- **Search and filters.** One search looks through both tabs, and each tab says how many it found. It finds only what the list
  shows; an admin's also finds the named warp points inside a place. Every word has to match something about a target: name, job, ship, faction or its tag, place,
  status, or username for an admin. Enter takes the best match, the arrow keys move and Escape closes. Three
  drop-downs, Faction, Status and Where (Places has no Status), each take several picks and combine. An entry says how many rows it
  would leave next to the search and the other two (`GhostOrbitModel.Options`, worked out only while the list is open and
  something changed). A ghost or an NPC is of no faction. Every faction that a job belongs to is in the Faction list, dimmed and with
  a 0 while there is nobody of it to show; it can be picked and waits for the first.
  Alive, Critical, SSD and Dead are always in the Status list the same way. Factions without a job, and the unaligned, are
  listed only while somebody of them is. Both sides take a faction's name, letters and colour from `GhostOrbitFactions`.
- **Rows.** A click warps and unfolds the row itself: ship, place and faction where the row doesn't say them already, and
  buttons for their ship, a pin and a ping. An arrow at the end of each row points at its target; the arrows are aimed every
  frame, but only those in view, and without laying anything out again. A narrow dock cuts the job before the name. A ship its
  owner isn't aboard stands on a line under them, with a bar for how whole it is (`ShipCondition` module). By faction, people
  go by job weight as on a crew manifest, then by name. The pointer on an entry outlines its target in the ghost's own view,
  only on the client and only if it is there to see. "Hurt" marks somebody whose health fell within the last half minute, by the lists the client was sent. Rows are
  kept from one update to the next, and nothing moves while the pointer is on the list.
- **Happening Now.** An event the player clicked stays after its end, marked as over, until they pick something else or fold it.
- **Now Watching.** A bar at the foot of the dock with whom the ghost orbits, Next, Previous, their ship and a pin. When the orbit ends it keeps
  the name, with Resume. After a warp the menu stays open (the default) or folds up into the bar; or the bar has a place of
  its own above the ghost buttons. That and what Next goes through are behind the menu's gear and in Options >
  Wolfgate > Interface.
- **Wide.** The table button turns the dock into a table of everybody that sorts by any column. Places keep their list.
  It is as wide as the chat leaves room for. The settings say which columns it has, and dragging a heading moves its column.
  Company is the player-run company on the ID, the same that anybody reads by examining it, so it is in every ghost's list; Faction
  is the side they play for.
- **Sizes.** Text, icons, spacing and the number of columns in the list are settings, behind the gear and in the options, and
  apply at once. With more than one column there is no wide table.
- **Pings and the auto-observer.** The bullhorn and the binoculars beside the search box; the `GhostEvents` module does the
  rest, with a request of its own that is far smaller than the list. While the auto-observer runs, a line says what it watches
  and why, with Stop.

**Right click.** On a person or a ghost it opens a short menu with Follow and Hide This Player. The `GhostHide` module does the
hiding, and leaves whoever a player hid out of every answer to them (`GhostOrbitSystem.GhostHide.cs`).

**Admins** also get usernames under the names, also for the dead and the disconnected, with playtime, bank balance, an antagonist mark, buttons
for the Player Panel, notes and admin help (each only with the permission its command needs), the usual context menu on a right click on an
entry or a ship's header, other admins' ghosts and admin-only warp points. The server puts these in the list for active admins
only, and the client drops that list when they step down. Everybody else's list never has them. It also never links a ship
to its owner by account, which would show that two characters are one player: their link needs a listed character with the
name on the deed.

**Whose somebody is.** A person's faction is the company they spawned with, whatever card they carry. Somebody without one, such as
a cyborg that was built, goes by the ID card in their ID slot or, for a cyborg, in its hands and modules; a spare card counts
for the job it was printed for. An AI, and a cyborg an AI is out in, goes by the ship or station of its core if there is no card.

**Places.** The sections and their order are `wgGhostPlaces` prototypes (`Resources/Prototypes/_WG/Ghost/places.yml`):
Caelestinus, factions, nodes and anchors, planets, stations and outposts, planet sites, wrecks, then objects. A place sorts
itself by what it is (`WGGhostPlaceKind`). It is a faction's when its grid carries a company or most of the jobs it offers
belong to one, so a new faction station needs no entry. Name a point of interest or game map under `stations` only when it
belongs in another section, as Caelestinus Central and Zeta Node do, and under `companies` when its jobs point at the wrong
company, as Freeport Camelot's do. What holds the sector's cells for a faction, an ADS node or a Reaver stronghold, is with the
anchors. A place whose warp points are all for admins, or whose point of interest hides its warp, is in an admin's list only. So is an encounter
kept off the map. A folded menu's answer about one target goes by the same rules as the list (`HullHidden`).

**Planets.** A planet is one entry with its layers: Space is around its body on the sector map, Orbit the top layer of its own
map, and Planetside the ground with the air over it and the caves under it. The orbital marker (`WGOrbitBeacon`) is in no list. The
row has a button for each layer, or opens into a line for each (`wg.ghost_menu.planets`), and a click on its name goes where most
people are. Orbit and Planetside, and how many people are there, are for admins: the server leaves them out of everybody else's list
and refuses the way there (`GhostOrbitLayerEvent`). People in space count for the nearest planet within the range a ship can enter
its orbit from (`WGOrbitLayerComponent.Range`), by the positions in the list. Planetside is the ground under the orbital marker; where
no terrain has been made there yet, which a ghost would see nothing of, it is the planetary site nearest to it.

**What the list holds.** `GhostOrbitTarget` is one entry. A ship is one entry by its grid, whatever warp points it carries, and
so is a place. A named warp point in a place goes with it: the opened row has a button for each. Somebody afloat or on a
planet's ground is aboard neither. NPCs are only
counted until a menu asks for them, by opening their group or with a search of three letters. A folded menu asks about the
one target it shows every 2 s (`GhostOrbitWatchRequestEvent`) and gets no list, except for Next and Previous, which don't go
by one older than 6 s. An open menu asks the same way about a target its list doesn't have.

**Ghost hearing.** The hearing toggle on a ghost's action bar is saved on the player's client (`wg.ghost.hear_all`, also
"Hear Everyone While a Ghost" in Options > Wolfgate > Chat) and `WGGhostHearingSystem` applies it to each new ghost they
get, admin ghosts included.

Live events are things that are happening, not things that exist. They include the game loop's own: armed warheads, planted nuclear drop beacons, Monolith
Scions once they sing (with their stage) and the Choir's flesh ships; armed nukes, singularities, tesla balls, rifts and
anything with `GhostInterestComponent`. A safe warhead, an idle nuke, a quiet Scion and the nuclear disk are under Objects in
Places instead. The others are
the events the `GhostEvents` module finds: ship fights, sites with people at them, anomalies, boardings and more. The
most urgent come first (`GhostOrbitTarget.Urgency`), then the newest (`StartedAt`). For
ghosts, chat and radio messages also carry a link that orbits their sender.

**Ghost notices**, after SS13's ghost alerts: when something worth watching happens, every ghost gets a chip down the
right of the screen (the source's sprite, a heading, a line and a draining bar, 30 s by default; an anchor breach lasts 45 s and a drop beacon until it lands) and a chat line. Clicking either
orbits the source; right-click dismisses a chip. Sent for a parasite infection and a larva bursting, the Choir's song
offered, answered or turning someone Remade, a corpse offered at a Scion's Tap, a Scion climbing a stage, a flesh ship
launched at an anchor, a drop beacon planted, a warhead armed or counting down, and a primary anchor falling. The same
notice about the same source is held back for 20 s. The server keeps the last 32
notices, and the menu shows a new ghost those of the last ten minutes whose source still exists. Other systems call `GhostNoticeSystem.Notify`.

The server builds a list at most once per `wg.ghost.orbit_share_seconds` (4) for ordinary ghosts and once for admins, each
with or without NPCs, and gives each ghost that list without themselves, since a build walks every mob in the world.

Entry points. Client: `GhostOrbitSystem` (requests, whom the ghost watches, chat links), `GhostOrbitModel` (grouping,
search, order and tours, with no controls in it), `GhostOrbitWindow` (the dock), `GhostOrbitList` and `GhostOrbitTable`,
`GhostOrbitTableColumns` (its columns), `GhostOrbitBar` with `GhostOrbitBarSystem` for the separate one, and `GhostOrbitLook` (fonts, boxes and colours of the
skin). Server: `GhostOrbitSystem` (the list and orbit requests) with `GhostOrbitSystem.Grouping.cs` (faction, place,
owners, accounts and which events are live), `GhostOrbitSystem.Places.cs` (hulls, places and their sections), `GhostOrbitSystem.GameMode.cs` (the game loop's events) and
`GhostOrbitSystem.LiveEvents.cs` (the rows of the `GhostEvents` module). Then `GhostInterestComponent`, and the server and
client `GhostNoticeSystem` with `GhostNoticeChip`.

**Look.** In Wolfgate Retro the casing and the readout are old equipment, with one chipped corner and one key off another
machine, and the bar, the selection and an opened row are new glass clamped onto it (`WolfgateSkin.NewEra`). Wolfgate is new
throughout. The casing art comes from the `Stylesheets` texture generator.

Colour comes in four families, and each has a word or an icon with it. A company's own colour says whose something is: on the
header of its ship or station, down the edge of a row, and in its tag. The skin's `Spectrum`, seven washed-out hues in Retro and
seven neon ones in Wolfgate, says what kind of thing it is: live events by `WGLiveEventKind`, sections of places, statuses.
Good to danger is health. The new-era accent is what the player picked. `GhostOrbitLook` holds all of them, lightens a company
colour that is too dark to see (`Mark`), and never writes text in one.

**Orbit diagnostics.** To find out why a ghost's orbit ends, the ghost's player runs `cvar wg.ghost.orbit_diagnostics true`
in the client console before orbiting; the cvar is not saved, so it resets on restart. The client
`GhostOrbitDiagnosticsSystem` then logs a warning (sawmill `wg.ghost.orbit`) each time the orbit ends, and how:
- a stop run on the client, with a stack trace that names the caller;
- the follow removed by a server state, which means the server ended it;
- a move input while orbiting, with the old and new buttons;
- the ghost leaving its target while still following it.

The lines show in the client console and in the launcher's `logs/client.stdout.log`.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Ghost/GhostNoticeSystem.cs`](GhostNoticeSystem.cs)
- [`Content.Server/_WG/Ghost/GhostOrbitSystem.Condition.cs`](GhostOrbitSystem.Condition.cs)
- [`Content.Server/_WG/Ghost/GhostOrbitSystem.cs`](GhostOrbitSystem.cs)
- [`Content.Server/_WG/Ghost/GhostOrbitSystem.GameMode.cs`](GhostOrbitSystem.GameMode.cs)
- [`Content.Server/_WG/Ghost/GhostOrbitSystem.Grouping.cs`](GhostOrbitSystem.Grouping.cs)
- [`Content.Server/_WG/Ghost/GhostOrbitSystem.LiveEvents.cs`](GhostOrbitSystem.LiveEvents.cs)
- [`Content.Server/_WG/Ghost/GhostOrbitSystem.People.cs`](GhostOrbitSystem.People.cs)
- [`Content.Server/_WG/Ghost/GhostOrbitSystem.Places.cs`](GhostOrbitSystem.Places.cs)
- [`Content.Server/_WG/Ghost/GhostOrbitSystem.Planets.cs`](GhostOrbitSystem.Planets.cs)
- [`Content.Server/_WG/Ghost/WGGhostHearingSystem.cs`](WGGhostHearingSystem.cs)

### Shared

- [`Content.Shared/_WG/Ghost/FollowerSystem.Save.cs`](../../../Content.Shared/_WG/Ghost/FollowerSystem.Save.cs)
- [`Content.Shared/_WG/Ghost/GhostInterestComponent.cs`](../../../Content.Shared/_WG/Ghost/GhostInterestComponent.cs)
- [`Content.Shared/_WG/Ghost/GhostNoticeEvents.cs`](../../../Content.Shared/_WG/Ghost/GhostNoticeEvents.cs)
- [`Content.Shared/_WG/Ghost/GhostOrbitDiagnosticsCVars.cs`](../../../Content.Shared/_WG/Ghost/GhostOrbitDiagnosticsCVars.cs)
- [`Content.Shared/_WG/Ghost/GhostOrbitEvents.cs`](../../../Content.Shared/_WG/Ghost/GhostOrbitEvents.cs)
- [`Content.Shared/_WG/Ghost/GhostOrbitFactions.cs`](../../../Content.Shared/_WG/Ghost/GhostOrbitFactions.cs)
- [`Content.Shared/_WG/Ghost/WGGhostHearing.cs`](../../../Content.Shared/_WG/Ghost/WGGhostHearing.cs)
- [`Content.Shared/_WG/Ghost/WGGhostMenu.cs`](../../../Content.Shared/_WG/Ghost/WGGhostMenu.cs)
- [`Content.Shared/_WG/Ghost/WGGhostPlacesPrototype.cs`](../../../Content.Shared/_WG/Ghost/WGGhostPlacesPrototype.cs)

### Client

- [`Content.Client/_WG/Ghost/GhostNoticeChip.cs`](../../../Content.Client/_WG/Ghost/GhostNoticeChip.cs)
- [`Content.Client/_WG/Ghost/GhostNoticeSystem.cs`](../../../Content.Client/_WG/Ghost/GhostNoticeSystem.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitBar.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitBar.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitBarSystem.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitBarSystem.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitCard.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitCard.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitDiagnosticsSystem.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitDiagnosticsSystem.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitDropDown.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitDropDown.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitFilter.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitFilter.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitGroup.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitGroup.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitHeading.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitHeading.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitLayout.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitLayout.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitLinkTag.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitLinkTag.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitList.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitList.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitLook.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitLook.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitModel.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitModel.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitRoom.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitRoom.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitRow.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitRow.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitSection.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitSection.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitSettings.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitSettings.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitSystem.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitSystem.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitSystem.Verbs.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitSystem.Verbs.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitSystem.View.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitSystem.View.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitTable.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitTable.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitTableColumns.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitTableColumns.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitText.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitText.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitVotes.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitVotes.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitWindow.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitWindow.cs)
- [`Content.Client/_WG/Ghost/WGGhostHearingSystem.cs`](../../../Content.Client/_WG/Ghost/WGGhostHearingSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Ghost/GhostHearingChoiceTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Ghost/GhostHearingChoiceTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Ghost/GhostNoticeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Ghost/GhostNoticeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Ghost/GhostOrbitConsoleTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Ghost/GhostOrbitConsoleTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Ghost/GhostOrbitFactionTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Ghost/GhostOrbitFactionTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Ghost/GhostOrbitGroupingTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Ghost/GhostOrbitGroupingTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Ghost/GhostOrbitListTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Ghost/GhostOrbitListTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Ghost/GhostOrbitModelTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Ghost/GhostOrbitModelTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Ghost/GhostOrbitNullspaceTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Ghost/GhostOrbitNullspaceTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Ghost/GhostOrbitShareTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Ghost/GhostOrbitShareTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Ghost/GhostOrbitWindowTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Ghost/GhostOrbitWindowTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Ghost/GhostPlacesTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Ghost/GhostPlacesTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Ghost/GhostPlanetLayersTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Ghost/GhostPlanetLayersTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Ghost/GhostPlanetPoiTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Ghost/GhostPlanetPoiTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Ghost/GhostRoleRemovalTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Ghost/GhostRoleRemovalTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Ghost/GhostWhisperTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Ghost/GhostWhisperTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Ghost/PdaActivationTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Ghost/PdaActivationTest.cs)

### Unit tests

- [`Content.Tests/_WG/Ghost/GhostOrbitBalanceTest.cs`](../../../Content.Tests/_WG/Ghost/GhostOrbitBalanceTest.cs)
- [`Content.Tests/_WG/Ghost/GhostOrbitLayoutTest.cs`](../../../Content.Tests/_WG/Ghost/GhostOrbitLayoutTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Ghost/places.yml`](../../../Resources/Prototypes/_WG/Ghost/places.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Ghost/ghost-hearing.ftl`](../../../Resources/Locale/en-US/_WG/Ghost/ghost-hearing.ftl)
- [`Resources/Locale/en-US/_WG/Ghost/ghost-menu.ftl`](../../../Resources/Locale/en-US/_WG/Ghost/ghost-menu.ftl)
- [`Resources/Locale/en-US/_WG/Ghost/ghost-notice.ftl`](../../../Resources/Locale/en-US/_WG/Ghost/ghost-notice.ftl)
- [`Resources/Locale/en-US/_WG/Ghost/ghost-orbit.ftl`](../../../Resources/Locale/en-US/_WG/Ghost/ghost-orbit.ftl)

## Non-modular edits

- [`Content.Client/UserInterface/BoundKeyHelpers.cs`](../../../Content.Client/UserInterface/BoundKeyHelpers.cs): most names are the key itself, such as "0", which has no string to look up and logged a warning
- [`Content.Client/UserInterface/Systems/Chat/ChatUIController.cs`](../../../Content.Client/UserInterface/Systems/Chat/ChatUIController.cs): orbit link for ghosts
- [`Content.Client/UserInterface/Systems/Ghost/GhostUIController.cs`](../../../Content.Client/UserInterface/Systems/Ghost/GhostUIController.cs)
  - GhostOrbitWindow fetches its own targets through GhostOrbitSystem.
  - GhostOrbitWindow sends its own orbit requests, no WarpClicked
  - orbit window has no WarpClicked; also unsubscribe the ghostnado button
  - the orbit window requests its targets when it opens
  - the menu docks where the player left it
- [`Content.Client/UserInterface/Systems/Ghost/Widgets/GhostGui.xaml.cs`](../../../Content.Client/UserInterface/Systems/Ghost/Widgets/GhostGui.xaml.cs): orbit menu replaces GhostTargetWindow
- [`Content.IntegrationTests/PoolManager.Cvars.cs`](../../../Content.IntegrationTests/PoolManager.Cvars.cs): tests read the orbit list right after changing the world
- [`Content.Server/Chat/Systems/ChatSystem.cs`](../../Chat/Systems/ChatSystem.cs): a ghost that hears all heard fragments from 2 to 5 m, and every word from further
- [`Content.Server/Ghost/GhostSystem.cs`](../../Ghost/GhostSystem.cs): the player's client saves the choice for their next ghost
- [`Content.Server/Ghost/Roles/GhostRoleSystem.cs`](../../Ghost/Roles/GhostRoleSystem.cs)
  - a role already being removed never unregisters again, and its entry broke the count once its body was gone
  - a dead or critical body stays off the list until OnMobStateChanged revives it
- [`Content.Server/Radio/EntitySystems/RadioSystem.cs`](../../Radio/EntitySystems/RadioSystem.cs): ghost orbit link
- [`Content.Shared/Follower/FollowerSystem.cs`](../../../Content.Shared/Follower/FollowerSystem.cs): only followers inside the saved entities let go; saving an item dropped every orbit on its map

<!-- WOLFGATE-GENERATED END -->
