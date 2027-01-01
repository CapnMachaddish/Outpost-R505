# Pyramid

The Coda's rarest enemy: a chrome pyramid 24 m tall that flies and fights like a ship without being a
grid. Once a minute, each crewed ship in the Coda's hazard bands has a 0.3 % chance of drawing it (doubled at full
depth). That only starts 45 minutes into the round, at most one comes per round, and never while one is out.
`WGPyramidSystem` runs it; every number, including the rarity, is on the `WGPyramid` prototype in
`Resources/Prototypes/_WG/Pyramid/pyramid.yml`. Admins: `wgpyramid summon|collapse`, and `wgpyramid swarm|lasers|flicker` to make one attack or move now; a summoned
one hunts its grid whoever is aboard and attacks every other grid in range too, until it breaks off.

- **Arrives** 650 m out with a warning to the crew and its arrival sound, `arrive.ogg`, at full volume aboard the ship it
  came for. The file is mastered about 4 LU over the ambience (a sound can't be played above 0 dB), and the first
  wave, which carries the ambience, waits ten seconds (`firstWave`) so it doesn't play over it.
- **On scanners** it has its own signature (`RadarBlipShape.WGPyramid`, drawn by `ShuttleNavControl.Pyramid.cs`): an
  eye in a triangle that stutters and is sometimes read upside down, broken rings that never close, echoes of it
  where it isn't, and a slipped row of static.
- **Hunts** the nearest crewed ship in the Coda within 1.5 km, circling it at 90 m and topping out at 16 m/s, so a fast
  ship can outrun it. With nothing to hunt for ten minutes it sinks away.
- **Flickers**: every 14 to 30 s it stops being where it is and is somewhere else on its circle, clear of any hull,
  and three times in ten it does so again within a second. It leaves a slit of negative space, its own outline and a
  tear to where it went, and arrives as a bright line that opens out. It holds still while a laser barrage charges.
- **Breaks off** once 60 hits have landed on its target's hull, lasers or missiles, about five whole swarms: it never
  hunts that grid again, turns on another ship in reach, or with none sinks away at once.
- **Attacks** every 12 s within 320 m. Four times in five it is a swarm; one in five (`laserChance`) the laser barrage.
- Anything else can launch a missile the Pyramid system flies (the Lattice's glyph swarm does): spawn an entity with
  `WGPyramidMissile`, fill it in, list any grids it should fly straight through in `Spared`, and handle
  `WGPyramidMissileEndedEvent` on it to draw its end in place of a rupture. Cancelling `WGPyramidMissileBlastEvent`
  keeps a hull blast back.
- **Antimatter swarm**: twelve missiles leave it 0.14 s apart, alternating flanks, fan out and weave in on random
  points of the hull at 34 m/s. `WGPyramidSystem.Swarm.cs` flies them itself; they have no body, so guns can't hit
  them, but they show on scanners.
  - A raised shield stops each one for 4,500 of its heat, so a whole swarm overloads any ship generator (`AbsorbWolfgateCollision`, so shunting counts), in a shell
    of negative space that skates along the field while the picture's rows slip. A field that is down, spent or open
    on that side lets them through.
  - On a hull each is an explosion of `WGPyramidAntimatter` at intensity 600, four heavy ship missiles' worth, dealing
    Structural damage only at five times the usual rate and breaking tiles down to space at the lightest touch. Walls
    and plating are unmade across a wide patch and nobody is gibbed or hurt by the blast. The hole to space is what
    kills. Everyone within 14 m takes 1 Drift and a jolt. On screen the world turns to its negative round a black
    hole that everything falls toward, then snaps shut.
- **Laser barrage**: it paints five three-tile patches on the hull, one under a crewmember, and speaks a protocol line.
  - The reticles close in over exactly six seconds, the length of the charge sound.
  - Crackling tethers reach from its eye to each mark, straightening and brightening as the charge builds.
  - Then lasers fire from the eye. Each hit lands like a heavy ship missile (intensity 150): an explosion of shattered
    chrome and broken pixels (`WGPyramidShatter`, no fire), with a shockwave, a flash and a moment of pixelated reality.
- **Force bubble**: ships within 35 m are shoved away, so it can't be rammed or boarded.
- **Warps reality**:
  - Space lenses around it (`SingularityDistortion`), and within 48 m reality swirls, ripples, tears into glitch bands
    and splits into its colours.
  - Every 10 s a wave runs out 400 m. As it leaves, the aura flares, the field spikes and a surge of fragments is
    flung upward; between waves, fragments peel off the faces and rise steadily.
  - The wave carries its ambience: each player hears it as the front reaches them, quieter farther out, along with a
    moment of warped screen, a camera jolt and 1.5 Drift.
- **NPC crews fight it**: `WGCrewAlertSystem.IsVessel` counts it as a vessel, and every two seconds it reports itself
  to each NPC-crewed ship within 700 m as one that has fired on them (`AlarmCrews`), as does every missile that lands.
  Their captains turn to fight and their gunners lay on it. It also carries `ShipNpcTarget` for Mono's AI ships and
  the `AllHostile` faction for mobs and turrets.
- **Fights back**: 60,000 health, resists heat, cold and small arms, takes extra from shock, and mends itself after
  20 s unhurt. An EMP stalls it for 12 s.
- **Collapses**: for 10 s it groans, shudders harder and harder, flickers and drags its fragments back in. Then it
  folds flat, sends one last strong wave and leaves three chrome shards. Each sells for 2,000,000, and the Coda's hunters
  want them back (`WGCodaLure`).

The client side is in `Content.Client/_WG/Pyramid`: fragments, a halo of glints on two tilted rings, the reality
field, impacts, tethers, lasers, missile trails, ruptures, flickers, waves and warp, all toned down for reduced
motion. The art comes from a generator (`draw_art.py`) that is not in the repository, and its first sounds come from
Paragon-Moon's chrome pyramid. The antimatter art is drawn by `Tools/_WG/Pyramid/draw_antimatter.py`. The swarm, flicker and
arrival sounds are made by `warp_sounds.py`, which bends sounds the game already has with FFmpeg: the standard
explosions, the tesla's crackle, the ship shield impacts, the Pyramid's laser, and `seeing.ogg` for the flicker and the
arrival. `PyramidTest` covers hunting, barrages, swarms, flickering, NPC crews, breaking off
and the collapse. Its lore page is
`Resources/ServerInfo/_WG/Pyramid/Pyramid.md`, under the lore book's unsettling pages.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Pyramid/NPCUtilitySystem.Pyramid.cs`](NPCUtilitySystem.Pyramid.cs)
- [`Content.Server/_WG/Pyramid/WGCrewAlertSystem.Pyramid.cs`](WGCrewAlertSystem.Pyramid.cs)
- [`Content.Server/_WG/Pyramid/WGPyramidCommand.cs`](WGPyramidCommand.cs)
- [`Content.Server/_WG/Pyramid/WGPyramidComponent.cs`](WGPyramidComponent.cs)
- [`Content.Server/_WG/Pyramid/WGPyramidSystem.cs`](WGPyramidSystem.cs)
- [`Content.Server/_WG/Pyramid/WGPyramidSystem.Swarm.cs`](WGPyramidSystem.Swarm.cs)

### Shared

- [`Content.Shared/_WG/Pyramid/WGPyramid.cs`](../../../Content.Shared/_WG/Pyramid/WGPyramid.cs)

### Client

- [`Content.Client/_WG/Pyramid/ShuttleNavControl.Pyramid.cs`](../../../Content.Client/_WG/Pyramid/ShuttleNavControl.Pyramid.cs)
- [`Content.Client/_WG/Pyramid/WGPyramidOverlays.cs`](../../../Content.Client/_WG/Pyramid/WGPyramidOverlays.cs)
- [`Content.Client/_WG/Pyramid/WGPyramidSystem.cs`](../../../Content.Client/_WG/Pyramid/WGPyramidSystem.cs)
- [`Content.Client/_WG/Pyramid/WGPyramidSystem.Rupture.cs`](../../../Content.Client/_WG/Pyramid/WGPyramidSystem.Rupture.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Pyramid/PyramidTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Pyramid/PyramidTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Pyramid/lore.yml`](../../../Resources/Prototypes/_WG/Pyramid/lore.yml)
- [`Resources/Prototypes/_WG/Pyramid/pyramid.yml`](../../../Resources/Prototypes/_WG/Pyramid/pyramid.yml)
- [`Resources/Prototypes/_WG/Pyramid/shaders.yml`](../../../Resources/Prototypes/_WG/Pyramid/shaders.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Pyramid/pyramid.ftl`](../../../Resources/Locale/en-US/_WG/Pyramid/pyramid.ftl)

### Textures

- [`Resources/Textures/_WG/Pyramid/antimatter.rsi/`](../../../Resources/Textures/_WG/Pyramid/antimatter.rsi/)
- [`Resources/Textures/_WG/Pyramid/mark.rsi/`](../../../Resources/Textures/_WG/Pyramid/mark.rsi/)
- [`Resources/Textures/_WG/Pyramid/missile.rsi/`](../../../Resources/Textures/_WG/Pyramid/missile.rsi/)
- [`Resources/Textures/_WG/Pyramid/pyramid.rsi/`](../../../Resources/Textures/_WG/Pyramid/pyramid.rsi/)
- [`Resources/Textures/_WG/Pyramid/Shaders/pyramid_field.swsl`](../../../Resources/Textures/_WG/Pyramid/Shaders/pyramid_field.swsl)
- [`Resources/Textures/_WG/Pyramid/Shaders/pyramid_impact.swsl`](../../../Resources/Textures/_WG/Pyramid/Shaders/pyramid_impact.swsl)
- [`Resources/Textures/_WG/Pyramid/Shaders/pyramid_rupture.swsl`](../../../Resources/Textures/_WG/Pyramid/Shaders/pyramid_rupture.swsl)
- [`Resources/Textures/_WG/Pyramid/Shaders/pyramid_warp.swsl`](../../../Resources/Textures/_WG/Pyramid/Shaders/pyramid_warp.swsl)
- [`Resources/Textures/_WG/Pyramid/Shaders/pyramid_wave.swsl`](../../../Resources/Textures/_WG/Pyramid/Shaders/pyramid_wave.swsl)
- [`Resources/Textures/_WG/Pyramid/shard.rsi/`](../../../Resources/Textures/_WG/Pyramid/shard.rsi/)
- [`Resources/Textures/_WG/Pyramid/shatter.rsi/`](../../../Resources/Textures/_WG/Pyramid/shatter.rsi/)

### Audio

- [`Resources/Audio/_WG/Pyramid/ambience.ogg`](../../../Resources/Audio/_WG/Pyramid/ambience.ogg)
- [`Resources/Audio/_WG/Pyramid/antimatter1.ogg`](../../../Resources/Audio/_WG/Pyramid/antimatter1.ogg)
- [`Resources/Audio/_WG/Pyramid/antimatter2.ogg`](../../../Resources/Audio/_WG/Pyramid/antimatter2.ogg)
- [`Resources/Audio/_WG/Pyramid/antimatter3.ogg`](../../../Resources/Audio/_WG/Pyramid/antimatter3.ogg)
- [`Resources/Audio/_WG/Pyramid/antimatter_far.ogg`](../../../Resources/Audio/_WG/Pyramid/antimatter_far.ogg)
- [`Resources/Audio/_WG/Pyramid/arrive.ogg`](../../../Resources/Audio/_WG/Pyramid/arrive.ogg)
- [`Resources/Audio/_WG/Pyramid/attributions.yml`](../../../Resources/Audio/_WG/Pyramid/attributions.yml)
- [`Resources/Audio/_WG/Pyramid/collapse.ogg`](../../../Resources/Audio/_WG/Pyramid/collapse.ogg)
- [`Resources/Audio/_WG/Pyramid/flicker1.ogg`](../../../Resources/Audio/_WG/Pyramid/flicker1.ogg)
- [`Resources/Audio/_WG/Pyramid/flicker2.ogg`](../../../Resources/Audio/_WG/Pyramid/flicker2.ogg)
- [`Resources/Audio/_WG/Pyramid/laser_charge.ogg`](../../../Resources/Audio/_WG/Pyramid/laser_charge.ogg)
- [`Resources/Audio/_WG/Pyramid/laser_fire.ogg`](../../../Resources/Audio/_WG/Pyramid/laser_fire.ogg)
- [`Resources/Audio/_WG/Pyramid/shatter_explosion1.ogg`](../../../Resources/Audio/_WG/Pyramid/shatter_explosion1.ogg)
- [`Resources/Audio/_WG/Pyramid/shatter_explosion2.ogg`](../../../Resources/Audio/_WG/Pyramid/shatter_explosion2.ogg)
- [`Resources/Audio/_WG/Pyramid/shatter_explosion3.ogg`](../../../Resources/Audio/_WG/Pyramid/shatter_explosion3.ogg)
- [`Resources/Audio/_WG/Pyramid/shatter_explosion_small1.ogg`](../../../Resources/Audio/_WG/Pyramid/shatter_explosion_small1.ogg)
- [`Resources/Audio/_WG/Pyramid/shatter_explosion_small2.ogg`](../../../Resources/Audio/_WG/Pyramid/shatter_explosion_small2.ogg)
- [`Resources/Audio/_WG/Pyramid/shatter_explosion_small3.ogg`](../../../Resources/Audio/_WG/Pyramid/shatter_explosion_small3.ogg)
- [`Resources/Audio/_WG/Pyramid/shatter_explosionfar.ogg`](../../../Resources/Audio/_WG/Pyramid/shatter_explosionfar.ogg)
- [`Resources/Audio/_WG/Pyramid/shatter_explosionsmallfar.ogg`](../../../Resources/Audio/_WG/Pyramid/shatter_explosionsmallfar.ogg)
- [`Resources/Audio/_WG/Pyramid/shear1.ogg`](../../../Resources/Audio/_WG/Pyramid/shear1.ogg)
- [`Resources/Audio/_WG/Pyramid/shear2.ogg`](../../../Resources/Audio/_WG/Pyramid/shear2.ogg)
- [`Resources/Audio/_WG/Pyramid/swarm_launch.ogg`](../../../Resources/Audio/_WG/Pyramid/swarm_launch.ogg)

### Guidebook

- [`Resources/ServerInfo/_WG/Pyramid/Pyramid.md`](../../../Resources/ServerInfo/_WG/Pyramid/Pyramid.md)

### Tools

- [`Tools/_WG/Pyramid/draw_antimatter.py`](../../../Tools/_WG/Pyramid/draw_antimatter.py)
- [`Tools/_WG/Pyramid/warp_sounds.py`](../../../Tools/_WG/Pyramid/warp_sounds.py)

### Docs

- [`Docs/_WG/Pyramid/DESIGN.md`](../../../Docs/_WG/Pyramid/DESIGN.md)

## Non-modular edits

- [`Content.Client/Shuttles/UI/ShuttleNavControl.xaml.cs`](../../../Content.Client/Shuttles/UI/ShuttleNavControl.xaml.cs): the Pyramid's own signature
- [`Content.Server/NPC/Systems/NPCUtilitySystem.cs`](../../NPC/Systems/NPCUtilitySystem.cs): the Pyramid is a live target too
- [`Content.Shared/_Mono/Radar/RadarMessages.cs`](../../../Content.Shared/_Mono/Radar/RadarMessages.cs): the Pyramid's own signature, drawn by ShuttleNavControl.Pyramid.cs

<!-- WOLFGATE-GENERATED END -->
