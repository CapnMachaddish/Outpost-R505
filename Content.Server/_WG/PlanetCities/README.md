# PlanetCities

Cities on planet surfaces, in two kinds.

**Fixed cities** are hand-made multi-level maps stamped onto a world every round at a random spot, as a
`wgFixedCity` prototype. Crocus (Monolith's Jianghui Industrial, `WGCityCrocus`) is the first, on Asclepiu. The
city's game map gives everything: its main map goes on the ground, its maps above (`CEStationZLevels`) on the
world's flight layers as static grids held up like mapped islands, and its maps below on the cavern, or on empty
layers this module adds when the world has no cavern. Each level is loaded as a plain grid and merged in by the POI
site code, so Monolith's map files are used as they are; it loads whole, since a level's buildings don't touch and a grid
free to split would lose all but one of them. The street's holes over stairs on the level below stay open and pinned, as
stairwells, so the biome doesn't grow over them. The game map's station is created over the city's grids
(the whole ground included), so it is joinable with the game map's jobs and spawn points; `joinable: false` (Crocus)
drops the station's jobs, so the city stays off the join list. The prototype lists
prototypes to swap on load (Crocus's indestructible rock and walls become ordinary ones, its observer spawns go, and
the bare computer on its reception counter becomes a field contracts board)
and road entrances cut from the city's streets to the edge of its footprint, where the world's roads join. A
fixed city is placed before the world's other sites; one that finds no room is left out with a warning. Bare rock on
the levels below the street (`terrain`) is dropped before loading where the layer under the world grows its own: the
cavern, or the cavern's rock without its mouths on a world with caverns off. The city is built a level per tick,
during the world's preload. Whatever has become of it, its `residents` (Crocus: 24 to 36 civilians with the odd dealer or
conspiracy nut, `WGCityResidents`) live in its rooms: standing on bare roofed floor on every level, the ground floor, the
upper levels and the underground each (`ground`/`upper`/`lower`), one on every level that has room and the rest in
proportion to each level's floor, a few tiles apart and clear of the spawn points. They wake like any NPC, when a player is
near on their map, so the ones in the towers wait for someone on that flight layer. Each round it also rolls one of its
`fates`: left alone, or overrun by groups of something (Crocus: zombies, spiders, crazy camps or aberrant flesh), kept
clear of its spawn points. A fate's `indoorShare` of its groups settle on roofed floor instead of the open streets, upstairs
too with `upperLevels`; only groups in the open get the fate's `gathering` props.

**Generated cities** will be a city boundary cut into blocks by a street grid, blocks filled wall to wall with
mapped plots, up to two floors above the street and a basement on the sewer level, and a sewer network under every
street. Only the mapping side exists so far: the plot and sewer templates, the markers the generator will read, and
a test that holds every city map to the rules below. The generator itself is not written yet.

Templates are written by `python Tools/_WG/PlanetCities/templates.py` into
`Resources/Maps/_WG/PlanetCities/Templates`; `--preview DIR` also draws them as PNGs. Copy one to start a new plot;
don't edit the templates in place, the script overwrites them.

## Hubs

A hub is a whole place around a clearing, for servers where people wake up in one. `WGHubPlanner` works it out from two
numbers, without a server or a map. Module `Wolfden` builds it.

- **The middle** (`PlanCentre`) comes from the season's number, so people can learn it: a clearing with a ragged outline,
  the road along it, ten plots of 12 by 12 for players' shops and five ways out. `WGHubCentreSettings` has the measures.
- **Everything beyond** (`Plan`) is new for each number. Streets repeat the outline of the clearing further out, so there is
  no grid. Building lots fill what the streets leave, square to the world and nearest to the clearing first; the leftover
  corners become yards.
- **A form** (`wgHubForm`, `Resources/Prototypes/_WG/PlanetCities/hubs.yml`) says what kind of place it is: a dense city, a tent
  camp, a wreck yard. It has either lots or things that stand about, such as tents and hulls. A new form is one entry.
