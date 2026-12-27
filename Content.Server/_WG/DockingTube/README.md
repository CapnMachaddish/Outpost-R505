# DockingTube

The docking umbilicals: a hatch in a ship's hull that runs a passage straight out, with an ordinary docking port riding at
its front. A pilot lines that port up and docks it from the docking screen like any other. The passage holds air from the
ship, and tears when it is shot, when the ships fly apart, or in a jump.

| | `WGDockingTube` | `WGDockingTubeLong` |
|---|---|---|
| Reach | 4 tiles | 8 tiles |
| Flatpack, at the flatpack vendors | 12,000 | 28,000 |
| Turn that tears it | 6 degrees for a small shuttle, up to 45 for a capital ship | 4 degrees, up to 30 |

The boards of both print at the circuit imprinter after Shuttlecraft. A housing is bolted into the hull facing space, where
an airlock would go, and turned with a wrench and the rotate verb. Anyone aboard works it from its right-click menu; its On,
Off and Toggle ports take a button or a signaller, which only someone aboard (not in the passage) or a manager of the ship
can link. The hatch locks with the ship.

Entry points: `WGDockingTubeSystem` (`TryExtend`, `TryRetract`, `IsOut`, `TearAll`, `TearForJump`), with `.Passage.cs` for
the tiles, `.Pushing.cs` for what is in the way, `.Air.cs` for the air, `.Tearing.cs` and `.Jumps.cs` for what ends a passage
early and `.Looks.cs` for what it shows and plays. `WGDockingHatchSystem` (Shared) keeps the hatch shut while the passage
isn't out. `WGDockingTubeStyleSystem` (Shared) and `WGDockingTubeVisualizerSystem` (Client) draw it.

## How it works

The passage is part of the ship's own grid, so the ship's docking screen, atmospherics and docked-ship systems need to
know nothing about it. Each tile is the style's floor, which nothing else uses, with a `WGDockingTubeSection` on it: two thin
airtight walls. `WGDockingTubePort` stands on the last tile and moves with it, so the passage is shut at both ends all the
time. None of the three has a price, materials or a way to take it apart, and none is ever saved.

- **Out:** a tile a second. It stops short of the ship's own hull, another hull or asteroid within 0.1 tiles, and anything
  fixed in space, and says what it was. A pilot may dock the port while it moves; it stays at that length. It doesn't go out
  on a planet, in a jump or from a protected grid.
- **In the way:** people and things adrift are slid to the side they are nearer to, at 2 tiles a second, and get their old
  speed back once they are clear. They only go where there is open space beside the passage or in front of it. If there is
  none, or a thing isn't clear after 2.5 s, the passage stops short of it.
- **Air:** once it is out, air is moved in from the hatch's own tile for up to 10 s, never past the point where the two are
  level. Taking the passage in moves its air into the housing (`Reserve`), which is used first the next time and let out if
  the housing goes. It keeps one passage at one atmosphere at most and lets the rest out into space, so it is no gas tank.
- **In:** refused while docked, while a person or thing is inside (named), or when there is hull beside or ahead of a tile
  that wasn't there when the tile was laid. It looks again once the hatch has shut, before it takes the air.
- **Outage:** it stops where it is and says so once, at the hatch and to whoever is at the ship's helm. It goes on when the
  power is back.
- **Panel:** the maintenance panel stays shut while the passage is out, and the passage doesn't go out while the panel is
  open, so the housing can't be taken apart behind someone.
- **Docks:** dock locks, Judges' clamps and raiders' clamps act on the port as on any other. The port opens only when docked,
  or by hand from a passage that is tearing. Autopilots, NPC pilots and jumps never pick it (`DockingSystem.DockingTube.cs`).

## What tears it

| Cause | Limit |
|---|---|
| Damage | 120 to a section, 160 to the port, after `WGDockingTubePassage` |
| Pull between docked ships | what 1.2 m/s2 of one ship away from the other comes to, 30 N at least, in 3 looks half a second apart |
| Turn between docked ships | see the table above, the same way |
| Jump | when something is inside or it can't come in, as without power; an empty passage comes in while the drive spools |
| Floor or housing gone, hull cut through it | always, at once |

