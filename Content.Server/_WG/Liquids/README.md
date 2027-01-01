# Liquids

Water and other liquids deep enough to wade, swim and dive in, and Neris, the freshwater world built around them.

Neris is a freshwater world between Aerumna and Thrascias, southwest of Kyphrus. Fly there with planet networks enabled,
or run `wgplanet spawn WGSurfaceNeris` on a development server. Land on the central island.
Walk north to the standard comms outpost. Repair its wrecked mass transceiver with five steel sheets,
a screwdriver and a welder to restore radio on both layers and earn the usual restoration bounty.
Two smaller islands lie northwest and southeast. The northwest island has a refuge.
The wooden pontoon has a lift bag, flotation vest, flippers, fishing gear and breathing supplies. Bring internals to reach the flooded wreck
eight tiles east of the pontoon. In deep water use the arrow on the action bar or right-click yourself to dive or surface.
Click exposed seabed with a refillable container to collect freshwater while diving. A drained base floor stays dry.

Eight tiles west of the pontoon, the research station has a breach in its southwest wall.
Seal it with the folded inflatable door. Enter through the red southeast airlock.
Close the outer door and wait for the chamber pump to stop before opening the inner door.
Both doors require a click. Check the lab with the gas analyzer before disconnecting internals.
Use the lift bag on loose gear or closed, unoccupied cargo on the seabed under open water.
Cut the bag away on deck. Drying a room does not replenish oxygen.

Stand over seaweed, shells, tube colonies or coral and right-click yourself to gather a specimen.
The same spot disappears from both views until it regrows five minutes later.

Examine yourself for depth, temperature, current direction and visible oil or acid.
A swim stroke takes 0.45 seconds plus 0.15 seconds per metre, up to 1.65 seconds.
A rested human can tread water for about a minute or hold their breath for about 20 seconds.
Creatures nobody plays don't tire at the surface, so an animal that wanders into the sea doesn't drown.
Feroxi breathe underwater through their gills, swim 15% faster and spend half the stamina treading water.
Their `WGSwimAffinity` stacks with fins and armour. Swimming speed is capped at normal land speed.
A Moyo swims by the water's temperature (`WGSwimThermal`): 1.3 times as fast on half the effort at 4 °C or colder,
1.2 at 12 °C, like anyone else from 22 to 26 °C, and 0.7 times as fast on 1.5 times the effort at 38 °C or warmer,
in straight lines between. `WGSwimThermalSystem` reads the same water temperature as the swimmer's examine line
when they touch new water and once a second while they swim, and keeps the last reading out of the water. A
pressure suit with a pressure helmet keeps it at 1. Any species can take the component with its own curve.
Fins multiply surface and underwater speed by 1.55, divide stroke time by 1.55 and reduce effort by 35%.
Armoured outerwear adds 35% to swimming effort. The vest supports an exhausted swimmer
on the surface. It cannot provide air underwater or inside a flooded room.
Water exchanges heat with swimmers. A pressure suit with a matching protective helmet
prevents this direct exposure. Finite baths use the solution temperature.
Open water follows its world (`WGSeaSpillSystem.Temperature`): a sea or lake is the world's base air plus its season,
kept between 1 and 35 °C, unless the surface recipe sets `seaTemperature`. The sea cools with depth in a straight line
to `deepSeaTemperature` (default 4 °C) at eight metres, so on Neris sand and reef are about 25 °C, a channel bed 17 °C and
a trench 4 °C. Swimmers at the surface feel the surface. Thrascias's polar lakes stay at 2 °C or colder. Lakes are 0.45 m
deep, too shallow to swim in, so their temperature only warms or cools a wader. Floodwater, and what a bilge pump draws,
is the sea it came from: on the seabed, the sea at the depth of the natural bed, which a hull or built floor reads from
the seabed's own terrain recipe. Water off a world stays 25 °C.

Print pool tiles at the cutter machine, lay them edge to edge, then use an open bucket. A filled vessel pours
and an empty one draws. The Homestead guide covers filling and rescue.

| Mapper tile | Depth | Capacity per tile |
|---|---:|---:|
| `WGBasinShallow` | 0.5 m | 500 units |
| `WGBasin` | 1 m | 1,000 units |
| `WGBasinDeep` | 1.5 m | 1,500 units |

Mix depths to build a wading shelf and a swimming lane. The lowest tiles fill first. A local water depth of
one metre starts swimming and stamina use. Place drains in the deep end so they stay wet until the pool empties.

The light and dark pool tiles and the Goon, Aurora, Bubber, Nova and Paradise pool floors
all have the same one-metre recess. You can mix styles in a single pool. Existing mapped
floors start empty unless a mapper fills them. Natural shorelines keep their usual slopes.
Hold a movement direction against the rim for one second to climb onto the deck, even
in an empty pool. A holding pool ladder tile shortens the climb to 0.4 seconds.
Letting go, changing direction or taking damage interrupts the climb. Catwalks span the recess.

For a mapped pool, paint any combination of the pool floors above. Put one `WGBasinFill` marker on an open tile in
each connected bed. Before initializing the map, edit its `WGBasinFill` component in server
View Variables. Set `Reagent` to an exact reagent prototype ID such as `Water`, `Blood` or
`SulfuricAcid`, and `Fraction` to a share of capacity. Save the uninitialized map with the marker.
The defaults give a full water pool. The fraction applies to total capacity. With one shallow and one deep tile,
a fraction of 0.75 gives 0.25 m of water on the shelf and 1.25 m in the deep end.
Four-way neighbours share one mixture. The marker fills an empty bed once and disappears.
Additional markers in the same bed cannot top it up or mix in other chemicals.
Keep the fraction at 1 for swimming. Only open sea supports a separate diving level.

Admins can use `wgliquid` at their feet or `wgliquid x y` on the current grid. `wgliquid sample`
logs 300 tick intervals, total server allocations and outbound bytes, plus the number of
liquid snapshots sent to clients. The same sample counts occupant queries, basin cells settled,
hull cells scanned, skipped plumes, active and dried coatings, contaminated sea cells and the oldest wait for drift.
Examine a powered bilge pump at close range to check its intake and any known route to outside water.

## Chemical projectors

Order the industrial projector from the engineering market. It starts with water
and fires up to seven tiles. The Underground armory sells a restricted military
model with a nine-tile range, automatic fire and a load of sulfuric acid.
Both hold 100 units. Drain and refill them like other chemical containers.
The sight glass shows four fill levels and takes its colour from the mixture.
A full tank gives 20 shots of 5 units. Keep clear of the splash when firing close up.

The solution ammo provider puts the actual mixture on each glob. No extra solution
entity travels with it. `WGChemicalProjectorSystem` spends 70% on a direct hit
and sends the remainder through `WGSplashSystem` within one tile. A shot reaching
open ground releases the full dose there. Only the landing tile receives runoff.
A wall takes the hit on its near face. Acid marks the impact on vehicle hulls
and mechs. Repeated hits build up the film, which can be washed off.
Vehicle damage follows the normal frame and hardpoint rules.

