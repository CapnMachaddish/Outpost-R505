"""Draws the Field of Dreams' own art.

- hex.rsi:    the raised hexagonal blocks: five tops, and one piece for each side that can show (the two lower ones
              carry the block's front face).
- ground.rsi: flat hexagons that lie on the floor: outlines, a brick patch, a ring of stones.
- Tiles/floor.png: the floor, 24 tiles that together draw one repeat of the honeycomb.
- trees.rsi, plants.rsi: the game's own trees, bushes, grass and flowers, redrawn in the Field's colours.

Everything is drawn in the colours field.swsl is fed, not the ones it shows: the shader maps brightness onto its two
teals and white, and leaves pink and blue alone.
Run from the repository root:  python Tools/_WG/FieldOfDreams/art.py
"""

import json
import math
import os

from PIL import Image

TEXTURES = os.path.join("Resources", "Textures")
OUT = os.path.join(TEXTURES, "_WG", "FieldOfDreams")
FLORA = os.path.join(TEXTURES, "Objects", "Decoration", "Flora")
DECALS = os.path.join(TEXTURES, "Decals", "Flora")
LICENSE = "CC-BY-SA-3.0"
TGSTATION = "tgstation (https://github.com/tgstation/tgstation)"

# What the shader shows as its deep teal, its lighter teal, the paler one of a block's top, a soft mint and white.
ABYSS = (4, 30, 32)
TEAL = (22, 88, 85)
TOP = (56, 134, 126)
SOFT = (110, 190, 178)
PALE = (236, 255, 248)
# The floor is lit by the map and by the stands of trees, where everything else is drawn unlit, so it is drawn darker
# than it is meant to look: evenly lit it sits between the two teals.
FLOOR = (16, 70, 68)
FLOOR_CHECK = (14, 64, 62)
FLOOR_SEAM = (26, 92, 88)
# What it leaves alone.
PINK_SHADE = (150, 52, 150)
PINK = (236, 104, 226)
PINK_LIGHT = (255, 150, 244)
BLUE_SHADE = (12, 70, 190)
BLUE = (40, 128, 240)
BLUE_LIGHT = (120, 190, 255)

PINKS = (PINK_SHADE, PINK, PINK_LIGHT)
BLUES = (BLUE_SHADE, BLUE, BLUE_LIGHT)
PALES = (SOFT, PALE, PALE)
BLOSSOM = (SOFT, PALE, PINK)
MOSS = ((40, 118, 112), (64, 142, 134), SOFT)
FERNS = ((64, 142, 134), SOFT, PALE)

# A cell is a hexagon 128 pixels across and 128 up with its points at top and bottom: four tiles by four, its slanted
# sides two across for one up. A raised one shows a front face RISE pixels high under its two lower sides.
WIDE = 128
HIGH = 128
RISE = 24


def top_of(x):
    """The topmost row of the hexagon in a column."""
    return 32 - (min(x, WIDE - 1 - x) + 1) // 2


def bottom_of(x):
    """The lowest row of the hexagon in a column."""
    return 95 + (min(x, WIDE - 1 - x) + 1) // 2


def inside(x, y, inset=0):
    """Whether a pixel is in the hexagon, or in one drawn that many pixels inside it."""
    if x < inset or x > WIDE - 1 - inset:
        return False
    lift = round(inset * 1.118)
    return top_of(x) + lift <= y <= bottom_of(x) - lift


def rim(x, y, inset, thick=1):
    return inside(x, y, inset) and not inside(x, y, inset + thick)


def noise(*values):
    """The same scatter every run."""
    h = 2166136261
    for value in values:
        h = ((h ^ (value & 0xffffffff)) * 16777619) & 0xffffffff
    h ^= h >> 13
    h = (h * 0x5bd1e995) & 0xffffffff
    return h ^ (h >> 15)


def save_rsi(name, size, states, copyright):
    folder = os.path.join(OUT, name)
    os.makedirs(folder, exist_ok=True)
    for old in os.listdir(folder):
        if old.endswith(".png"):
            os.remove(os.path.join(folder, old))
    for state, image in states.items():
        image.save(os.path.join(folder, state + ".png"))
    meta = {
        "version": 1,
        "license": LICENSE,
        "copyright": copyright,
        "size": {"x": size[0], "y": size[1]},
        "states": [{"name": state} for state in states],
    }
    with open(os.path.join(folder, "meta.json"), "w", encoding="utf-8", newline="\n") as file:
        json.dump(meta, file, indent=2)
        file.write("\n")
    print(f"{name}: {len(states)} states")


# The raised blocks.

