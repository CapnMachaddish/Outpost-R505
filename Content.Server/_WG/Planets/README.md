# Planets

Planets you can fly to, land on and crash into. Each world of the sector's star system that has a Wolfgate surface is
a stack of CE z-levels: an orbit layer, air layers and the ground. Ships hop into orbit from the sector with the
shuttle console's orbit button (an unsanctioned world asks first, in the surface's own words if it has an `entryWarning`), descend through the atmosphere on landing
thrusters, lift off again, and land hard, skid, break up or crash when lift is lost. Hulls that stop keeping station
fall out of orbit, and a world's gravity well pulls adrift hulls in from the sector. A crash section still skidding
8 s after the breakup (`WGFlightSystem.DebrisSettleTime`) is wedged against the others; it is stopped and made static
wreckage, since pinned sections never slowed below the skid stop speed and bumped each other every tick. A hull
climbing into orbit keeps its x and y, and the CE exit explodes whatever it arrives inside, so a climb under a grid
parked in orbit is moved aside first (`CEZLevelsSystem.WgClearOrbitArrival`). It searches rings of the set's own size,
starting toward the planet's centre, for an offset that leaves every layer of the convoy inside its circle and 8 tiles
clear of every grid; a layer's own ground grid doesn't count. Failing that, it takes one that clears orbit and whose
hulls overlap no lower-layer grid they don't already overlap in place. If no sampled offset passes, the convoy arrives
where it is.

With `wg.planet_pvs_range_limited` on (off by default; it was turned off because a client returning to a layer it
left saw its walls and objects missing, which Lupine#4 fixes), every layer but orbit is range-limited in PVS
(`WGPlanetPvsSystem`): a client gets a
layer's map and terrain only while a viewer is on or near it, instead of every planet tile on every join. The orbit
layer stays sent to everyone, so radar, the FTL target and parked hulls work from anywhere; the ground is deleted on
a client that leaves and arrives as new when it returns, so client code resolves layer references with `TryGetEntity`.

The hop into and out of orbit is `WGPlanetHopSystem` (`Hop/`), its own state and not FTL: no hull in a hop ever has an
`FTLComponent`, and no drive, beacon, range or cooldown is asked or started, so a driveless hull or one with its drive
cooling down can enter and leave. A hop warms up for five seconds on the old map (ripple, spool-up sound, shields
down), then the hull and the grids docked to it wait five seconds on a private hold map (`WGPlanetHopMapComponent`,
where the approach overlay draws the planet), and land at the spot picked at the start, pushed inside the world's ring
and clear of other grids. Whatever else is on the hold map, such as crew blown off the deck or a piece that broke off,
comes out as far from the hull as it was before the map is deleted. The physical refusals are a hop or an FTL jump
already under way, a protected or anchored hull, a transit map, and whatever a system adds on `WGPlanetHopAttemptEvent` (docking clamps, the crash and Reaver
scenarios). Systems that cared about an FTL jump listen for `WGPlanetHopStartedEvent` and `WGPlanetHopCompletedEvent`.

The shuttle console's flight panel (`WGOrbitButton`, fed by `WGConsoleOrbitTargetComponent`) shows the flight
phase, lift against what flight needs, whether the engines are short of power, what holds a landed hull down, and how many thrusters to convert
or add (`CEZLevelsSystem.WgGetLiftAdvice`). Holding ascend on the ground lifts off and holding descend in orbit enters
the atmosphere when no confirm is needed; the buttons do the same. Both checks judge on lift alone: an engine with no
power gives none, and an overloaded grid shows as lift that drops while its engines rest. Ordinary thrusters give half thrust below orbit
and landing thrusters full thrust; power draw is the same as in space. The ship previewer estimates the strongest
gravity a vessel lifts off in (`ShipPreviewLift`). The guidebook page is Planet Flight, under Piloting.

Rideable vehicles use the same z-level physics as loose objects, so a hoverbike and its buckled rider leaving a
descending ship move onto the planet layers before the temporary flight map is deleted.

Worlds have day and night, phased weather with thunder, drawn and voiced by WolfWeather through each world's
`wolfWeathers` table (off until `wg.planet_weather` is set; admins can still force it), fauna, ambience, a map on the orbit radar (`PlanetMap`) and an approach
cinematic on the hop in; Carcinoma is a quarantined flesh world whose tendrils hold landed hulls down; its flesh ground has scabbed lake shores, long blood rivers with clotted banks, bone fields of bleached bone and calcified flesh, hive pockets in the tendon forest, a blood-pool meat marsh and dried crust with dead growth round the groves (`Resources/Prototypes/_WG/Planets/Biomes/carcinoma.yml`). Lower layers of a planet are drawn smaller
(`WGPlanetView`, the perspective Monolith turned off for other z-levels), except to someone inside a building, under a roof on the ground or a city's level, who sees the floors below full size. Over a world's layers the shuttle console's
strategic plot shows the world itself, drawn by the sector's planet shader close enough to fill it, instead of space
(`ShuttleMapControl.PlanetBackground`). A floor nobody built that breaks on a planet, pried up or blown apart, gives
the natural ground back instead of station plating and lattice (`WGPlanetTileBreakSystem`); a player's own floor over
the ground breaks the station way, down to the ground they built on. A blast never leaves plating or lattice on the
ground: natural ground holds or opens into the caverns, and a player's floor never breaks through. Jetpacks only
work in orbit and lattice goes straight onto natural ground. A room built on a planet holds its own air once it has a
floor: bare ground counts as outdoors and keeps the planet's air. So does a hole dug through soft ground to the layer
below (Merak's sand), and the lattice and floor laid over it start from that air, not a vacuum. A world whose air its own life couldn't breathe lists
that life in `WGPlanetNatives` on its network (wildlife tables, entities, slime breeds), and `WGPlanetNativesSystem`
gives each `BreathingImmunity` while it is there; Carcinoma's carbon dioxide (`_WG/PlanetVents`) is the one so far.
Players use landing thruster kits, parachutes and the
planet timepiece. Admins get the Planet Control panel in the Wolfgate admin tab (`planetcontrol`) for sanction, time
of day, weather and gravity, and `wgplanet` to build a star system's worlds.

Seasons and climate: a world's `wgPlanetWeather` lists `seasons`, looped in order from a random one each round (one
season is perpetual, none means no seasons). Asclepiu runs spring, summer, autumn and winter, 90 minutes each (a year is
six local days; winter snows and fogs, summer storms); Merak dry and dust seasons, Aerumna dry and monsoon, Thrascias a
perpetual deep winter, Fervidus and Carcinoma none. A world whose `wgPlanetWeather` is `perpetual` never clears: storm follows storm, and its cycle runs whether or not `wg.planet_weather` is on (Vallum, where it always rains). A season weights the world's storms or brings its own, stretches
clear spells and shifts the temperature. `WGPlanetWeatherSystem` rolls each world's weather three hours ahead
(`WGPlanetWeatherComponent.Upcoming`, `TryGetSchedule`), rolled again when an admin sets the weather or the season,
so the forecast is what happens. `WGPlanetClimateSystem` sets the outdoor air: the ground's air temperature plus the
season, the weather (`weatherTemperature`) and the hour (`dayTemperatureSwing` either side, warmest at 15:00, coldest
at 05:00), moving at most 0.1 K a second into the map air of the ground and air layers, which bare ground shares
(Planet Control snaps it to the target at once when an admin sets the hour, weather or season, so a set blizzard is cold
straight away); rooms keep their own air. Other code reads it with `WGPlanetClimateSystem.GetOutsideTemperature(map, at)` and
`GetSeason(map, at)`. The timepiece HUD shows the season and outside temperature, Planet Control shows and sets the
season (`planetcontrol <world> season <id>`), and the weather forecast computer (`WGComputerWeatherForecast`, its
board from the circuit imprinter; one on Caelestinus Central) lists a world's weather and temperature for the next
three hours, exact for the next change and vaguer further out.

The corpse of a wild animal goes after `wg.planet_corpse_retire` seconds (900) with nobody within 96 m, unless someone
dragged it, it left its ground, it lies on or beside a built floor or it holds an item it wasn't born with
(`WGPlanetFaunaSystem.Corpses.cs`). A body whose player has left counts as somebody. A puddle on bare ground goes after
`wg.planet_puddle_retire` seconds (600) with nobody within 48 m, in person or through a camera or an AI's eye, unless it lies
in a site or beside a built floor (`WGPlanetPuddleSystem`). Zero turns either off. The log names each corpse and counts the
puddles.

Verda has wildlife and forage of its own (`Prototypes/_WG/Planets/Life/verda.yml` and `verda_mobs.yml`). Each region's
biome layer places its own `WGFaunaVerda*` spawner: meadows and woods get mutated deer herds that bolt from anyone close
(one deer in ten charges), foxes, and bees and snakes where the wildflowers and tall grass grow; lake and pond shores
frogs and crabs; the irradiated scars a two-headed deer, irradiated rats and now and then a rat king's pack; the
highlands penguins and frost bears. LivingWorld plants grow in the same regions: forest mushrooms (with a soup of their
own), berry bushes, lake reeds for plant fibre, shore sage and pond lotus to heal with, snapping brambles that lash and
give thorns to a knife, and glowroot that irradiates whoever comes close. The recoloured frost bear and two-headed deer
sprites are made by `Tools/_WG/Planets/gen_verda_life_art.py`.

Entry points: `WGPlanetNetworkSystem` and `WGPlanetRegistrySystem` (the z-level stack per world), `WGOrbitEntrySystem`
(hops in and out of orbit), `WGFlightSystem` with the `CEZLevelsSystem.WG*` partials (flight, liftoff, landing and
crashes), `WGOrbitDecaySystem`, `WGGravityWellSystem`, `WGPlanetWeatherSystem`, `WGParachuteSystem` and
`PlanetControlSystem`. Upstream systems are extended through partials in this module (`CEZLevelsSystem.WG*`,
`ThrusterSystem.WG*`, `ShuttleSystem.WGOrbit`). `WGTerrainAtmosphereSystem` gives every layer with ground a grid
atmosphere that `AtmosphereSystem.WGTerrain` keeps sparse: tiles the layer's biome lays (and what digging turns them
into) are bare ground, treated like tiles off the grid and never tracked until something is built beside them, so
loading terrain costs atmos nothing; `WGTerrainOpenTilesEvent` lets a module name more ground. A tile newly built
on any other grid on a planet layer, such as a city's upper level when it gets its atmosphere, starts with that
layer's air instead of a vacuum; orbit's air is space, so tiles there still start empty.
`BiomeSystem.WGUnload` unloads planet terrain nobody is near, in place of upstream's unloader, which let go of
almost none of it: untouched biome entities go with their chunk, and the ground under a hull, beside a build or
loaded by hand stays. Lava and other liquid tiles that were only waded through count as untouched. Ground that is only unloaded still holds up whatever was left on it. `BiomeSystem.WGRoll`
makes a planet's rock spawner rolls in the loader, seeded from the tile, so surface rock unloads too and the same
rock comes back. `BiomeSystem.WGLoad` puts off the far part of a planet load area and loads it nearest first over
the next passes, so an arrival or a flight does not load it all in one tick. Round a player's body only the 16-tile
block it stands in and the blocks within `wg.planet_terrain_load_now_pad` (2) tiles load at once; the six by six chunks
round it, `wg.planet_terrain_load_now_ring` 2, was thirty-six chunks in a pass, over a tenth of a second in a cavern.
Someone on foot on a surface loads `wg.planet_terrain_load_reach` (24) tiles each way, or what their client is sent and a
chunk more if that is further; riders, hulls and eyes load the full 32. So does someone on foot in a cavern, because cave
animals only appear on loaded ground 24 to 64 m away. Unloaded ground is still ground to z-physics (`WgUnloadedGround`), so a body that lands on it does not fall. A hull that sets down flattens what is
under it as an FTL arrival does, breaks the trees and rock it would rest against (`WgClearLandingObstacles`), and
hurts a mob under it and shoves it clear instead of gibbing it (`ShuttleSystem.WGSetDown`). Only walls, windows and doors hold a landing off; trees, rocks, furniture, machines, tables and grilles under the footprint are flattened (`WGLandingSurveySystem.IsCrushable`). A ship holding just above the ground warns its pilot as they leave the helm, and everyone by an outer door as it opens, that it hasn't landed (`WGHoverWarningSystem`). A hull is kept inside a world's circle by the middle of its bounds, not its origin, on every layer including orbit: it is pushed back in the last tiles and put back inside, docked grids and all, if it reaches the circle. One entering orbit from further out comes in over the edge on its own side, or further in if another ship is parked there. Every layer of a network has a name (`WGPlanetLayerNameSystem`) and the shuttle map labels sector space, surfaces and levels (`WGMapLabelSystem`).
Every world is a circle (`radius` on its `wgPlanetSurface`, 256 tiles unless the prototype or `wg.planet_radius` says
otherwise): `WGPlanetBoundsSystem` marks each layer with `WGPlanetBoundsComponent` when the network is built, the loader
never generates a chunk outside it (`BiomeSystem.WGBounds`), an impassable boundary rings the ground and the layers
below it, the radar draws nothing past it, a hull can't enter the atmosphere unless it is wholly inside, one adrift out
there is pulled back to the edge before it falls, and one flying out in the air is turned back (`WGPlanetDragSystem`).
`WGPlanetPreloadSystem` then generates the whole circle, nearest the centre first and `wg.planet_preload_budget` ms a
tick, one world at a time, and lays the last two tiles inside the edge in the surface's `boundaryTile`, sheer rock
with the barrier at its inner edge (a rim of tiles and no entities; `boundaryWall` lays one wall a tile instead); a preloaded ground
(`WGPlanetPreloadedComponent`) keeps its tiles and decals for good. Its trees, rocks and plants are stashed instead
(`BiomeSystem.WGStash`, `wg.planet_terrain_stash`): once everything that needed them in place has been placed, the
preload puts away the untouched biome entities of every chunk nobody is near, the loader lays them again from the
recipe as someone comes within its load area, and the unloader puts them away again once the chunk has been idle for
`wg.planet_terrain_unload_idle`. A touched one stays and pins its tile, as when terrain unloads, and a tile someone
stands on is left bare when the rest comes back. A planet layer's navmesh, and that of any grid standing on one
(a city's upper levels, wrecks), is built only within `wg.planet_pathfinding_range` of players and awake NPCs,
`wg.planet_pathfinding_chunk_budget` chunks an update (`PathfindingSystem.WGPlanetLazy`); upstream built a whole
world's in one tick and kept it. A path asked for across ground not built yet has the unbuilt chunks along its straight
line built first, nearest its start first, and waits for them up to ten seconds instead of finding no way
(`PathfindingSystem.WGPlanetPathWake`). Generation steps that can't be split and run past 100 ms are logged as
`Slow world generation step` (`WGPlanetPreloadSystem.Time`).
`WGPlanetPreloadStartingEvent` goes out the tick before,
for whatever must be placed while the ground is still unloaded, such as cavern mouths, and `WGPlanetPreloadedEvent`
once the ring is laid. Caverns stay streamed, inside the same circle, with their own ring laid onto bare pinned ground.
While the lobby is open, `WGPlanetRegistrySystem` builds the lobby preset's round-start worlds where its star system
will put them (`wg.planet_prebuild`), so the preload runs at `wg.planet_preload_budget_lobby` before anyone is in the
round; the body that spawns at a prebuilt centre under the same name takes that network over in `TryBuildNetwork`,
and any network no body takes is deleted a few seconds into the round.
The rest of a world's generation, its sites, cities, roads, wrecks and camps, the boundary ring and what is let loose
once the ground exists, is spread over ticks the same way: it awaits `WGPlanetPreloadSystem.Breathe`, which carries on
until `wg.planet_generation_budget` ms of the tick are spent (`wg.planet_generation_budget_lobby` in the lobby) and then
resumes next tick. Map files for sites and cities are parsed off the main thread. What can't be split still takes its
own tick: loading one map's entities, merging one site into the ground, one heavy spawn such as a crewed vehicle, and
the road planner. `WGPlanetPreloadedEvent` handlers put that kind of work in its `Work` list, and the ground is only
marked preloaded once it is done.
`WGWorldFormingSystem` sends every client how far each forming world has got, four times a second: the holds (sites,
roads, cavern mouths) report through `WGPlanetPreloadSystem.ReportProgress`, then the chunks, the ring and the work
after it fill the rest. The lobby shows it as a bar under the start time; a player on or over a world still forming
gets a small bar at the top of the screen. Stock weather loops off a planet follow the ambience slider and stop when the
player has no body (`WGWeatherAudioSystem`), since the weather system left them looping in the lobby after a respawn.
When the lobby countdown runs out while a prebuilt world is still forming, `WGPlanetRoundHoldSystem` holds the start
(a hook in `GameTicker.StartRound`, through `WGRoundStartHoldEvent`), tells the lobby the worlds are still forming and
starts the round itself once they are done, or after `wg.planet_round_hold_max` seconds (180) regardless. An admin's
start round waits the same way, under the same cap; a paused countdown calls a held start off. A world that is still
forming once the round is under way, because the cap ran out or it was built mid-round, refuses descent from orbit
with a popup until it is done (`WGOrbitEntrySystem.TryDropFromOrbit`).
`PlanetEntityCensusTest.Census` (run by hand) prints what a formed world holds by source and prototype, and
`PlanetFirstMinuteTest` times the minute after all six of Kyphrus's worlds form, with what each slow tick spent.
Settings are in `PlanetCVars` (`wg.planet_networks`, `wg.planet_terrain_atmos`, `wg.planet_terrain_unload`,
`wg.planet_terrain_load_budget`, `wg.planet_bounds`, `wg.planet_radius`, `wg.planet_preload`,
`wg.planet_preload_budget`, `wg.planet_generation_budget`, `wg.planet_round_hold_max`); ecology and
landing notes and the playtest checklist are in `Docs/_WG/Planets`. `WGBiomeNoiseCacheSystem` keeps one seeded copy
of each biome layer's noise for `SharedBiomeSystem.GetNoise`, which copied it for every tile planets and caverns
generate or sample.

Other modules build on it through `WGDetachedTerrainComponent` (a grid that is ground, not a hull),
`WGLiftoffAttemptEvent`, `WGGridLiftLoadEvent`, `WGPlanetGroundSpawnedEvent`, `WGPlanetLowerLayersEvent` and
`WGPlanetNetworkBuiltEvent` (maps below the ground, kept in `WGPlanetNetworkComponent.LowerLayers`, which
`CEZLevelsSystem.WgClosedToHulls` keeps every hull out of and where an orbital faller is maimed as on the ground) and
`WGOrbitLayerComponent.RadarScars`.

Thrascias is a frozen world, and its ground (`Resources/Prototypes/_WG/Planets/Biomes/thrascias.yml`) is built from the
imported Decor Import and RMC tiles through weather child tiles, so snow falls on all of it. Plain snow is broken by
rough and calm snow and bare frozen dirt, with ice grass, frostbelles, snow shrubs and snow rocks. Where the old ice
patches were there is pack ice (cracked, rough and clear ice) with clear frozen lakes in the middle, ice rocks and
short runs of ice cliff; the clear ice is slightly see-through, so the layer below shows through it, and the lakes and
the smooth clear ice are slippery as the old ice was. Pine pockets are a small
share of the snow. Every liquid plasma pool sits in a crystal field of frozen plasma, with crystal rocks and trees and a
few small crystal wall clusters. Its lakes use `WGPolarLake` terrain and freeze and thaw
by the air like every world's: at Thrascias's temperature they read frozen from the first tile, and warm the world and they
thaw. Roads and sites keep out of them as out of any lake. `ThrasciasBiomeTest` samples the whole surface and `LakeClimateTest`
drives each world's lakes through its air.

Jetpacks in the atmosphere: a gas jetpack refuses below a world's orbit layer and cuts out if carried down. The
atmospheric jetpack (`WGJetpackAtmospheric`, `WGAtmosphericJetpackComponent`) is the reverse: it burns welding fuel,
flies on the ground and air layers, climbs and descends half a layer a second on the jetpack's ascend and descend
keys, and refuses in orbit, where there is no air to burn. It holds 100 units, burns one a second hovering and two
moving, a quarter more above 1 g, and refuels from any welding fuel tank the way a welder does. Above 1.5 g it will
not lift anyone, so a 3 g world grounds it. An empty tank switches it off mid-air and the wearer falls; a parachute
takes it from there. It flies in a cavern too, and up or down through a hole in the ground, but nowhere else: the
ground overhead is a ceiling (the Caverns `WgSealedAbove`). `WGAtmosphericJetpackSystem` (shared) decides where it lights and refuels it,
`WGAtmosphericJetpackFuelSystem` burns the fuel. John Wolfgate stocks it.

Wings and other z-flight (Avali, moths) don't work in orbit either: `WGOrbitFlightSystem` refuses take-off on an orbit
layer and stops a flyer that reaches one, since flying between orbit and the air layer below desynced the flyer.

On the original worlds, lakes and ponds stay a few dozen tiles across at most (`PlanetLakeTest`).
[Neris](../Liquids/README.md) has sea terrain and a streamed seabed. The planet network allows one lower layer per world.
`BiomeSystem.WgIsWater` says whether the biome grows water on a tile from its recipe alone, before the ground exists, so
the PlanetPois placement keeps sites, roads and camps out of it.

Aerumna, the dark 3 g world that went wrong, is a patchwork of regions (`Resources/Prototypes/_WG/Planets/Biomes/aerumna.yml`,
pulled in by `WGShadowClearings` in `open_biomes.yml`). Chromite flats are cut by shrouded clay and patches of bare rock; a fungal
forest of giant mushrooms, glowshrooms and bioluminescent plants grows on shrouded ground; the old shadow groves stay on the flats;
boulder fields lie where the gravity dropped them; pale crystal spires and a few overgrown root-wall ruins are rare. The pools,
chromite ore and fauna are as before. Every Decor Import tile it lays is a `weather: true` child (`WGFloorAerumna*`), so rain falls on
all of it, and `AerumnaBiomeTest` samples the whole surface for the tile set, each region and the walkable share.

Aerumna is the xenonids' homeworld. About 8% of its surface is hive (`WGAerumnaHive`, laid last so its ground wins where regions
overlap): dark crust under wild weeds, with small resin chambers (a ring of resin walls with gaps and doors round a floor of weeds and
eggs), dormant eggs in clusters inside them, and thicker drone, runner and spitter wildlife than the rest of the planet
(`WGFaunaAerumnaHive`). These wild xenos are AI-only. Ghosts can take members of a wild hive's brood.
The wild weeds (`WGXenoWeedsWild`, `_WG/Xenonids/Wild`) never spread and any hive's own weeds replace them. A wild
egg (`WGXenoEggWild`) comes grown and opens for whoever walks up to it, like any egg, so it is the real infection; it never turns fragile.
Aerumna's living hives grow in its cavern. A resin spire marks each hive mouth after maturation (`_WG/Xenonids/Wild`). Mouths to
the cavern may open on hive ground but never through a wall, door or egg.