A direct pure-water jet scours a full surface stain in one hit. A direct acid jet
on a character spends three quarters of its contact dose immediately. The remainder
stays on the outer layer. Protection still applies. Splash, mist and hits on
structures use ordinary contact and corrosion.

## Sprays and stains

Spray a bottle or extinguisher toward a target, swing an open bucket with a wide attack,
or throw a spillable container. A direct click keeps the usual small contact dose. On a
grid, the first solid face stops each ray and catches a quarter of its remaining dose.
Closed airlocks, including glass ones, stop sprays. Opening the door lets a spray through.
Water from an extinguisher cools each fire it reaches, even on a cluttered floor. The
deposited liquid still splits between targets. Large fires may need a second pass.
Clean water rising over a deck puts out the tile fires on it, and no fire spreads to or lights on a flooded tile.
A tile needs at least 5 units of fluorosulfuric acid or chlorine trifluoride in one
dose to strip the floor. Smaller splashes can still injure a bystander.
Liquid left after contact can clean tiles, enter a pool, mix
with a sea patch or collect on the floor. In space, sprayers keep their vapor projectiles.

Blood, oil, acid and other mixtures leave a tinted coating on the outer garment, exposed
body, loose item, chassis or fixture. The mark appears on the inventory icon and stays with the garment
when you remove it. Examine the wearer or the garment up close to see dampness
and dried stains. Antiseptic leaves a faint sheen that evaporates in nine seconds.
Stored items keep their own stain, reagent and remaining drying time. Loading a container rebuilds the visible
coating without applying another dose.

`WGCoatingVisualsSystem` also accepts local face and torso marks. They share the coating shader,
lighting and drip effects while keeping their own drying times. Clearing them removes their drips
and leaves the replicated stain, footwear and inventory icons alone.

Wolfmed uses the same coating when a hit increases bleeding. Slashes spread blood
to either side of the impact. At close range the weapon and gloves pick up blood
and a lighter spray hits the exposed garment or body, even when wet.
A shot within 1.5 tiles can spray back onto the shooter. The chance is 35% for
a one-tile spray and 100% for longer sprays with a clear path back. Pulling a melee weapon out
of a bleeding host can also throw a small spray.

Nearby clients animate up to 64 blood sprays. The server traces each path once,
coats each bystander once per spray, and checks that the original wall still blocks
the path at landing. Wall stains remain until washed. Each tile holds one translucent
combat splat, offset from its centre and rotated in quarter turns. Blood on sprites
uses a clustered mask with tinted highlights, separate from the chemical sheen.

Click yourself with a spray bottle or use it in hand to apply one dose. Use space
cleaner to remove a stain. Clean puddles and shallows rinse feet and footwear. Water
at least 0.45 metres deep washes the exposed body or outer garment. Swimming or
diving also rinses gloves and held items. Washed stains leave a brief cloud in their
own colour. The cloud drifts with ocean currents and stays local in pools and flooded
rooms. Showers and rain wash exposed stains.
A charged xenonid hit still needs the timed wipe to stop corrosion.

Click yourself, a character, an item or a stained fixture with a mop, towel or rag. Craft a
rag from one cloth. A dry tool blots fresh blood and picks up the stain. Dried blood
needs soap or a tool wetted with water, holy water or space cleaner. A scrub uses up
to two units. Wipe again for gloves and shoes after the exposed layer is clean.
Wiping leaves wounds and forensic evidence to their own systems. Click a sink or recessed
pool with stained gear in hand to rinse it in five units of pure water. Refillable vessels
keep their usual transfer controls. Rain also cleans exposed dried blood on fixtures.
Ten seconds of rain wakes a dehydrated carp or an animal cube left loose in the open. One in a hand, bag or crate, or
under a roof, stays dry (`WGRainSoakSystem`).
The server revisits up to 64 dried blood stains every two seconds in rotation.
Washing or deleting a fixture removes it from the rotation immediately.

Examine blood up close to distinguish fresh, drying and dried marks. Wet blood transfers
to gloves or exposed clothing when pulling someone, handling a weapon or carrying a casualty.
Carrying stains the outer layer. Surgery through an open incision stains the surgeon's gloves
or exposed clothing. Active bleeding supplies fresh blood. Existing smears transfer a
diminishing fraction with their original drying time. Dried blood stays put.

A splash adds one twentieth of the water dose reaching the character to body wetness.
Five units dampen an exposed character and twenty fully soak them. The surface sheen
lasts nine seconds. Body wetness dries at the same rate as after a swim.

Soaked characters drip the colour of the visible liquid. Rain and snow also cause
dripping, and swimmers drip for nine seconds after leaving deep liquid. Nearby clients
draw up to 128 drops with fading marks underfoot. These marks last six seconds and
carry no reagents or damage.

A bubbling acid splash can burn every two seconds for up to eight seconds. Wash
the affected surface or take off the garment to stop exposure. The coating follows
the garment, so putting it back on too soon can expose the wearer again. Wolfmed
takes over once sustained damage causes a deep chemical burn. Rinse the patient to
remove wound residue. Frayed clothing passes up to 25% more residual damage.

Oil and space lube reduce traction. Space glue slows walking and running. Remove
or clean the affected shoes. Shoes and bare feet absorb up to 5 units from puddles
until washed or dry. Saturated soles still leave prints and react to slippery or sticky spills.
Blood can still smear the outside of saturated shoes without taking more liquid.
The worn boots show this stain independently of the torso. Examine footwear to check the soles. Unused prints follow the shoes between wearers.
Picking up a wet bloody or oily item transfers a smear to gloves or exposed clothing.
Capsaicin briefly blurs unprotected eyes.
Fuel and napalm use ordinary fire stacks. Heat ignites wet incendiary residue on
susceptible equipment and fixtures. Wash the surface before applying heat.

Xenonid spit leaves green splatter and short-lived visual runoff. Sustained
bubbling follows the xenonid ability, including its original wipe and expiry.
It never produces harvestable acid or an additional chemical damage loop.
On a vehicle frame or mech, up to three impact patches follow the chassis as it turns.
Hits within half a tile build up the same patch through four intensity levels.
A hit elsewhere starts a new patch, replacing the weakest when all three are occupied.
This only changes the appearance. The eight-second corrosion timer and damage stay fixed.

- Use `WGSplashSystem.TryFan` for a directed dose and `PuddleSystem.TrySplashSpillAt`
  for a released mixture. Each target receives one touch share. The remaining shares run
  tile reactions, then dry runoff collects at the largest landing. Existing puddles,
  basins and sea tiles receive their local shares. Use `TrySpillAt` for a direct pour.
