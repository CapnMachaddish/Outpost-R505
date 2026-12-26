# Rests

A Rest is a patch of the Coda that holds still on its own, named for a silence in a score, with a rift at its middle
that leads to a pocket of its own. Each Lattice map is given four (`wg.rests.count`) at round start, 82 to 118 km out,
5 km clear of every grid and 20 km from each other. Admins: `wgrest place`, `wgrest where` (which also says what each opens on) and `wgrest set <pocket>` (the Rest
nearest the caller, while nobody has been through it). Players have a how-to page under the Lattice's (`Rests.xml`).
The design is in
`Docs/_WG/CodaSites/EXPANSION.md`.

**The Rest** is one entity on the map itself (`WGRest` in `Resources/Prototypes/_WG/Rests/rests.yml`): a secondary
Lattice anchor with no station (`WGLatticeAnchor`, strength 0.12). The Lattice's field does the rest, with no code of
its own here:

- **Calm.** Inside its well the band is no longer the Coda, so Drift stops climbing at that band's ceiling and the
  Coda's hazards (hunters, failures, rot, flesh, the leviathan, the Pyramid) pass a ship by.
- **Seen.** Radars draw the Coda's static only where the field says the Coda is, so a Rest is a clear disc in it.
- **Heard.** It sings Compline, a hummed piece that is mostly silence, or another gentle piece to anyone inside (a `WGSongSource`, CodaSong
  module), as far out as it holds.
- **No FTL.** Its anchor is set not to mend drives (`mendsFtl: false`, Lattice module), so ships still fly in and out.
- **The end.** When the Lattice is unstrung it lets go with every other secondary anchor.

