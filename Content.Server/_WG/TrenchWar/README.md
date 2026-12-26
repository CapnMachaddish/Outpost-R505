# TrenchWar

Vallum, the shielded world: a drowned brown planet in a pocket of its own (`WGPocketVallum`, Rests module), where the
United Nations and the Dynasty fight over the same mud without end. It always rains. A ship that enters its orbit never
leaves: the orbit confirmation says so in red before she goes in. Everything is in
`Resources/Prototypes/_WG/TrenchWar`; the design notes are in `Docs/_WG/CodaSites/EXPANSION.md`.

**The shield** (`WGPlanetShieldSystem`, `WGPlanetShieldComponent` on the orbit layer). A hull on the orbit layer can
neither hop back to the system nor jump away; both are refused with the shield's line. Landing, lifting off and flying
between the layers work as on any world. The warning on the way in is the surface's `entryWarning` (Planets module),
which only the pilot sees, so the shield adds its own: the first order to enter (`WGOrbitEntryAttemptEvent`, Planets
module) is refused, everyone aboard the hull and anything docked to her is told in a popup and in chat what the
shield does, and she stands off for 20 seconds. The same order given after that takes her in. A warning stays given
for three minutes. The hop itself raises the event, so a hull the world's gravity is pulling in is warned and held off
the same way.

**The trenches** (`WGTrenchPlanner`, `WGTrenchWorldSystem`). A front winds across the middle of the world, north to
south or east to west. On each side of no-man's-land (18 to 34 tiles of open mud) run a fire trench, a support trench
and a reserve trench, joined by zigzag communication trenches, with saps out to sandbagged listening posts, dugouts,
dead-end spurs, and wire in front with lanes at the gaps where a wave goes over. Behind them broken older lines run
out to the world's edge, with open fields between that a ship can set down in. Every line is traversed (it steps
back and forth), so nobody sees far along one. The plan is a pure function of a seed and a radius, and also records
where each side's men stand (`WGTrenchSide`: fire steps, ways over, reserve and support points, dugouts).

Only tiles are laid, before the ground forms (`WGPlanetPreloadStartingEvent`). The world's biome then grows the
earthworks on them: a bank (`WGTrenchBank`, a wall) on every bank tile, sandbags (`WGTrenchSandbags`, cover shot over
from beside) on every fire bay's tile, and wire (`WGTrenchWire`, slows and cuts) on the belts' tile. So the works load,
unload and come back with the ground like its rocks, and twenty thousand walls are never all alive at once. A cavern
mouth that claimed a tile first keeps it. The works count as open ground: a trench holds no air of its own.

**The ground** (`tiles.yml`). Mud slows whoever crosses it (three quarters speed), deep mud more (half) and a flooded
shell hole most (two fifths, and waist deep); a trench's duckboards are full speed, so the trenches are the fast way
anywhere. Rain falls on all of it but the dugouts' floors. Craters, stumps, bones and stray wire come from the biome,
as does what is in a dugout: a lit candle, a mattress, a chair, now and then a tin of beans.

**The rain** is the Planets module's `perpetual` weather: storm follows storm with no clear spell, whether or not the
weather cycle is switched on.

**The war** (`WGTrenchWarSystem`, `WGTrenchWarComponent` on the ground, which names the two armies). It is fought
wherever a player who is not dead is on the ground, and nowhere else. A player down in the mud still counts, and once
nobody is left alive the war goes on round where they were for five minutes (`linger`), so it does not stop over a
man who has fallen:

- Someone flying low over the ground, in the layers of air above it, counts as there: the war is fought under a ship
  as it is round a man. From the air they see twice as far (`airView`) and no bank hides anything from them.
- Players within 40 tiles of each other are one party (`party`). The war is fought in front of each party, up to
  three of them (`parties`), the largest first; a party beyond that has its neighbours' war or none.