- `ReactiveSystem.DoEntityReaction` publishes one surface contact per touch mixture.
  `WGCoatingSystem` stores a single blended stain. For cosmetic splatter, use `Stain`
  directly as Wolfmed does. This leaves blood loss, floor decals and damage with their
  existing systems. A coating holds no transferable reagent.
- The most abundant reagent with a quantity-scaled, caustic-only `Acidic` touch
  effect supplies the active film. At most 20 units remain on a surface. Four
  increasingly strong pulses each deal up to four damage before resistances.
  A 5u contact with pure sulfuric, fluorosulfuric or polytrinic acid deals about
  4, 8 or 14 total caustic damage on unprotected skin. Washing reduces the dose. Each
  pulse checks the wearer's reactive groups and decontamination protection and
  skips anyone with active Wolfmed chemical residue. The original touch still
  runs once, including effects such as emotes. No acid entity is spawned.
- Tune finishes, residual damage, traction, speed, fuel and incendiary heat in
  `Resources/Prototypes/_WG/Liquids/coatings.yml`. The `corrosion` rates are weighted by
  material quantity on anchored fixtures. Unknown and resistant constituents protect the assembly.
  The `susceptible` list explicitly includes fixtures without composition data.
- The server keeps up to 512 small water or cleaner deposits for 12 seconds.
  A new puddle takes up any remaining film. Clients draw up to 64 recent bursts and
  apply the coating to the sprite before water refraction. Droplets have no entities.

## Mapping an ocean

Start with [WGSurfaceNeris](../../../Resources/Prototypes/_WG/Liquids/neris.yml). Set
`automaticSeabed: true` on a `wgPlanetSurface` with its lower level free. Use direct
`BiomeTileLayer` entries with a full base layer as in
[WGArchipelago](../../../Resources/Prototypes/_WG/Liquids/archipelago.yml).
Set `landingIsland` to the radius of the clear landing circle. Each `islandOffsets` entry adds an island
about 36 tiles across relative to the centre. Overlapping shores join. Neris uses the first offset to
extend the north shore for the outpost, whose south gate faces the landing circle. The first other
clear island gets the refuge. The bottom follows the same seed, thresholds and island shapes.
Only terrain is copied.
Use `seabed:` alone to supply an independent underwater planet.

| Surface brush | Generated bottom |
| --- | --- |
| `WGSeaShallows` | `WGSandBed` |
| `WGSeaReef` | `WGReefBed` |
| `WGSea` | `WGChannelBed` |
| `WGSeaTrench` | `WGTrenchBed` |
| `WGBeachSand`, `FloorGrass` | `WGIslandBase` |

The pairs come from `wgSeabedTile` in [terrain.yml](../../../Resources/Prototypes/_WG/Liquids/terrain.yml).
Paint ocean or island tiles over existing terrain to change the natural bottom. Ordinary surface
floors preserve the original depth. A pier over a channel leaves room to swim underneath it,
while a covered sandbank blocks passage. Custom underwater floors and separate grids stay independent.
Breaking through an island or the seabed restores the underlying ground. Enter the lower level by diving in deep water.
Live edits last for the current map. Edit the biome YAML to reproduce changes on each spawn.

## Ships and underwater bases

Land a sealed ship over a channel or trench to float. Open edges and holes admit water
through connected deck tiles. Shut bulkheads, patch the opening and pump out the water.
Crew receive escalating bilge warnings at first ingress, 10%, 25%, 40% and 50% capacity.
The impeller turns while the pump actually removes water.
When the hull is at least half full for six consecutive half-second checks, it can sink.
Each open deck tile holds 1,000 units of floodwater, including tiles over recessed pools.
Walls and shut doors displace floodwater and exclude their tiles from capacity. Pumping the
water off a pool exposes its original mixture again. Airtight barriers divide adjoining pools.
Moving ships sample up to eight rows and eight columns. The ship is grounded when at least
a quarter of the occupied samples have less than a metre of water beneath them. If no sample
hits the hull, the system checks the full footprint. Impacts and final descent always use the
shallowest tile centre. Water cuts vertical impact speed by 3.75% per metre, up to 30%.

Water at least a metre deep has no grip on a hull (`CEZLevelsSystem.WaterGrip`), so a floating ship moves and turns
under its own thrusters. Shallows, reefs and lakes still hold it. A ship docked to a port on the planet's own ground
keeps the old water grip, since that ground has no physics body to weld it to.

A sinking ship carries its occupants and cargo to the same position on the seabed and
is anchored there. Docks, multi-level ships, nearby divers, overlapping grids
or an obstructed bottom delay the descent. A blocked hull retries every three seconds.

A hull sunk this way (`WGSunkHullComponent`) rises again after three seconds with every sealed
compartment dry, if the sea can reach less than 40% of its deck. Compartments open to the sea
are not counted. A dock, a grid or structure overhead, a living player in the way, or anything
but deep water above holds it down, and it retries. Fish and bodies don't. The crew are told
each reason once. Mapped wrecks and bases never rise.

Print the bilge pump board on a circuit imprinter and assemble it in a machine frame.
The pump needs 1 kW of grid power and removes up to 500 units of floodwater per second.
It discards the discharge without spawning a puddle. Examine it to check its status.
The first inlet sets one reagent and tint for the hull until it drains completely.
A submerged base samples the surface above it. Missing sources default to freshwater.
Currents and transient spill contamination do not alter that inventory.
Floor drains also remove floodwater. Use a drain or a container for pools.

Build a base directly on the seabed by laying a continuous floor inside airtight walls.
Anchor a powered bilge pump on the floor in each compartment. Use a two-door airlock with a pump
between the doors. Close the outer door and drain the chamber before opening the inner door.
An exposed patch of natural seabed, a missing floor or a breach admits water again.
Examine the pump to check for a bare intake or an open route to the sea.
Mappers can also load a separate grid on the seabed map with `ForceAnchor` on the grid.
Exposed seats provide no protection from drowning. Keep the landing clear on both sides
of a dive, including the tile under anyone you are pulling.
Flooding overlays the deck without displacing atmospheric gas. The bilge pump removes
liquid only. Neris uses nitrogen at about 180 kPa outside on the seabed. A breach can
leave a room oxygen-poor after draining. Use normal atmospherics to restore breathable air.
The Neris wreck shows a breached grid in `WGOceanSystem.Sites`.

The seabed uses the same flood and drain queues as ships. Floor and seal changes index the
affected tiles and their neighbours. Natural chunks never need a hull scan. Drained floors
keep a zero-depth compartment marker in the nearby liquid snapshots so swimmers regain
normal movement and breathing while still on the lower map.

## Storage and simulation

- `WGLiquidSystem.At` reads depth, height, tint and source type from terrain unless a cell has changed.
  `Contact` checks the traveller's own grid, gravity, airborne status and catwalks. The client draws a
  water batch and a bounded ring buffer of wakes. Generated lakes have paired ice terrain.