- **Who is there** is given apart from the form. With only players in it a hub has no shops, and its homes are shut.

`HubPlannerTest` checks for many numbers that nothing overlaps, leaves the ground or stands in the clearing, and that every
building, every shop plot and all four edges can be reached on foot.

- **Buildings.** `WGHubBuilder` picks a plot for each lot that wants one, turns it so that its front door opens on a street and stands it at
  that edge. The ground floors come from `WGCityPlotSystem`, which reads each map file once. Of a thing in it only the prototype, the place and the
  rotation are kept: a mapper who wants something special in a plot makes a prototype of it.

## Plots

A plot is one building, one map file per floor, in `Resources/Maps/_WG/PlanetCities/Plots/<district>/`, or in
`Resources/Maps/_Mono/Crocus/Plots/<district>/` if it was cut from Crocus:
`<name>_ground.yml` (required), `<name>_upper1.yml`, `<name>_upper2.yml` and `<name>_basement.yml`. Upper floors go on
the planet's two flight layers above the ground and the basement on the cavern layer below, where the sewers are.

- **Size.** 8 to 32 tiles a side in steps of 4. The templates cover 8x8, 8x12, 12x12, 12x16, 16x16 and 16x24. Every
  floor of a plot has the same size and lines up with the ground floor.
- **Full rectangle.** Every tile of the rectangle has a floor, outside walls included. Nothing outside it.
- **Facing.** The street is south (the bottom row). The generator rotates the plot to face its street.
- **Front door.** At least one door on the bottom row of the ground floor, with a `WGCityFrontDoor` marker on the same
  tile. Storefronts can be windows and glass doors along the whole row.
- **Back door.** Optional, on the top row of the ground floor, marked `WGCityBackDoor`. Used when the plot backs onto
  an alley.
- **Yards.** A building may be smaller than its plot. It stands at the street edge, and the ground beside and behind it is
  open floor without a roof.
- **Shared walls.** The outside walls sit on the rectangle's edge, but for a yard. Neighbouring plots stand wall to wall; the
  generator keeps one wall where two meet, so don't leave the side edges open.
- **Stairs.** `WGCityStairs` marks the foot of stairs on a floor; the floor above has `WGCityStairwell` on the same
  tile, which the generator opens. The ground floor's stairs go up to `upper1`; a basement's stairs come up into the
  ground floor. Keep the tiles in front of them clear. The templates use the back-left corner for going up and the
  back-right corner for the basement.
- **Basement to sewer.** Optional: a door in a basement's outside wall marked `WGCitySewerLink` opens onto the sewer
  tunnel behind it if one runs there.
- **District.** The folder name is the district: `shops`, `homes`, `bars`, `clinics`, `police`, `industrial`,
  `warehouses`, `civic`, `lots` (empty lots, parks). The generator mixes districts by these.
- **Who's there.** Leave NPCs and loot as spawners, not placed mobs, so the generator can make a block lived-in,
  abandoned or hostile.
- **Roofs.** Every tile of every floor is roofed in the templates; keep it, it's what makes the inside indoors.

### Plots cut from maps we have

`python Tools/_WG/PlanetCities/cut_plots.py` cuts plots out of finished maps by the list in `plots.yml`: a box, the side its
street is on, and a district. It turns the building until its street is in the south, pads it to an allowed size, puts the
markers on its street and alley doors, and roofs what is shut in. Wiring, stairs, spawn points, weapons and money stay
behind, and lights become ones that need no cable. It says what a mapper has to look at, such as a room nobody can reach.

A cut is only a start. Once somebody has worked on a plot, its file is what counts: the script never cuts it again unless
asked for by name with `--force`.