- In front of each party each army keeps four squads of five (NpcSquads) on its nearest fire steps, out to 140 tiles
  from anyone (`forget`). Where those steps are 45 tiles from every player and unseen (`standing`) the squad is put
  straight onto them, one squad a think, so the line is found manned by whoever walks up to it. Nearer than that a
  squad forms on the reserve or support line, as far back and as unseen, a man or two at a time, and walks up; that
  is how the dead are replaced. Squads come up 18 to 30 seconds apart, but a party with none of an army's squads
  within 40 tiles of it (`party`) gets one at once, even when four others farther along the line count as its own.
- Out of sight is a real check: never within 14 tiles of a player (`near`), and inside a player's view (17 tiles to
  the corner of the widest screen, times their zoom, plus however far a scope pushes their eye, `view`) only with
  something solid in the way, as a trench's banks are. A squad still gathering when someone comes in sight finishes somewhere else.
- By turns, every two and a half to four and a half minutes or so, each army sends a squad over the top in front of every
  party, behind a short barrage on the trench opposite. The leader blows a whistle. A squad that gets in holds the
  trench for 100 s, then goes home to its support line and back up to its steps.
- A squad that breaks off under fire rests in its support line for about a minute and goes back up. A squad that is
  wiped out is replaced.
- Stray shells land in no-man's-land within earshot, never within seven tiles of a player. A barrage's shells fall on
  the trench being raided, but one due within `barrageClear` (4 tiles) of a player doesn't land.
- Squads with no player within 85 tiles are taken off the field; an empty world costs nothing.

**Taking a side** (`WGTrenchBrassard.cs`). Each squad leader wears his army's brassard at the neck. Worn by anyone
else it takes every other allegiance off them and makes them that army's: its soldiers leave them be and the other
army's shoot first. Taken off, they are whoever they were. It has to be worn: one in a pocket or a bag does nothing.
The only way to get one is off a leader, before the mud has him.

**The field telephone** (`WGTrenchTelephone.cs`, in a dugout here and there). A survey logger used on it is read
down the line: what it holds is paid into the caller's account and the logger is emptied (`WGSurveyLoggerSystem.Cash`,
Rests module). It is the one thing that leaves Vallum, and it is not a way out.

**The dead** (`WGTrenchWarSystem.Fallen.cs`, `WGTrenchSoldierComponent` on every soldier the war fields). A dead
soldier lies where he fell for two and a half minutes (`sinkAfter`), long enough to be searched. Then the mud takes
him over 14 seconds (`sinkTime`), with whatever he was issued that lies loose within two and a half tiles; what a
player has picked up stays theirs. He must be lying on the ground itself: carried aboard a ship, bagged, or being
dragged, he is let be and the wait starts over when he is set down. A soldier who is dead, or whose squad is gone, with
no player within 85 tiles is removed at once. What sinks carries `WGMudSinkingComponent` (Shared), and the client's
`WGMudSinkingSystem` stains it the mud's colour, settles it and fades it out. Players' own bodies never sink.

Soldiers are NpcCrew crewmen from the navies' profiles (`WGCrewProfileTsf`, `WGCrewProfilePdv`) in the kit of
`soldiers.yml`, in their navies' factions, and outside the planet natives' truce. Which army holds which side of the
front is settled by the world's seed. A player is shot by whichever army his own faction is at war with.

Each army calls its men by its own ranks (`riflemanTitle`, `leaderTitle` on the army): Marine and Sergeant for the
United Nations, Asvaran and Denasvar for the Dynasty, on the name and on the card. Vallum's pocket has its own sky
(`WGPocketSkyVallum`, `parallax.yml`: a bank of smoke and thin cold stars) and is filled with the pieces of the sites to fear (the Litany and others), a little turned (`wgPocket.song`, Rests module).