- `WGBasinSystem` discovers four-way connected recessed tiles on first fill. One active pool owns one
  solution entity. Bed edits and seal changes rebuild only adjoining pools. One unit covers
  one tile to a depth of one millimetre. The waterline solver counts tiles at each depth
  and fills each shelf in turn, retaining fractional units. A split assigns volume by wet depth and gives the
  last portion the rounding remainder. Detached beds transfer once per destination. Pools
  larger than 16 tiles combine repeated updates to their level and tint until the next system
  update. First fill, emptying, overflow and chemical transfers remain immediate.
  Changes share one occupant query per affected 16 by 16 chunk. Crossing a movement or
  immersion threshold wakes stationary swimmers, as does a change between clean and
  contaminated liquid, even when the colour stays the same. Removing a catwalk also
  refreshes the old contact. Ongoing exposure samples the live solution.
  An enclosed rim retains excess volume until an outlet opens. An intact rim beside space
  loses only overflow. A hole in a wet bed drains 250 units of mixture per five-second
  interval from each adjoining pool until patched. A grid split transfers its beds intact.
- `WGBasinSystem.Climate` samples the gas over exposed pool cells every five seconds.
  Below 5 kPa, volatile reagents evaporate according to their concentration, boiling point
  and evaporation speed. Evaporation cools the remainder according to its heat capacity.
  Removed liquid leaves the simulation. Warm or cold air gradually changes the bath temperature.
  Water at 90% purity or higher freezes at 0 degrees Celsius and thaws above 2 degrees Celsius. Frozen pools retain their
  original floor and contents. Movement treats the ice as solid and pumps and buckets cannot
  draw from it. The existing column palette carries the frozen flag. No ice entities are spawned.
  Ordinary puddles retain their mopping and evaporation systems.
- `WGSeaSpillSystem` tracks at most 512 local patches, with a 200-unit limit per patch. Every second,
  each patch loses 10 units. Up to 64 patches drift one cell in deep water per second.
  The batch detaches before moving so adjacent spills travel once. Replacing a
  contaminated tile retires its spill. The inspection counter includes both dilution and amounts over either limit. The background
  source remains effectively infinite. Current direction depends on position and terrain seed.
  Chemical contact samples 0.5 to 2 units by depth on entry and every two seconds until
  the swimmer leaves or the patch disperses. Only exposed swimmers need repeat checks.
  Seabed spills share this budget without adding a surface column. The client animates up to
  32 tinted plumes. Fresh blood leaves a ten-second scent even when the plume limit is reached.
  Rinses blend by amount removed per tile, limited to eight tiles per half second.
  They share the plume renderer and never create reagents, damage or scent.
- `WGFloodSystem` tracks deck tiles and exposed edges per floating or submerged grid.
  A seal change updates its cell. A floor change also updates the four neighbours.
  Each half second, active grids share 1,024 indexing operations and 64 flood steps in
  rotating order. The initial scan shares the indexing budget. Water transfer during a
  grid split and the final clearance check before sinking are synchronous.
  Each exposed cell remembers its route to a breach. Closing a seal revokes dependent
  paths and checks their borders for another route. Pumps share searches as they meet.
  A stroke visits up to 256 positions. A dry room sleeps until water returns or topology
  changes. Searches join by linking their queues. Closing a visited route invalidates
  only that search. Opening a route extends an adjacent search at the next flood step.
  `WGBilgePumpSystem` draws directly from the same water inventory as floor drains.
  `WGFloodSystem.Hulls` checks buoyancy and `CEZLevelsSystem.Sinking` moves the ship.
- `WGLiquidNetworkSystem` publishes 16 by 16 replacement snapshots for changed chunks within three
  chunks of the viewer, at most four times a second. Nearby viewers share a snapshot per
  chunk version. Each snapshot stores each distinct liquid column once. A wet cell uses one
  byte for its tile index and one for its column index. A client clears missing cells on
  replacement. Ordinary water uses tile replication. The client remembers the last 1,024
  outstanding grid IDs for snapshots received before the grid itself.
  The client caches which terrain chunks need the overlay, invalidates a chunk when its tiles
  change and includes replicated pools and floods even on previously dry terrain.
- `WGOceanSystem` pairs the CE levels and places the radio station, island refuge, pontoon, station and wreck.
  Wildlife encounters use the planet manager's visitor and retirement rules. Site selection only
  probes local footprints. Up to 48 seabed sites plus 12 surface sites are coordinate records.
  Every five seconds the manager prepares up to four encounters near visitors. Reef carp and
  lagoon fish flee approaching swimmers. Trench carp and sharks patrol deeper water and follow
  blood within ten tiles. Only the local variants have WGAquatic. Stranded fish suffocate.
- WGSeabed selects identical colonies on the client and server. Up to 128 harvested locations
  per bed are mirrored to the surface. Only collecting a sample creates an item.
- The landing island is part of both terrain recipes after biome initialization. Radar samples the
  same surface. Sand, reef, channel and trench share sprite variants with the bed at 0.25, 0.85,
  3 and 8 metres. The surface shows exposed seabed sprites with depth-dependent tint.
  `WGSeabedViewSystem` samples a 32-tile square around each surface observer four times a second.
  It adds up to 64 existing bodies to normal visibility checks. Divers also send worn
  clothing and held items so the client can draw the equipped sprite through the water.
  Pockets, bag contents and the interiors of submerged grids and seabed buildings stay hidden.
  When crowded, mobs and light sources take priority,
  with the closest bodies selected first in each group. Stealth hides both the projected
  sprite and its glow.
  `WaterOverlay.Seabed` projects solid floors through open water as roofing on the seabed
  and hull plating on separate grids. Glass, lattice and breaches leave gaps. The same
  footprint hides occupants and lights from surface observers without adding roof entities.
- `WGBeachSand` uses the existing sand variants on both the landing island and the outer
  islands. The water batch draws damp sand and wash on the land side of the coastline.
- `WGOceanSystem.Sinking` checks loose bodies after movement and landing. Below a metre,
  objects rest within wading reach. In deeper water the same entity moves to the seabed.
  Divers, casualties and loose cargo entering shallow sand or reef rise to the surface.
  Island foundations and blocked ascents stop the step. Live native fish can swim in shallow reefs.
  Vehicles with `CanMoveInAir` hover over the water with their riders. A submerged hoverbike
  rises on its next contact check if the surface is clear.
  Wood planks and flotation vests have `WGBuoyant`. Water bottles float when closed and less
  than half full. Opening one releases the trapped air. Critical and dead bodies sink unless
  supported by a vest. Cargo on the pontoon and anchored catwalks stays dry.
- `WGOceanSystem.Actions` grants a swimmer one reusable action when they reach deep water on
  Neris. The icon and tooltip change underwater. Leaving the water removes the action from the bar.
  A full inland pool costs stamina but never offers a dive.
  Ghosts are left out of all of it: water doesn't slow them, they leave no wake and get no action.
  The action stays in the character's container for reuse. No swim hotkeys are registered.