Fervidus is black basalt cut by lava channels. Lava has a crust of cooled ash rock round it (the lava noise at a lower
threshold), and about a third of the surface is ashfields: ash flats, scrub ground, sparse ash flowers, shrooms, cacti,
dead scrub and burnt trees, with rare tar and sulfur pools a few tiles across and scattered volcanic rock piles. It
lives in `Resources/Prototypes/_WG/Planets/Biomes/fervidus.yml` (the weather child tiles and the `WGFervidusAshFields`
template) and `WGOpenBasalt`, and `FervidusBiomeTest` samples it. The pools are plain tiles and cosmetic: roads and
sites treat them as dry ground, and the cavern mouths never land on them.

Fervidus has living regions (`Resources/Prototypes/_WG/Planets/Life/fervidus.yml`, strings in `life_fervidus.ftl`, sampled by
`FervidusLifeTest`). Black basalt keeps the argocytes (`WGFaunaFervidus`). The ashfields add ashen laser raptors and slow ash
golems (`WGFaunaFervidusAshfields`). The lava crust, a band laid on the lava noise by the `WGFervidusLavaCrust` meta layer, adds
cinder slimes that set what they hit alight, a very rare lava hellspawn (`WGFaunaFervidusCrust`) and ember flowers that spit a
burning ember at anyone within five metres. All of them take the Xeno faction so the natives don't fight each other, and ignore
the heat and the lack of air. Plants are `LivingWorld` children of the old decor flora: fire-blossoms (burn whoever steps on
them; the bloom is an ingredient for blossom fizz), ash caps and ash leaves (mildly toxic raw, safe once cooked into ash mushroom
soup), cool cacti (a water pod) and ash lungs (a short weak toxin cloud when someone passes).

Verda's ground (`Resources/Prototypes/_WG/Planets/Biomes/verda.yml`, `biomes.yml`, `open_biomes.yml`) is built from the
imported Decor Import and RMC floors and flora, each through a `weather: true` child tile. Plains run to wildflower
meadow and dark forest floor, with oak, hardwood and pine woods; every lake and pond sits in a ring of marsh, mud and
wet sand with reeds and lilies at the waterline; a few per cent of the surface is irradiated scar of dead trees, scrub and
bones; the snow highlands have rough snow, drifts, snow-capped rocks and shrubs. `VerdaBiomeTest` samples the whole world
for each region.

Merak's ground (`Resources/Prototypes/_WG/Planets/Biomes/merak.yml`, `MerakBiomeTest`) is dune seas of golden, tan and pale sand,
over which noise lays red-rock badlands (red desert sand and rock, dark flats, black boulders,
a few short orange mesa clusters), cactus fields (barrel cacti, agave, yucca, mesquite, desert grass), and quake-cracked
gravel flats (gravel, sandrock, cracked mud, rock spires, bones). Oases are rare, a handful on the whole world: each is a
pond of the old water layer ringed by dirt and grass with palms and reeds. Every tile is a `weather: true` child so dust storms draw;
the soft ones still dig through to the cavern. Ore, boulders and fauna are unchanged.

Thrascias is alive by region (`Resources/Prototypes/_WG/Planets/Life/thrascias.yml`, `ThrasciasLifeTest`): penguins and snow foxes on the tundra; frost bears and the rare yeti on the pack ice; crystal crabs, glowing crystal blooms and frost pods in the crystal fields; snow spiders and whipvines in the boreal pockets. Frostbelles can be picked and eaten for a painkiller that slows you, frozen fungus grows only in the snowdrifts and cooks into a warming soup, and ice crystals are chipped with a shovel for crystal shards. The natives don't breathe or feel the cold. The animals are recoloured vanilla sprites (`Tools/_WG/Planets/recolor_thrascias_life.py`).

The descent warning raises `WGLiftWarningEvent` with the rigid set's hull and cargo mass, so a module that can restore
lift (CargoLoad, by dropping crates) adds its hint from the same set lift weighs, and `WGGridLiftLoadEvent` carries
cargo weight into lift and gravgen support. The flight panel shows a cargo row with the rigid set's load
(`WGConsoleOrbitTargetComponent.CargoLoad`).

`WGCarcinomaInfestationSystem` faces each tendril's roots over an exposed edge of the landed grid.
The hooks and knot of sinew sit on the wall tile. One hook tears off at 20 damage and the anchor breaks at 40.
The layered sprite in `Resources/Prototypes/_WG/Planets/infestation.yml` uses existing CC BY-SA 3.0 art from
[Shiptest](../../../Resources/Textures/_WG/Fauna/Objects/Shiptest/mining.rsi/meta.json) (sinew),
[EmoGarbage404 and Aleksh](../../../Resources/Textures/Mobs/Aliens/flesh.rsi/meta.json) (clamp),
and [Sojourn Station](../../../Resources/Textures/_WG/Fauna/Objects/Sojourn/helldiver_tooth.rsi/meta.json) (hooks).