**The rift** (`WGRift`, `WGRestSystem.Rifts.cs`) stands at the Rest's middle and shows on scanners within 15 km with
a signature of its own (`RadarBlipShape.WGRift`, drawn by `ShuttleNavControl.Rift.cs` in the client's Rests folder): a
shadow in a ring of light, a tilted disc with a knot of light going round it, and rings falling in. A ship that holds inside it (40 m) for three seconds is carried through, with anything docked to it, by a
jump the Lattice doesn't stop.
- **The toll:** it takes one piece of exotic matter from anywhere aboard. A ship with none is turned away and its
  crew told what the rift wants.
- **The pocket:** a star system made the first time a ship goes through, one for each Rest (see below).
- **The way back:** a rift in the pocket that asks nothing and brings the ship out 300 to 450 m from the Rest.
- **Afterwards** no rift takes that ship again for 45 seconds, and a rift that anything carries off is put back.
- **Its look:** a small twin of Kyphrus, 84 m across: the same black shadow, photon ring, tilted disk of plasma
  streams and far side of the disk bent over and under the shadow, with space lensing round it
  (`SingularityDistortion`) as round the Pyramid. The client's `WGRiftOverlay` draws every rift in view with the black
  hole's own shader (the `WGRift` shader prototype; BlackHole module), so it is sharp at any zoom. The shader's
  `riftLight` input recasts the hole's warm colours in the rift's light and keeps its white heat: the way in is the
  colour of its pocket, the way back the violet the hole itself turns out in the deep.
- **Its sound:** within 300 m it holds one unresolved chord, the Fermata (a `WGSongSource`; the most local source
  has the listener, so it is heard over the Rest's own). As it carries a ship, everyone aboard her and the hulls
  docked to her hears the chord resolve (`rift_resolve.ogg`).

**Pockets** (`wgPocket` in `pockets.yml`, `WGPocketPrototype`). A pocket kind names a star system, the same kind of
definition the sector's own is: the star stands at the middle, its worlds on their orbits, and the way back 3.5 km
from the star with three to five wrecks from the salvage maps round it, each with one found record of the lost worlds
somewhere on its deck (`LeaveRecord`, the LostWorlds module's `WGLostWorldsScrapSpawnerCoda`). A Rest's pocket is a kind no other Rest on
its map has, while one is free: with seven kinds, up to seven Rests each open on a pocket of their own. A pocket is
made the first time a ship goes through its rift and each of its worlds the first time a ship comes near, so a Rest
nobody visits costs the server one anchor and one rift. No drive works in a pocket, so the rift is the only way out.

| Pocket | Star | Worlds |
|---|---|---|
| Vorago | blue-white star | Vorago, a ringed violet gas giant; Hiems, tundra |
| Pallor | white star | Pallor, a pale ice giant; Silva, jungle |
| Vestigia | yellow dwarf | Vestigia, Verda as it would be had nothing held through the Long Night: its grassland gone grey, with shadow growth in it; Oculus, which keeps one face to the star |
| Noctis | an ember, under a black sky | Noctis, sunless shadow ground and groves, thin air; from orbit, dark ground seen by starlight with the groves' own light on it |
| Fracta | orange dwarf, with a belt | Ignis, its crust in plates on its own magma; Fracta, the shattered planet: basalt, open magma, the most ore, little gravity |
| Amoena | white star | Amoena, the garden world: meadow, copses and lakes, showers only; Pelagus, nearly all sea |
| Vallum | white star | Vallum, the shielded world, where the war is (TrenchWar module) |

A world's star decides how it looks from orbit: the planet shaders light a body with its star's colour and
brightness, so a jungle under a red dwarf is a black disc. Noctis's ember lights nothing, and the world is seen by its
own glowing veins.

**The suns** (`WGStar*` star types in `pockets.yml`, the `WGSun*` shaders in `shaders.yml`, `star.swsl`). Each is a
stock class's mass and colour, so its worlds are lit as that class lights them, drawn by a shader of the pockets'
own: a face that turns on a leaning axis, granules that boil and crowd together towards the limb, spots with a dark
heart and a paler skirt that cross with the turning, bright regions round them, a limb that darkens and deepens in
colour, prominences that rise and sink back, and a corona gathered into streamers. The look is set a shader
prototype: `WGSunBlue` (Vorago: a white-hot face, the longest corona), `WGSunPale` (Pallor, Amoena, Vallum),
`WGSunYellow` (Vestigia), `WGSunOrange` (Fracta: the most spotted and restless) and `WGSunEmber` (Noctis: a failed
star, dark plates of crust with the seams between them alight in patches, and no corona to speak of). It takes
everything the stock star shader takes, so the sector's star overlay and the far star overlay both draw it.

Fracta is drawn in pieces round a molten heart by a shader of its own, `WGShatteredPlanet`
(`Resources/Textures/_WG/Rests/Shaders/shattered_planet.swsl`). Its ground is the rocky planet shader's, from
Monolith's star systems (PR #4459, Eris; AGPL-3.0); the pieces, their broken faces, the heart and the rubble are new.

The other pocket worlds are drawn by two shaders that are Monolith's with a closer look, in the same folder and under
the same licence. `WGRockyPlanet` (`rocky_planet.swsl`; Hiems, Silva, Vestigia, Noctis, Amoena) adds finer ground,
mottled land, the sun's road on any sea that is not molten, clouds that swirl and stand in relief, a warm line of
twilight and a night side seen faintly by starlight. `WGGasGiant` (`gas_giant.swsl`; Vorago, Pallor) adds finer
turbulence, belts of two widths and storms; `bandContrast` turns the belts down for an ice giant.

A Rest's pocket is decided when the Rest is placed (`WGRestComponent.Kind`). Every pocket's star is seen from the
sector: each `wgPocket` has an `orbit` round the black hole (radius in kilometres, period in minutes, phase), and the
client's `WGSectorStarOverlay` draws the stars with their own shaders, small and deep in the sky (`WGSectorStars`), on
any map whose star is the black hole. From the middle they stand 25 to 50 m from the black hole, clear of its disc;
from anywhere else the nearer ones are in a zoomed-out view. They drift a little as a ship flies and creep round the
black hole over the round. Positions come from server time, so every client sees them in the same place. They light
nothing and are not tied to any one Rest. The backdrop draws one step under them and the black hole one step over, so
its lensing bends their light.

A Rest can be kept (`WGRestComponent.Kept`, `PlaceAt(..., kept: true)`): something lives in it, so it is not counted
among a map's Rests and `RestsOn` and `Nearest` leave it out unless asked. Nothing keeps one at present.

Three more worlds are only seen, each drawn by a shader of its own in `Resources/Textures/_WG/Rests/Shaders/`, built
on the rocky planet shader's ground as Fracta's is:

- **Ignis** (`WGMoltenPlanet`, `molten_planet.swsl`): plates of crust with seams of fire between them, brightest on
  the night side, and vents that erupt.
- **Pelagus** (`WGOceanPlanet`, `ocean_planet.swsl`): the sun's road on the water, pale shelves round its few islands,
  and cyclones turning over the sea.
- **Oculus** (`WGEyePlanet`, `eye_planet.swsl`): it does not turn. Burnt black under its star, streaked desert round
  that, a thin green twilight, ice over the far side: from anywhere it is an eye looking at its star.

**Ruins** (`ruins.yml`). Every pocket world that can be landed on rolls a few ruins before its ground forms, from a
PlanetPois table of its own: the ancient temple, the sector's expedition ruins that suit its ground, a vessel or two
come down and reclaimed, and on Vestigia and Amoena houses with nobody in them. Nobody lives on any of them, so the
tables have no camps, residents, vehicles or roads. Beside the vessels that came down, each table has `derelicts`
(PlanetPois): one to three named hulls of whoever was lost there, such as the Vanguard boats that left the fortress
on Vestigia, the United Nations survey craft on Silva, and boats standing whole on Amoena's green with nobody aboard.

**Wildlife** (`life.yml`). The worlds' borrowed ground brings the sector's animals with it: Verda's on grass and snow,
Aerumna's in the shadow clearings, Fervidus's on basalt. Each world also has a spawner of its own, placed by the last
layer of its biome: foxes, penguins and a yeti on Hiems; parrots, frogs, snakes, monkeys and a spider on Silva;
carrion birds, bats and grey deer on Vestigia; moths, bats and a living light on Noctis; golems of ore on Fracta. On
Amoena the layers copy the borrowed meadow's own noise and tiles and are listed after it, so a gentle spawner (deer,
songbirds, frogs, butterflies) stands on every tile where a charging deer, bees or a snake would have.

**Derelicts adrift** (`wgPocket.derelicts`, `LeaveDerelicts`). Each pocket has one to three named hulls further out
than the salvage: Union convoy hulls at Vorago and Fracta, United Nations ships at Pallor and Amoena, the Vanguard's
at Vestigia and Noctis, both navies' off Vallum. `WGPlanetPoiSystem.WreckAdrift` tears each open, deletes its
consoles and deed and puts what is left of its crew aboard (risen, unarmed; `ruins_entities.yml`), and each has a
found record. They are still ships, and nobody's (`WGDerelictComponent`): a crew that patches one, or docks to it,
can bring it home through the rift, and the hull that comes home is theirs. `GrantSalvage` gives it a deed in the
name of a living player aboard and puts a salvage title card that holds the deed in their hand (`WGSalvageTitle`, by
way of the shipyard's `GrantDeed`), so a shipyard console takes it like any bought ship's.

A pocket's wrecks and derelicts are queued when it is made and loaded one a second (`LoadHulls`): a ship is nine
seconds in the rift, so the pocket is furnished as she arrives and no one tick loads eight hulls.

**A rift's colour** (`wgPocket.riftColor`, `Tint`). The way in glows, and shows on a scanner, in the colour of the
sun behind it, so a crew that has learnt the small suns round the hole knows where a rift leads before it pays.

**The fallen Helios** (`Resources/Maps/_WG/Rests/helios_ruin.yml`) is on every Vestigia: the Dynasty's fortress as it
would be where the Lattice was never built and nothing in the sky holds its place. It came down on the grassland and
broke its back. A third of it is gone, nothing in it works, its lockers are empty and its turrets are dead; what is
left is walls, bones, glass, four papers that say what happened (`wg-helios-ruin-*`), and the shape of the place
for anyone who knows the real one. It is made from Monolith's Helios map (`Resources/Maps/_Mono/POI/pdvhelios.yml`,
by starch70; AGPL-3.0, as this copy is): holed, emptied of everything but what a ruin is made of, every link and
container stripped, the floor worn. Vestigia's cavern has few mouths, far apart, so the fortress finds a
stretch of ground with none in it.

The giants are only seen. The other six can be landed on: each has a planet surface, ground, biome, weather,
ambience and cavern in `Resources/Prototypes/_WG/Rests/Worlds/`, with the Planets and Caverns modules doing the work.
They are new worlds made from the sector's pieces: every biome is its own arrangement of the open templates, with
some growth of its own, and every cavern wraps one of the sector's. A pocket's world is built the first time a ship
comes for it, never at round start: when a ship with someone living aboard is within two of its orbit ranges
(`WGRestSystem.Worlds.cs`). Until then no console offers its orbit. It asks before a ship enters its orbit.

Each pocket has a sky of its own (`wgPocket.parallax`, the `WGPocketSky*` backdrops in `parallax.yml`, their art in
`Resources/Textures/_WG/Rests/Parallaxes/`): one great nebula shown once, a fine field of the pocket's own stars over
it (`<pocket>_stars.png`, which tiles and is even all over so the tiling cannot be seen), and its few great stars
with their halos and spikes along a drift of lesser ones (`<pocket>_bright.png`, shown once like the nebula). Each
takes its colours and its crowding from the place: thick and cold behind Vorago, old gold with swollen red stars
behind Vestigia, almost none behind Noctis. It also has a piece of the Coda's song that fills it and every layer of its
worlds (`wgPocket.song`, `songTurned`, `songNear`): the pieces of the sites that shelter behind Vorago, Pallor and Amoena, those of the sites to fear behind the
rest, more turned the worse the place is. A rift's Fermata is still heard over it close to. `EnsurePocket(rest, kind)` opens a
named kind, for admins and tests.

**The survey logger** (`WGSurveyLogger`, `WGSurveyLogger.cs`) pays for the trip. Kept in a pocket for three minutes,
in a hand or on a deck, it records that pocket and chimes; it sells for 200,000 a pocket it holds. Kept for two
minutes on the ground of a world in a pocket, it records that world and sells for 150,000 more, so landing pays and
sitting by the way back pays less. Each pocket and each world is recorded once a round, by whichever logger finishes
first, and examining a logger says how far along it is or that the place is already recorded. It is made at the
lathes that make the drift logger.

`WGRestSystem` places Rests, works out how far each holds (`WGRestComponent.Radius`, about 2.2 km: where its own hold
falls to the hazard band's threshold) and answers `RestsOn`, `RestAt`, `Nearest` and `RiftOf` for whatever wants to
point at one. The Lighthouse's keeper does: asked about still water he gives the nearest Rest's bearing and distance
(CodaSites module). What can be built at a Rest is still to come. `WGRestTest` covers the well, the song's reach,
placement, a trip through the rift and back, the survey logger, an admin's choice of pocket and the derelicts'
crews in every kind of pocket; `PocketRuinsTest` covers the ruins tables, their derelicts, each world's own wildlife
and the fortress finding room on a Vestigia of its real size.

The rift and pocket code comes from the unmerged Abyss work (branch `the-abyss-stash`, `WFAbyssSystem`), without its
hub map and its fleets.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Rests/WGRestCommand.cs`](WGRestCommand.cs)
- [`Content.Server/_WG/Rests/WGRestComponent.cs`](WGRestComponent.cs)
- [`Content.Server/_WG/Rests/WGRestSystem.cs`](WGRestSystem.cs)
- [`Content.Server/_WG/Rests/WGRestSystem.Rifts.cs`](WGRestSystem.Rifts.cs)
- [`Content.Server/_WG/Rests/WGRestSystem.Worlds.cs`](WGRestSystem.Worlds.cs)
- [`Content.Server/_WG/Rests/WGRiftComponents.cs`](WGRiftComponents.cs)
- [`Content.Server/_WG/Rests/WGSurveyLogger.cs`](WGSurveyLogger.cs)

### Shared

- [`Content.Shared/_WG/Rests/WGPocketPrototype.cs`](../../../Content.Shared/_WG/Rests/WGPocketPrototype.cs)
- [`Content.Shared/_WG/Rests/WGRestCVars.cs`](../../../Content.Shared/_WG/Rests/WGRestCVars.cs)
- [`Content.Shared/_WG/Rests/WGRiftVisualsComponent.cs`](../../../Content.Shared/_WG/Rests/WGRiftVisualsComponent.cs)

### Client

- [`Content.Client/_WG/Rests/ShuttleNavControl.Rift.cs`](../../../Content.Client/_WG/Rests/ShuttleNavControl.Rift.cs)
- [`Content.Client/_WG/Rests/WGRiftOverlay.cs`](../../../Content.Client/_WG/Rests/WGRiftOverlay.cs)
- [`Content.Client/_WG/Rests/WGRiftOverlaySystem.cs`](../../../Content.Client/_WG/Rests/WGRiftOverlaySystem.cs)
- [`Content.Client/_WG/Rests/WGSectorStarOverlay.cs`](../../../Content.Client/_WG/Rests/WGSectorStarOverlay.cs)
- [`Content.Client/_WG/Rests/WGSectorStarSystem.cs`](../../../Content.Client/_WG/Rests/WGSectorStarSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Rests/PocketRuinsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Rests/PocketRuinsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Rests/WGRestSkyTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Rests/WGRestSkyTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Rests/WGRestTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Rests/WGRestTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Rests/life.yml`](../../../Resources/Prototypes/_WG/Rests/life.yml)
- [`Resources/Prototypes/_WG/Rests/parallax.yml`](../../../Resources/Prototypes/_WG/Rests/parallax.yml)
- [`Resources/Prototypes/_WG/Rests/pockets.yml`](../../../Resources/Prototypes/_WG/Rests/pockets.yml)
- [`Resources/Prototypes/_WG/Rests/rests.yml`](../../../Resources/Prototypes/_WG/Rests/rests.yml)
- [`Resources/Prototypes/_WG/Rests/ruins.yml`](../../../Resources/Prototypes/_WG/Rests/ruins.yml)
- [`Resources/Prototypes/_WG/Rests/ruins_entities.yml`](../../../Resources/Prototypes/_WG/Rests/ruins_entities.yml)
- [`Resources/Prototypes/_WG/Rests/shaders.yml`](../../../Resources/Prototypes/_WG/Rests/shaders.yml)
- [`Resources/Prototypes/_WG/Rests/Worlds/amoena.yml`](../../../Resources/Prototypes/_WG/Rests/Worlds/amoena.yml)
- [`Resources/Prototypes/_WG/Rests/Worlds/fracta.yml`](../../../Resources/Prototypes/_WG/Rests/Worlds/fracta.yml)
- [`Resources/Prototypes/_WG/Rests/Worlds/hiems.yml`](../../../Resources/Prototypes/_WG/Rests/Worlds/hiems.yml)
- [`Resources/Prototypes/_WG/Rests/Worlds/noctis.yml`](../../../Resources/Prototypes/_WG/Rests/Worlds/noctis.yml)
- [`Resources/Prototypes/_WG/Rests/Worlds/silva.yml`](../../../Resources/Prototypes/_WG/Rests/Worlds/silva.yml)
- [`Resources/Prototypes/_WG/Rests/Worlds/vestigia.yml`](../../../Resources/Prototypes/_WG/Rests/Worlds/vestigia.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Rests/rests.ftl`](../../../Resources/Locale/en-US/_WG/Rests/rests.ftl)

### Textures

- [`Resources/Textures/_WG/Rests/Parallaxes/amoena.png`](../../../Resources/Textures/_WG/Rests/Parallaxes/amoena.png)
- [`Resources/Textures/_WG/Rests/Parallaxes/amoena.png.yml`](../../../Resources/Textures/_WG/Rests/Parallaxes/amoena.png.yml)
- [`Resources/Textures/_WG/Rests/Parallaxes/amoena_bright.png`](../../../Resources/Textures/_WG/Rests/Parallaxes/amoena_bright.png)
- [`Resources/Textures/_WG/Rests/Parallaxes/amoena_bright.png.yml`](../../../Resources/Textures/_WG/Rests/Parallaxes/amoena_bright.png.yml)
- [`Resources/Textures/_WG/Rests/Parallaxes/amoena_stars.png`](../../../Resources/Textures/_WG/Rests/Parallaxes/amoena_stars.png)
- [`Resources/Textures/_WG/Rests/Parallaxes/amoena_stars.png.yml`](../../../Resources/Textures/_WG/Rests/Parallaxes/amoena_stars.png.yml)
- [`Resources/Textures/_WG/Rests/Parallaxes/attributions.yml`](../../../Resources/Textures/_WG/Rests/Parallaxes/attributions.yml)
- [`Resources/Textures/_WG/Rests/Parallaxes/fracta.png`](../../../Resources/Textures/_WG/Rests/Parallaxes/fracta.png)
- [`Resources/Textures/_WG/Rests/Parallaxes/fracta.png.yml`](../../../Resources/Textures/_WG/Rests/Parallaxes/fracta.png.yml)
- [`Resources/Textures/_WG/Rests/Parallaxes/fracta_bright.png`](../../../Resources/Textures/_WG/Rests/Parallaxes/fracta_bright.png)
- [`Resources/Textures/_WG/Rests/Parallaxes/fracta_bright.png.yml`](../../../Resources/Textures/_WG/Rests/Parallaxes/fracta_bright.png.yml)
- [`Resources/Textures/_WG/Rests/Parallaxes/fracta_stars.png`](../../../Resources/Textures/_WG/Rests/Parallaxes/fracta_stars.png)
- [`Resources/Textures/_WG/Rests/Parallaxes/fracta_stars.png.yml`](../../../Resources/Textures/_WG/Rests/Parallaxes/fracta_stars.png.yml)
- [`Resources/Textures/_WG/Rests/Parallaxes/noctis.png`](../../../Resources/Textures/_WG/Rests/Parallaxes/noctis.png)
- [`Resources/Textures/_WG/Rests/Parallaxes/noctis.png.yml`](../../../Resources/Textures/_WG/Rests/Parallaxes/noctis.png.yml)
- [`Resources/Textures/_WG/Rests/Parallaxes/noctis_bright.png`](../../../Resources/Textures/_WG/Rests/Parallaxes/noctis_bright.png)
- [`Resources/Textures/_WG/Rests/Parallaxes/noctis_bright.png.yml`](../../../Resources/Textures/_WG/Rests/Parallaxes/noctis_bright.png.yml)
- [`Resources/Textures/_WG/Rests/Parallaxes/noctis_stars.png`](../../../Resources/Textures/_WG/Rests/Parallaxes/noctis_stars.png)
- [`Resources/Textures/_WG/Rests/Parallaxes/noctis_stars.png.yml`](../../../Resources/Textures/_WG/Rests/Parallaxes/noctis_stars.png.yml)
- [`Resources/Textures/_WG/Rests/Parallaxes/pallor.png`](../../../Resources/Textures/_WG/Rests/Parallaxes/pallor.png)
- [`Resources/Textures/_WG/Rests/Parallaxes/pallor.png.yml`](../../../Resources/Textures/_WG/Rests/Parallaxes/pallor.png.yml)
- [`Resources/Textures/_WG/Rests/Parallaxes/pallor_bright.png`](../../../Resources/Textures/_WG/Rests/Parallaxes/pallor_bright.png)
- [`Resources/Textures/_WG/Rests/Parallaxes/pallor_bright.png.yml`](../../../Resources/Textures/_WG/Rests/Parallaxes/pallor_bright.png.yml)
- [`Resources/Textures/_WG/Rests/Parallaxes/pallor_stars.png`](../../../Resources/Textures/_WG/Rests/Parallaxes/pallor_stars.png)
- [`Resources/Textures/_WG/Rests/Parallaxes/pallor_stars.png.yml`](../../../Resources/Textures/_WG/Rests/Parallaxes/pallor_stars.png.yml)
- [`Resources/Textures/_WG/Rests/Parallaxes/vestigia.png`](../../../Resources/Textures/_WG/Rests/Parallaxes/vestigia.png)
- [`Resources/Textures/_WG/Rests/Parallaxes/vestigia.png.yml`](../../../Resources/Textures/_WG/Rests/Parallaxes/vestigia.png.yml)
- [`Resources/Textures/_WG/Rests/Parallaxes/vestigia_bright.png`](../../../Resources/Textures/_WG/Rests/Parallaxes/vestigia_bright.png)
- [`Resources/Textures/_WG/Rests/Parallaxes/vestigia_bright.png.yml`](../../../Resources/Textures/_WG/Rests/Parallaxes/vestigia_bright.png.yml)
- [`Resources/Textures/_WG/Rests/Parallaxes/vestigia_stars.png`](../../../Resources/Textures/_WG/Rests/Parallaxes/vestigia_stars.png)
- [`Resources/Textures/_WG/Rests/Parallaxes/vestigia_stars.png.yml`](../../../Resources/Textures/_WG/Rests/Parallaxes/vestigia_stars.png.yml)
- [`Resources/Textures/_WG/Rests/Parallaxes/vorago.png`](../../../Resources/Textures/_WG/Rests/Parallaxes/vorago.png)
- [`Resources/Textures/_WG/Rests/Parallaxes/vorago.png.yml`](../../../Resources/Textures/_WG/Rests/Parallaxes/vorago.png.yml)
- [`Resources/Textures/_WG/Rests/Parallaxes/vorago_bright.png`](../../../Resources/Textures/_WG/Rests/Parallaxes/vorago_bright.png)
- [`Resources/Textures/_WG/Rests/Parallaxes/vorago_bright.png.yml`](../../../Resources/Textures/_WG/Rests/Parallaxes/vorago_bright.png.yml)
- [`Resources/Textures/_WG/Rests/Parallaxes/vorago_stars.png`](../../../Resources/Textures/_WG/Rests/Parallaxes/vorago_stars.png)
- [`Resources/Textures/_WG/Rests/Parallaxes/vorago_stars.png.yml`](../../../Resources/Textures/_WG/Rests/Parallaxes/vorago_stars.png.yml)
- [`Resources/Textures/_WG/Rests/Shaders/eye_planet.swsl`](../../../Resources/Textures/_WG/Rests/Shaders/eye_planet.swsl)
- [`Resources/Textures/_WG/Rests/Shaders/gas_giant.swsl`](../../../Resources/Textures/_WG/Rests/Shaders/gas_giant.swsl)
- [`Resources/Textures/_WG/Rests/Shaders/molten_planet.swsl`](../../../Resources/Textures/_WG/Rests/Shaders/molten_planet.swsl)
- [`Resources/Textures/_WG/Rests/Shaders/ocean_planet.swsl`](../../../Resources/Textures/_WG/Rests/Shaders/ocean_planet.swsl)
- [`Resources/Textures/_WG/Rests/Shaders/rocky_planet.swsl`](../../../Resources/Textures/_WG/Rests/Shaders/rocky_planet.swsl)
- [`Resources/Textures/_WG/Rests/Shaders/shattered_planet.swsl`](../../../Resources/Textures/_WG/Rests/Shaders/shattered_planet.swsl)
- [`Resources/Textures/_WG/Rests/Shaders/star.swsl`](../../../Resources/Textures/_WG/Rests/Shaders/star.swsl)

### Audio

- [`Resources/Audio/_WG/Rests/attributions.yml`](../../../Resources/Audio/_WG/Rests/attributions.yml)
- [`Resources/Audio/_WG/Rests/rift_resolve.ogg`](../../../Resources/Audio/_WG/Rests/rift_resolve.ogg)

### Maps

- [`Resources/Maps/_WG/Rests/helios_ruin.yml`](../../../Resources/Maps/_WG/Rests/helios_ruin.yml)

### Guidebook

- [`Resources/ServerInfo/_WG/Rests/Rests.md`](../../../Resources/ServerInfo/_WG/Rests/Rests.md)

## Non-modular edits

- [`Content.Client/Parallax/ParallaxOverlay.cs`](../../../Content.Client/Parallax/ParallaxOverlay.cs): under the pockets' stars, which draw before the black hole so it lenses them
- [`Content.Client/Shuttles/UI/ShuttleNavControl.xaml.cs`](../../../Content.Client/Shuttles/UI/ShuttleNavControl.xaml.cs): a rift's own signature
- [`Content.Shared/_Mono/Radar/RadarMessages.cs`](../../../Content.Shared/_Mono/Radar/RadarMessages.cs): a rift's own signature, drawn by ShuttleNavControl.Rift.cs

<!-- WOLFGATE-GENERATED END -->