- `WGLiquidVisualsSystem` measures wading depth from the feet and uses the sprite's vertical
  scale for the floating waterline. The renderer follows cosmetic pixel shifts. Contact and
  breathing depend on the character's actual tile. Height changes appearance only.
  Loose objects get a temporary client shader target on contact. Non-buoyant cargo sinks visually
  in pools over 0.46 seconds. Buoyant items bob, using the same flotation rule as the server.
  Incoming bodies throw droplets and ripples coloured by the local liquid. Wakes, impacts and
  brief seabed descents share a 128-cue limit. None of these effects creates an entity.
- `WGLiquidImmersionSystem` fades one local water loop between beach, shallows and open sea.
  Submersion muffles spatial sounds. Global cues and sounds attached to the listener stay clear.
  The loop follows the ambience slider. Existing internals supply the breathing sound.
- `WaterOverlay.Flora` reuses the visible water tiles to place coral and seaweed at matching
  coordinates on both levels, alongside shells, tube sponges, rocks and vents. The original
  plants use DecorImport's `flora_water_plants.rsi` (CC BY-SA 3.0). New sprites in
  `seabed.rsi`, `bilge.rsi` and `Tiles/basin.png` are original CC0 pixel art. The water shader fades the sunlit pattern with depth. Open sea wakes
  turn cyan as ambient light falls. Wakes, submerged tints and waterlines follow local lighting.
  None of these effects creates entities.
- `WGOceanOverlay` draws up to nine nearby schools of six fish. They scatter around the local
  swimmer and have no collision or interaction. Diving adds bubbles, drifting silt, disturbed
  sediment and a peripheral haze that deepens in trenches. Walking ashore leaves a few seconds
  of drips and up to eight fading prints visible only to the local player.
- Treading deep water costs 100 stamina per minute. Underwater, conscious swimmers
  automatically hold their breath at five stamina per second until exhausted. Both costs
  scale with swimming affinity and gear. Reach a dry deck or wade to rest.
- `WGSwimTowComponent` marks both ends of a tow between two swimmers: speed and effort for the one that pulls, and support at the
  surface for the other, as from a flotation vest. `WGSwimCrossAttemptEvent` lets another module refuse a dive, and
  `WGSeaBloodEvent` tells of blood in deep water.
- `RespiratorSystem.Swimming` pauses the breath cycle while holding air. Internals and
  water-breathing lungs keep working normally. Exhaustion resumes normal oxygen loss and
  `WGOceanSystem` plays bubbles on asphyxiation damage. The client draws breath bubbles
  only for swimmers with `Internals`, leaving submerged borgs quiet.

See the [checklist](../../../Docs/_WG/Liquids/TASKS.md) and [measurements](../../../Docs/_WG/Liquids/BENCHMARKS.md).
All maps were built in this checkout using existing Wolfgate prototypes and art.
The schools reuse the Fishing module's sea bass and sunfish from Paragon Moon and Meridian
(CC-BY-SA-3.0). The water loop reuses jackthemurray's CC0 recording in `Audio/_CE/Ambience`.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Liquids/BiomeSystem.Liquids.cs`](BiomeSystem.Liquids.cs)
- [`Content.Server/_WG/Liquids/CEZLevelsSystem.Sinking.cs`](CEZLevelsSystem.Sinking.cs)
- [`Content.Server/_WG/Liquids/CEZLevelsSystem.WaterGrip.cs`](CEZLevelsSystem.WaterGrip.cs)
- [`Content.Server/_WG/Liquids/RespiratorSystem.Swimming.cs`](RespiratorSystem.Swimming.cs)
- [`Content.Server/_WG/Liquids/WGAquaticSystem.cs`](WGAquaticSystem.cs)
- [`Content.Server/_WG/Liquids/WGBasinSystem.Climate.cs`](WGBasinSystem.Climate.cs)
- [`Content.Server/_WG/Liquids/WGBasinSystem.cs`](WGBasinSystem.cs)
- [`Content.Server/_WG/Liquids/WGBasinSystem.Weather.cs`](WGBasinSystem.Weather.cs)
- [`Content.Server/_WG/Liquids/WGBilgePumpSystem.cs`](WGBilgePumpSystem.cs)
- [`Content.Server/_WG/Liquids/WGChemicalProjectorSystem.cs`](WGChemicalProjectorSystem.cs)
- [`Content.Server/_WG/Liquids/WGCoatingSystem.Acid.cs`](WGCoatingSystem.Acid.cs)
- [`Content.Server/_WG/Liquids/WGCoatingSystem.Cleaning.cs`](WGCoatingSystem.Cleaning.cs)
- [`Content.Server/_WG/Liquids/WGCoatingSystem.Contact.cs`](WGCoatingSystem.Contact.cs)
- [`Content.Server/_WG/Liquids/WGCoatingSystem.cs`](WGCoatingSystem.cs)
- [`Content.Server/_WG/Liquids/WGCoatingSystem.Residue.cs`](WGCoatingSystem.Residue.cs)
- [`Content.Server/_WG/Liquids/WGCoatingSystem.Spit.cs`](WGCoatingSystem.Spit.cs)
- [`Content.Server/_WG/Liquids/WGFloodSystem.cs`](WGFloodSystem.cs)
- [`Content.Server/_WG/Liquids/WGFloodSystem.Hulls.cs`](WGFloodSystem.Hulls.cs)
- [`Content.Server/_WG/Liquids/WGLiquidCommand.cs`](WGLiquidCommand.cs)
- [`Content.Server/_WG/Liquids/WGLiquidContactSystem.cs`](WGLiquidContactSystem.cs)
- [`Content.Server/_WG/Liquids/WGLiquidContactSystem.Fires.cs`](WGLiquidContactSystem.Fires.cs)
- [`Content.Server/_WG/Liquids/WGLiquidNetworkSystem.cs`](WGLiquidNetworkSystem.cs)
- [`Content.Server/_WG/Liquids/WGOceanSystem.Actions.cs`](WGOceanSystem.Actions.cs)
- [`Content.Server/_WG/Liquids/WGOceanSystem.cs`](WGOceanSystem.cs)
- [`Content.Server/_WG/Liquids/WGOceanSystem.Diving.cs`](WGOceanSystem.Diving.cs)
- [`Content.Server/_WG/Liquids/WGOceanSystem.Salvage.cs`](WGOceanSystem.Salvage.cs)
- [`Content.Server/_WG/Liquids/WGOceanSystem.Sinking.cs`](WGOceanSystem.Sinking.cs)
- [`Content.Server/_WG/Liquids/WGOceanSystem.Sites.cs`](WGOceanSystem.Sites.cs)
- [`Content.Server/_WG/Liquids/WGRainSoakComponent.cs`](WGRainSoakComponent.cs)
- [`Content.Server/_WG/Liquids/WGRainSoakSystem.cs`](WGRainSoakSystem.cs)
- [`Content.Server/_WG/Liquids/WGSeabedViewSystem.cs`](WGSeabedViewSystem.cs)
- [`Content.Server/_WG/Liquids/WGSeaEvents.cs`](WGSeaEvents.cs)
- [`Content.Server/_WG/Liquids/WGSeaSpillSystem.cs`](WGSeaSpillSystem.cs)
- [`Content.Server/_WG/Liquids/WGSeaSpillSystem.Temperature.cs`](WGSeaSpillSystem.Temperature.cs)
- [`Content.Server/_WG/Liquids/WGSplashSystem.cs`](WGSplashSystem.cs)
- [`Content.Server/_WG/Liquids/WGSplashSystem.Walls.cs`](WGSplashSystem.Walls.cs)
- [`Content.Server/_WG/Liquids/WGSunkHullComponent.cs`](WGSunkHullComponent.cs)
- [`Content.Server/_WG/Liquids/WGSwimThermalSystem.cs`](WGSwimThermalSystem.cs)