**From orbit** the world is drawn by `WGShieldedPlanet`
(`Resources/Textures/_WG/TrenchWar/Shaders/shielded_planet.swsl`): a grey storm torn open in a lane along the
front, with black no man's land in the lane and a pale trench line either side of it. Stretches of the front are quiet
or hot, and that moves along the line over minutes. The hot ones smoulder and wink with small-arms fire, and each
stretch's battery fires a salvo every half minute to a minute: a flash at the guns, the shells in the air, then three
landing in turn, burning down slowly and leaving smoke. Flares hang over the line now and then, lightning shows in
the cloud, and the shield's lattice shows at the limb and rings outward where it is struck. `battlePace` in
`shaders.yml` sets how often the batteries fire. Its ground is the rocky planet shader's, from Monolith's star systems
(PR #4459, Eris; AGPL-3.0); the shield, the lightning, the front and the battle are new.

The art (tiles, earthworks, craters) was made for Wolfgate by Drift, CC-BY-SA-3.0.

Tests: `WGTrenchPlannerTest` (the plan: same seed same world, trenches join up, a way across, no long straights),
`WGTrenchPartyTest` (how players are gathered into parties) and `TrenchWorldTest` (the tiles on the ground, the
earthworks grown, the rain, the shield, the armies in the field and fighting, what counts as in sight, a war for each
of two parties, and the mud taking the dead).

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/TrenchWar/WGPlanetShieldSystem.cs`](WGPlanetShieldSystem.cs)
- [`Content.Server/_WG/TrenchWar/WGTrenchBrassard.cs`](WGTrenchBrassard.cs)
- [`Content.Server/_WG/TrenchWar/WGTrenchFrontComponent.cs`](WGTrenchFrontComponent.cs)
- [`Content.Server/_WG/TrenchWar/WGTrenchPlanner.cs`](WGTrenchPlanner.cs)
- [`Content.Server/_WG/TrenchWar/WGTrenchTelephone.cs`](WGTrenchTelephone.cs)
- [`Content.Server/_WG/TrenchWar/WGTrenchWarComponent.cs`](WGTrenchWarComponent.cs)
- [`Content.Server/_WG/TrenchWar/WGTrenchWarSystem.cs`](WGTrenchWarSystem.cs)
- [`Content.Server/_WG/TrenchWar/WGTrenchWarSystem.Fallen.cs`](WGTrenchWarSystem.Fallen.cs)
- [`Content.Server/_WG/TrenchWar/WGTrenchWorldSystem.cs`](WGTrenchWorldSystem.cs)

### Shared

- [`Content.Shared/_WG/TrenchWar/WGMudSinkingComponent.cs`](../../../Content.Shared/_WG/TrenchWar/WGMudSinkingComponent.cs)
- [`Content.Shared/_WG/TrenchWar/WGPlanetShieldComponent.cs`](../../../Content.Shared/_WG/TrenchWar/WGPlanetShieldComponent.cs)
- [`Content.Shared/_WG/TrenchWar/WGTrenchWorldComponent.cs`](../../../Content.Shared/_WG/TrenchWar/WGTrenchWorldComponent.cs)

### Client

- [`Content.Client/_WG/TrenchWar/WGMudSinkingSystem.cs`](../../../Content.Client/_WG/TrenchWar/WGMudSinkingSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/TrenchWar/TrenchWorldTest.cs`](../../../Content.IntegrationTests/Tests/_WG/TrenchWar/TrenchWorldTest.cs)

### Unit tests

