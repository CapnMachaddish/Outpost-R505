"""Draws the Coda's generated sites and writes them as map files.

Each site is a floor plan in text, one character to a tile, or (the two rock fields) a shape grown from a seed with
its buildings stamped on. A site's legend says what each character is: a floor tile and whatever stands on it. The
Lighthouse, the Hospice and the Echo are not here: the first is drawn by hand and the others are maps the game
already has.
Run from the repository root:  python Tools/_WG/CodaSites/sites.py [site ...]
"""

import base64
import datetime
import glob
import math
import os
import random
import re
import struct
import sys

OUT = os.path.join("Resources", "Maps", "_WG", "CodaSites")
PROTOTYPES = os.path.join("Resources", "Prototypes")

NORTH, WEST, SOUTH, EAST = 0.0, math.pi / 2, math.pi, 3 * math.pi / 2
# A docking airlock faces out of the hull: the turn for each side the open space may be on.
DOCK_TURN = {(0, -1): 0.0, (1, 0): math.pi / 2, (0, 1): math.pi, (-1, 0): 3 * math.pi / 2}
# A wall light hangs on the wall beside it: the turn for each side the wall may be on.
LIGHT_TURN = {(0, 1): NORTH, (-1, 0): WEST, (0, -1): SOUTH, (1, 0): EAST}

# Air a sealed site is filled with, as moles of each gas in a tile, by the pressure and temperature it is kept at.
THIN = ("70", "250", 17.680036, 66.510612)
FULL = ("101.3", "293.15", 21.816416, 82.085934)


class Piece:
    """What one character of a plan is: the tile under it and what stands there."""

    def __init__(self, tile, *protos, solid=False, dock=False, light=False, turn=None):
        self.tile = tile
        self.protos = protos
        self.solid = solid
        self.dock = dock
        self.light = light
        self.turn = turn