### Shared

- [`Content.Shared/_WG/Liquids/BiomeTileLayer.Island.cs`](../../../Content.Shared/_WG/Liquids/BiomeTileLayer.Island.cs)
- [`Content.Shared/_WG/Liquids/ContentTileDefinition.Liquids.cs`](../../../Content.Shared/_WG/Liquids/ContentTileDefinition.Liquids.cs)
- [`Content.Shared/_WG/Liquids/WGBasinLevel.cs`](../../../Content.Shared/_WG/Liquids/WGBasinLevel.cs)
- [`Content.Shared/_WG/Liquids/WGBilgeVisuals.cs`](../../../Content.Shared/_WG/Liquids/WGBilgeVisuals.cs)
- [`Content.Shared/_WG/Liquids/WGCoatingComponent.cs`](../../../Content.Shared/_WG/Liquids/WGCoatingComponent.cs)
- [`Content.Shared/_WG/Liquids/WGCutIceEvent.cs`](../../../Content.Shared/_WG/Liquids/WGCutIceEvent.cs)
- [`Content.Shared/_WG/Liquids/WGFootingSystem.cs`](../../../Content.Shared/_WG/Liquids/WGFootingSystem.cs)
- [`Content.Shared/_WG/Liquids/WGLiquidChunks.cs`](../../../Content.Shared/_WG/Liquids/WGLiquidChunks.cs)
- [`Content.Shared/_WG/Liquids/WGLiquidSystem.Climb.cs`](../../../Content.Shared/_WG/Liquids/WGLiquidSystem.Climb.cs)
- [`Content.Shared/_WG/Liquids/WGLiquidSystem.cs`](../../../Content.Shared/_WG/Liquids/WGLiquidSystem.cs)
- [`Content.Shared/_WG/Liquids/WGPlanetSurfacePrototype.Ocean.cs`](../../../Content.Shared/_WG/Liquids/WGPlanetSurfacePrototype.Ocean.cs)
- [`Content.Shared/_WG/Liquids/WGSeabed.cs`](../../../Content.Shared/_WG/Liquids/WGSeabed.cs)
- [`Content.Shared/_WG/Liquids/WGSurfaceChemistryPrototype.cs`](../../../Content.Shared/_WG/Liquids/WGSurfaceChemistryPrototype.cs)
- [`Content.Shared/_WG/Liquids/WGSwimming.cs`](../../../Content.Shared/_WG/Liquids/WGSwimming.cs)
- [`Content.Shared/_WG/Liquids/WGSwimThermal.cs`](../../../Content.Shared/_WG/Liquids/WGSwimThermal.cs)
- [`Content.Shared/_WG/Liquids/WGWaterTemperature.cs`](../../../Content.Shared/_WG/Liquids/WGWaterTemperature.cs)

### Client

- [`Content.Client/_WG/Liquids/WaterOverlay.Flora.cs`](../../../Content.Client/_WG/Liquids/WaterOverlay.Flora.cs)
- [`Content.Client/_WG/Liquids/WaterOverlay.Seabed.cs`](../../../Content.Client/_WG/Liquids/WaterOverlay.Seabed.cs)
- [`Content.Client/_WG/Liquids/WGCoatingVisualsSystem.cs`](../../../Content.Client/_WG/Liquids/WGCoatingVisualsSystem.cs)
- [`Content.Client/_WG/Liquids/WGCoatingVisualsSystem.Drips.cs`](../../../Content.Client/_WG/Liquids/WGCoatingVisualsSystem.Drips.cs)
- [`Content.Client/_WG/Liquids/WGLiquidImmersionSystem.cs`](../../../Content.Client/_WG/Liquids/WGLiquidImmersionSystem.cs)
- [`Content.Client/_WG/Liquids/WGLiquidNetworkSystem.cs`](../../../Content.Client/_WG/Liquids/WGLiquidNetworkSystem.cs)
- [`Content.Client/_WG/Liquids/WGLiquidVisualsSystem.cs`](../../../Content.Client/_WG/Liquids/WGLiquidVisualsSystem.cs)
- [`Content.Client/_WG/Liquids/WGLiquidVisualsSystem.Objects.cs`](../../../Content.Client/_WG/Liquids/WGLiquidVisualsSystem.Objects.cs)
- [`Content.Client/_WG/Liquids/WGOceanOverlay.cs`](../../../Content.Client/_WG/Liquids/WGOceanOverlay.cs)
- [`Content.Client/_WG/Liquids/WGSplashOverlay.cs`](../../../Content.Client/_WG/Liquids/WGSplashOverlay.cs)
- [`Content.Client/_WG/Liquids/WGWakeOverlay.cs`](../../../Content.Client/_WG/Liquids/WGWakeOverlay.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Liquids/AnimalSwimTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Liquids/AnimalSwimTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Liquids/BasinTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Liquids/BasinTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Liquids/BloodContactTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Liquids/BloodContactTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Liquids/ChemicalProjectorTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Liquids/ChemicalProjectorTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Liquids/LiquidReplicationTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Liquids/LiquidReplicationTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Liquids/LiquidTerrainTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Liquids/LiquidTerrainTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Liquids/OceanTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Liquids/OceanTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Liquids/RainSoakTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Liquids/RainSoakTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Liquids/SplashTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Liquids/SplashTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Liquids/WaterTemperatureTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Liquids/WaterTemperatureTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Liquids/WGSeaHandlingTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Liquids/WGSeaHandlingTest.cs)

### Unit tests