The street plots come from Crocus (Monolith's Jianghui Industrial by starch, kasature90 and others, Monolith #4806 to #4853). The
rest come from the sites in `PlanetPois`, by the mappers of Wolfgate. A plot has the license of the map it was cut from.

## Sewers

Sewer pieces are 8x8 cells (16x16 for a chamber) in `Resources/Maps/_WG/PlanetCities/Templates/Sewers/`, laid under the
streets and rotated to fit. A 6-wide tunnel with a two-tile channel of moving water (`CEWaterMoving`, half speed to
wade) and catwalks where it turns.

- Every opening has a `WGCitySewerLink` marker on its middle edge tile; pieces join where links meet.
- `WGCityManhole` marks a walkway tile with a ladder up to the street.
- Templates: straight, corner, tee, cross, dead end, manhole straight and a 16x16 chamber. More kinds (outfall, pump
  room, collapsed tunnel, gang den) just need the same rules.

`CityTemplateTest` checks all of this for every map under `Resources/Maps/_WG/PlanetCities`.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/PlanetCities/Plots/WGCityPlot.cs`](Plots/WGCityPlot.cs)
- [`Content.Server/_WG/PlanetCities/Plots/WGCityPlotSystem.cs`](Plots/WGCityPlotSystem.cs)
- [`Content.Server/_WG/PlanetCities/WGHubBuilder.cs`](WGHubBuilder.cs)
- [`Content.Server/_WG/PlanetCities/WGHubFormPrototype.cs`](WGHubFormPrototype.cs)
- [`Content.Server/_WG/PlanetCities/WGHubPlan.cs`](WGHubPlan.cs)
- [`Content.Server/_WG/PlanetCities/WGHubPlanner.cs`](WGHubPlanner.cs)
- [`Content.Server/_WG/PlanetCities/WGPlanetCitiesComponent.cs`](WGPlanetCitiesComponent.cs)
- [`Content.Server/_WG/PlanetCities/WGPlanetCitySystem.cs`](WGPlanetCitySystem.cs)
- [`Content.Server/_WG/PlanetCities/WGPlanetPoiSystem.Cities.cs`](WGPlanetPoiSystem.Cities.cs)
- [`Content.Server/_WG/PlanetCities/WGPlanetPoiSystem.CityFates.cs`](WGPlanetPoiSystem.CityFates.cs)
- [`Content.Server/_WG/PlanetCities/WGPlanetPoiSystem.CityPeople.cs`](WGPlanetPoiSystem.CityPeople.cs)

### Shared

- [`Content.Shared/_WG/PlanetCities/WGFixedCityPrototype.cs`](../../../Content.Shared/_WG/PlanetCities/WGFixedCityPrototype.cs)
- [`Content.Shared/_WG/PlanetCities/WGPlanetCityGridComponent.cs`](../../../Content.Shared/_WG/PlanetCities/WGPlanetCityGridComponent.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/PlanetCities/CityPlotTest.cs`](../../../Content.IntegrationTests/Tests/_WG/PlanetCities/CityPlotTest.cs)
- [`Content.IntegrationTests/Tests/_WG/PlanetCities/CityTemplateTest.cs`](../../../Content.IntegrationTests/Tests/_WG/PlanetCities/CityTemplateTest.cs)
- [`Content.IntegrationTests/Tests/_WG/PlanetCities/CrocusAirTest.cs`](../../../Content.IntegrationTests/Tests/_WG/PlanetCities/CrocusAirTest.cs)
- [`Content.IntegrationTests/Tests/_WG/PlanetCities/CrocusLevelsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/PlanetCities/CrocusLevelsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/PlanetCities/FixedCityTest.cs`](../../../Content.IntegrationTests/Tests/_WG/PlanetCities/FixedCityTest.cs)
- [`Content.IntegrationTests/Tests/_WG/PlanetCities/HubPlannerTest.cs`](../../../Content.IntegrationTests/Tests/_WG/PlanetCities/HubPlannerTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/PlanetCities/crocus.yml`](../../../Resources/Prototypes/_WG/PlanetCities/crocus.yml)
- [`Resources/Prototypes/_WG/PlanetCities/hubs.yml`](../../../Resources/Prototypes/_WG/PlanetCities/hubs.yml)
- [`Resources/Prototypes/_WG/PlanetCities/markers.yml`](../../../Resources/Prototypes/_WG/PlanetCities/markers.yml)
- [`Resources/Prototypes/_WG/PlanetCities/residents.yml`](../../../Resources/Prototypes/_WG/PlanetCities/residents.yml)
- [`Resources/Prototypes/_WG/PlanetCities/turrets.yml`](../../../Resources/Prototypes/_WG/PlanetCities/turrets.yml)

### Localization

- [`Resources/Locale/en-US/_WG/PlanetCities/cities.ftl`](../../../Resources/Locale/en-US/_WG/PlanetCities/cities.ftl)
- [`Resources/Locale/en-US/_WG/PlanetCities/hubs.ftl`](../../../Resources/Locale/en-US/_WG/PlanetCities/hubs.ftl)

### Maps

- [`Resources/Maps/_WG/PlanetCities/Plots/bars/inn_ground.yml`](../../../Resources/Maps/_WG/PlanetCities/Plots/bars/inn_ground.yml)
- [`Resources/Maps/_WG/PlanetCities/Plots/homes/atalis_house_ground.yml`](../../../Resources/Maps/_WG/PlanetCities/Plots/homes/atalis_house_ground.yml)
- [`Resources/Maps/_WG/PlanetCities/Plots/homes/verda_corner_house_ground.yml`](../../../Resources/Maps/_WG/PlanetCities/Plots/homes/verda_corner_house_ground.yml)
- [`Resources/Maps/_WG/PlanetCities/Plots/homes/verda_house_ground.yml`](../../../Resources/Maps/_WG/PlanetCities/Plots/homes/verda_house_ground.yml)
- [`Resources/Maps/_WG/PlanetCities/Plots/homes/verda_small_house_ground.yml`](../../../Resources/Maps/_WG/PlanetCities/Plots/homes/verda_small_house_ground.yml)
- [`Resources/Maps/_WG/PlanetCities/Plots/industrial/mechanic_ground.yml`](../../../Resources/Maps/_WG/PlanetCities/Plots/industrial/mechanic_ground.yml)
- [`Resources/Maps/_WG/PlanetCities/Plots/lots/greenhouse_ground.yml`](../../../Resources/Maps/_WG/PlanetCities/Plots/lots/greenhouse_ground.yml)
- [`Resources/Maps/_WG/PlanetCities/Plots/shops/gas_station_ground.yml`](../../../Resources/Maps/_WG/PlanetCities/Plots/shops/gas_station_ground.yml)
- [`Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_12x12_basement.yml`](../../../Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_12x12_basement.yml)
- [`Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_12x12_ground.yml`](../../../Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_12x12_ground.yml)
- [`Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_12x12_upper1.yml`](../../../Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_12x12_upper1.yml)
- [`Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_12x12_upper2.yml`](../../../Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_12x12_upper2.yml)
- [`Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_12x16_basement.yml`](../../../Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_12x16_basement.yml)
- [`Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_12x16_ground.yml`](../../../Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_12x16_ground.yml)
- [`Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_12x16_upper1.yml`](../../../Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_12x16_upper1.yml)
- [`Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_12x16_upper2.yml`](../../../Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_12x16_upper2.yml)
- [`Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_16x16_basement.yml`](../../../Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_16x16_basement.yml)
- [`Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_16x16_ground.yml`](../../../Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_16x16_ground.yml)
- [`Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_16x16_upper1.yml`](../../../Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_16x16_upper1.yml)
- [`Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_16x16_upper2.yml`](../../../Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_16x16_upper2.yml)
- [`Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_16x24_basement.yml`](../../../Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_16x24_basement.yml)
- [`Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_16x24_ground.yml`](../../../Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_16x24_ground.yml)
- [`Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_16x24_upper1.yml`](../../../Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_16x24_upper1.yml)
- [`Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_16x24_upper2.yml`](../../../Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_16x24_upper2.yml)
- [`Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_8x12_basement.yml`](../../../Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_8x12_basement.yml)
- [`Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_8x12_ground.yml`](../../../Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_8x12_ground.yml)
- [`Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_8x12_upper1.yml`](../../../Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_8x12_upper1.yml)
- [`Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_8x12_upper2.yml`](../../../Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_8x12_upper2.yml)
- [`Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_8x8_basement.yml`](../../../Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_8x8_basement.yml)
- [`Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_8x8_ground.yml`](../../../Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_8x8_ground.yml)
- [`Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_8x8_upper1.yml`](../../../Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_8x8_upper1.yml)
- [`Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_8x8_upper2.yml`](../../../Resources/Maps/_WG/PlanetCities/Templates/Plots/plot_8x8_upper2.yml)
- [`Resources/Maps/_WG/PlanetCities/Templates/Sewers/sewer_chamber.yml`](../../../Resources/Maps/_WG/PlanetCities/Templates/Sewers/sewer_chamber.yml)
- [`Resources/Maps/_WG/PlanetCities/Templates/Sewers/sewer_corner.yml`](../../../Resources/Maps/_WG/PlanetCities/Templates/Sewers/sewer_corner.yml)
- [`Resources/Maps/_WG/PlanetCities/Templates/Sewers/sewer_cross.yml`](../../../Resources/Maps/_WG/PlanetCities/Templates/Sewers/sewer_cross.yml)
- [`Resources/Maps/_WG/PlanetCities/Templates/Sewers/sewer_end.yml`](../../../Resources/Maps/_WG/PlanetCities/Templates/Sewers/sewer_end.yml)
- [`Resources/Maps/_WG/PlanetCities/Templates/Sewers/sewer_manhole.yml`](../../../Resources/Maps/_WG/PlanetCities/Templates/Sewers/sewer_manhole.yml)
- [`Resources/Maps/_WG/PlanetCities/Templates/Sewers/sewer_straight.yml`](../../../Resources/Maps/_WG/PlanetCities/Templates/Sewers/sewer_straight.yml)
- [`Resources/Maps/_WG/PlanetCities/Templates/Sewers/sewer_tee.yml`](../../../Resources/Maps/_WG/PlanetCities/Templates/Sewers/sewer_tee.yml)

### Tools

- [`Tools/_WG/PlanetCities/cut_plots.py`](../../../Tools/_WG/PlanetCities/cut_plots.py)
- [`Tools/_WG/PlanetCities/plots.yml`](../../../Tools/_WG/PlanetCities/plots.yml)
- [`Tools/_WG/PlanetCities/templates.py`](../../../Tools/_WG/PlanetCities/templates.py)

## Non-modular edits

- [`Content.Client/_CE/ZLevels/Core/Overlays/CEZLevelShadowOverlay.cs`](../../../Content.Client/_CE/ZLevels/Core/Overlays/CEZLevelShadowOverlay.cs): a city's upper floors are buildings, roofed already, not a ship overhead.
- [`Content.Client/Entry/EntryPoint.cs`](../../../Content.Client/Entry/EntryPoint.cs): only the server plans hubs
- [`Resources/Prototypes/_Mono/Loadouts/Crocus/dockworker.yml`](../../../Resources/Prototypes/_Mono/Loadouts/Crocus/dockworker.yml): dockworkers spawn with a bag, headset, PDA, survival box and wallet
- [`Resources/Prototypes/_Mono/Roles/Jobs/Crocus/dockworker.yml`](../../../Resources/Prototypes/_Mono/Roles/Jobs/Crocus/dockworker.yml): dockworkers keep Common so they can talk to anyone

<!-- WOLFGATE-GENERATED END -->