def hex_top(kind):
    image = Image.new("RGBA", (WIDE, HIGH + RISE))
    px = image.load()
    for x in range(WIDE):
        for y in range(HIGH):
            if not inside(x, y):
                continue
            # The fine check the whole Field is drawn in.
            colour = TOP if (x + y) % 2 else (50, 126, 119)
            if kind == "ring":
                if rim(x, y, 12):
                    colour = PALE
                elif rim(x, y, 22):
                    colour = SOFT
            elif kind == "glass":
                if rim(x, y, 9):
                    colour = PALE
                elif inside(x, y, 10):
                    # Three panes, and the light lying across each of them.
                    if x in (43, 44, 83, 84):
                        colour = PALE
                    elif (x + y) % 22 < 3:
                        colour = SOFT
                    elif (x + y) % 22 in (6, 7):
                        colour = (64, 142, 134)
            elif kind == "brick":
                if inside(x, y, 10):
                    row = (y - 10) // 6
                    along = (x + (6 if row % 2 else 0)) % 14
                    ragged = not inside(x, y, 16) and noise(x // 14, row, 5) % 3 == 0
                    if (y - 10) % 6 < 4 and along < 11 and not ragged:
                        colour = PALE if noise((x + (6 if row % 2 else 0)) // 14, row) % 5 else SOFT
            elif kind == "vent":
                if rim(x, y, 11):
                    colour = SOFT
                elif inside(x, y, 14) and (y % 7) < 2:
                    colour = ABYSS
            px[x, y] = colour + (255,)
    return image


def hex_edge(side):
    """The line along one side, and under the two lower sides the face of the block."""
    image = Image.new("RGBA", (WIDE, HIGH + RISE))
    px = image.load()
    columns = range(0, 64) if side in ("nw", "sw") else range(64, WIDE)
    if side in ("nw", "ne"):
        for x in columns:
            px[x, top_of(x)] = px[x, top_of(x) + 1] = PALE + (255,)
    elif side in ("w", "e"):
        for x in ((0, 1) if side == "w" else (WIDE - 2, WIDE - 1)):
            for y in range(top_of(x), bottom_of(x) + 1):
                px[x, y] = PALE + (255,)
    else:
        for x in columns:
            foot = bottom_of(x)
            px[x, foot] = px[x, foot - 1] = PALE + (255,)
            for down in range(1, RISE + 1):
                if side == "sw":
                    # The side the light is on: white, with a ledge near its foot.
                    colour = TEAL if down in (RISE - 7, RISE - 6) else PALE
                else:
                    # The side it isn't: banded dark, and closed with a line at its foot and at each fold.
                    colour = TEAL if (down // 3) % 2 == 0 else ABYSS
                    if down > RISE - 2 or x < 66 or x > WIDE - 3:
                        colour = PALE
                px[x, foot + down] = colour + (255,)
    return image


def hex_states():
    states = {"top-" + kind: hex_top(kind) for kind in ("plain", "ring", "glass", "brick", "vent")}
    for side in ("ne", "e", "se", "sw", "w", "nw"):
        states["edge-" + side] = hex_edge(side)
    return states


# What lies flat on the floor.

def ground(kind):
    image = Image.new("RGBA", (WIDE, HIGH))
    px = image.load()
    for x in range(WIDE):
        for y in range(HIGH):
            colour = None
            if kind == "outline":
                if rim(x, y, 7):
                    colour = SOFT
            elif kind == "inset":
                if rim(x, y, 7):
                    colour = SOFT
                elif rim(x, y, 15):
                    colour = PALE if (x // 3 + y // 3) % 2 else None
            elif kind == "bricks":
                if inside(x, y, 14):
                    row = (y - 14) // 6
                    shift = 6 if row % 2 else 0
                    brick = (x + shift) // 14
                    ragged = not inside(x, y, 26) and noise(brick, row, 9) % 5 < 3
                    if (y - 14) % 6 < 4 and (x + shift) % 14 < 11 and not ragged:
                        colour = PALE if noise(brick, row, 3) % 6 else SOFT
            elif kind == "stones":
                # A ring of standing stones, seen from above.
                for stone in range(7):
                    angle = stone * math.tau / 7 + 0.3
                    sx, sy = 64 + 34 * math.cos(angle), 64 + 26 * math.sin(angle)
                    if abs(x - sx) <= 3 and abs(y - sy) <= 2:
                        colour = PALE
                    elif abs(x - sx) <= 4 and 2 < y - sy <= 4:
                        colour = SOFT
            if colour is not None:
                px[x, y] = colour + (255,)
    return image


# The floor: one repeat of the honeycomb, four tiles by six, cut into its tiles.

def cell_at(x, y):
    """The cell a point is in, in tiles: WGFieldOfDreamsSystem.CellAt."""
    row = math.floor(y / 3)
    for r in (row, row - 1):
        shift = 2 if r % 2 else 0
        c = math.floor((x - shift) / 4)
        dx, dy = x - (4 * c + 2 + shift), y - (3 * r + 2)
        if abs(dy) <= 2 - abs(dx) / 2:
            return c, r
    return c, r


def floor_tiles():
    strip = Image.new("RGBA", (32 * 24, 32))
    px = strip.load()
    for ty in range(6):
        for tx in range(4):
            variant = tx + 4 * ty
            for i in range(32):
                for j in range(32):
                    # World pixels, y up; the picture's rows run down.
                    wx, wy = tx * 32 + i, ty * 32 + 31 - j
                    here = cell_at((wx + 0.5) / 32, (wy + 0.5) / 32)
                    seam = here != cell_at((wx + 1.5) / 32, (wy + 0.5) / 32) or here != cell_at((wx + 0.5) / 32, (wy + 1.5) / 32)
                    colour = FLOOR_SEAM if seam else (FLOOR if (wx + wy) % 2 else FLOOR_CHECK)
                    px[variant * 32 + i, j] = colour + (255,)
    folder = os.path.join(OUT, "Tiles")
    os.makedirs(folder, exist_ok=True)
    strip.save(os.path.join(folder, "floor.png"))
    with open(os.path.join(folder, "attributions.yml"), "w", encoding="utf-8", newline="\n") as file:
        file.write('- files: ["floor.png"]\n')
        file.write(f'  license: "{LICENSE}"\n')
        file.write('  copyright: "Drawn for Wolfgate by Tools/_WG/FieldOfDreams/art.py."\n')
        file.write('  source: "https://github.com/VanguardControl/Wolfgate"\n')
    print("Tiles/floor.png: 24 variants")


# The game's own plants, redrawn.

def greenish(r, g, b):
    return g >= r - 4 and g > b + 6


def redraw(path, leaf, ramp, bark=PALES, size=None):
    """
    Redraws a sprite in a few flat tones: its leaves (whatever the test picks out, or everything) in the ramp from
    dark to light, the rest as pale wood. Its soft ground shadow is left behind.
    """
    source = Image.open(path).convert("RGBA")
    if size is not None:
        source = source.crop((0, 0, size[0], size[1]))
    src = source.load()
    width, height = source.size
    light, leaves = {}, {}
    for x in range(width):
        for y in range(height):
            r, g, b, a = src[x, y]
            if a < 200:
                continue
            light[x, y] = 0.299 * r + 0.587 * g + 0.114 * b
            leaves[x, y] = leaf is None or leaf(r, g, b)

    # Smoothed a little, so the tones fall in patches and not in speckle.
    smooth = {}
    for (x, y), value in light.items():
        near = [light[x + dx, y + dy] for dx in (-1, 0, 1) for dy in (-1, 0, 1)
                if (x + dx, y + dy) in light and leaves[x + dx, y + dy] == leaves[x, y]]
        smooth[x, y] = (value + sum(near)) / (len(near) + 1)

    out = Image.new("RGBA", source.size)
    px = out.load()
    for part, tones in ((True, ramp), (False, bark)):
        values = sorted(smooth[p] for p in smooth if leaves[p] == part)
        if not values:
            continue
        low, high = values[int(len(values) * 0.42)], values[int(len(values) * 0.86)]
        for p, value in smooth.items():
            if leaves[p] == part:
                px[p] = (tones[0] if value < low else tones[1] if value < high or high <= low else tones[2]) + (255,)
    return out


def stand(image, size=(128, 160), foot=150):
    """Sets a tree on the common canvas, the foot of its trunk at the middle, a little above the bottom."""
    box = image.getbbox()
    px = image.load()
    lowest = [x for x in range(box[0], box[2]) for y in range(max(box[1], box[3] - 6), box[3]) if px[x, y][3]]
    middle = sum(lowest) // len(lowest)
    canvas = Image.new("RGBA", size)
    canvas.alpha_composite(image.crop(box), (max(0, min(size[0] - (box[2] - box[0]), size[0] // 2 - (middle - box[0]))),
                                             max(0, foot - (box[3] - box[1]))))
    return canvas


def tree_states():
    def tree(folder, state, leaf, ramp, bark=PALES):
        return stand(redraw(os.path.join(FLORA, folder + ".rsi", state + ".png"), leaf, ramp, bark))

    states = {}
    for i in range(1, 7):
        states[f"pink{i}"] = tree("flora_trees", f"tree0{i}", greenish, PINKS)
    for i, source in enumerate((1, 3, 5), 1):
        states[f"great{i}"] = tree("flora_treeslarge", f"treelarge0{source}", greenish, PINKS)
    for i in range(1, 4):
        states[f"spire{i}"] = tree("flora_treesconifer", f"treeconifer0{i}", None, PINKS)
    for i in range(1, 3):
        states[f"willow{i}"] = tree("flora_treeslight", f"tree0{i}", lambda r, g, b: b > r + 25, BLUES)
    for i, source in enumerate((1, 3, 6), 1):
        states[f"pale{i}"] = tree("flora_shadow_trees", f"tree0{source}", lambda r, g, b: b > g + 12, BLOSSOM)
    for i in range(1, 4):
        states[f"bare{i}"] = tree("flora_treessnow", f"treesnow0{i}", None, PALES)
    for i, source in enumerate((3, 4, 5, 6), 1):
        states[f"sapling{i}"] = tree("flora_treeslight", f"tree0{source}", lambda r, g, b: b > r + 25, BLUES)
    return states


def tuft(seed):
    """A few blades, as the Field draws its grass."""
    image = Image.new("RGBA", (32, 32))
    px = image.load()
    blades = 2 + noise(seed, 1) % 3
    for blade in range(blades):
        root = 16 + (blade - blades // 2) * 2
        lean = (blade - (blades - 1) / 2) * (0.5 + noise(seed, blade, 2) % 3 * 0.15)
        tall = 6 + noise(seed, blade, 3) % 6
        for step in range(tall):
            x, y = int(round(root + lean * step)), 24 - step
            if 0 <= x < 32:
                px[x, y] = (PALE if step > 1 else SOFT) + (255,)
    return image


def plant_states():
    def decal(folder, state, leaf, ramp, bark=PALES):
        return redraw(os.path.join(DECALS, folder + ".rsi", state + ".png"), leaf, ramp, bark, (32, 32))

    states = {}
    for i, source in enumerate(["grassa1", "grassa3", "grassa5", "grassb1", "grassb3", "grassb5"], 1):
        states[f"moss{i}"] = decal("flora_grass", source, None, MOSS)
    for i, source in enumerate(["grassc1", "grassc3", "grassd1", "grassd2", "grassd3", "grasse1", "grasse2", "grasse3"], 1):
        states[f"reed{i}"] = decal("flora_grass", source, None, PALES)
    for i, source in enumerate(["busha1", "busha2", "busha3", "bushf1", "bushf2", "bushf3", "bushc1", "bushc2"], 1):
        states[f"fern{i}"] = decal("flora_bushes", source, None, FERNS)
    for i, source in enumerate(["bushd1", "bushd2", "bushd3", "bushg1", "bushg2", "bushg3", "bushi1", "bushi2", "bushi3"], 1):
        states[f"bluebush{i}"] = decal("flora_bushes", source, None, BLUES)
    for i, source in enumerate(["bushb1", "bushb2", "bushe1", "bushe2", "bushe3", "bushh1", "bushh2", "bushj1", "bushj2"], 1):
        states[f"pinkbush{i}"] = decal("flora_bushes", source, None, PINKS)
    flowers = ["flowersy1", "flowersy2", "flowersy3", "flowersy4", "flowersbr1", "flowersbr2", "flowersbr3",
               "flowerspv1", "flowerspv2", "flowerspv3"]
    for i, source in enumerate(flowers, 1):
        bloom = (PINKS, BLUES, (PALE, PALE, PALE))[i % 3]
        # Stems and leaves are what is green; the rest is the flower.
        states[f"flower{i}"] = decal("flora_flowers", source, lambda r, g, b: not greenish(r, g, b), bloom, (SOFT, SOFT, SOFT))
    for i in range(1, 9):
        states[f"tuft{i}"] = tuft(i)
    return states


def main():
    save_rsi("hex.rsi", (WIDE, HIGH + RISE), hex_states(), "Drawn for Wolfgate by Tools/_WG/FieldOfDreams/art.py.")
    save_rsi("ground.rsi", (WIDE, HIGH), {kind: ground(kind) for kind in ("outline", "inset", "bricks", "stones")},
             "Drawn for Wolfgate by Tools/_WG/FieldOfDreams/art.py.")
    floor_tiles()
    save_rsi("trees.rsi", (128, 160), tree_states(),
             "Redrawn for Wolfgate by Tools/_WG/FieldOfDreams/art.py from Objects/Decoration/Flora: flora_trees, flora_treeslarge, "
             f"flora_treesconifer and flora_treessnow, taken from {TGSTATION}; flora_treeslight, created by TheShuEd for Space "
             f"Station 14; flora_shadow_trees, taken from {TGSTATION} and recoloured by TheShuEd.")
    save_rsi("plants.rsi", (32, 32), plant_states(),
             "Redrawn for Wolfgate by Tools/_WG/FieldOfDreams/art.py from Decals/Flora (flora_grass, flora_bushes, flora_flowers), "
             f"taken from {TGSTATION}; the tufts drawn by the same script.")


if __name__ == "__main__":
    main()