- [`Content.Tests/_WG/Liquids/BasinLevelTest.cs`](../../../Content.Tests/_WG/Liquids/BasinLevelTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Liquids/actions.yml`](../../../Resources/Prototypes/_WG/Liquids/actions.yml)
- [`Resources/Prototypes/_WG/Liquids/archipelago.yml`](../../../Resources/Prototypes/_WG/Liquids/archipelago.yml)
- [`Resources/Prototypes/_WG/Liquids/basin.yml`](../../../Resources/Prototypes/_WG/Liquids/basin.yml)
- [`Resources/Prototypes/_WG/Liquids/bilge.yml`](../../../Resources/Prototypes/_WG/Liquids/bilge.yml)
- [`Resources/Prototypes/_WG/Liquids/coating.yml`](../../../Resources/Prototypes/_WG/Liquids/coating.yml)
- [`Resources/Prototypes/_WG/Liquids/coatings.yml`](../../../Resources/Prototypes/_WG/Liquids/coatings.yml)
- [`Resources/Prototypes/_WG/Liquids/guidebook.yml`](../../../Resources/Prototypes/_WG/Liquids/guidebook.yml)
- [`Resources/Prototypes/_WG/Liquids/marine.yml`](../../../Resources/Prototypes/_WG/Liquids/marine.yml)
- [`Resources/Prototypes/_WG/Liquids/neris.yml`](../../../Resources/Prototypes/_WG/Liquids/neris.yml)
- [`Resources/Prototypes/_WG/Liquids/projector.yml`](../../../Resources/Prototypes/_WG/Liquids/projector.yml)
- [`Resources/Prototypes/_WG/Liquids/terrain.yml`](../../../Resources/Prototypes/_WG/Liquids/terrain.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Liquids/liquids.ftl`](../../../Resources/Locale/en-US/_WG/Liquids/liquids.ftl)
- [`Resources/Locale/en-US/_WG/Liquids/projector.ftl`](../../../Resources/Locale/en-US/_WG/Liquids/projector.ftl)

### Textures

- [`Resources/Textures/_WG/Liquids/bilge.rsi/`](../../../Resources/Textures/_WG/Liquids/bilge.rsi/)
- [`Resources/Textures/_WG/Liquids/projector.rsi/`](../../../Resources/Textures/_WG/Liquids/projector.rsi/)
- [`Resources/Textures/_WG/Liquids/seabed.rsi/`](../../../Resources/Textures/_WG/Liquids/seabed.rsi/)
- [`Resources/Textures/_WG/Liquids/Shaders/coating.swsl`](../../../Resources/Textures/_WG/Liquids/Shaders/coating.swsl)
- [`Resources/Textures/_WG/Liquids/Tiles/attributions.yml`](../../../Resources/Textures/_WG/Liquids/Tiles/attributions.yml)
- [`Resources/Textures/_WG/Liquids/Tiles/basin.png`](../../../Resources/Textures/_WG/Liquids/Tiles/basin.png)
- [`Resources/Textures/_WG/Liquids/Tiles/basin_deep.png`](../../../Resources/Textures/_WG/Liquids/Tiles/basin_deep.png)
- [`Resources/Textures/_WG/Liquids/Tiles/basin_shallow.png`](../../../Resources/Textures/_WG/Liquids/Tiles/basin_shallow.png)

### Audio

- [`Resources/Audio/_WG/Liquids/attributions.yml`](../../../Resources/Audio/_WG/Liquids/attributions.yml)
- [`Resources/Audio/_WG/Liquids/dive.ogg`](../../../Resources/Audio/_WG/Liquids/dive.ogg)
- [`Resources/Audio/_WG/Liquids/stroke.ogg`](../../../Resources/Audio/_WG/Liquids/stroke.ogg)
- [`Resources/Audio/_WG/Liquids/surface.ogg`](../../../Resources/Audio/_WG/Liquids/surface.ogg)

### Maps

- [`Resources/Maps/_WG/Liquids/habitat.yml`](../../../Resources/Maps/_WG/Liquids/habitat.yml)
- [`Resources/Maps/_WG/Liquids/pontoon.yml`](../../../Resources/Maps/_WG/Liquids/pontoon.yml)
- [`Resources/Maps/_WG/Liquids/shelter.yml`](../../../Resources/Maps/_WG/Liquids/shelter.yml)
- [`Resources/Maps/_WG/Liquids/wreck.yml`](../../../Resources/Maps/_WG/Liquids/wreck.yml)

### Guidebook

- [`Resources/ServerInfo/_WG/Liquids/Liquids.md`](../../../Resources/ServerInfo/_WG/Liquids/Liquids.md)

### Docs

- [`Docs/_WG/Liquids/BENCHMARKS.md`](../../../Docs/_WG/Liquids/BENCHMARKS.md)
- [`Docs/_WG/Liquids/Media/diving.png`](../../../Docs/_WG/Liquids/Media/diving.png)
- [`Docs/_WG/Liquids/Media/pontoon.png`](../../../Docs/_WG/Liquids/Media/pontoon.png)
- [`Docs/_WG/Liquids/Media/shelter.png`](../../../Docs/_WG/Liquids/Media/shelter.png)
- [`Docs/_WG/Liquids/Media/shore.png`](../../../Docs/_WG/Liquids/Media/shore.png)
- [`Docs/_WG/Liquids/Media/swimming.png`](../../../Docs/_WG/Liquids/Media/swimming.png)
- [`Docs/_WG/Liquids/Media/wreck.png`](../../../Docs/_WG/Liquids/Media/wreck.png)
- [`Docs/_WG/Liquids/PR.md`](../../../Docs/_WG/Liquids/PR.md)
- [`Docs/_WG/Liquids/TASKS.md`](../../../Docs/_WG/Liquids/TASKS.md)

## Non-modular edits

- [`Content.Client/_Mono/Tiles/TileEntityShaderSystem.cs`](../../../Content.Client/_Mono/Tiles/TileEntityShaderSystem.cs)
  - release transient water shaders
  - identify the water pass even when clothing also has a coating
  - screen Y alone vanishes when the camera rotates a quarter turn
  - allow water to coexist with coating and shield passes
  - release the water pass when a loose object leaves the pool
  - leave other passes intact on leaving the water
  - empty basins and dry floors leave the sprite alone
- [`Content.Client/_Mono/Water/WaterOverlay.cs`](../../../Content.Client/_Mono/Water/WaterOverlay.cs)
  - read surface height and tint from terrain
  - negative depths draw light on the seabed
  - reuse the eight shoreline samples for smooth depth transitions
  - identify submerged terrain
  - enumerate only visible chunks with water
  - share overlapping samples within this draw only
  - clip the existing batch to the wet parts of this grid
  - draw the actual column in the existing water batch
  - draw frozen beds even on a grid with no open water
  - draw plants on this grid before decks and characters
  - show loose cargo and swimmers beneath open water
  - light on the bottom has no shoreline foam
  - adjoining depths share a shoreline
  - UV.y carries signed depth alongside each tile tint