A torn passage casts off, shuts at both ends and leaks for 5 s, with a hiss inside and an alarm at the hatch. Whoever is in it
can open the hatch (a locked ship's only with access) or the port by hand. Then it goes, and what is left in it is in space.
If its floor or housing is gone, or the ship leaves in a jump, there is nothing to hold it and it goes at once. Before a jump
with someone inside it warns, then starts to leak 5 s before the ships go, or straight away when the drive is faster. Those
inside are told the seconds that are left until the jump. If both ships spool up, the first jump to come counts, and the other
one if that is called off; so it is with a boarding tube's grip. The hatch throws sparks and shows red lamps until it is
welded, for 10 s and 15 fuel.

**Pull.** A ship thrusting away at `a` pulls on the dock with `a` times the product of the two masses over their sum, so one
acceleration suits every pair. Of 35 of our ships measured, 27 to 673 kg, the strongest direction makes 2.0 to 24 m/s2 (7
is usual) and the weakest 1.3 to 9.6. At 1.2 (`tearPull`) all of them tear it by flying off, in 1 to 1.5 s, and none by a tap on
the controls. That is 15 N by the formula for two 25 kg shuttles, so the least of 30 N (`minTearForce`) counts there, 60 N for
two of 100 kg and 400 N for two of 670 kg. From 60 % of the limit on it creaks, and the first look over it warns everyone inside.

**Turn.** The dock's spring is set by the ships' mass and not their inertia, so the same leftover spin swings a large ship much
further. At 3 degrees a second (`dockSpin`), a 7 by 10 tile shuttle at a station swings about 6 degrees, a 25 by 35 tile ship
about 20 and a 60 by 120 tile one about 47 (`TurnLimit`, capped by `maxTearAngle`). The first 5 s after docking don't count.
The way the hulls lie then is taken as the dock's rest, since ships dock up to 15 degrees askew and are pressed flush. The
rest then follows them by up to half a degree a second (`easeAngle`), as large hulls take a minute to press flush.

**Damage.** 20 piercing, slash and structural, 15 heat and 10 blunt come off every hit. A pistol, a knife or a
light laser does nothing, and a stronger laser leaves a few points a hit (3.5 of the retro blaster's 22 heat). A 7.62 rifle takes about 8 hits on one tile, a .50 round, an anti-materiel rifle, any ship gun and any explosive one.

Nothing runs while it is in, or out and not docked. Docked, it is looked at twice a second, and not at all while both ships
are at rest in the physics engine.

## Adding a look

Everything drawn, lit or played comes from one `wgDockingTubeStyle` prototype (`Resources/Prototypes/_WG/DockingTube/styles.yml`,
fields in `WGDockingTubeStylePrototype`). The code names no sprite, light or sound. To add one:

1. Put the RSI in `Resources/Textures/_WG/DockingTube`, 32 by 32, with four directions. Draw each state for a tube that runs
   **south**, down the page; the game picks or turns the rest.
2. Copy `WGDockingTubeStyleStandard` under a new ID and point its layers at your states.
3. Set `style` in the `WGDockingTubeVisuals` of a housing. Its passage and port take the style from it. The `Sprite` on the
   housing entity is only its icon in menus.

| Piece | Layers | Needs |
|---|---|---|
| `hatch` | one with `door: true` | the states `closed`, `open`, `opening` and `closing` in one RSI; the door system plays them |
| `section` | any | a tile of the passage, walls along both sides, open to the north and south |
| `end` | any, may be left out | the last tile, where the port stands |
| `port` | one with `door: true` | as the hatch |
| `cut` | any, boarding tubes only | drawn on the wall it cuts, to be seen from inside: **south** is into the other ship |
| `collar` | any, boarding tubes only | the frame in the hole: **south** is out of the other ship |

- `when` limits a layer or a light to some looks: `Stowed`, `Moving`, `Filling`, `Out`, `Cutting` (a boarding tube at
  work), `Strained` (a load over 60 % of what it holds), `Leaking` (torn, in its last seconds) and `Torn` (the hatch until it is welded). Without it the layer always
  shows. A stretched wall, a torn hatch or a blinking lamp is a layer with a `when`; an animated state blinks by itself.
- `shipColor: true` multiplies a layer by the ship's radar colour, and tints a light with some of it. Draw those parts in light greys. Dark colours are
  brightened, and whites and greys lean towards `fallbackColor`, which also stands in for ships that hide their colour
  on radar.
- `layer` takes what any sprite layer does (`sprite`, `state`, `color`, `shader: unshaded`, `offset`, `rotation`).
- A piece has one light at a time, the first in its list that fits; `blink` makes it flash. Space is dark, so the
  passage is only as visible as its lights and `shader: unshaded` layers make it.
- `floor` is a tile nothing else uses, with `deconstructTools: []`. Every style's floor counts as passage floor.
- Sounds: `stepSound`, `denySound`, `strainSound`, `tearSound`, and the loops `moveSound`, `leakSound` and `alarmSound`. A
  boarding tube adds `clampSound`, `breachSound`, and the loops `cutSound` and `klaxonSound`. They have to
  be mono, or they play at full volume everywhere.

`EveryStyleIsComplete` fails a style that names a sprite, state, sound, effect or floor that doesn't exist.

## Another kind of end

`SetGrip` gives the end of a passage a weld joint of the caller's own in place of a dock. It then counts as docked: it is watched for
load, tears, and comes in only once the grip is gone. `WGDockingTubeCastOffEvent` on the housing tells the caller to let go. The
`BoardingTube` module uses this.

## Saves, drydocks and splits

- Before a ship is saved or copied (`BeforeSerializationEvent`), the passage is taken in at once and what was in it is
  moved behind the hatch. A repair snapshot leaves out the passage's floor and what stands on it.
- A drydock tears it off before it breaks up the hull, so it pays nothing, and won't record a fit while it is out.
- A planet hop is refused while it is out.
- When a hull splits, a passage whole on one piece stays with that piece. Otherwise it goes, and loose passage floor is
  taken up on every piece.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/DockingTube/DockingSystem.DockingTube.cs`](DockingSystem.DockingTube.cs)
- [`Content.Server/_WG/DockingTube/WGDockingTubeActiveComponent.cs`](WGDockingTubeActiveComponent.cs)
- [`Content.Server/_WG/DockingTube/WGDockingTubeCastOffEvent.cs`](WGDockingTubeCastOffEvent.cs)
- [`Content.Server/_WG/DockingTube/WGDockingTubeComponent.cs`](WGDockingTubeComponent.cs)
- [`Content.Server/_WG/DockingTube/WGDockingTubePartComponent.cs`](WGDockingTubePartComponent.cs)
- [`Content.Server/_WG/DockingTube/WGDockingTubeSystem.Air.cs`](WGDockingTubeSystem.Air.cs)
- [`Content.Server/_WG/DockingTube/WGDockingTubeSystem.cs`](WGDockingTubeSystem.cs)
- [`Content.Server/_WG/DockingTube/WGDockingTubeSystem.Jumps.cs`](WGDockingTubeSystem.Jumps.cs)
- [`Content.Server/_WG/DockingTube/WGDockingTubeSystem.Looks.cs`](WGDockingTubeSystem.Looks.cs)
- [`Content.Server/_WG/DockingTube/WGDockingTubeSystem.Passage.cs`](WGDockingTubeSystem.Passage.cs)
- [`Content.Server/_WG/DockingTube/WGDockingTubeSystem.Pushing.cs`](WGDockingTubeSystem.Pushing.cs)
- [`Content.Server/_WG/DockingTube/WGDockingTubeSystem.Tearing.cs`](WGDockingTubeSystem.Tearing.cs)

### Shared

- [`Content.Shared/_WG/DockingTube/SharedShipRepairSystem.DockingTube.cs`](../../../Content.Shared/_WG/DockingTube/SharedShipRepairSystem.DockingTube.cs)
- [`Content.Shared/_WG/DockingTube/WGDockingHatchComponent.cs`](../../../Content.Shared/_WG/DockingTube/WGDockingHatchComponent.cs)
- [`Content.Shared/_WG/DockingTube/WGDockingHatchSystem.cs`](../../../Content.Shared/_WG/DockingTube/WGDockingHatchSystem.cs)
- [`Content.Shared/_WG/DockingTube/WGDockingTubeRepairDoAfterEvent.cs`](../../../Content.Shared/_WG/DockingTube/WGDockingTubeRepairDoAfterEvent.cs)
- [`Content.Shared/_WG/DockingTube/WGDockingTubeStylePrototype.cs`](../../../Content.Shared/_WG/DockingTube/WGDockingTubeStylePrototype.cs)
- [`Content.Shared/_WG/DockingTube/WGDockingTubeStyleSystem.cs`](../../../Content.Shared/_WG/DockingTube/WGDockingTubeStyleSystem.cs)
- [`Content.Shared/_WG/DockingTube/WGDockingTubeVisualsComponent.cs`](../../../Content.Shared/_WG/DockingTube/WGDockingTubeVisualsComponent.cs)

### Client

- [`Content.Client/_WG/DockingTube/WGDockingTubeDrawnComponent.cs`](../../../Content.Client/_WG/DockingTube/WGDockingTubeDrawnComponent.cs)
- [`Content.Client/_WG/DockingTube/WGDockingTubeVisualizerSystem.cs`](../../../Content.Client/_WG/DockingTube/WGDockingTubeVisualizerSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/DockingTube/WGDockingTubeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/DockingTube/WGDockingTubeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/DockingTube/WGDockingTubeTest.Looks.cs`](../../../Content.IntegrationTests/Tests/_WG/DockingTube/WGDockingTubeTest.Looks.cs)
- [`Content.IntegrationTests/Tests/_WG/DockingTube/WGDockingTubeTest.RoughUse.cs`](../../../Content.IntegrationTests/Tests/_WG/DockingTube/WGDockingTubeTest.RoughUse.cs)

### Prototypes

- [`Resources/Prototypes/_WG/DockingTube/docking_tube.yml`](../../../Resources/Prototypes/_WG/DockingTube/docking_tube.yml)
- [`Resources/Prototypes/_WG/DockingTube/lathe_recipes.yml`](../../../Resources/Prototypes/_WG/DockingTube/lathe_recipes.yml)
- [`Resources/Prototypes/_WG/DockingTube/styles.yml`](../../../Resources/Prototypes/_WG/DockingTube/styles.yml)
- [`Resources/Prototypes/_WG/DockingTube/tiles.yml`](../../../Resources/Prototypes/_WG/DockingTube/tiles.yml)

### Localization

- [`Resources/Locale/en-US/_WG/DockingTube/docking-tube.ftl`](../../../Resources/Locale/en-US/_WG/DockingTube/docking-tube.ftl)
- [`Resources/Locale/en-US/_WG/DockingTube/entities.ftl`](../../../Resources/Locale/en-US/_WG/DockingTube/entities.ftl)

## Non-modular edits

- [`Content.Server/Shuttles/Systems/DockingSystem.Shuttle.cs`](../../Shuttles/Systems/DockingSystem.Shuttle.cs): autopilots, NPC pilots and jumps leave docking tubes alone; a pilot docks with one by hand
- [`Content.Server/Shuttles/Systems/ShuttleSystem.FasterThanLight.cs`](../../Shuttles/Systems/ShuttleSystem.FasterThanLight.cs): a jump rips docking tubes off before the ships move, so whoever is in one stays here
- [`Content.Shared/_Mono/ShipRepair/SharedShipRepairSystem.cs`](../../../Content.Shared/_Mono/ShipRepair/SharedShipRepairSystem.cs)
  - an extended docking tube is no part of the hull to rebuild
  - what stands in a docking tube goes when it does
- [`Content.Shared/_Mono/ShipRepair/SharedShipRepairSystem.Tool.cs`](../../../Content.Shared/_Mono/ShipRepair/SharedShipRepairSystem.Tool.cs): there is nothing to rebuild under a passage
- [`Resources/Prototypes/_Mono/Catalogs/VendingMachines/Inventories/flatpackvendpremium.yml`](../../../Resources/Prototypes/_Mono/Catalogs/VendingMachines/Inventories/flatpackvendpremium.yml): the docking umbilicals are off-the-shelf fittings
- [`Resources/Prototypes/_NF/Catalog/VendingMachines/Inventories/flatpackvend.yml`](../../../Resources/Prototypes/_NF/Catalog/VendingMachines/Inventories/flatpackvend.yml): the docking umbilicals are off-the-shelf fittings
- [`Resources/Prototypes/Recipes/Lathes/Packs/science.yml`](../../../Resources/Prototypes/Recipes/Lathes/Packs/science.yml): the docking umbilicals can be built by hand
- [`Resources/Prototypes/Research/industrial.yml`](../../../Resources/Prototypes/Research/industrial.yml): the docking umbilicals can be built by hand

<!-- WOLFGATE-GENERATED END -->