class Site:
    def __init__(self, name, title, site, air=None, powered=False, guarded=False):
        self.name = name
        self.title = title
        self.site = site
        self.air = air
        self.powered = powered
        self.guarded = guarded
        self.tiles = {}
        self.solid = set()
        # (proto, x, y, turn, extra component lines)
        self.things = []

    def floor(self, x, y, tile):
        self.tiles[(x, y)] = tile

    def put(self, proto, x, y, turn=None, extra=()):
        self.things.append((proto, x, y, turn, tuple(extra)))

    def plan(self, rows, legend, left=None, bottom=None):
        """Lays a floor plan down. Its first row is its northernmost; by default its middle goes on the origin."""
        width = len(rows[0])
        for row in rows:
            assert len(row) == width, f"{self.name}: a row of the plan is {len(row)} wide, not {width}: {row!r}"

        left = -(width // 2) if left is None else left
        bottom = -(len(rows) // 2) if bottom is None else bottom
        cells = {}
        for r, row in enumerate(rows):
            for c, char in enumerate(row):
                if char != " ":
                    assert char in legend, f"{self.name}: nothing in the legend for {char!r}"
                    cells[(left + c, bottom + len(rows) - 1 - r)] = legend[char]

        for (x, y), piece in cells.items():
            self.floor(x, y, piece.tile)
            if piece.solid:
                self.solid.add((x, y))

            turn = piece.turn
            if piece.dock:
                out = [d for d in DOCK_TURN if (x + d[0], y + d[1]) not in cells and (x + d[0], y + d[1]) not in self.tiles]
                assert len(out) == 1, f"{self.name}: the dock at {x},{y} needs open space on exactly one side, not {len(out)}"
                turn = DOCK_TURN[out[0]]
            elif piece.light:
                walls = [d for d in LIGHT_TURN if cells.get((x + d[0], y + d[1])) is not None and cells[(x + d[0], y + d[1])].solid]
                assert walls, f"{self.name}: the light at {x},{y} has no wall to hang on"
                turn = LIGHT_TURN[walls[0]]

            for proto in piece.protos:
                extra = ("    - type: ApcPowerReceiver", "      needsPower: false") if piece.dock else ()
                self.put(proto, x, y, turn, extra)

    def write(self, known):
        for proto, *_ in self.things:
            assert proto in known, f"{self.name}: no such prototype as {proto}"

        names = ["Space"] + sorted(set(self.tiles.values()))
        ids = {name: i for i, name in enumerate(names)}
        lines = [
            "meta:", "  format: 7", "  category: Grid", "  engineVersion: 291.0.0", '  forkId: ""', '  forkVersion: ""',
            "  time: " + datetime.datetime.now().strftime("%m/%d/%Y %H:%M:%S"), f"  entityCount: {len(self.things) + 1}",
            "maps: []", "grids:", "- 1", "orphans:", "- 1", "nullspace: []", "tilemap:",
        ]
        lines += [f"  {i}: {name}" for i, name in enumerate(names)]
        lines += ["entities:", '- proto: ""', "  entities:", "  - uid: 1", "    components:", "    - type: MetaData",
                  f"      name: {self.title}", "    - type: Transform", "      pos: 0,0", "      parent: invalid",
                  "    - type: MapGrid", "      chunks:"]

        chunks = sorted({(x // 16, y // 16) for x, y in self.tiles})
        for cx, cy in chunks:
            data = b"".join(struct.pack("<iBBB", ids.get(self.tiles.get((cx * 16 + x, cy * 16 + y), "Space")), 0, 0, 0)
                            for y in range(16) for x in range(16))
            lines += [f"        {cx},{cy}:", f"          ind: {cx},{cy}", "          tiles: " + base64.b64encode(data).decode(),
                      "          version: 7"]

        lines += ["    - type: Broadphase", "    - type: Physics", "      bodyStatus: InAir", "      fixedRotation: False",
                  "      bodyType: Dynamic", "    - type: Fixtures", "      fixtures: {}", "    - type: OccluderTree",
                  "    - type: Shuttle", "      dampingModifier: 0.25", "    - type: ImplicitRoof", "    - type: GridPathfinding",
                  "    - type: Gravity", "      gravityShakeSound: !type:SoundPathSpecifier", "        path: /Audio/Effects/alert.ogg",
                  "      enabled: True", "      inherent: True", "    - type: DecalGrid", "      chunkCollection:",
                  "        version: 2", "        nodes: []", "    - type: GridAtmosphere", "      version: 2", "      data:"]
        if self.air is None:
            lines += ["        tiles: {}", "        uniqueMixes: []"]
        else:
            # Every tile that isn't walled in solid holds the site's air: one bit a tile, in blocks of four by four.
            masks = {}
            for x, y in self.tiles:
                if (x, y) not in self.solid:
                    key = (x // 4, y // 4)
                    masks[key] = masks.get(key, 0) | 1 << ((x % 4) + (y % 4) * 4)
            lines += ["        tiles:"]
            for (ax, ay), mask in sorted(masks.items()):
                lines += [f"          {ax},{ay}:", f"            0: {mask}"]
            lines += ["        uniqueMixes:", "        - volume: 2500", f"          temperature: {self.air[1]}", "          moles:",
                      f"            Oxygen: {self.air[2]}", f"            Nitrogen: {self.air[3]}"]
        lines += ["        chunkSize: 4", "    - type: GasTileOverlay", "    - type: RadiationGridResistance",
                  "    - type: ExplosionAirtightGrid", "    - type: CleanupImmune", "    - type: WGCodaSiteGrid", f"      site: {self.site}"]
        if self.powered:
            lines += ["    - type: WGSelfPoweredGrid"]
        if self.air is not None:
            lines += ["    - type: WGFixedAtmosphere", f"      pressure: {self.air[0]}", f"      temperature: {self.air[1]}"]
        if self.guarded:
            lines += ["    - type: WGCodaHazardImmune", "    - type: ProtectedGrid", "      preventFloorRemoval: true",
                      "      preventFloorPlacement: true", "      preventRCDUse: true"]

        uid = 2
        for proto in sorted({thing[0] for thing in self.things}):
            lines += [f"- proto: {proto}", "  entities:"]
            for name, x, y, turn, extra in self.things:
                if name != proto:
                    continue
                lines += [f"  - uid: {uid}", "    components:", "    - type: Transform"]
                if turn:
                    lines += [f"      rot: {turn!r} rad"]
                lines += [f"      pos: {x + 0.5},{y + 0.5}", "      parent: 1"]
                lines += list(extra)
                uid += 1

        with open(os.path.join(OUT, self.name + ".yml"), "w", encoding="utf-8", newline="\n") as file:
            file.write("\n".join(lines) + "\n")
        print(f"wrote {self.name}.yml: {len(self.tiles)} tiles, {len(self.things)} entities")


def waiting_room():
    """A derelict clinic: a lobby of chairs under the board, a clerk behind the counter, consulting rooms nobody is
    called into, and the sealed room behind the office."""
    site = Site("waiting_room", "Derelict", "WGCodaSiteWaitingRoom", air=THIN, powered=True, guarded=True)
    dark, white = "FloorDark", "FloorWhiteMono"
    legend = {
        "#": Piece("Plating", "WallPlastitanium", solid=True),
        ".": Piece(dark), ",": Piece(white),
        "D": Piece("Plating", "AirlockGlassShuttle", dock=True),
        "d": Piece(dark, "Airlock"),
        "S": Piece(white, "SolidReinforcedSecretDoor"),
        "l": Piece(dark, "PoweredSmallLight", light=True), "L": Piece(white, "PoweredSmallLight", light=True),
        "c": Piece(dark, "Chair", turn=SOUTH), "C": Piece(white, "Chair", turn=SOUTH),
        "N": Piece(dark, "WGWaitingBoard"), "k": Piece(dark, "WGTicketDispenser"),
        "T": Piece(dark, "TableReinforced"), "R": Piece(white, "WGWaitingClerk"),
        "f": Piece(white, "filingCabinet"), "h": Piece(white, "ChairOfficeDark"),
        "b": Piece(white, "WGCodaBones"), "w": Piece(white, "Cobweb1"),
        "o": Piece(dark, "PottedPlantRandom"),
    }
    site.plan([
        "###############################",
        "#l....N....l..o#f,,,L,,#,,L,,,#",
        "#.cccccc.ccccc.#,,,,,,,#,CCCC,#",
        "D..............T,R,,,,,S,,,,,,#",
        "#.cccccc.ccccc.T,,,h,,,#,CCCC,#",
        "#....k.........#,,,,,,f#,,b,,w#",
        "#.cccccc.ccccc.####d####,,,,,,#",
        "#l.........l......l...o########",
        "####d#####d#####d######        ",
        "#,L,,,#,L,,,#,L,,,,,,,#        ",
        "#,C,,,#,C,,,#,C,,,,b,,#        ",
        "#,,,,,#,,,w,#,,,,,,,,,#        ",
        "#######################        ",
    ], legend)
    return site


def broadcast_tower():
    """A relay station: the mast in the middle of its control room, a bunk room and a generator room either side, and
    a dock at each end."""
    site = Site("broadcast_tower", "Relay station", "WGCodaSiteBroadcastTower", air=FULL, powered=True, guarded=True)
    floor = "FloorDark"
    legend = {
        "#": Piece("Plating", "WallPlastitanium", solid=True),
        "=": Piece("Plating", "ReinforcedWindow", solid=True),
        ".": Piece(floor),
        "D": Piece("Plating", "AirlockGlassShuttle", dock=True),
        "d": Piece(floor, "Airlock"),
        "l": Piece(floor, "PoweredSmallLight", light=True),
        "M": Piece(floor, "WGBroadcastTransmitter"), "x": Piece(floor, "WGBroadcastSwitch"),
        "O": Piece(floor, "WGTowerOperator"),
        "t": Piece(floor, "TableReinforced"), "C": Piece(floor, "ComputerBroken"),
        "b": Piece(floor, "Bed"), "h": Piece(floor, "ChairOfficeDark"),
        "g": Piece(floor, "GeneratorRTGDamaged"), "r": Piece(floor, "Rack"),
        "e": Piece(floor, "Bed", "BedsheetBrown"), "k": Piece(floor, "LockerWoodenGeneric"),
        "u": Piece(floor, "TableReinforced", "DrinkMugOne"), "m": Piece(floor, "Carpet"),
        "o": Piece(floor, "PottedPlantRandom"), "j": Piece(floor, "Stool"),
    }
    site.plan([
        "#########################",
        "#lk.e.#l....t....l#l.g..#",
        "#u.h..d....CtC....d..g..#",
        "#.mm.e#.....O.....#.....#",
        "#o....#...........#..r..#",
        "##d####.....M.....####d##",
        "D.....=.....x.....=.....D",
        "#l.j..=...........=....l#",
        "#########################",
    ], legend)
    return site


def last_anchor():
    """A stone chapel round a dying anchor, kept by one man for a long time: pews turned to the core, his cell on one
    side with its bed, stove, books and rug, his store on the other, and a porch with a bench and a dock."""
    site = Site("last_anchor", "The Last Anchor", "WGCodaSiteLastAnchor", air=FULL, guarded=True)
    stone, rough, wood = "WGCodaFloorStone", "WGCodaFloorRough", "WGCodaFloorWood"
    legend = {
        "#": Piece("Plating", "WGCodaStoneWall", solid=True),
        "=": Piece("Plating", "WGCodaStainedGlass", solid=True),
        ".": Piece(stone), ",": Piece(rough), ":": Piece(wood),
        "D": Piece("Plating", "AirlockGlassShuttle", dock=True),
        "d": Piece(stone, "WoodDoor"),
        "c": Piece(stone, "WGCodaCandleStand"), "B": Piece(wood, "WGCodaBrazier"),
        "A": Piece(stone, "WGLastAnchorCore"),
        "K": Piece(wood, "WGLastAnchorTender"),
        "p": Piece(stone, "WoodenBench"), "m": Piece(stone, "Carpet"),
        "l": Piece(wood, "WGCodaWallTorch", light=True),
        # The tender's cell.
        "e": Piece(wood, "Bed", "BedsheetBrown"), "t": Piece(wood, "TableWood", "CandleInfinite"),
        "u": Piece(wood, "TableWood", "DrinkMugOne"), "h": Piece(wood, "ChairWood"),
        "S": Piece(wood, "Bookshelf"), "F": Piece(wood, "Fireplace"), "w": Piece(wood, "Carpet"),
        "o": Piece(wood, "PottedPlantRandom"),
        # His store.
        "r": Piece(wood, "Rack"), "x": Piece(wood, "WoodenBarrel"), "y": Piece(wood, "CrateWood"),
        # The porch.
        "j": Piece(rough, "WoodenBench"), "O": Piece(rough, "PottedPlantRandom"),
    }
    site.plan([
        "           ###=====###           ",
        "         ###.........###         ",
        "        ##....c...c....##        ",
        " ########.......m.......######## ",
        " #eSl:F:#..pp...m...pp..#rrl:xx# ",
        " #t:www:#.......m.......#::::::# ",
        " #::wwwo#.......A.......#y::::B# ",
        " #K:www:d...............d::::::# ",
        " #S:::hu#..pp.......pp..#rr::yy# ",
        " ########....c.....c....######## ",
        "        ##.............##        ",
        "         ###.........###         ",
        "           ###=,,,=###           ",
        "             #=,,O=#             ",
        "             #=j,,=#             ",
        "             ##,,,##             ",
        "              ##D##              ",
    ], legend)
    return site


def inside(x, y, wide, high):
    return (x / wide) ** 2 + (y / high) ** 2 <= 1.0


def graveyard():
    """A field of grave rocks in rows either side of a lantern-lit path, with a roofless chapel at its head and the
    gravedigger's hut at its foot."""
    site = Site("graveyard", "Grave field", "WGCodaSiteGraveyard")
    sand = "FloorAsteroidSand"
    for x in range(-22, 23):
        for y in range(-17, 18):
            if inside(x, y, 22.4, 17.4):
                site.floor(x, y, sand)

    legend = {
        "#": Piece(sand, "WGCodaStoneWall", solid=True), ".": Piece(sand),
        "t": Piece(sand, "WGCodaTombstone"), "T": Piece(sand, "WGCodaTombstoneCracked"),
        "c": Piece(sand, "WGCodaCandleStand"), "b": Piece(sand, "WGCodaBones"),
        "G": Piece(sand, "WGGravedigger"), "s": Piece(sand, "Shovel"), "r": Piece(sand, "Rack"),
        "d": Piece(sand, "WoodDoor"), "B": Piece(sand, "WGCodaBrazier"),
    }
    # The chapel has lost its roof and its south wall: the field can see in.
    chapel = [
        "##.###.##",
        "#.t.B.T.#",
        "#.......#",
        "#c.....c#",
        "#.......#",
        "##.....##",
    ]
    hut = [
        "#####",
        "#s.r#",
        "#.G.#",
        "##d##",
    ]
    site.plan(chapel, legend, left=-4, bottom=10)
    site.plan(hut, legend, left=14, bottom=-9)
    taken = {(x, y) for x in range(-5, 6) for y in range(8, 17)} | {(x, y) for x in range(13, 20) for y in range(-11, -4)}

    # A path up the middle to the chapel, and one across, lanterns along both.
    path = {(x, y) for x in range(-1, 2) for y in range(-17, 10)} | {(x, y) for x in range(-22, 23) for y in range(-1, 2)}
    for y in range(-14, 9, 6):
        site.put("WGCodaLanternPost", -2, y)
        site.put("WGCodaLanternPost", 2, y)
    for x in (-18, -12, -6, 6, 12, 18):
        site.put("WGCodaLanternPost", x, 2)
    taken |= {(-2, y) for y in range(-14, 9, 6)} | {(2, y) for y in range(-14, 9, 6)} | {(x, 2) for x in (-18, -12, -6, 6, 12, 18)}

    # Grave rocks in rows three apart, a step between each, every one with the number of the name it will carry.
    spots = [(x, y) for y in range(15, -16, -3) for x in range(-21, 22, 2)
             if (x, y) in site.tiles and (x, y) not in taken and (x, y) not in path
             and all((x + dx, y + dy) in site.tiles for dx in (-1, 0, 1) for dy in (-1, 0, 1))]
    # Nearest the chapel first, so the first to die lie closest to it.
    spots.sort(key=lambda spot: (spot[0] ** 2 + (spot[1] - 9) ** 2, spot))
    for index, (x, y) in enumerate(spots):
        site.put("WGGraveRock", x, y, extra=("    - type: WGGraveRock", f"      index: {index}"))
    assert len(spots) >= 90, f"graveyard: only {len(spots)} graves"

    rng = random.Random(41)
    loose = [spot for spot in site.tiles if spot not in taken and spot not in path and spot not in set(spots)]
    for x, y in rng.sample(loose, 14):
        site.put(rng.choice(["WGCodaBones", "WGCodaTombstone", "WGCodaTombstoneCracked"]), x, y)
    return site


def orchard():
    """A lost rock grown through with flesh vines: a clearing round the root, lanes cut through the stone to it, the
    hanged along the lanes, and the gardener's shed at the end of one."""
    site = Site("orchard", "Lost rock", "WGCodaSiteOrchard")
    sand = "FloorAsteroidSand"
    rng = random.Random(97)
    for x in range(-24, 25):
        for y in range(-20, 21):
            if inside(x, y, 24.4, 20.4):
                site.floor(x, y, sand)

    # Open ground: the clearing, and four lanes that wander out from it to the edge.
    open_ground = {(x, y) for x in range(-8, 9) for y in range(-8, 9) if x * x + y * y <= 60}
    lanes = []
    for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
        x, y, lane = dx * 7, dy * 7, []
        while (x, y) in site.tiles:
            for wx in (-1, 0, 1):
                for wy in (-1, 0, 1):
                    open_ground.add((x + wx, y + wy))
            lane.append((x, y))
            x, y = x + dx, y + dy
            if rng.random() < 0.35:
                x, y = x + (dy and rng.choice((-1, 1))), y + (dx and rng.choice((-1, 1)))
        lanes.append(lane)

    legend = {
        "#": Piece(sand, "WGCodaStoneWall", solid=True), ".": Piece(sand),
        "G": Piece(sand, "WGOrchardGardener"), "r": Piece(sand, "Rack"), "s": Piece(sand, "Bucket"),
        "d": Piece(sand, "WoodDoor"), "c": Piece(sand, "WGCodaCandleStand"),
    }
    shed = [
        "#####",
        "#r.s#",
        "#.G.#",
        "#c..#",
        "##d##",
    ]
    site.plan(shed, legend, left=-17, bottom=8)
    shed_ground = {(x, y) for x in range(-18, -11) for y in range(4, 14)}
    # A way from the shed's door down to the west lane.
    for y in range(-1, 8):
        for x in (-16, -15, -14):
            open_ground.add((x, y))

    site.put("WGOrchardRoot", 0, 0)
    vines = [(0, 1), (1, 0), (0, -1), (-1, 0)]
    hanged = []
    for lane in lanes:
        for i, (x, y) in enumerate(lane):
            if i % 4 == 2 and (x * x + y * y) > 80:
                vines.append((x, y + 1))
                if i % 8 == 2:
                    hanged.append((x, y))
    for x, y in vines:
        if (x, y) in site.tiles and (x, y) not in shed_ground:
            site.put("WGOrchardVine", x, y)
    for x, y in hanged:
        if (x, y) in site.tiles and (x, y) not in shed_ground:
            site.put("WGOrchardHanged", x, y)
            site.put("WGCodaChains", x, y)
    assert len(hanged) >= 8, f"orchard: only {len(hanged)} hanged"

    vine_tiles = set(vines)
    for (x, y) in site.tiles:
        if (x, y) not in open_ground and (x, y) not in shed_ground and (x, y) not in vine_tiles:
            site.put("AsteroidRock", x, y)
    return site


# Fallowstone: the two pieces of the lost colony that are drawn for it (its other pieces are homes from the sector's
# worlds, set up as they are placed). Each is a slab of its ground, broken off along the back wall of a building, so
# that wall faces open space and takes the dock.

# Seats face south unturned.
FACE_NORTH, FACE_WEST = math.pi, 3 * math.pi / 2
COOL = ("101.3", "288.15", 22.193, 83.503)


def slab(site, wide, high, seed, tile, keep):
    """A ragged oval of ground, kept only where the colony didn't break."""
    rng = random.Random(seed)
    phases = [rng.uniform(0, math.tau) for _ in range(3)]
    for x in range(-int(wide) - 4, int(wide) + 5):
        for y in range(-int(high) - 4, int(high) + 5):
            angle = math.atan2(y, x)
            edge = 1 + 0.07 * math.sin(3 * angle + phases[0]) + 0.05 * math.sin(5 * angle + phases[1]) \
                + 0.03 * math.sin(9 * angle + phases[2])
            if keep(x, y) and inside(x, y, wide * edge, high * edge):
                site.floor(x, y, tile)


def path(site, spots, tile="FloorDirt"):
    for spot in spots:
        if spot in site.tiles:
            site.tiles[spot] = tile


def fallowstone(name):
    return Site("fallowstone_" + name, "Fallowstone", "WGCodaSiteFallowstone", air=COOL, powered=True, guarded=True)


def fallowstone_school():
    """The schoolhouse: desks in their rows, the register on the teacher's table, the bean rows in the yard."""
    site = fallowstone("school")
    slab(site, 13.4, 11.4, 31, "FloorGrass", lambda x, y: x <= 9)
    path(site, [(4, y) for y in range(-9, -4)] + [(x, -9) for x in range(-7, 5)])
    wood = "FloorWood"
    legend = {
        "#": Piece("Plating", "WallWood", solid=True), "=": Piece("Plating", "Window", solid=True),
        ".": Piece(wood), "d": Piece(wood, "WoodDoor"),
        "D": Piece("Plating", "AirlockGlassShuttle", dock=True),
        "l": Piece(wood, "PoweredSmallLight", light=True),
        "T": Piece(wood, "TableWood"), "c": Piece(wood, "ChairWood", turn=FACE_WEST),
        "E": Piece(wood, "TableWood", "WGLostWorldsScrapFallowstoneLesson"),
        "p": Piece(wood, "TableWood", "Paper"), "m": Piece(wood, "TableWood", "PlushieMoth"),
        "R": Piece(wood, "TableWood", "WGLostWorldsScrapFallowstoneRegister"), "P": Piece(wood, "TableWood", "Pen"),
        "h": Piece(wood, "ChairWood", turn=FACE_NORTH),
        "B": Piece(wood, "Bookshelf"), "k": Piece(wood, "LockerWoodenGeneric"),
        "b": Piece(wood, "TableWood", "WGAsfBlueprintSurveyArray"),
        "s": Piece(wood, "WGLostWorldsScrapSpawnerFallowstone"),
    }
    # The classroom, with the cloakroom on the broken side.
    site.plan([
        "##=#=#=#######",
        "#Bl.mcTc.l#kk#",
        "=.........#.l#",
        "#P..TcEc..#..#",
        "#R........d..D",
        "#h..pcTc..#..#",
        "=.........#s.#",
        "#Bl.Tcpc.l#.b#",
        "##=#=#=#d#####",
    ], legend, left=-4, bottom=-4)
    for x in (-3, -2, -1, 0):
        site.put("hydroponicsSoil", x, -7)
    site.put("Bucket", 1, -7)
    site.put("HydroponicsToolMiniHoe", -4, -7)
    site.put("WGCodaLanternPost", 6, -6)
    site.put("WGFallowstoneBeacon", -8, 1)
    site.put("WoodenBench", -6, -2)
    for spot in ((-9, 6), (-8, -5), (2, 8), (-3, 9), (7, 8)):
        site.put("FloraTree", *spot)
    return site


def fallowstone_landing():
    """The landing ground: an empty pad with a lamp at each corner, stores set out for a ship that never called, and
    the control hut where the colony's transponder still runs."""
    site = fallowstone("landing")
    slab(site, 16.4, 12.4, 47, "FloorDirt", lambda x, y: x <= 13)
    for x in range(-9, 8):
        for y in range(-6, 7):
            site.floor(x, y, "FloorConcrete")
    steel = "FloorSteel"
    legend = {
        "#": Piece("Plating", "WallSolid", solid=True), "=": Piece("Plating", "Window", solid=True),
        ".": Piece(steel), "d": Piece(steel, "Airlock"),
        "D": Piece("Plating", "AirlockGlassShuttle", dock=True),
        "l": Piece(steel, "PoweredSmallLight", light=True),
        "C": Piece(steel, "ComputerBroken"), "M": Piece(steel, "WGFallowstoneBeacon"),
        "t": Piece(steel, "TableReinforced", "WGLostWorldsScrapFallowstoneTransponder"),
        "m": Piece(steel, "TableReinforced", "DrinkMugOne"),
        "h": Piece(steel, "ChairOfficeDark", turn=FACE_NORTH),
        "b": Piece(steel, "TableReinforced", "WGAsfBlueprintSurveyArray"),
        "k": Piece(steel, "LockerWoodenGeneric"),
        "s": Piece(steel, "WGLostWorldsScrapSpawnerFallowstone"),
    }
    site.plan([
        "##=###",
        "=CtmM#",
        "#lh..#",
        "d....D",
        "#..s.#",
        "=lb.k#",
        "##=###",
    ], legend, left=8, bottom=-3)
    for spot in ((-9, -6), (-9, 6), (7, -6), (7, 6)):
        site.put("WGCodaLanternPost", *spot)
    for spot in ((-8, 4), (-7, 4), (-8, 3), (-5, 5)):
        site.put("CrateGenericSteel", *spot)
    site.put("WGLostWorldsScrapFallowstoneCharter", -6, 4)
    site.put("WoodenBench", 5, -5)
    for spot in ((-12, 8), (3, 10), (-13, -6), (9, -9), (10, 9)):
        site.put("FloraTree", *spot)
    return site



def main():
    known = set()
    for path in glob.glob(os.path.join(PROTOTYPES, "**", "*.yml"), recursive=True):
        with open(path, encoding="utf-8", errors="ignore") as file:
            known.update(re.findall(r"^  id: (\S+)", file.read(), re.M))

    builders = (waiting_room, broadcast_tower, last_anchor, graveyard, orchard,
                fallowstone_school, fallowstone_landing)
    # Named sites only, if any are named: a rewritten map changes its timestamp.
    wanted = sys.argv[1:]
    for build in builders:
        if not wanted or build.__name__ in wanted:
            build().write(known)


if __name__ == "__main__":
    main()