- [`Content.Client/Interactable/Components/InteractionOutlineComponent.cs`](../../../Content.Client/Interactable/Components/InteractionOutlineComponent.cs): a coating preserves the silhouette and can be outlined normally
- [`Content.Client/UserInterface/Systems/Storage/Controls/ItemGridPiece.cs`](../../../Content.Client/UserInterface/Systems/Storage/Controls/ItemGridPiece.cs)
  - coat the stored icon directly
  - coat only this item during its draw
  - use the normal sprite draw without a pooled post-shader target
- [`Content.Server/_CE/ZLevels/Core/CEZLevelsSystem.GroundFriction.cs`](../../_CE/ZLevels/Core/CEZLevelsSystem.GroundFriction.cs): none on water a hull floats in
- [`Content.Server/_ES/TileFires/ESTileFireSystem.cs`](../../_ES/TileFires/ESTileFireSystem.cs)
  - a fire lit in standing water goes straight out
  - fire doesn't spread over floodwater
- [`Content.Server/Body/Systems/RespiratorSystem.cs`](../../Body/Systems/RespiratorSystem.cs): submerged swimmers can spend stamina to hold their current breath
- [`Content.Server/Chemistry/TileReactions/PryTileReaction.cs`](../../Chemistry/TileReactions/PryTileReaction.cs): require a full dose on this tile before dismantling it
- [`Content.Server/Fluids/EntitySystems/DrainSystem.cs`](../../Fluids/EntitySystems/DrainSystem.cs): a floor drain fitted in a basin draws from its shared volume first
- [`Content.Server/Fluids/EntitySystems/PuddleSystem.cs`](../../Fluids/EntitySystems/PuddleSystem.cs)
  - split a single impact across reachable surfaces and targets
  - retained liquid has no puddle that callers can modify or delete
  - merge residual mist into this puddle once
- [`Content.Server/Fluids/EntitySystems/PuddleSystem.Spillable.cs`](../../Fluids/EntitySystems/PuddleSystem.Spillable.cs)
  - a wide swing throws a measured fan, a precise strike keeps the contact cap
  - attribute the splash to the thrower
- [`Content.Server/Fluids/EntitySystems/SpraySystem.cs`](../../Fluids/EntitySystems/SpraySystem.cs)
  - a bottle must spray before it can be treated as a drink
  - clicks on the user's sprite can be offset from their origin
  - a direct spray shares attempt, volume and cooldown checks with a fan
  - resolve handheld sprays on one grid and keep ballistic vapor in space
- [`Content.Server/Parallax/BiomeSystem.ChunkLoader.cs`](../../Parallax/BiomeSystem.ChunkLoader.cs)
  - collect lake tiles during the existing feature pass
  - replace the water feature before it can spawn
  - update the chunk's water in one tile change
  - let natural lakes and their winter ice unload
- [`Content.Server/Weapons/Ranged/Systems/GunSystem.Solution.cs`](../../Weapons/Ranged/Systems/GunSystem.Solution.cs): carry a sealed dose on the projectile without a child solution entity
- [`Content.Shared/_Mono/Tiles/TileReagentSystem.cs`](../../../Content.Shared/_Mono/Tiles/TileReagentSystem.cs): draw from exposed seabeds and transfer finite pools' actual contents
- [`Content.Shared/Chemistry/ReactiveSystem.cs`](../../../Content.Shared/Chemistry/ReactiveSystem.cs): expose the outside of the target once before individual reagent effects
- [`Content.Shared/Movement/Systems/SharedMoverController.cs`](../../../Content.Shared/Movement/Systems/SharedMoverController.cs)
  - climb out of recessed floors
  - hold the mover inside the pool until the rim climb completes
- [`Content.Shared/Parallax/Biomes/SharedBiomeSystem.cs`](../../../Content.Shared/Parallax/Biomes/SharedBiomeSystem.cs): the chart and streamed chunks share the landing island
- [`Resources/Prototypes/_DEN/Tiles/floor.yml`](../../../Resources/Prototypes/_DEN/Tiles/floor.yml): let pool floors retain finite mixtures
- [`Resources/Prototypes/_DV/Entities/Mobs/Species/feroxi.yml`](../../../Resources/Prototypes/_DV/Entities/Mobs/Species/feroxi.yml): Feroxi swim faster and tread water with less effort
- [`Resources/Prototypes/_FarHorizons/Space/systems.yml`](../../../Resources/Prototypes/_FarHorizons/Space/systems.yml): Neris lies between Aerumna and Thrascias, clear of the Wilds
- [`Resources/Prototypes/Entities/Clothing/Shoes/misc.yml`](../../../Resources/Prototypes/Entities/Clothing/Shoes/misc.yml): configure swimming and buoyancy
- [`Resources/Prototypes/Entities/Objects/Consumable/Drinks/drinks_bottles.yml`](../../../Resources/Prototypes/Entities/Objects/Consumable/Drinks/drinks_bottles.yml): configure swimming and buoyancy
- [`Resources/Prototypes/Entities/Objects/Materials/materials.yml`](../../../Resources/Prototypes/Entities/Objects/Materials/materials.yml): configure swimming and buoyancy
- [`Resources/Prototypes/Reagents/Consumable/Drink/drinks.yml`](../../../Resources/Prototypes/Reagents/Consumable/Drink/drinks.yml): preserve water's gas fire cooling alongside blood cleanup
- [`Resources/Prototypes/Recipes/Lathes/Packs/engineering.yml`](../../../Resources/Prototypes/Recipes/Lathes/Packs/engineering.yml): print bilge pump boards at a circuit imprinter
- [`Resources/Prototypes/Recipes/Lathes/Packs/tiles.yml`](../../../Resources/Prototypes/Recipes/Lathes/Packs/tiles.yml): fabricate recessed pool floors
- [`Resources/ServerInfo/Guidebook/Mobs/_DV/Feroxi.md`](../../../Resources/ServerInfo/Guidebook/Mobs/_DV/Feroxi.md): describe the Feroxi swimming bonus
- [`Resources/Textures/_Mono/Shaders/submerged.swsl`](../../../Resources/Textures/_Mono/Shaders/submerged.swsl)
  - bob and sink loose objects without moving hitboxes
  - vertical travel relative to the surface
  - light only the added water colors since Clyde already lit the sprite
  - retain coverage on the premultiplied post-shader target
  - confine the highlight to the swimmer's silhouette
- [`Resources/Textures/_Mono/Shaders/water.swsl`](../../../Resources/Textures/_Mono/Shaders/water.swsl)
  - use local precipitation over open ocean
  - grid-locked, pixel-sized caustics over the matching bed sprite
  - only recessed pools and built edges have a dark lip
  - spend the shoreline noise samples only near land
  - scalloped wash breaks up into drifting clusters of bubbles
  - let the bed show through clear water

<!-- WOLFGATE-GENERATED END -->