- [`Content.Tests/_WG/TrenchWar/WGTrenchPartyTest.cs`](../../../Content.Tests/_WG/TrenchWar/WGTrenchPartyTest.cs)
- [`Content.Tests/_WG/TrenchWar/WGTrenchPlannerTest.cs`](../../../Content.Tests/_WG/TrenchWar/WGTrenchPlannerTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/TrenchWar/entities.yml`](../../../Resources/Prototypes/_WG/TrenchWar/entities.yml)
- [`Resources/Prototypes/_WG/TrenchWar/parallax.yml`](../../../Resources/Prototypes/_WG/TrenchWar/parallax.yml)
- [`Resources/Prototypes/_WG/TrenchWar/shaders.yml`](../../../Resources/Prototypes/_WG/TrenchWar/shaders.yml)
- [`Resources/Prototypes/_WG/TrenchWar/soldiers.yml`](../../../Resources/Prototypes/_WG/TrenchWar/soldiers.yml)
- [`Resources/Prototypes/_WG/TrenchWar/tiles.yml`](../../../Resources/Prototypes/_WG/TrenchWar/tiles.yml)
- [`Resources/Prototypes/_WG/TrenchWar/world.yml`](../../../Resources/Prototypes/_WG/TrenchWar/world.yml)

### Localization

- [`Resources/Locale/en-US/_WG/TrenchWar/trenchwar.ftl`](../../../Resources/Locale/en-US/_WG/TrenchWar/trenchwar.ftl)

### Textures

- [`Resources/Textures/_WG/TrenchWar/decals.rsi/`](../../../Resources/Textures/_WG/TrenchWar/decals.rsi/)
- [`Resources/Textures/_WG/TrenchWar/Parallaxes/attributions.yml`](../../../Resources/Textures/_WG/TrenchWar/Parallaxes/attributions.yml)
- [`Resources/Textures/_WG/TrenchWar/Parallaxes/vallum.png`](../../../Resources/Textures/_WG/TrenchWar/Parallaxes/vallum.png)
- [`Resources/Textures/_WG/TrenchWar/Parallaxes/vallum.png.yml`](../../../Resources/Textures/_WG/TrenchWar/Parallaxes/vallum.png.yml)
- [`Resources/Textures/_WG/TrenchWar/Parallaxes/vallum_bright.png`](../../../Resources/Textures/_WG/TrenchWar/Parallaxes/vallum_bright.png)
- [`Resources/Textures/_WG/TrenchWar/Parallaxes/vallum_bright.png.yml`](../../../Resources/Textures/_WG/TrenchWar/Parallaxes/vallum_bright.png.yml)
- [`Resources/Textures/_WG/TrenchWar/Parallaxes/vallum_stars.png`](../../../Resources/Textures/_WG/TrenchWar/Parallaxes/vallum_stars.png)
- [`Resources/Textures/_WG/TrenchWar/Parallaxes/vallum_stars.png.yml`](../../../Resources/Textures/_WG/TrenchWar/Parallaxes/vallum_stars.png.yml)
- [`Resources/Textures/_WG/TrenchWar/Shaders/shielded_planet.swsl`](../../../Resources/Textures/_WG/TrenchWar/Shaders/shielded_planet.swsl)
- [`Resources/Textures/_WG/TrenchWar/Tiles/attributions.yml`](../../../Resources/Textures/_WG/TrenchWar/Tiles/attributions.yml)
- [`Resources/Textures/_WG/TrenchWar/Tiles/duckboard.png`](../../../Resources/Textures/_WG/TrenchWar/Tiles/duckboard.png)
- [`Resources/Textures/_WG/TrenchWar/Tiles/dugout.png`](../../../Resources/Textures/_WG/TrenchWar/Tiles/dugout.png)
- [`Resources/Textures/_WG/TrenchWar/Tiles/flooded.png`](../../../Resources/Textures/_WG/TrenchWar/Tiles/flooded.png)
- [`Resources/Textures/_WG/TrenchWar/Tiles/flooded_corner.png`](../../../Resources/Textures/_WG/TrenchWar/Tiles/flooded_corner.png)
- [`Resources/Textures/_WG/TrenchWar/Tiles/flooded_edge.png`](../../../Resources/Textures/_WG/TrenchWar/Tiles/flooded_edge.png)
- [`Resources/Textures/_WG/TrenchWar/Tiles/mire.png`](../../../Resources/Textures/_WG/TrenchWar/Tiles/mire.png)
- [`Resources/Textures/_WG/TrenchWar/Tiles/mire_corner.png`](../../../Resources/Textures/_WG/TrenchWar/Tiles/mire_corner.png)
- [`Resources/Textures/_WG/TrenchWar/Tiles/mire_edge.png`](../../../Resources/Textures/_WG/TrenchWar/Tiles/mire_edge.png)
- [`Resources/Textures/_WG/TrenchWar/Tiles/mud.png`](../../../Resources/Textures/_WG/TrenchWar/Tiles/mud.png)
- [`Resources/Textures/_WG/TrenchWar/Tiles/parapet.png`](../../../Resources/Textures/_WG/TrenchWar/Tiles/parapet.png)
- [`Resources/Textures/_WG/TrenchWar/trench.rsi/`](../../../Resources/Textures/_WG/TrenchWar/trench.rsi/)

## Non-modular edits

None.

<!-- WOLFGATE-GENERATED END -->