Planet navmesh is built lazily where players and awake NPCs are, and freed again where nobody has been for
`wg.pathfinding.evict_idle_seconds` (300; 0 keeps it all) by `PathfindingSystem.WGEvict.cs`. A sweep looks at 256 chunks
a tick, one grid at a time, and keeps a chunk within the build range or a path's 640 m corridor of anyone, a chunk a
path request wants, and any chunk with portals. A freed chunk is cleared out of its neighbours as a rebuild clears it,
left dirty, and built again when someone comes near or a path is asked for across it.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Planets/Administration/PlanetControlCommand.cs`](Administration/PlanetControlCommand.cs)
- [`Content.Server/_WG/Planets/Administration/PlanetControlSystem.cs`](Administration/PlanetControlSystem.cs)
- [`Content.Server/_WG/Planets/Atmosphere/AtmosphereSystem.WGMapAir.cs`](Atmosphere/AtmosphereSystem.WGMapAir.cs)
- [`Content.Server/_WG/Planets/Atmosphere/AtmosphereSystem.WGTerrain.cs`](Atmosphere/AtmosphereSystem.WGTerrain.cs)
- [`Content.Server/_WG/Planets/Atmosphere/WGMapAirSwapComponent.cs`](Atmosphere/WGMapAirSwapComponent.cs)
- [`Content.Server/_WG/Planets/Atmosphere/WGTerrainAtmosphereComponent.cs`](Atmosphere/WGTerrainAtmosphereComponent.cs)
- [`Content.Server/_WG/Planets/Atmosphere/WGTerrainAtmosphereSystem.cs`](Atmosphere/WGTerrainAtmosphereSystem.cs)
- [`Content.Server/_WG/Planets/Atmosphere/WGTerrainOpenTilesEvent.cs`](Atmosphere/WGTerrainOpenTilesEvent.cs)
- [`Content.Server/_WG/Planets/BiomeSystem.WGLoad.cs`](BiomeSystem.WGLoad.cs)
- [`Content.Server/_WG/Planets/BiomeSystem.WGRoll.cs`](BiomeSystem.WGRoll.cs)
- [`Content.Server/_WG/Planets/BiomeSystem.WGStash.cs`](BiomeSystem.WGStash.cs)
- [`Content.Server/_WG/Planets/BiomeSystem.WGUnload.cs`](BiomeSystem.WGUnload.cs)
- [`Content.Server/_WG/Planets/BiomeSystem.WGWater.cs`](BiomeSystem.WGWater.cs)
- [`Content.Server/_WG/Planets/BiomeSystem.Wolfgate.cs`](BiomeSystem.Wolfgate.cs)
- [`Content.Server/_WG/Planets/Bounds/BiomeSystem.WGBounds.cs`](Bounds/BiomeSystem.WGBounds.cs)
- [`Content.Server/_WG/Planets/Bounds/WGPlanetBoundsSystem.cs`](Bounds/WGPlanetBoundsSystem.cs)
- [`Content.Server/_WG/Planets/Bounds/WGPlanetPreloadEvents.cs`](Bounds/WGPlanetPreloadEvents.cs)
- [`Content.Server/_WG/Planets/Bounds/WGPlanetPreloadSystem.Budget.cs`](Bounds/WGPlanetPreloadSystem.Budget.cs)
- [`Content.Server/_WG/Planets/Bounds/WGPlanetPreloadSystem.cs`](Bounds/WGPlanetPreloadSystem.cs)
- [`Content.Server/_WG/Planets/Bounds/WGPlanetPreloadSystem.Progress.cs`](Bounds/WGPlanetPreloadSystem.Progress.cs)
- [`Content.Server/_WG/Planets/CEZLevelsSystem.WGTerrain.cs`](CEZLevelsSystem.WGTerrain.cs)
- [`Content.Server/_WG/Planets/CEZLevelsSystem.Wolfgate.cs`](CEZLevelsSystem.Wolfgate.cs)
- [`Content.Server/_WG/Planets/Commands/WGPlanetCommand.cs`](Commands/WGPlanetCommand.cs)
- [`Content.Server/_WG/Planets/ExplosionSystem.WGPlanets.cs`](ExplosionSystem.WGPlanets.cs)
- [`Content.Server/_WG/Planets/Flight/CEZLevelsSystem.WGAdoptStanders.cs`](Flight/CEZLevelsSystem.WGAdoptStanders.cs)
- [`Content.Server/_WG/Planets/Flight/CEZLevelsSystem.WGFlight.cs`](Flight/CEZLevelsSystem.WGFlight.cs)
- [`Content.Server/_WG/Planets/Flight/CEZLevelsSystem.WGGravityCache.cs`](Flight/CEZLevelsSystem.WGGravityCache.cs)
- [`Content.Server/_WG/Planets/Flight/CEZLevelsSystem.WGGroundGrid.cs`](Flight/CEZLevelsSystem.WGGroundGrid.cs)
- [`Content.Server/_WG/Planets/Flight/CEZLevelsSystem.WGLandingClearance.cs`](Flight/CEZLevelsSystem.WGLandingClearance.cs)
- [`Content.Server/_WG/Planets/Flight/CEZLevelsSystem.WGLandingRefusal.cs`](Flight/CEZLevelsSystem.WGLandingRefusal.cs)
- [`Content.Server/_WG/Planets/Flight/CEZLevelsSystem.WGLiftAdvice.cs`](Flight/CEZLevelsSystem.WGLiftAdvice.cs)
- [`Content.Server/_WG/Planets/Flight/CEZLevelsSystem.WGLiftoff.cs`](Flight/CEZLevelsSystem.WGLiftoff.cs)
- [`Content.Server/_WG/Planets/Flight/CEZLevelsSystem.WGOrbitArrival.cs`](Flight/CEZLevelsSystem.WGOrbitArrival.cs)
- [`Content.Server/_WG/Planets/Flight/CEZLevelsSystem.WGTransitOrphans.cs`](Flight/CEZLevelsSystem.WGTransitOrphans.cs)
- [`Content.Server/_WG/Planets/Flight/CEZLevelsSystem.WGVirtualMass.cs`](Flight/CEZLevelsSystem.WGVirtualMass.cs)
- [`Content.Server/_WG/Planets/Flight/MoverController.WGAtmosphere.cs`](Flight/MoverController.WGAtmosphere.cs)
- [`Content.Server/_WG/Planets/Flight/ShuttleSystem.WGSetDown.cs`](Flight/ShuttleSystem.WGSetDown.cs)
- [`Content.Server/_WG/Planets/Flight/ThrusterSystem.WGAtmosphere.cs`](Flight/ThrusterSystem.WGAtmosphere.cs)
- [`Content.Server/_WG/Planets/Flight/ThrusterSystem.WGCrashThrust.cs`](Flight/ThrusterSystem.WGCrashThrust.cs)
- [`Content.Server/_WG/Planets/Flight/ThrusterSystem.WGPowerPulses.cs`](Flight/ThrusterSystem.WGPowerPulses.cs)
- [`Content.Server/_WG/Planets/Flight/WGAirborneDampingSystem.cs`](Flight/WGAirborneDampingSystem.cs)
- [`Content.Server/_WG/Planets/Flight/WGAtmosphereThrusterComponent.cs`](Flight/WGAtmosphereThrusterComponent.cs)
- [`Content.Server/_WG/Planets/Flight/WGConsoleLiftSystem.cs`](Flight/WGConsoleLiftSystem.cs)
- [`Content.Server/_WG/Planets/Flight/WGCrashApcFaultComponent.cs`](Flight/WGCrashApcFaultComponent.cs)
- [`Content.Server/_WG/Planets/Flight/WGCrashApcFaultSystem.cs`](Flight/WGCrashApcFaultSystem.cs)
- [`Content.Server/_WG/Planets/Flight/WGCrashFractures.cs`](Flight/WGCrashFractures.cs)
- [`Content.Server/_WG/Planets/Flight/WGCrashImpactComponent.cs`](Flight/WGCrashImpactComponent.cs)
- [`Content.Server/_WG/Planets/Flight/WGCrashThrustComponent.cs`](Flight/WGCrashThrustComponent.cs)
- [`Content.Server/_WG/Planets/Flight/WGFlightAmbienceComponent.cs`](Flight/WGFlightAmbienceComponent.cs)
- [`Content.Server/_WG/Planets/Flight/WGFlightAmbienceSystem.cs`](Flight/WGFlightAmbienceSystem.cs)
- [`Content.Server/_WG/Planets/Flight/WGFlightSystem.Breakup.cs`](Flight/WGFlightSystem.Breakup.cs)
- [`Content.Server/_WG/Planets/Flight/WGFlightSystem.cs`](Flight/WGFlightSystem.cs)
- [`Content.Server/_WG/Planets/Flight/WGFlightSystem.GroundContact.cs`](Flight/WGFlightSystem.GroundContact.cs)
- [`Content.Server/_WG/Planets/Flight/WGFlightSystem.Lattice.cs`](Flight/WGFlightSystem.Lattice.cs)
- [`Content.Server/_WG/Planets/Flight/WGFlightSystem.Scar.cs`](Flight/WGFlightSystem.Scar.cs)
- [`Content.Server/_WG/Planets/Flight/WGFlightSystem.Skid.cs`](Flight/WGFlightSystem.Skid.cs)
- [`Content.Server/_WG/Planets/Flight/WGGridLiftLoadEvent.cs`](Flight/WGGridLiftLoadEvent.cs)
- [`Content.Server/_WG/Planets/Flight/WGHoverWarningSystem.cs`](Flight/WGHoverWarningSystem.cs)
- [`Content.Server/_WG/Planets/Flight/WGLandingThrusterKitComponent.cs`](Flight/WGLandingThrusterKitComponent.cs)
- [`Content.Server/_WG/Planets/Flight/WGLandingThrusterKitSystem.cs`](Flight/WGLandingThrusterKitSystem.cs)
- [`Content.Server/_WG/Planets/Flight/WGLiftoffComponent.cs`](Flight/WGLiftoffComponent.cs)
- [`Content.Server/_WG/Planets/Flight/WGOrbitalMobFallSystem.cs`](Flight/WGOrbitalMobFallSystem.cs)
- [`Content.Server/_WG/Planets/Flight/WGPlanetDragComponent.cs`](Flight/WGPlanetDragComponent.cs)
- [`Content.Server/_WG/Planets/Flight/WGPlanetDragSystem.cs`](Flight/WGPlanetDragSystem.cs)
- [`Content.Server/_WG/Planets/Flight/WGShipFlightHoldSystem.cs`](Flight/WGShipFlightHoldSystem.cs)
- [`Content.Server/_WG/Planets/Flight/WGSkidComponent.cs`](Flight/WGSkidComponent.cs)
- [`Content.Server/_WG/Planets/Flight/WGThrustAmbienceSystem.cs`](Flight/WGThrustAmbienceSystem.cs)
- [`Content.Server/_WG/Planets/Flight/WGThrusterIndexSystem.cs`](Flight/WGThrusterIndexSystem.cs)
- [`Content.Server/_WG/Planets/Forecast/WGWeatherForecastConsoleSystem.cs`](Forecast/WGWeatherForecastConsoleSystem.cs)
- [`Content.Server/_WG/Planets/GameTicker.WGRoundHold.cs`](GameTicker.WGRoundHold.cs)
- [`Content.Server/_WG/Planets/Hop/WGPlanetHopComponent.cs`](Hop/WGPlanetHopComponent.cs)
- [`Content.Server/_WG/Planets/Hop/WGPlanetHopEvents.cs`](Hop/WGPlanetHopEvents.cs)
- [`Content.Server/_WG/Planets/Hop/WGPlanetHopSystem.cs`](Hop/WGPlanetHopSystem.cs)
- [`Content.Server/_WG/Planets/Hop/WGPlanetHopSystem.Effects.cs`](Hop/WGPlanetHopSystem.Effects.cs)
- [`Content.Server/_WG/Planets/Hop/WGPlanetHopSystem.Spot.cs`](Hop/WGPlanetHopSystem.Spot.cs)
- [`Content.Server/_WG/Planets/Hop/WGPlanetHopSystem.Transit.cs`](Hop/WGPlanetHopSystem.Transit.cs)
- [`Content.Server/_WG/Planets/Infestation/WGCarcinomaInfestationComponent.cs`](Infestation/WGCarcinomaInfestationComponent.cs)
- [`Content.Server/_WG/Planets/Infestation/WGCarcinomaInfestationSystem.cs`](Infestation/WGCarcinomaInfestationSystem.cs)
- [`Content.Server/_WG/Planets/Jetpack/WGAtmosphericJetpackFuelSystem.cs`](Jetpack/WGAtmosphericJetpackFuelSystem.cs)
- [`Content.Server/_WG/Planets/Natives/WGPlanetNativesComponent.cs`](Natives/WGPlanetNativesComponent.cs)
- [`Content.Server/_WG/Planets/Natives/WGPlanetNativesSystem.cs`](Natives/WGPlanetNativesSystem.cs)
- [`Content.Server/_WG/Planets/PathfindingSystem.WGEvict.cs`](PathfindingSystem.WGEvict.cs)
- [`Content.Server/_WG/Planets/PathfindingSystem.WGPlanetLazy.cs`](PathfindingSystem.WGPlanetLazy.cs)
- [`Content.Server/_WG/Planets/PathfindingSystem.WGPlanetPathWake.cs`](PathfindingSystem.WGPlanetPathWake.cs)
- [`Content.Server/_WG/Planets/ShuttleSystem.WGOrbit.cs`](ShuttleSystem.WGOrbit.cs)
- [`Content.Server/_WG/Planets/StarSystemMapSystem.Wolfgate.cs`](StarSystemMapSystem.Wolfgate.cs)
- [`Content.Server/_WG/Planets/WGBiomeGrownComponent.cs`](WGBiomeGrownComponent.cs)
- [`Content.Server/_WG/Planets/WGGravityWellSystem.cs`](WGGravityWellSystem.cs)
- [`Content.Server/_WG/Planets/WGGridAudienceSystem.cs`](WGGridAudienceSystem.cs)
- [`Content.Server/_WG/Planets/WGLooseDebrisComponent.cs`](WGLooseDebrisComponent.cs)
- [`Content.Server/_WG/Planets/WGLooseDebrisSystem.cs`](WGLooseDebrisSystem.cs)
- [`Content.Server/_WG/Planets/WGOrbitDecayComponent.cs`](WGOrbitDecayComponent.cs)
- [`Content.Server/_WG/Planets/WGOrbitDecaySystem.cs`](WGOrbitDecaySystem.cs)
- [`Content.Server/_WG/Planets/WGOrbitEntrySystem.Atmosphere.cs`](WGOrbitEntrySystem.Atmosphere.cs)
- [`Content.Server/_WG/Planets/WGOrbitEntrySystem.cs`](WGOrbitEntrySystem.cs)
- [`Content.Server/_WG/Planets/WGOrbitEntrySystem.Liftoff.cs`](WGOrbitEntrySystem.Liftoff.cs)
- [`Content.Server/_WG/Planets/WGPlanetBiomassSystem.cs`](WGPlanetBiomassSystem.cs)
- [`Content.Server/_WG/Planets/WGPlanetClimateSystem.cs`](WGPlanetClimateSystem.cs)
- [`Content.Server/_WG/Planets/WGPlanetClimateSystem.History.cs`](WGPlanetClimateSystem.History.cs)
- [`Content.Server/_WG/Planets/WGPlanetFaunaSpawnerComponent.cs`](WGPlanetFaunaSpawnerComponent.cs)
- [`Content.Server/_WG/Planets/WGPlanetFaunaSystem.Corpses.cs`](WGPlanetFaunaSystem.Corpses.cs)
- [`Content.Server/_WG/Planets/WGPlanetFaunaSystem.cs`](WGPlanetFaunaSystem.cs)
- [`Content.Server/_WG/Planets/WGPlanetGroundSpawnedEvent.cs`](WGPlanetGroundSpawnedEvent.cs)
- [`Content.Server/_WG/Planets/WGPlanetLayerNameSystem.cs`](WGPlanetLayerNameSystem.cs)
- [`Content.Server/_WG/Planets/WGPlanetLowerLayersEvent.cs`](WGPlanetLowerLayersEvent.cs)
- [`Content.Server/_WG/Planets/WGPlanetNetworkBuiltEvent.cs`](WGPlanetNetworkBuiltEvent.cs)
- [`Content.Server/_WG/Planets/WGPlanetNetworkComponent.cs`](WGPlanetNetworkComponent.cs)
- [`Content.Server/_WG/Planets/WGPlanetNetworkSystem.cs`](WGPlanetNetworkSystem.cs)
- [`Content.Server/_WG/Planets/WGPlanetNetworkSystem.Prebuild.cs`](WGPlanetNetworkSystem.Prebuild.cs)
- [`Content.Server/_WG/Planets/WGPlanetPuddleSystem.cs`](WGPlanetPuddleSystem.cs)
- [`Content.Server/_WG/Planets/WGPlanetPvsSystem.cs`](WGPlanetPvsSystem.cs)
- [`Content.Server/_WG/Planets/WGPlanetRegistrySystem.cs`](WGPlanetRegistrySystem.cs)
- [`Content.Server/_WG/Planets/WGPlanetRegistrySystem.Lobby.cs`](WGPlanetRegistrySystem.Lobby.cs)
- [`Content.Server/_WG/Planets/WGPlanetRoundHoldSystem.cs`](WGPlanetRoundHoldSystem.cs)
- [`Content.Server/_WG/Planets/WGPlanetTileBreakSystem.cs`](WGPlanetTileBreakSystem.cs)
- [`Content.Server/_WG/Planets/WGPlanetTimepieceSystem.cs`](WGPlanetTimepieceSystem.cs)
- [`Content.Server/_WG/Planets/WGPlanetWeatherComponent.cs`](WGPlanetWeatherComponent.cs)
- [`Content.Server/_WG/Planets/WGPlanetWeatherSystem.Admin.cs`](WGPlanetWeatherSystem.Admin.cs)
- [`Content.Server/_WG/Planets/WGPlanetWeatherSystem.cs`](WGPlanetWeatherSystem.cs)
- [`Content.Server/_WG/Planets/WGPlanetWeatherSystem.Daylight.cs`](WGPlanetWeatherSystem.Daylight.cs)
- [`Content.Server/_WG/Planets/WGPlanetWeatherSystem.Seasons.cs`](WGPlanetWeatherSystem.Seasons.cs)
- [`Content.Server/_WG/Planets/WGPlanetWeatherSystem.Storms.cs`](WGPlanetWeatherSystem.Storms.cs)
- [`Content.Server/_WG/Planets/WGPlanetWildlifeComponent.cs`](WGPlanetWildlifeComponent.cs)
- [`Content.Server/_WG/Planets/WGPlanetWildlifeKeepsRoleComponent.cs`](WGPlanetWildlifeKeepsRoleComponent.cs)
- [`Content.Server/_WG/Planets/WGRoundStartHoldEvent.cs`](WGRoundStartHoldEvent.cs)
- [`Content.Server/_WG/Planets/WGWorldFormingSystem.cs`](WGWorldFormingSystem.cs)

### Shared

- [`Content.Shared/_WG/Planets/Administration/PlanetControlEvents.cs`](../../../Content.Shared/_WG/Planets/Administration/PlanetControlEvents.cs)
- [`Content.Shared/_WG/Planets/CESharedZLevelsSystem.Ghosts.cs`](../../../Content.Shared/_WG/Planets/CESharedZLevelsSystem.Ghosts.cs)
- [`Content.Shared/_WG/Planets/CESharedZLevelsSystem.Riders.cs`](../../../Content.Shared/_WG/Planets/CESharedZLevelsSystem.Riders.cs)
- [`Content.Shared/_WG/Planets/CESharedZLevelsSystem.Roofs.cs`](../../../Content.Shared/_WG/Planets/CESharedZLevelsSystem.Roofs.cs)
- [`Content.Shared/_WG/Planets/CESharedZLevelsSystem.Terrain.cs`](../../../Content.Shared/_WG/Planets/CESharedZLevelsSystem.Terrain.cs)
- [`Content.Shared/_WG/Planets/Flight/WGApcRepairDoAfterEvent.cs`](../../../Content.Shared/_WG/Planets/Flight/WGApcRepairDoAfterEvent.cs)
- [`Content.Shared/_WG/Planets/Flight/WGEnterAtmosphereMessage.cs`](../../../Content.Shared/_WG/Planets/Flight/WGEnterAtmosphereMessage.cs)
- [`Content.Shared/_WG/Planets/Flight/WGLandingThrusterComponent.cs`](../../../Content.Shared/_WG/Planets/Flight/WGLandingThrusterComponent.cs)
- [`Content.Shared/_WG/Planets/Flight/WGLiftLostComponent.cs`](../../../Content.Shared/_WG/Planets/Flight/WGLiftLostComponent.cs)
- [`Content.Shared/_WG/Planets/Flight/WGLiftoffAttemptEvent.cs`](../../../Content.Shared/_WG/Planets/Flight/WGLiftoffAttemptEvent.cs)
- [`Content.Shared/_WG/Planets/Flight/WGOrbitFlightSystem.cs`](../../../Content.Shared/_WG/Planets/Flight/WGOrbitFlightSystem.cs)
- [`Content.Shared/_WG/Planets/Forecast/WGWeatherForecast.cs`](../../../Content.Shared/_WG/Planets/Forecast/WGWeatherForecast.cs)
- [`Content.Shared/_WG/Planets/Jetpack/WGAtmosphericJetpackComponent.cs`](../../../Content.Shared/_WG/Planets/Jetpack/WGAtmosphericJetpackComponent.cs)
- [`Content.Shared/_WG/Planets/Jetpack/WGAtmosphericJetpackSystem.cs`](../../../Content.Shared/_WG/Planets/Jetpack/WGAtmosphericJetpackSystem.cs)
- [`Content.Shared/_WG/Planets/Parachute/WGParachuteComponents.cs`](../../../Content.Shared/_WG/Planets/Parachute/WGParachuteComponents.cs)
- [`Content.Shared/_WG/Planets/Parachute/WGParachuteSystem.cs`](../../../Content.Shared/_WG/Planets/Parachute/WGParachuteSystem.cs)
- [`Content.Shared/_WG/Planets/SharedBiomeSystem.Wolfgate.cs`](../../../Content.Shared/_WG/Planets/SharedBiomeSystem.Wolfgate.cs)
- [`Content.Shared/_WG/Planets/SharedShuttleSystem.Wolfgate.cs`](../../../Content.Shared/_WG/Planets/SharedShuttleSystem.Wolfgate.cs)
- [`Content.Shared/_WG/Planets/SharedWeatherSystem.Planets.cs`](../../../Content.Shared/_WG/Planets/SharedWeatherSystem.Planets.cs)
- [`Content.Shared/_WG/Planets/WGBiomeKeepComponent.cs`](../../../Content.Shared/_WG/Planets/WGBiomeKeepComponent.cs)
- [`Content.Shared/_WG/Planets/WGBiomeNoiseCacheSystem.cs`](../../../Content.Shared/_WG/Planets/WGBiomeNoiseCacheSystem.cs)
- [`Content.Shared/_WG/Planets/WGCarcinomaTendrilVisuals.cs`](../../../Content.Shared/_WG/Planets/WGCarcinomaTendrilVisuals.cs)
- [`Content.Shared/_WG/Planets/WGConsoleLiftComponent.cs`](../../../Content.Shared/_WG/Planets/WGConsoleLiftComponent.cs)
- [`Content.Shared/_WG/Planets/WGConsoleOrbitTargetComponent.cs`](../../../Content.Shared/_WG/Planets/WGConsoleOrbitTargetComponent.cs)
- [`Content.Shared/_WG/Planets/WGDetachedTerrainComponent.cs`](../../../Content.Shared/_WG/Planets/WGDetachedTerrainComponent.cs)
- [`Content.Shared/_WG/Planets/WGMapLabelSystem.cs`](../../../Content.Shared/_WG/Planets/WGMapLabelSystem.cs)
- [`Content.Shared/_WG/Planets/WGOrbitLayerComponent.cs`](../../../Content.Shared/_WG/Planets/WGOrbitLayerComponent.cs)
- [`Content.Shared/_WG/Planets/WGPlanetAmbiencePrototype.cs`](../../../Content.Shared/_WG/Planets/WGPlanetAmbiencePrototype.cs)
- [`Content.Shared/_WG/Planets/WGPlanetApproachComponent.cs`](../../../Content.Shared/_WG/Planets/WGPlanetApproachComponent.cs)
- [`Content.Shared/_WG/Planets/WGPlanetBoundsComponent.cs`](../../../Content.Shared/_WG/Planets/WGPlanetBoundsComponent.cs)
- [`Content.Shared/_WG/Planets/WGPlanetBuiltTilesComponent.cs`](../../../Content.Shared/_WG/Planets/WGPlanetBuiltTilesComponent.cs)
- [`Content.Shared/_WG/Planets/WGPlanetEnvironmentComponent.cs`](../../../Content.Shared/_WG/Planets/WGPlanetEnvironmentComponent.cs)
- [`Content.Shared/_WG/Planets/WGPlanetHopMapComponent.cs`](../../../Content.Shared/_WG/Planets/WGPlanetHopMapComponent.cs)
- [`Content.Shared/_WG/Planets/WGPlanetLayerComponent.cs`](../../../Content.Shared/_WG/Planets/WGPlanetLayerComponent.cs)
- [`Content.Shared/_WG/Planets/WGPlanetOrbitMessages.cs`](../../../Content.Shared/_WG/Planets/WGPlanetOrbitMessages.cs)
- [`Content.Shared/_WG/Planets/WGPlanetRadarSystem.cs`](../../../Content.Shared/_WG/Planets/WGPlanetRadarSystem.cs)
- [`Content.Shared/_WG/Planets/WGPlanetSurfacePrototype.cs`](../../../Content.Shared/_WG/Planets/WGPlanetSurfacePrototype.cs)
- [`Content.Shared/_WG/Planets/WGPlanetTimepieceComponent.cs`](../../../Content.Shared/_WG/Planets/WGPlanetTimepieceComponent.cs)
- [`Content.Shared/_WG/Planets/WGPlanetView.cs`](../../../Content.Shared/_WG/Planets/WGPlanetView.cs)
- [`Content.Shared/_WG/Planets/WGPlanetWeatherPrototype.cs`](../../../Content.Shared/_WG/Planets/WGPlanetWeatherPrototype.cs)
- [`Content.Shared/_WG/Planets/WGSectorPlanetComponent.cs`](../../../Content.Shared/_WG/Planets/WGSectorPlanetComponent.cs)
- [`Content.Shared/_WG/Planets/WGWorldFormingEvents.cs`](../../../Content.Shared/_WG/Planets/WGWorldFormingEvents.cs)

### Client

- [`Content.Client/_WG/Planets/Administration/PlanetControlSystem.cs`](../../../Content.Client/_WG/Planets/Administration/PlanetControlSystem.cs)
- [`Content.Client/_WG/Planets/Administration/PlanetControlWindow.xaml`](../../../Content.Client/_WG/Planets/Administration/PlanetControlWindow.xaml)
- [`Content.Client/_WG/Planets/Administration/PlanetControlWindow.xaml.cs`](../../../Content.Client/_WG/Planets/Administration/PlanetControlWindow.xaml.cs)
- [`Content.Client/_WG/Planets/ContentAudioSystem.Planets.cs`](../../../Content.Client/_WG/Planets/ContentAudioSystem.Planets.cs)
- [`Content.Client/_WG/Planets/Flight/WGEnterAtmosphereConfirmWindow.xaml`](../../../Content.Client/_WG/Planets/Flight/WGEnterAtmosphereConfirmWindow.xaml)
- [`Content.Client/_WG/Planets/Flight/WGEnterAtmosphereConfirmWindow.xaml.cs`](../../../Content.Client/_WG/Planets/Flight/WGEnterAtmosphereConfirmWindow.xaml.cs)
- [`Content.Client/_WG/Planets/Forecast/WGWeatherForecastBoundUserInterface.cs`](../../../Content.Client/_WG/Planets/Forecast/WGWeatherForecastBoundUserInterface.cs)
- [`Content.Client/_WG/Planets/Forecast/WGWeatherForecastWindow.cs`](../../../Content.Client/_WG/Planets/Forecast/WGWeatherForecastWindow.cs)
- [`Content.Client/_WG/Planets/Parachute/WGParachuteVisualsSystem.cs`](../../../Content.Client/_WG/Planets/Parachute/WGParachuteVisualsSystem.cs)
- [`Content.Client/_WG/Planets/ScalingViewport.Planets.cs`](../../../Content.Client/_WG/Planets/ScalingViewport.Planets.cs)
- [`Content.Client/_WG/Planets/ShuttleMapControl.PlanetBackground.cs`](../../../Content.Client/_WG/Planets/ShuttleMapControl.PlanetBackground.cs)
- [`Content.Client/_WG/Planets/ShuttleNavControl.Terrain.cs`](../../../Content.Client/_WG/Planets/ShuttleNavControl.Terrain.cs)
- [`Content.Client/_WG/Planets/StencilOverlay.Planets.cs`](../../../Content.Client/_WG/Planets/StencilOverlay.Planets.cs)
- [`Content.Client/_WG/Planets/WGHudPlacement.cs`](../../../Content.Client/_WG/Planets/WGHudPlacement.cs)
- [`Content.Client/_WG/Planets/WGOrbitButton.cs`](../../../Content.Client/_WG/Planets/WGOrbitButton.cs)
- [`Content.Client/_WG/Planets/WGPlanetAmbienceSystem.cs`](../../../Content.Client/_WG/Planets/WGPlanetAmbienceSystem.cs)
- [`Content.Client/_WG/Planets/WGPlanetApproachOverlay.cs`](../../../Content.Client/_WG/Planets/WGPlanetApproachOverlay.cs)
- [`Content.Client/_WG/Planets/WGPlanetApproachSystem.cs`](../../../Content.Client/_WG/Planets/WGPlanetApproachSystem.cs)
- [`Content.Client/_WG/Planets/WGPlanetTimepieceHud.cs`](../../../Content.Client/_WG/Planets/WGPlanetTimepieceHud.cs)
- [`Content.Client/_WG/Planets/WGPlanetTimepieceHudSystem.cs`](../../../Content.Client/_WG/Planets/WGPlanetTimepieceHudSystem.cs)
- [`Content.Client/_WG/Planets/WGUnsanctionedOrbitConfirmWindow.xaml`](../../../Content.Client/_WG/Planets/WGUnsanctionedOrbitConfirmWindow.xaml)
- [`Content.Client/_WG/Planets/WGUnsanctionedOrbitConfirmWindow.xaml.cs`](../../../Content.Client/_WG/Planets/WGUnsanctionedOrbitConfirmWindow.xaml.cs)
- [`Content.Client/_WG/Planets/WGWeatherAudioSystem.cs`](../../../Content.Client/_WG/Planets/WGWeatherAudioSystem.cs)
- [`Content.Client/_WG/Planets/WGWorldFormingBar.cs`](../../../Content.Client/_WG/Planets/WGWorldFormingBar.cs)
- [`Content.Client/_WG/Planets/WGWorldFormingClientSystem.cs`](../../../Content.Client/_WG/Planets/WGWorldFormingClientSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Planets/AirLayerAtmosphereTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/AirLayerAtmosphereTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/AtmosphereThrusterTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/AtmosphereThrusterTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/AtmosphericJetpackTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/AtmosphericJetpackTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/AudioExhaustionTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/AudioExhaustionTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/BiomeNoiseCacheTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/BiomeNoiseCacheTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/Biomes/AerumnaBiomeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/Biomes/AerumnaBiomeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/Biomes/AerumnaLifeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/Biomes/AerumnaLifeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/Biomes/CarcinomaBiomeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/Biomes/CarcinomaBiomeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/Biomes/CarcinomaLifeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/Biomes/CarcinomaLifeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/Biomes/CarcinomaPlantsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/Biomes/CarcinomaPlantsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/Biomes/FervidusBiomeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/Biomes/FervidusBiomeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/Biomes/FervidusLifeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/Biomes/FervidusLifeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/Biomes/MerakBiomeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/Biomes/MerakBiomeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/Biomes/MerakLifeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/Biomes/MerakLifeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/Biomes/ThrasciasBiomeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/Biomes/ThrasciasBiomeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/Biomes/ThrasciasLifeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/Biomes/ThrasciasLifeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/Biomes/VerdaBiomeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/Biomes/VerdaBiomeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/Biomes/VerdaLifeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/Biomes/VerdaLifeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/CarcinomaInfestationTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/CarcinomaInfestationTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/CarcinomaTendrilAttackTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/CarcinomaTendrilAttackTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/CrashApcFaultTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/CrashApcFaultTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/CrashAudioTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/CrashAudioTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/CrashBreakupFallTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/CrashBreakupFallTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/CrashThrustTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/CrashThrustTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/CrashVehicleFallTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/CrashVehicleFallTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/DugHoleAtmosphereTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/DugHoleAtmosphereTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/FlightAudioLoadTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/FlightAudioLoadTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/FlightReadinessTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/FlightReadinessTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/FlightSafetyTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/FlightSafetyTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/FlightTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/FlightTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/GroundContactTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/GroundContactTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/HoverWarningTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/HoverWarningTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/KyphrusPlanetsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/KyphrusPlanetsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/LandingCrushTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/LandingCrushTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/LandingHoldTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/LandingHoldTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/LiftoffPowerTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/LiftoffPowerTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/LiftoffTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/LiftoffTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/MerakHeatTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/MerakHeatTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/OrbitalMobFallTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/OrbitalMobFallTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/OrbitArrivalTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/OrbitArrivalTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/OrbitBeaconPinTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/OrbitBeaconPinTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/OrbitClimbArrivalTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/OrbitClimbArrivalTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/OrbitDecayTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/OrbitDecayTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/OrbitEntryTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/OrbitEntryTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/OrbitEntryTest.Hop.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/OrbitEntryTest.Hop.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/ParachuteTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/ParachuteTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/PlanetAmbiencePlaybackTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/PlanetAmbiencePlaybackTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/PlanetAmbiencePrototypeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/PlanetAmbiencePrototypeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/PlanetArrivalTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/PlanetArrivalTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/PlanetBoundsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/PlanetBoundsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/PlanetDragTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/PlanetDragTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/PlanetDroneBeltTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/PlanetDroneBeltTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/PlanetEcologyLifecycleTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/PlanetEcologyLifecycleTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/PlanetEcologyTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/PlanetEcologyTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/PlanetEntityCensusTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/PlanetEntityCensusTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/PlanetExplosionGroundTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/PlanetExplosionGroundTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/PlanetFirstMinuteTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/PlanetFirstMinuteTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/PlanetFixture.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/PlanetFixture.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/PlanetGroundTakeoffTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/PlanetGroundTakeoffTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/PlanetLakeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/PlanetLakeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/PlanetLayerNamesTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/PlanetLayerNamesTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/PlanetLayerReturnTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/PlanetLayerReturnTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/PlanetLitterTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/PlanetLitterTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/PlanetNetworkTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/PlanetNetworkTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/PlanetOreMarkerTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/PlanetOreMarkerTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/PlanetPathWakeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/PlanetPathWakeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/PlanetPopulationTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/PlanetPopulationTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/PlanetPrebuildTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/PlanetPrebuildTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/PlanetPrototypeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/PlanetPrototypeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/PlanetPvsRangeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/PlanetPvsRangeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/PlanetRadarDrawingTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/PlanetRadarDrawingTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/PlanetRadarTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/PlanetRadarTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/PlanetRoofFallTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/PlanetRoofFallTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/PlanetRoundHoldTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/PlanetRoundHoldTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/PlanetSeasonsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/PlanetSeasonsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/PlanetStashTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/PlanetStashTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/PlanetTileBreakTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/PlanetTileBreakTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/PlanetTimepieceTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/PlanetTimepieceTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/PlanetViewTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/PlanetViewTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/PlanetWeatherRoofTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/PlanetWeatherRoofTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/PlanetWeatherTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/PlanetWeatherTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/ProspectiveLiftTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/ProspectiveLiftTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/PullPointerTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/PullPointerTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/SectorBodyPinTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/SectorBodyPinTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/SetDownTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/SetDownTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/StraightAscentTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/StraightAscentTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/StructuralCrashTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/StructuralCrashTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/TerrainArrivalLoadTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/TerrainArrivalLoadTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/TerrainAtmosphereTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/TerrainAtmosphereTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/TerrainLoadTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/TerrainLoadTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/TerrainUnloadTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/TerrainUnloadTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/ThrustAmbienceTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/ThrustAmbienceTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/TransitOrphanTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/TransitOrphanTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/WeatherAudioTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/WeatherAudioTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/WGPathfindingEvictTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/WGPathfindingEvictTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/WorldFormingProgressTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/WorldFormingProgressTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Planets/ZLevelJumpTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Planets/ZLevelJumpTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Planets/biomes.yml`](../../../Resources/Prototypes/_WG/Planets/biomes.yml)
- [`Resources/Prototypes/_WG/Planets/Biomes/aerumna.yml`](../../../Resources/Prototypes/_WG/Planets/Biomes/aerumna.yml)
- [`Resources/Prototypes/_WG/Planets/Biomes/carcinoma.yml`](../../../Resources/Prototypes/_WG/Planets/Biomes/carcinoma.yml)
- [`Resources/Prototypes/_WG/Planets/Biomes/fervidus.yml`](../../../Resources/Prototypes/_WG/Planets/Biomes/fervidus.yml)
- [`Resources/Prototypes/_WG/Planets/Biomes/merak.yml`](../../../Resources/Prototypes/_WG/Planets/Biomes/merak.yml)
- [`Resources/Prototypes/_WG/Planets/Biomes/thrascias.yml`](../../../Resources/Prototypes/_WG/Planets/Biomes/thrascias.yml)
- [`Resources/Prototypes/_WG/Planets/Biomes/verda.yml`](../../../Resources/Prototypes/_WG/Planets/Biomes/verda.yml)
- [`Resources/Prototypes/_WG/Planets/bounds.yml`](../../../Resources/Prototypes/_WG/Planets/bounds.yml)
- [`Resources/Prototypes/_WG/Planets/carcinoma.yml`](../../../Resources/Prototypes/_WG/Planets/carcinoma.yml)
- [`Resources/Prototypes/_WG/Planets/carcinoma_regions.yml`](../../../Resources/Prototypes/_WG/Planets/carcinoma_regions.yml)
- [`Resources/Prototypes/_WG/Planets/crash_effects.yml`](../../../Resources/Prototypes/_WG/Planets/crash_effects.yml)
- [`Resources/Prototypes/_WG/Planets/entities.yml`](../../../Resources/Prototypes/_WG/Planets/entities.yml)
- [`Resources/Prototypes/_WG/Planets/fauna.yml`](../../../Resources/Prototypes/_WG/Planets/fauna.yml)
- [`Resources/Prototypes/_WG/Planets/flight.yml`](../../../Resources/Prototypes/_WG/Planets/flight.yml)
- [`Resources/Prototypes/_WG/Planets/flight_alerts.yml`](../../../Resources/Prototypes/_WG/Planets/flight_alerts.yml)
- [`Resources/Prototypes/_WG/Planets/forecast_console.yml`](../../../Resources/Prototypes/_WG/Planets/forecast_console.yml)
- [`Resources/Prototypes/_WG/Planets/guidebook.yml`](../../../Resources/Prototypes/_WG/Planets/guidebook.yml)
- [`Resources/Prototypes/_WG/Planets/infestation.yml`](../../../Resources/Prototypes/_WG/Planets/infestation.yml)
- [`Resources/Prototypes/_WG/Planets/jetpack.yml`](../../../Resources/Prototypes/_WG/Planets/jetpack.yml)
- [`Resources/Prototypes/_WG/Planets/kyphrus_planets.yml`](../../../Resources/Prototypes/_WG/Planets/kyphrus_planets.yml)
- [`Resources/Prototypes/_WG/Planets/lathe_recipes.yml`](../../../Resources/Prototypes/_WG/Planets/lathe_recipes.yml)
- [`Resources/Prototypes/_WG/Planets/Life/aerumna.yml`](../../../Resources/Prototypes/_WG/Planets/Life/aerumna.yml)
- [`Resources/Prototypes/_WG/Planets/Life/carcinoma.yml`](../../../Resources/Prototypes/_WG/Planets/Life/carcinoma.yml)
- [`Resources/Prototypes/_WG/Planets/Life/fervidus.yml`](../../../Resources/Prototypes/_WG/Planets/Life/fervidus.yml)
- [`Resources/Prototypes/_WG/Planets/Life/merak.yml`](../../../Resources/Prototypes/_WG/Planets/Life/merak.yml)
- [`Resources/Prototypes/_WG/Planets/Life/thrascias.yml`](../../../Resources/Prototypes/_WG/Planets/Life/thrascias.yml)
- [`Resources/Prototypes/_WG/Planets/Life/verda.yml`](../../../Resources/Prototypes/_WG/Planets/Life/verda.yml)
- [`Resources/Prototypes/_WG/Planets/Life/verda_mobs.yml`](../../../Resources/Prototypes/_WG/Planets/Life/verda_mobs.yml)
- [`Resources/Prototypes/_WG/Planets/open_biomes.yml`](../../../Resources/Prototypes/_WG/Planets/open_biomes.yml)
- [`Resources/Prototypes/_WG/Planets/parachute.yml`](../../../Resources/Prototypes/_WG/Planets/parachute.yml)
- [`Resources/Prototypes/_WG/Planets/planet_ambience.yml`](../../../Resources/Prototypes/_WG/Planets/planet_ambience.yml)
- [`Resources/Prototypes/_WG/Planets/planet_surfaces.yml`](../../../Resources/Prototypes/_WG/Planets/planet_surfaces.yml)
- [`Resources/Prototypes/_WG/Planets/planet_weather.yml`](../../../Resources/Prototypes/_WG/Planets/planet_weather.yml)
- [`Resources/Prototypes/_WG/Planets/planets.yml`](../../../Resources/Prototypes/_WG/Planets/planets.yml)
- [`Resources/Prototypes/_WG/Planets/road_tiles.yml`](../../../Resources/Prototypes/_WG/Planets/road_tiles.yml)
- [`Resources/Prototypes/_WG/Planets/timepiece.yml`](../../../Resources/Prototypes/_WG/Planets/timepiece.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Planets/aerumna_life.ftl`](../../../Resources/Locale/en-US/_WG/Planets/aerumna_life.ftl)
- [`Resources/Locale/en-US/_WG/Planets/carcinoma.ftl`](../../../Resources/Locale/en-US/_WG/Planets/carcinoma.ftl)
- [`Resources/Locale/en-US/_WG/Planets/carcinoma_life.ftl`](../../../Resources/Locale/en-US/_WG/Planets/carcinoma_life.ftl)
- [`Resources/Locale/en-US/_WG/Planets/climate.ftl`](../../../Resources/Locale/en-US/_WG/Planets/climate.ftl)
- [`Resources/Locale/en-US/_WG/Planets/flight.ftl`](../../../Resources/Locale/en-US/_WG/Planets/flight.ftl)
- [`Resources/Locale/en-US/_WG/Planets/forge.ftl`](../../../Resources/Locale/en-US/_WG/Planets/forge.ftl)
- [`Resources/Locale/en-US/_WG/Planets/guidebook.ftl`](../../../Resources/Locale/en-US/_WG/Planets/guidebook.ftl)
- [`Resources/Locale/en-US/_WG/Planets/infestation.ftl`](../../../Resources/Locale/en-US/_WG/Planets/infestation.ftl)
- [`Resources/Locale/en-US/_WG/Planets/jetpack.ftl`](../../../Resources/Locale/en-US/_WG/Planets/jetpack.ftl)
- [`Resources/Locale/en-US/_WG/Planets/kyphrus.ftl`](../../../Resources/Locale/en-US/_WG/Planets/kyphrus.ftl)
- [`Resources/Locale/en-US/_WG/Planets/life_fervidus.ftl`](../../../Resources/Locale/en-US/_WG/Planets/life_fervidus.ftl)
- [`Resources/Locale/en-US/_WG/Planets/life_merak.ftl`](../../../Resources/Locale/en-US/_WG/Planets/life_merak.ftl)
- [`Resources/Locale/en-US/_WG/Planets/life_thrascias.ftl`](../../../Resources/Locale/en-US/_WG/Planets/life_thrascias.ftl)
- [`Resources/Locale/en-US/_WG/Planets/life_verda.ftl`](../../../Resources/Locale/en-US/_WG/Planets/life_verda.ftl)
- [`Resources/Locale/en-US/_WG/Planets/liftoff.ftl`](../../../Resources/Locale/en-US/_WG/Planets/liftoff.ftl)
- [`Resources/Locale/en-US/_WG/Planets/parachute.ftl`](../../../Resources/Locale/en-US/_WG/Planets/parachute.ftl)
- [`Resources/Locale/en-US/_WG/Planets/planets.ftl`](../../../Resources/Locale/en-US/_WG/Planets/planets.ftl)
- [`Resources/Locale/en-US/_WG/Planets/timepiece.ftl`](../../../Resources/Locale/en-US/_WG/Planets/timepiece.ftl)
- [`Resources/Locale/en-US/_WG/Planets/weather.ftl`](../../../Resources/Locale/en-US/_WG/Planets/weather.ftl)
- [`Resources/Locale/en-US/_WG/Planets/world_forming.ftl`](../../../Resources/Locale/en-US/_WG/Planets/world_forming.ftl)

### Textures

- [`Resources/Textures/_WG/Planets/BloodWater/blood-lake.rsi/`](../../../Resources/Textures/_WG/Planets/BloodWater/blood-lake.rsi/)
- [`Resources/Textures/_WG/Planets/BloodWater/blood-river.rsi/`](../../../Resources/Textures/_WG/Planets/BloodWater/blood-river.rsi/)
- [`Resources/Textures/_WG/Planets/BoneField/attributions.yml`](../../../Resources/Textures/_WG/Planets/BoneField/attributions.yml)
- [`Resources/Textures/_WG/Planets/BoneField/bleached_bone.png`](../../../Resources/Textures/_WG/Planets/BoneField/bleached_bone.png)
- [`Resources/Textures/_WG/Planets/BoneField/bones.rsi/`](../../../Resources/Textures/_WG/Planets/BoneField/bones.rsi/)
- [`Resources/Textures/_WG/Planets/BoneField/bones_64x64.rsi/`](../../../Resources/Textures/_WG/Planets/BoneField/bones_64x64.rsi/)
- [`Resources/Textures/_WG/Planets/BoneField/calcified_flesh.png`](../../../Resources/Textures/_WG/Planets/BoneField/calcified_flesh.png)
- [`Resources/Textures/_WG/Planets/BoneField/cartilage.png`](../../../Resources/Textures/_WG/Planets/BoneField/cartilage.png)
- [`Resources/Textures/_WG/Planets/BoneField/clotted_blood.png`](../../../Resources/Textures/_WG/Planets/BoneField/clotted_blood.png)
- [`Resources/Textures/_WG/Planets/BoneField/dried_crust.png`](../../../Resources/Textures/_WG/Planets/BoneField/dried_crust.png)
- [`Resources/Textures/_WG/Planets/BoneField/lumps.rsi/`](../../../Resources/Textures/_WG/Planets/BoneField/lumps.rsi/)
- [`Resources/Textures/_WG/Planets/BoneField/marsh_mud.png`](../../../Resources/Textures/_WG/Planets/BoneField/marsh_mud.png)
- [`Resources/Textures/_WG/Planets/BoneField/marsh_scab.png`](../../../Resources/Textures/_WG/Planets/BoneField/marsh_scab.png)
- [`Resources/Textures/_WG/Planets/BoneField/scab_shore.png`](../../../Resources/Textures/_WG/Planets/BoneField/scab_shore.png)
- [`Resources/Textures/_WG/Planets/Effects/parachute_canopy.rsi/`](../../../Resources/Textures/_WG/Planets/Effects/parachute_canopy.rsi/)
- [`Resources/Textures/_WG/Planets/Effects/thunderbolt.rsi/`](../../../Resources/Textures/_WG/Planets/Effects/thunderbolt.rsi/)
- [`Resources/Textures/_WG/Planets/Effects/weather_tg.rsi/`](../../../Resources/Textures/_WG/Planets/Effects/weather_tg.rsi/)
- [`Resources/Textures/_WG/Planets/Life/merak/tarantula.rsi/`](../../../Resources/Textures/_WG/Planets/Life/merak/tarantula.rsi/)
- [`Resources/Textures/_WG/Planets/Life/Thrascias/crystal_crab.rsi/`](../../../Resources/Textures/_WG/Planets/Life/Thrascias/crystal_crab.rsi/)
- [`Resources/Textures/_WG/Planets/Life/Thrascias/frost_bear.rsi/`](../../../Resources/Textures/_WG/Planets/Life/Thrascias/frost_bear.rsi/)
- [`Resources/Textures/_WG/Planets/Life/Thrascias/snow_fox.rsi/`](../../../Resources/Textures/_WG/Planets/Life/Thrascias/snow_fox.rsi/)
- [`Resources/Textures/_WG/Planets/Life/Thrascias/snow_spider.rsi/`](../../../Resources/Textures/_WG/Planets/Life/Thrascias/snow_spider.rsi/)
- [`Resources/Textures/_WG/Planets/Life/Thrascias/yeti.rsi/`](../../../Resources/Textures/_WG/Planets/Life/Thrascias/yeti.rsi/)
- [`Resources/Textures/_WG/Planets/Life/verda/frost_bear.rsi/`](../../../Resources/Textures/_WG/Planets/Life/verda/frost_bear.rsi/)
- [`Resources/Textures/_WG/Planets/Life/verda/mutant_deer_buck.rsi/`](../../../Resources/Textures/_WG/Planets/Life/verda/mutant_deer_buck.rsi/)
- [`Resources/Textures/_WG/Planets/Objects/jetpack_atmospheric.rsi/`](../../../Resources/Textures/_WG/Planets/Objects/jetpack_atmospheric.rsi/)
- [`Resources/Textures/_WG/Planets/Objects/parachute.rsi/`](../../../Resources/Textures/_WG/Planets/Objects/parachute.rsi/)
- [`Resources/Textures/_WG/Planets/Structures/flesh_trees.rsi/`](../../../Resources/Textures/_WG/Planets/Structures/flesh_trees.rsi/)
- [`Resources/Textures/_WG/Planets/Tiles/attributions.yml`](../../../Resources/Textures/_WG/Planets/Tiles/attributions.yml)
- [`Resources/Textures/_WG/Planets/Tiles/rim_rock.png`](../../../Resources/Textures/_WG/Planets/Tiles/rim_rock.png)

### Audio

- [`Resources/Audio/_WG/Planets/Flight/atmo_wind.ogg`](../../../Resources/Audio/_WG/Planets/Flight/atmo_wind.ogg)
- [`Resources/Audio/_WG/Planets/Flight/attributions.yml`](../../../Resources/Audio/_WG/Planets/Flight/attributions.yml)
- [`Resources/Audio/_WG/Planets/Flight/crash10.ogg`](../../../Resources/Audio/_WG/Planets/Flight/crash10.ogg)
- [`Resources/Audio/_WG/Planets/Flight/crash11.ogg`](../../../Resources/Audio/_WG/Planets/Flight/crash11.ogg)
- [`Resources/Audio/_WG/Planets/Flight/crash12.ogg`](../../../Resources/Audio/_WG/Planets/Flight/crash12.ogg)
- [`Resources/Audio/_WG/Planets/Flight/crash3.ogg`](../../../Resources/Audio/_WG/Planets/Flight/crash3.ogg)
- [`Resources/Audio/_WG/Planets/Flight/crash4.ogg`](../../../Resources/Audio/_WG/Planets/Flight/crash4.ogg)
- [`Resources/Audio/_WG/Planets/Flight/dont_sink.ogg`](../../../Resources/Audio/_WG/Planets/Flight/dont_sink.ogg)
- [`Resources/Audio/_WG/Planets/Flight/fall_rumble.ogg`](../../../Resources/Audio/_WG/Planets/Flight/fall_rumble.ogg)
- [`Resources/Audio/_WG/Planets/Flight/ground_grind_loop.ogg`](../../../Resources/Audio/_WG/Planets/Flight/ground_grind_loop.ogg)
- [`Resources/Audio/_WG/Planets/Flight/hard_landing.ogg`](../../../Resources/Audio/_WG/Planets/Flight/hard_landing.ogg)
- [`Resources/Audio/_WG/Planets/Flight/lift_lost.ogg`](../../../Resources/Audio/_WG/Planets/Flight/lift_lost.ogg)
- [`Resources/Audio/_WG/Planets/Flight/pull_up.ogg`](../../../Resources/Audio/_WG/Planets/Flight/pull_up.ogg)
- [`Resources/Audio/_WG/Planets/Flight/sink_rate.ogg`](../../../Resources/Audio/_WG/Planets/Flight/sink_rate.ogg)
- [`Resources/Audio/_WG/Planets/Flight/skid.ogg`](../../../Resources/Audio/_WG/Planets/Flight/skid.ogg)
- [`Resources/Audio/_WG/Planets/Flight/takeoff.ogg`](../../../Resources/Audio/_WG/Planets/Flight/takeoff.ogg)
- [`Resources/Audio/_WG/Planets/Flight/terrain.ogg`](../../../Resources/Audio/_WG/Planets/Flight/terrain.ogg)
- [`Resources/Audio/_WG/Planets/Flight/thrust_loop.ogg`](../../../Resources/Audio/_WG/Planets/Flight/thrust_loop.ogg)
- [`Resources/Audio/_WG/Planets/Flight/too_low_terrain.ogg`](../../../Resources/Audio/_WG/Planets/Flight/too_low_terrain.ogg)
- [`Resources/Audio/_WG/Planets/Weather/attributions.yml`](../../../Resources/Audio/_WG/Planets/Weather/attributions.yml)
- [`Resources/Audio/_WG/Planets/Weather/rain_end.ogg`](../../../Resources/Audio/_WG/Planets/Weather/rain_end.ogg)
- [`Resources/Audio/_WG/Planets/Weather/rain_mid.ogg`](../../../Resources/Audio/_WG/Planets/Weather/rain_mid.ogg)
- [`Resources/Audio/_WG/Planets/Weather/rain_start.ogg`](../../../Resources/Audio/_WG/Planets/Weather/rain_start.ogg)
- [`Resources/Audio/_WG/Planets/Weather/thunder_1.ogg`](../../../Resources/Audio/_WG/Planets/Weather/thunder_1.ogg)
- [`Resources/Audio/_WG/Planets/Weather/thunder_2.ogg`](../../../Resources/Audio/_WG/Planets/Weather/thunder_2.ogg)
- [`Resources/Audio/_WG/Planets/Worlds/aerumna/aerumna_ambience_loop_1.ogg`](../../../Resources/Audio/_WG/Planets/Worlds/aerumna/aerumna_ambience_loop_1.ogg)
- [`Resources/Audio/_WG/Planets/Worlds/aerumna/aerumna_ambience_loop_2.ogg`](../../../Resources/Audio/_WG/Planets/Worlds/aerumna/aerumna_ambience_loop_2.ogg)
- [`Resources/Audio/_WG/Planets/Worlds/aerumna/aerumna_ambience_loop_3.ogg`](../../../Resources/Audio/_WG/Planets/Worlds/aerumna/aerumna_ambience_loop_3.ogg)
- [`Resources/Audio/_WG/Planets/Worlds/aerumna/aerumna_ambience_loop_4.ogg`](../../../Resources/Audio/_WG/Planets/Worlds/aerumna/aerumna_ambience_loop_4.ogg)
- [`Resources/Audio/_WG/Planets/Worlds/aerumna/aerumna_random_sound_1.ogg`](../../../Resources/Audio/_WG/Planets/Worlds/aerumna/aerumna_random_sound_1.ogg)
- [`Resources/Audio/_WG/Planets/Worlds/aerumna/aerumna_random_sound_2.ogg`](../../../Resources/Audio/_WG/Planets/Worlds/aerumna/aerumna_random_sound_2.ogg)
- [`Resources/Audio/_WG/Planets/Worlds/aerumna/aerumna_random_sound_3.ogg`](../../../Resources/Audio/_WG/Planets/Worlds/aerumna/aerumna_random_sound_3.ogg)
- [`Resources/Audio/_WG/Planets/Worlds/aerumna/aerumna_random_sound_4.ogg`](../../../Resources/Audio/_WG/Planets/Worlds/aerumna/aerumna_random_sound_4.ogg)
- [`Resources/Audio/_WG/Planets/Worlds/aerumna/attributions.yml`](../../../Resources/Audio/_WG/Planets/Worlds/aerumna/attributions.yml)
- [`Resources/Audio/_WG/Planets/Worlds/asclepiu/asclepiu_ambience_day_loop_1.ogg`](../../../Resources/Audio/_WG/Planets/Worlds/asclepiu/asclepiu_ambience_day_loop_1.ogg)
- [`Resources/Audio/_WG/Planets/Worlds/asclepiu/asclepiu_ambience_night_loop_1.ogg`](../../../Resources/Audio/_WG/Planets/Worlds/asclepiu/asclepiu_ambience_night_loop_1.ogg)
- [`Resources/Audio/_WG/Planets/Worlds/asclepiu/attributions.yml`](../../../Resources/Audio/_WG/Planets/Worlds/asclepiu/attributions.yml)
- [`Resources/Audio/_WG/Planets/Worlds/carcinoma/anchoring_tendril_loop.ogg`](../../../Resources/Audio/_WG/Planets/Worlds/carcinoma/anchoring_tendril_loop.ogg)
- [`Resources/Audio/_WG/Planets/Worlds/carcinoma/attributions.yml`](../../../Resources/Audio/_WG/Planets/Worlds/carcinoma/attributions.yml)
- [`Resources/Audio/_WG/Planets/Worlds/carcinoma/carcinoma_ambience_day_loop_2.ogg`](../../../Resources/Audio/_WG/Planets/Worlds/carcinoma/carcinoma_ambience_day_loop_2.ogg)
- [`Resources/Audio/_WG/Planets/Worlds/carcinoma/carcinoma_ambience_night_loop_1.ogg`](../../../Resources/Audio/_WG/Planets/Worlds/carcinoma/carcinoma_ambience_night_loop_1.ogg)
- [`Resources/Audio/_WG/Planets/Worlds/carcinoma/carcinoma_ambience_night_loop_2.ogg`](../../../Resources/Audio/_WG/Planets/Worlds/carcinoma/carcinoma_ambience_night_loop_2.ogg)
- [`Resources/Audio/_WG/Planets/Worlds/carcinoma/carcinoma_random_sound_1.ogg`](../../../Resources/Audio/_WG/Planets/Worlds/carcinoma/carcinoma_random_sound_1.ogg)
- [`Resources/Audio/_WG/Planets/Worlds/carcinoma/carcinoma_random_sound_2.ogg`](../../../Resources/Audio/_WG/Planets/Worlds/carcinoma/carcinoma_random_sound_2.ogg)
- [`Resources/Audio/_WG/Planets/Worlds/carcinoma/carcinoma_random_sound_3.ogg`](../../../Resources/Audio/_WG/Planets/Worlds/carcinoma/carcinoma_random_sound_3.ogg)
- [`Resources/Audio/_WG/Planets/Worlds/carcinoma/carcinoma_random_sound_night_1.ogg`](../../../Resources/Audio/_WG/Planets/Worlds/carcinoma/carcinoma_random_sound_night_1.ogg)
- [`Resources/Audio/_WG/Planets/Worlds/carcinoma/carcinoma_random_sound_night_2.ogg`](../../../Resources/Audio/_WG/Planets/Worlds/carcinoma/carcinoma_random_sound_night_2.ogg)
- [`Resources/Audio/_WG/Planets/Worlds/carcinoma/carcinoma_random_sound_night_3.ogg`](../../../Resources/Audio/_WG/Planets/Worlds/carcinoma/carcinoma_random_sound_night_3.ogg)
- [`Resources/Audio/_WG/Planets/Worlds/carcinoma/tendril_deploy_1.ogg`](../../../Resources/Audio/_WG/Planets/Worlds/carcinoma/tendril_deploy_1.ogg)
- [`Resources/Audio/_WG/Planets/Worlds/carcinoma/tendril_deploy_2.ogg`](../../../Resources/Audio/_WG/Planets/Worlds/carcinoma/tendril_deploy_2.ogg)
- [`Resources/Audio/_WG/Planets/Worlds/carcinoma/tendril_deploy_3.ogg`](../../../Resources/Audio/_WG/Planets/Worlds/carcinoma/tendril_deploy_3.ogg)
- [`Resources/Audio/_WG/Planets/Worlds/fervidus/attributions.yml`](../../../Resources/Audio/_WG/Planets/Worlds/fervidus/attributions.yml)
- [`Resources/Audio/_WG/Planets/Worlds/fervidus/fervidus_ambience_loop_1.ogg`](../../../Resources/Audio/_WG/Planets/Worlds/fervidus/fervidus_ambience_loop_1.ogg)
- [`Resources/Audio/_WG/Planets/Worlds/fervidus/fervidus_ambience_loop_2.ogg`](../../../Resources/Audio/_WG/Planets/Worlds/fervidus/fervidus_ambience_loop_2.ogg)
- [`Resources/Audio/_WG/Planets/Worlds/fervidus/fervidus_ambience_loop_3.ogg`](../../../Resources/Audio/_WG/Planets/Worlds/fervidus/fervidus_ambience_loop_3.ogg)
- [`Resources/Audio/_WG/Planets/Worlds/fervidus/fervidus_ambience_loop_4.ogg`](../../../Resources/Audio/_WG/Planets/Worlds/fervidus/fervidus_ambience_loop_4.ogg)
- [`Resources/Audio/_WG/Planets/Worlds/merak/attributions.yml`](../../../Resources/Audio/_WG/Planets/Worlds/merak/attributions.yml)
- [`Resources/Audio/_WG/Planets/Worlds/merak/merak_ambience_day_loop_1.ogg`](../../../Resources/Audio/_WG/Planets/Worlds/merak/merak_ambience_day_loop_1.ogg)
- [`Resources/Audio/_WG/Planets/Worlds/merak/merak_ambience_night_loop_1.ogg`](../../../Resources/Audio/_WG/Planets/Worlds/merak/merak_ambience_night_loop_1.ogg)
- [`Resources/Audio/_WG/Planets/Worlds/thrascias/attributions.yml`](../../../Resources/Audio/_WG/Planets/Worlds/thrascias/attributions.yml)
- [`Resources/Audio/_WG/Planets/Worlds/thrascias/thracias_ambience_loop_1.ogg`](../../../Resources/Audio/_WG/Planets/Worlds/thrascias/thracias_ambience_loop_1.ogg)
- [`Resources/Audio/_WG/Planets/Worlds/thrascias/thracias_ambience_loop_2.ogg`](../../../Resources/Audio/_WG/Planets/Worlds/thrascias/thracias_ambience_loop_2.ogg)

### Guidebook

- [`Resources/ServerInfo/_WG/Planets/Guidebook/PlanetFlight.md`](../../../Resources/ServerInfo/_WG/Planets/Guidebook/PlanetFlight.md)

### Tools

- [`Tools/_WG/Planets/gen_blood_water.py`](../../../Tools/_WG/Planets/gen_blood_water.py)
- [`Tools/_WG/Planets/gen_carcinoma_scab.py`](../../../Tools/_WG/Planets/gen_carcinoma_scab.py)
- [`Tools/_WG/Planets/gen_flight_placeholders.py`](../../../Tools/_WG/Planets/gen_flight_placeholders.py)
- [`Tools/_WG/Planets/gen_verda_life_art.py`](../../../Tools/_WG/Planets/gen_verda_life_art.py)
- [`Tools/_WG/Planets/recolor_thrascias_life.py`](../../../Tools/_WG/Planets/recolor_thrascias_life.py)

### Docs

- [`Docs/_WG/Planets/OverhaulPRs/01-contract-site-cleanup.md`](../../../Docs/_WG/Planets/OverhaulPRs/01-contract-site-cleanup.md)
- [`Docs/_WG/Planets/OverhaulPRs/02-expedition-site-hold.md`](../../../Docs/_WG/Planets/OverhaulPRs/02-expedition-site-hold.md)
- [`Docs/_WG/Planets/OverhaulPRs/03-pda-board-choice.md`](../../../Docs/_WG/Planets/OverhaulPRs/03-pda-board-choice.md)
- [`Docs/_WG/Planets/OverhaulPRs/04-field-data-terminal.md`](../../../Docs/_WG/Planets/OverhaulPRs/04-field-data-terminal.md)
- [`Docs/_WG/Planets/OverhaulPRs/05-construction-kits.md`](../../../Docs/_WG/Planets/OverhaulPRs/05-construction-kits.md)
- [`Docs/_WG/Planets/OverhaulPRs/06-board-variety.md`](../../../Docs/_WG/Planets/OverhaulPRs/06-board-variety.md)
- [`Docs/_WG/Planets/OverhaulPRs/07-signals-and-waypoints.md`](../../../Docs/_WG/Planets/OverhaulPRs/07-signals-and-waypoints.md)
- [`Docs/_WG/Planets/OverhaulPRs/08-mechanic-shop-air.md`](../../../Docs/_WG/Planets/OverhaulPRs/08-mechanic-shop-air.md)
- [`Docs/_WG/Planets/OverhaulPRs/09-planetside-boards.md`](../../../Docs/_WG/Planets/OverhaulPRs/09-planetside-boards.md)
- [`Docs/_WG/Planets/OverhaulPRs/10-drop-pods-and-beacons.md`](../../../Docs/_WG/Planets/OverhaulPRs/10-drop-pods-and-beacons.md)
- [`Docs/_WG/Planets/OverhaulPRs/11-hazard-pay-and-streak.md`](../../../Docs/_WG/Planets/OverhaulPRs/11-hazard-pay-and-streak.md)
- [`Docs/_WG/Planets/OverhaulPRs/12-planetary-warrants.md`](../../../Docs/_WG/Planets/OverhaulPRs/12-planetary-warrants.md)
- [`Docs/_WG/Planets/OverhaulPRs/13-comms-restoration-bounty.md`](../../../Docs/_WG/Planets/OverhaulPRs/13-comms-restoration-bounty.md)
- [`Docs/_WG/Planets/OverhaulPRs/14-expedition-flow.md`](../../../Docs/_WG/Planets/OverhaulPRs/14-expedition-flow.md)
- [`Docs/_WG/Planets/OverhaulPRs/15-cavern-contracts.md`](../../../Docs/_WG/Planets/OverhaulPRs/15-cavern-contracts.md)
- [`Docs/_WG/Planets/OverhaulPRs/16-road-sweep-contracts.md`](../../../Docs/_WG/Planets/OverhaulPRs/16-road-sweep-contracts.md)
- [`Docs/_WG/Planets/OverhaulPRs/17-ecology-supply.md`](../../../Docs/_WG/Planets/OverhaulPRs/17-ecology-supply.md)
- [`Docs/_WG/Planets/OverhaulPRs/18-short-chains.md`](../../../Docs/_WG/Planets/OverhaulPRs/18-short-chains.md)
- [`Docs/_WG/Planets/OverhaulPRs/B1-gunship-aggro.md`](../../../Docs/_WG/Planets/OverhaulPRs/B1-gunship-aggro.md)
- [`Docs/_WG/Planets/OverhaulPRs/B2-slime-latch.md`](../../../Docs/_WG/Planets/OverhaulPRs/B2-slime-latch.md)
- [`Docs/_WG/Planets/OverhaulPRs/B3-chimera-medical-bounty.md`](../../../Docs/_WG/Planets/OverhaulPRs/B3-chimera-medical-bounty.md)
- [`Docs/_WG/Planets/OverhaulPRs/B4-liftoff-power.md`](../../../Docs/_WG/Planets/OverhaulPRs/B4-liftoff-power.md)
- [`Docs/_WG/Planets/OverhaulPRs/README.md`](../../../Docs/_WG/Planets/OverhaulPRs/README.md)
- [`Docs/_WG/Planets/PLANET_ECOLOGY.md`](../../../Docs/_WG/Planets/PLANET_ECOLOGY.md)
- [`Docs/_WG/Planets/PLANETARY_OVERHAUL_PLAN.md`](../../../Docs/_WG/Planets/PLANETARY_OVERHAUL_PLAN.md)
- [`Docs/_WG/Planets/PLAYTEST_CHECKLIST.md`](../../../Docs/_WG/Planets/PLAYTEST_CHECKLIST.md)
- [`Docs/_WG/Planets/SHIP_LANDING_ASSESSMENT.md`](../../../Docs/_WG/Planets/SHIP_LANDING_ASSESSMENT.md)
- [`Docs/_WG/Planets/ship_landing_measurements.json`](../../../Docs/_WG/Planets/ship_landing_measurements.json)

## Non-modular edits

- [`Content.Client/_CE/ZLevels/Core/Overlays/CEZLevelShadowOverlay.cs`](../../../Content.Client/_CE/ZLevels/Core/Overlays/CEZLevelShadowOverlay.cs): orbit is above the atmosphere, not a storey up.
- [`Content.Client/_CE/ZLevels/Core/ScalingViewport.CEZLevels.cs`](../../../Content.Client/_CE/ZLevels/Core/ScalingViewport.CEZLevels.cs)
  - an empty air layer under orbit is skipped, each pass being a whole render
  - a planet's layers keep the perspective Monolith turned off, aboard a ship
- [`Content.Client/_FarHorizons/StarSystem/PlanetOverlay.cs`](../../../Content.Client/_FarHorizons/StarSystem/PlanetOverlay.cs): public (was private), so the planet approach can draw the very same body over the orbit hop.
- [`Content.Client/_Mono/Audio/AudioEchoSystem.cs`](../../../Content.Client/_Mono/Audio/AudioEchoSystem.cs)
  - a ray from a non-finite position is not cast, since a NaN crashes the client.
  - never hand MathF.Sign a NaN.
- [`Content.Client/Audio/ContentAudioSystem.AmbientMusic.cs`](../../../Content.Client/Audio/ContentAudioSystem.AmbientMusic.cs)
  - planet soundscapes replace ordinary ambient music.
  - no ordinary ambient music on a planet, whether a biome, grid, timer or combat-exit request asked.
- [`Content.Client/Light/RoofOverlay.cs`](../../../Content.Client/Light/RoofOverlay.cs)
  - the open-grating check below reads tile definitions.
  - open grating is no roof.
- [`Content.Client/Movement/Systems/FloorOcclusionSystem.cs`](../../../Content.Client/Movement/Systems/FloorOcclusionSystem.cs): a new entity's state lands before its sprite initialises; startup sets the shader.
- [`Content.Client/Overlays/StencilOverlay.Weather.cs`](../../../Content.Client/Overlays/StencilOverlay.Weather.cs): no rain down a stairwell onto an indoor floor
- [`Content.Client/Shuttles/UI/MapScreen.xaml.cs`](../../../Content.Client/Shuttles/UI/MapScreen.xaml.cs): sector space, surfaces and levels say what they are
- [`Content.Client/Shuttles/UI/NavScreen.xaml`](../../../Content.Client/Shuttles/UI/NavScreen.xaml): enter/leave planet orbit, which needs no FTL drive (xmlns:wg above).
- [`Content.Client/Shuttles/UI/NavScreen.xaml.cs`](../../../Content.Client/Shuttles/UI/NavScreen.xaml.cs)
  - the orbit button reads its state off the console entity.
  - the flight panel's phase replaces the coarse status over a planet.
- [`Content.Client/Shuttles/UI/ShuttleMapControl.xaml.cs`](../../../Content.Client/Shuttles/UI/ShuttleMapControl.xaml.cs): over a world, the world fills the plot instead of space.
- [`Content.Client/Shuttles/UI/ShuttleNavControl.xaml.cs`](../../../Content.Client/Shuttles/UI/ShuttleNavControl.xaml.cs)
  - retain the moving origin while panned.
  - a map-pinned radar must follow travel to another map.
  - terrain toggle overlays the radar, not the settings column.
  - a grid's map can change between BUI updates (FTL / planet layer travel).
  - cached planetary terrain beneath radar contacts.
- [`Content.Server/_CE/ZLevels/Core/CEZGroundFrictionController.cs`](../../_CE/ZLevels/Core/CEZGroundFrictionController.cs)
  - crash skids slide before regaining ordinary parked-hull grip.
  - detached crash sections can yaw while skidding, then regain normal parked grip.
- [`Content.Server/_CE/ZLevels/Core/CEZLevelsSystem.Gravity.cs`](../../_CE/ZLevels/Core/CEZLevelsSystem.Gravity.cs)
  - over a planet only landing thrusters lift.
  - landing thrusters are the planet-side lift.
  - grids parked on a planet orbit layer never fall.
  - sets level with each other met on an earlier tick.
  - partial landing-thruster lift slows the sink, and this is where lift lost begins.
  - the sink uses the lift-adjusted gravity.
  - no descending onto a building's upper floor, by the key or by settling
  - only a held descend sets a hull down on a planet's ground, never on an upper floor.
  - no setting down on walls or rock.
  - a gentle set-down onto walls or rock holds just above them; a crash still comes down.
  - planetary landings can clear, land hard, break up or skid instead of only crashing.
  - leave clearance around planetary impact wrecks.
  - a lift-lost hull that touched down slowly enough lands hard and skids instead of exploding.
  - survivable ship breakup.
  - a crash with planar speed left ploughs on instead of stopping dead.
  - one crash, one bang.
  - a comma for the added silent argument.
  - only one blast of a crash plays its sound.
  - cargo virtual mass counts against pooled lift.
  - same virtual mass the lift check uses, so the readout agrees.
- [`Content.Server/_CE/ZLevels/Core/CEZLevelsSystem.GroundFriction.cs`](../../_CE/ZLevels/Core/CEZLevelsSystem.GroundFriction.cs): a crash skid scales down the landed body's tile friction instead of adding drag.
- [`Content.Server/_CE/ZLevels/Core/CEZLevelsSystem.PilotControl.cs`](../../_CE/ZLevels/Core/CEZLevelsSystem.PilotControl.cs)
  - the liftoff latch needs the pilot.
  - a console on planet ground has no ship to lift.
  - descend from orbit enters the atmosphere only when no confirm is needed.
  - a console latch feeds the same CE takeoff spool and flight integrator.
  - the climb is scaled by the maneuvering factor below.
  - only thrust left after hovering can climb.
  - planetary lift replaces, rather than supplements, the station gravgen gate.
  - pilots can't descend below a planet's ground.
- [`Content.Server/_CE/ZLevels/Core/CEZLevelsSystem.Transit.cs`](../../_CE/ZLevels/Core/CEZLevelsSystem.Transit.cs)
  - a grid on a planet orbit layer holds its height instead of sinking.
  - hulls leave orbit through transit and never hop below ground.
  - crates and players the ground layer still owns ride the hull off the planet.
  - riders' contacts with the old map must not survive the move.
  - planet ground is the map's own grid; moving it stops physics server-wide.
  - nothing in the convoy may be a map's own grid either.
  - hulls never descend below a planet's ground.
  - a held climb pops out into a planet's orbit layer instead of pinning under it.
  - a broken-off piece or a docked ship falls on, instead of being deleted with its crew.
  - a descending convoy lands on the ground instead of hopping below it.
  - a climb into orbit arrives clear of parked grids instead of exploding into them
  - a hull that sets down breaks the trees and rocks it would rest against
  - whatever else the hull came down wedged on goes too, however it got there
- [`Content.Server/_CE/ZLevels/Core/CEZLevelsSystem.View.cs`](../../_CE/ZLevels/Core/CEZLevelsSystem.View.cs): a planet's lower layers are drawn smaller, so their eyes see wider
- [`Content.Server/_CE/ZLevels/Core/CEZLevelsSystem.WallCollision.cs`](../../_CE/ZLevels/Core/CEZLevelsSystem.WallCollision.cs)
  - a skidding hull flattens obstacles instead of bouncing.
  - pinned between walls an axis has no way out; pushing by the difference swaps the overlaps and shakes the hull forever.
- [`Content.Server/_FarHorizons/StarSystem/StarSystemMapSystem.cs`](../../_FarHorizons/StarSystem/StarSystemMapSystem.cs)
  - keep the star off hulls that arrive on top of it.
  - register sector bodies that have a Wolfgate surface.
- [`Content.Server/_Mono/FireControl/FireControlSystem.cs`](../../_Mono/FireControl/FireControlSystem.cs): no firing mid-hop
- [`Content.Server/Atmos/EntitySystems/AtmosphereSystem.API.cs`](../../Atmos/EntitySystems/AtmosphereSystem.API.cs): bare planet ground nobody built on isn't tracked
- [`Content.Server/Atmos/EntitySystems/AtmosphereSystem.Processing.cs`](../../Atmos/EntitySystems/AtmosphereSystem.Processing.cs)
  - bare planet ground keeps no map tile alive
  - bare planet ground shares the map's air, like a tile off the grid
  - a tile built on a planet starts with the air around it, not a vacuum
- [`Content.Server/Atmos/EntitySystems/AtmosphereSystem.Utils.cs`](../../Atmos/EntitySystems/AtmosphereSystem.Utils.cs): bare planet ground is off the atmos grid but still carries walls
- [`Content.Server/Chemistry/TileReactions/CreateEntityTileReaction.cs`](../../Chemistry/TileReactions/CreateEntityTileReaction.cs): spilled chimera blood cannot seed an unbounded planetary hive.
- [`Content.Server/Explosion/EntitySystems/ExplosionSystem.cs`](../../Explosion/EntitySystems/ExplosionSystem.cs)
  - silent parameter, see QueuedExplosion.Silent.
  - one audible contributor is enough to make the merged blast audible.
  - carries the silent flag into the queued explosion.
  - a silent blast still carves its crater, it just does not shake, push or sound.
  - upstream sound, re-indented under the silent guard above.
- [`Content.Server/Explosion/EntitySystems/ExplosionSystem.Processing.cs`](../../Explosion/EntitySystems/ExplosionSystem.Processing.cs)
  - a blast leaves a planet's ground, not station plating, lattice or a hole under a player's floor.
  - silent flag, so a crash's storm of blasts makes one bang.
- [`Content.Server/GameTicking/GameTicker.RoundFlow.cs`](../../GameTicking/GameTicker.RoundFlow.cs): round-start worlds still forming hold the start
- [`Content.Server/Movement/Systems/JetpackSystem.cs`](../../Movement/Systems/JetpackSystem.cs)
  - an atmospheric pack burns welding fuel from a solution, not gas from a tank.
  - a wearer carried below orbit on a hull never changes parent, so the pack is cut here.
- [`Content.Server/Movement/Systems/PullController.cs`](../../Movement/Systems/PullController.cs): a pointer on another map has no distance to cap; capping it made a NaN position.
- [`Content.Server/NPC/Pathfinding/PathfindingSystem.cs`](../../NPC/Pathfinding/PathfindingSystem.cs)
  - free planet navmesh nobody has been near, before anything walks it
  - requests across unbuilt planet ground wait for it
  - held until the planet ground on its way is built
- [`Content.Server/NPC/Pathfinding/PathfindingSystem.Grid.cs`](../../NPC/Pathfinding/PathfindingSystem.Grid.cs)
  - a planet layer builds only the dirty chunks near someone, a slice an update
  - what wasn't built this update stays dirty
- [`Content.Server/Parallax/BiomeSystem.ChunkLoader.cs`](../../Parallax/BiomeSystem.ChunkLoader.cs)
  - nobody standing in a chunk as it loads is walled in
  - a planet's rock spawner is rolled here from its tile, so the rock unloads and comes back the same
- [`Content.Server/Parallax/BiomeSystem.ConfigManager.cs`](../../Parallax/BiomeSystem.ConfigManager.cs): the loader's spawner rolls follow reloaded entity prototypes
- [`Content.Server/Parallax/BiomeSystem.cs`](../../Parallax/BiomeSystem.cs)
  - a chunk's own entities need no bookkeeping as its unload deletes them
  - a biome grid being deleted needs no bookkeeping; the chunk walk below is per entity
  - planet layers unload on their own schedule, see BiomeSystem.WGUnload.cs
  - a planet layer is left to its own unloader
  - the far part of a planet layer's load area is put off
  - what was put off loads nearest first, within the pass's budget
- [`Content.Server/Parallax/BiomeSystem.PlayerTracker.cs`](../../Parallax/BiomeSystem.PlayerTracker.cs)
  - a planet layer loads nearest its loaders first
  - someone on foot loads what they can see
  - less loads at once round an eye than round a body
  - an eye on a cavern loads a box sized to its view
  - an eye may load a smaller box
- [`Content.Server/Physics/Controllers/MoverController.cs`](../../Physics/Controllers/MoverController.cs): planet lift and cargo load scale thrust
- [`Content.Server/Pinpointer/PinpointerSystem.cs`](../../Pinpointer/PinpointerSystem.cs)
  - a hop moves the pinpointer's map like a jump
  - pinpointers find their target again after a hop
- [`Content.Server/Salvage/RestrictedRangeSystem.cs`](../../Salvage/RestrictedRangeSystem.cs): one fixture per edge, not one chain fixture with many child edges
- [`Content.Server/Shuttles/Systems/ShuttleConsoleSystem.cs`](../../Shuttles/Systems/ShuttleConsoleSystem.cs): warn a pilot who leaves a hovering ship's helm
- [`Content.Server/Shuttles/Systems/ShuttleSystem.FasterThanLight.cs`](../../Shuttles/Systems/ShuttleSystem.FasterThanLight.cs)
  - a hull mid-hop can't jump, nor can a ship docked to one
  - the docking branch never calls TrySetupFTL, so it asks the same gate.
  - a planet is left from orbit, never from the surface, the air or mid-transit.
  - a hop leaves NoFTL entities behind too
  - a hull coming down on a planet hurts a mob under it and shoves it clear, and gibs nobody
- [`Content.Server/Shuttles/Systems/ThrusterSystem.cs`](../../Shuttles/Systems/ThrusterSystem.cs)
  - show atmospheric rating and conversion status.
  - atmospheric overload recovery must survive power-change callbacks.
  - atmospheric efficiency and continuous power demand.
  - severed engines retain their last firing command while powered.
  - preserve upgraded rating across atmosphere transitions.
- [`Content.Shared/_CE/ZLevels/Core/EntitySystems/CESharedZLevelsSystem.Movement.cs`](../../../Content.Shared/_CE/ZLevels/Core/EntitySystems/CESharedZLevelsSystem.Movement.cs)
  - lift and transit hold a hull, not the tile at its origin; one with none there sank.
  - a roof one layer down is something to stand on, not to drop through.
  - planet terrain that isn't loaded is still ground
  - riders buckled to a moving seat take its level too
- [`Content.Shared/_CE/ZLevels/Core/EntitySystems/CESharedZLevelsSystem.Update.cs`](../../../Content.Shared/_CE/ZLevels/Core/EntitySystems/CESharedZLevelsSystem.Update.cs)
  - z-motion carried off the z-network is cleared, not kept for the next planet.
  - a ghost never sticks to stairs or stays between levels
  - a landed vessel's roof is a ceiling, so flyers can't rise out through it
  - a thrown body stays InAir until the throw lands, or friction eats a jump at once.
- [`Content.Shared/_CE/ZLevels/Core/EntitySystems/CESharedZLevelsSystem.WallCollision.cs`](../../../Content.Shared/_CE/ZLevels/Core/EntitySystems/CESharedZLevelsSystem.WallCollision.cs): retain the contacted obstacle for crash ploughing.
- [`Content.Shared/_CE/ZLevels/Flight/CESharedZFlightSystem.Controllable.cs`](../../../Content.Shared/_CE/ZLevels/Flight/CESharedZFlightSystem.Controllable.cs): a refused take-off (orbit) must not leave the preventive visuals running
- [`Content.Shared/_CE/ZLevels/Throwing/CEZLevelThrowingSystem.cs`](../../../Content.Shared/_CE/ZLevels/Throwing/CEZLevelThrowingSystem.cs)
  - launch speed whose apex stays under one level (v² = 2gh, h = 0.8).
  - a throw only has an arc where there are levels to arc through.
  - no fresh arc mid-air.
  - a long throw peaked above a level and landed on the one over it
- [`Content.Shared/_Mono/ForceParent/ForceParentSystem.cs`](../../../Content.Shared/_Mono/ForceParent/ForceParentSystem.cs): the pin isn't networked, so a client applying a body's state must not re-parent it to nothing.
- [`Content.Shared/CCVar/CCVars.Game.cs`](../../../Content.Shared/CCVar/CCVars.Game.cs): defaults to WGContestedSector (was nfpirate), whose round start spawns the star system.
- [`Content.Shared/Maps/TileSystem.cs`](../../../Content.Shared/Maps/TileSystem.cs): lattice laid on a planet's ground gives the ground back, not a hole through the world.
- [`Content.Shared/Movement/Systems/SharedJetpackSystem.cs`](../../../Content.Shared/Movement/Systems/SharedJetpackSystem.cs)
  - the condition continues on the next line.
  - a jetpack cuts out below a planet's orbit layer.
  - an atmosphere refusal is said plainly, rather than the gravity line, which is not why it failed.
  - jetpacks fly on a planet's orbit layer but not in its atmosphere.
  - no jetpack below a planet's orbit layer.
- [`Content.Shared/Movement/Systems/SharedMoverController.cs`](../../../Content.Shared/Movement/Systems/SharedMoverController.cs): every species can move in air for z-levels, so a thrown mob (a jump) must not, or ground friction stops it.
- [`Content.Shared/Movement/Systems/SharedMoverController.Input.cs`](../../../Content.Shared/Movement/Systems/SharedMoverController.Input.cs): a planet surface is a map that is also a grid, and its tiles are ground, not space.
- [`Content.Shared/Parallax/Biomes/SharedBiomeSystem.cs`](../../../Content.Shared/Parallax/Biomes/SharedBiomeSystem.cs)
  - reuse one copy per source noise and seed, since callers only read it
  - keep the copy for later calls
- [`Content.Shared/Shuttles/Systems/SharedShuttleSystem.cs`](../../../Content.Shared/Shuttles/Systems/SharedShuttleSystem.cs): you only FTL out of a planet network from orbit, and never FTL into an orbit layer.
- [`Content.Shared/Tiles/FloorTileSystem.cs`](../../../Content.Shared/Tiles/FloorTileSystem.cs)
  - reads the planet ground under a tile.
  - a planet's natural ground takes lattice directly, and remembers what is under it.
  - lattice also goes straight onto planet ground.
  - the ground under lattice is kept so cutting it gives the ground back.
  - only a planet's untouched biome ground takes lattice directly.
- [`Content.Shared/Weather/SharedWeatherSystem.cs`](../../../Content.Shared/Weather/SharedWeatherSystem.cs): on a planet, roofs decide rather than the tile, and a vessel is always under cover.
- [`Resources/ConfigPresets/Build/development.toml`](../../../Resources/ConfigPresets/Build/development.toml): planet networks are on in development builds.
- [`Resources/Locale/en-US/_Mono/guidebook/planets.ftl`](../../../Resources/Locale/en-US/_Mono/guidebook/planets.ftl): Asclepiu is called Verda
- [`Resources/Maps/_Mono/Outpost/caelestinus_central.yml`](../../../Resources/Maps/_Mono/Outpost/caelestinus_central.yml): A weather forecast computer beside the station radar console.
- [`Resources/Prototypes/_FarHorizons/Entities/Objects/StarSystem/star_system.yml`](../../../Resources/Prototypes/_FarHorizons/Entities/Objects/StarSystem/star_system.yml): a hull that passes over it would carry it along
- [`Resources/Prototypes/_FarHorizons/Space/planets.yml`](../../../Resources/Prototypes/_FarHorizons/Space/planets.yml): Asclepiu is called Verda
- [`Resources/Prototypes/_FarHorizons/Space/systems.yml`](../../../Resources/Prototypes/_FarHorizons/Space/systems.yml)
  - orbit well kept out of lock-on range of Monolith's drone belt.
  - orbit well moved out of Monolith's drone belt, a hazard world at its edge.
  - quarantined biothreat world, unsanctioned.
- [`Resources/Prototypes/_Mono/Entities/Mobs/Chimera/biomass.yml`](../../../Resources/Prototypes/_Mono/Entities/Mobs/Chimera/biomass.yml): prevent action-spawned biomass from colonizing planets, too.
- [`Resources/Prototypes/_NF/Guidebook/nf14.yml`](../../../Resources/Prototypes/_NF/Guidebook/nf14.yml): planet flight guide under piloting
- [`Resources/Prototypes/_NF/Loadouts/contractor_loadout_groups.yml`](../../../Resources/Prototypes/_NF/Loadouts/contractor_loadout_groups.yml): planetary clock and weather HUD.
- [`Resources/Prototypes/Entities/foldable.yml`](../../../Resources/Prototypes/Entities/foldable.yml): thrown folding chairs, body bags and tables fall through a planet's air layers like items.
- [`Resources/Prototypes/Entities/Objects/Vehicles/buckleable.yml`](../../../Resources/Prototypes/Entities/Objects/Vehicles/buckleable.yml): vehicles and their riders leave temporary flight maps through normal z-level physics.
- [`Resources/Prototypes/Entities/Structures/Machines/lathe.yml`](../../../Resources/Prototypes/Entities/Structures/Machines/lathe.yml): landing thruster kits and parachutes.
- [`Resources/Prototypes/Entities/Structures/Storage/Closets/big_boxes.yml`](../../../Resources/Prototypes/Entities/Structures/Storage/Closets/big_boxes.yml): no BaseStructure parent, so the box never fell between z-levels
- [`Resources/Prototypes/Recipes/Lathes/Packs/engineering.yml`](../../../Resources/Prototypes/Recipes/Lathes/Packs/engineering.yml): weather forecast console board

<!-- WOLFGATE-GENERATED END -->
