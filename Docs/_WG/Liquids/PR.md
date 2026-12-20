## About the PR

This branch adds Neris, a freshwater archipelago in Kyphrus, and recessed floors for pools.
Generated lakes, seas and the seabed use terrain. A connected pool owns one solution while
filled. The client draws water and wakes. The server sends nearby players only the changed
chunks for pools, spills and flooding. Standard sprays, bucket swings and impacts share
one dose between targets and surfaces. Blood and chemicals stain the exposed garment,
body, equipment or fixtures. The client draws droplets and stains. Surface profiles
control corrosion and grip. Xenonid attacks keep their existing damage and wipes.

## Why / Balance

The [terrain measurements](BENCHMARKS.md) show 7,170 fewer peak entities on Asclepiu at
radius 256 and 14,392 fewer at 384. Its settled entity count after stashing stayed the same.
Neris terrain generated zero entities in the isolated benchmark. The live world also loads
four small grids, the standard comms outpost, their equipment and local wildlife. Preloading still costs time.

Each recessed floor holds 1,000 units. The ocean provides unlimited fresh water. Local
contamination affects touch and colour until it disperses. Drawing from the sea still
gives the base reagent. Treading water costs three stamina per second before equipment modifiers.
Flippers save effort and armoured suits cost more. The flotation vest keeps an exhausted swimmer afloat. Exhausted
swimmers need shallow water or breathing gear. Air breathers need internals to stay submerged.
Deep water lets a sealed ship float and cushions vertical impact by up to 30%. Open edges
let water in. A ship that stays half full for roughly three seconds sinks when the bottom is
clear. A shut bulkhead protects the next room. Anchored grids on the seabed use the same
flooding rules. A drained wreck stays on the bottom. A bilge pump draws 1 kW and empties
one fully flooded tile in two seconds. The first breach determines the liquid until the hull
is pumped dry. Full pools cost stamina and stay separate from the sea. Divers need to
reach shallow water or a dry deck to recover stamina.

## Media

These client captures show the reef, the pontoon and an underwater dive.

| Landing island reef | Swimming at the pontoon | Reef from below |
|---|---|---|
| ![Shore](Media/shore.png) | ![Swimming](Media/swimming.png) | ![Seabed](Media/diving.png) |

| Pontoon | Seabed wreck | Island shelter |
|---|---|---|
| ![Wooden pontoon](Media/pontoon.png) | ![Flooded wreck layout](Media/wreck.png) | ![Island refuge](Media/shelter.png) |

## Requirements

- [ ] I have read the relevant [devwiki guidelines](https://monolith-station.github.io/mono-docs/).
- [x] I have added media to this PR.
- [ ] This PR follows the [AI-generated content policy](https://github.com/VanguardControl/Wolfgate/blob/main/Docs/_WG/Contributing/AI_POLICY.md).

## How to test

1. Enable `wg.planet_networks` and `wg.planet_preload`. On an empty development map run
   `wgplanet spawn WGSurfaceNeris`. Check the dry landing area at (0, 0) and the
   landing circle on the planet scan. Check for two offshore islands and a comms signal just
   north of the circle. Repair the wrecked mast and check surface and seabed radio coverage.
   Find the pontoon at the logged Neris harbour. Run `wgliquid`
   on a beach, in water and on a deck. Compare depths and movement. Use `wgliquid sample`
   to log 300 tick intervals and total bytes sent. Walk east to the sand near (36, 0).
   Check the wet edge as waves recede and compare it with the deck at the pontoon.
   Walk back onto the beach. Watch your prints fade, then move inland until the surf fades.
2. Fill an empty bucket in the sea. Pour into one corner of a three-by-three recessed floor.
   Eighteen 250-unit buckets fill it halfway. Mix in a coloured reagent and draw from the
   far corner. Check volume, tint and temperature. Remove the centre row, put it back,
   fill past the rim, then drain the pool. Rejoin with a second client during the test.
3. Look for coral and seaweed over the reef. Compare them with the same spot underwater.
   Watch the sunlight fade with depth. Swim at night and check that the wake glows in the
   ocean and stays ordinary in a pool.
4. Tread water without internals. Watch the waterline rise as stamina drops. Listen for
   bubbles during oxygen damage, then wade ashore. Check the down arrow leaves the action bar.
   Recover, switch on internals and swim back out. Dive with the down arrow. Compare the up
   arrow's tooltip over a reef and a trench. Use it in open water to surface. Try different
   character heights and pixel shifts. Dive just east of the pontoon with internals on.
   Swim east to the flooded wreck. Check that nearby sounds dull underwater, the edges of
   your view darken in the trench and fish scatter as you approach.
5. Toss a tool into a dark channel, then dive to retrieve it. Drop another in the
   shallows and check you can pick it up while wading. Repeat on the pontoon.
6. Paint `WGSeaReef` over existing Neris terrain. Check for `WGReefBed` directly below.
   Paint `WGSeaTrench` in the same spot and check for `WGTrenchBed`. Place a steel floor
   below and confirm that changing the water above it leaves the steel in place.
7. Land a sealed ship over a trench. Open an outer hatch, close it and drain the compartment.
   Repeat with the interior doors open. Keep the seabed clear and check that passengers and
   cargo arrive with the wreck. Repair it and check the atmosphere before disabling internals.
8. Print a bilge pump board and finish the machine in a powered room. Check its status
   with the breaker off, then switch it on and compare the room with a flooded room behind
   a closed door. Pour Space Lube into a pool and check its volume with `wgliquid`.
9. Check fishing and ice holes on existing planets. Check that Carcinoma still yields blood.
   Run the Liquids fixtures and the terrain atmosphere, lake, cavern and planet tests.

10. Walk through blood, remove the boots, then give them to a second character. Check that the
    remaining prints follow the boots. Examine the soles, then rinse the boots in a sink.
11. Pull and carry a bleeding casualty. Compare stains on gloves and outer clothing. Operate
    through an open incision, handle a bloody weapon and examine the stains as they dry.
12. Use a rag on a bloody wall before and after the blood dries. Wash the stained rag in a
    clean pool. Compare exposed blood with blood under a roof during heavy rain.
13. Check the powered transceiver on the landing island with a radio on the seabed and one
    off-world. Disconnect the power, wait for the station batteries to drain and try again.
14. Pick up the vest and flippers at the pontoon. Compare stamina with and without each,
    and swim past the reef into a trench. Check the current by examining yourself.
15. Throw a crowbar into a coloured pool. Check the tinted impact, sinking and underwater sprite.
    Pick it back up and check that the hand icon is dry. Drop a plank, a closed empty water bottle and a full water bottle offshore. Uncap the
    empty bottle. Watch which objects sink. Check the pump impeller and flood warnings on a ship.

## Breaking changes

Mapped water entities and existing IDs remain valid. Generated lakes use tiles, so code
that looked for an anchored water entity should query `WGLiquidSystem.At` on live tiles
or `BiomeSystem.WgIsWater` before generation. Small blood traces without evidence can dry into cleanable decals. Neris uses a seabed in the lower layer slot that other worlds use for caverns.
There is no general vertical flow solver or continuous pressure simulation.

**Changelog**

:cl:
- add: Find Neris between Aerumna and Thrascias. Repair the comms outpost north of the landing zone and explore its two offshore islands, reefs and trenches.
- add: Find flippers and a flotation vest at the pontoon. Examine yourself in water to check depth, temperature and currents.
- add: Flooding ships warn the crew as the water rises. Bilge pumps show when they are draining.
- tweak: Deeper dives take longer. Immersion affects body temperature and chemical baths keep reacting with exposed skin.
- tweak: Small traces of plain blood dry into washable stains. Samples with forensic evidence stay liquid.
- tweak: Acid can eat into clothing and cause deep chemical burns. Rinse promptly or remove the affected clothing.
- add: Bleeding hits stain melee weapons and gloves. Slashes throw a wider spray and close shots can splash blood back onto the shooter.
- add: Pulling a weapon out of a bleeding victim can spray blood.
- tweak: Blood sprays land faster, with fewer overlapping floor stains. Drag trails retain their full strength.
- tweak: Shoes and bare feet absorb at most 5 units from puddles until washed or dry.
- add: Footprints follow shoes between wearers. Examine the soles to check how wet they are.
- add: Blood darkens as it dries. Rain washes exposed blood away.
- add: Handling casualties, operating through an incision and picking up bloody weapons can stain gloves and clothing.
- add: Wipe blood off people, equipment and fixtures. Use soap or a wet tool for dried blood.
- add: Rinse stained gear in a sink or a clean pool.
- add: Soaked characters leave a short trail of drips as they move.
- add: Sprays coat walls, windows, doors and loose items. Xenonid acid bubbles until it is removed.
- add: Oily shoes lose grip and glue slows you down. Wet blood and oil can rub off on gloves.
- add: Heat can ignite fuel and thermite on susceptible surfaces. Capsaicin irritates unprotected eyes.
- add: Swing an open bucket to splash nearby targets. Sprays and spills now reach pools.
- add: Blood and chemicals stain clothing, bodies and mechs. Examine a stain up close or check your inventory.
- tweak: Click yourself with a spray bottle or use it in hand to spray yourself. Space cleaner removes stains.
- add: Print recessed tiles to build pools. Fill them with buckets or rain and empty them with a floor drain.
- add: Swim over Neris's reefs, leave a glowing wake at night and dive to the flooded wreck.
- add: Objects splash into pools, sink through coloured liquid or bob on the surface if buoyant.
- add: Walk the sandy shores of Neris. Dive to recover items lost in deep water.
- add: Hear the surf fade as you dive, swim through schools of fish and leave wet prints on the beach.
- add: Land sealed ships on deep water. Close bulkheads and pump out flooding to keep the ship afloat.
- add: Build powered bilge pumps to drain flooded ships and underwater bases.
- tweak: Generated lakes now use terrain. You can still fish, collect liquid and break holes in the ice.
