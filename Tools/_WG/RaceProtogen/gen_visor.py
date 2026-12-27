#!/usr/bin/env python3
"""Writes the shapes of the visor editor to Resources/Prototypes/_WG/RaceProtogen/visor_shapes.yml.

The outlines are half widths from top to bottom. The glyphs are small pixel shapes, drawn here by formula or as the rows
below. The masks say which pixels are head in the front and right side view; they are read from the sprites of the heads
that have a visor or a screen. All of it is original to Wolfgate, but for the outlines of the heads. No other art is read.

    python Tools/_WG/RaceProtogen/gen_visor.py            # needs Pillow and the textures
    python Tools/_WG/RaceProtogen/gen_visor.py --check    # fails if the file is out of date
"""

import argparse
import pathlib
import sys

ROOT = pathlib.Path(__file__).resolve().parents[3]
TEXTURES = ROOT / "Resources/Textures"
OUT = ROOT / "Resources/Prototypes/_WG/RaceProtogen/visor_shapes.yml"

# The heads that can have a visor. Lengths are in half pixels of the body, from 8 pixels left of the sprite's edge and its top:
# "center" and "half" are where a visor of 100% is in front and half of how large, "side" is how far it runs back along the
# head, where its middle is and half of how high. "spread" is how far apart the parts of a face are there, 1 being as far as on
# the Protogen's. "margin" is how far it can stand out, and nothing is drawn under "rows".
CYBER = "_EinsteinEngines/Mobs/Species/Cybernetics"


def monitor(name, middle, *sprites):
    """An IPC's monitor. The glass of all of them is five pixels wide and high, and only its edge shows from the side."""
    return name, sprites, dict(center=(15, middle), half=(5, 5), side=(2, middle, 5), spread=(0.8, 0.85), margin=0, rows=(middle + 7) // 2)


def natural(name, sprite, middle=14, half=8, spread=1):
    """The head of a species that is flesh by nature, for its synthetic bodies: a band over the eyes and the mouth, as on a Synth.
    It is cut to the bare head, as snouts and ears differ from one character to the next. Male and female heads have the same
    outline, but for a pixel of the nose."""
    return name, [sprite], dict(center=(15, middle), half=(half, 4), side=(13, middle, 4), spread=(spread, 0.75), margin=0, rows=16, whole=True)


HEADS = [
    ("Protogen", ["_Mono/Mobs/Species/Protogen/parts.rsi/head_m"],
     dict(center=(15, 14), half=(7, 6), side=(14, 15, 7), spread=(1, 1), margin=1, rows=16)),
    ("Synth", ["_HL/Mobs/Species/Synth/parts.rsi/head", "_HL/Mobs/Customization/Synth/snout.rsi/nose",
               "_HL/Mobs/Customization/Synth/snout.rsi/chin"],
     dict(center=(15, 14), half=(8, 4), side=(13, 14, 4), spread=(1, 0.75), margin=0, rows=16)),
    monitor("Ipc", 15, "_EinsteinEngines/Mobs/Species/IPC/parts.rsi/head_m"),
    monitor("Bishop", 15, f"{CYBER}/bishop/bishop_monitor.rsi/head", f"{CYBER}/bishop/bishop_monitor.rsi/head-2"),
    monitor("Hesphiastos", 15, f"{CYBER}/hesphiastos/hesphiastos_monitor.rsi/head-1",
            f"{CYBER}/hesphiastos/hesphiastos_monitor.rsi/head-2"),
    monitor("Morpheus", 15, f"{CYBER}/morpheus/morpheus_main.rsi/head"),
    monitor("Shellguard", 13, f"{CYBER}/shellguard/shellguard_monitor.rsi/head-1",
            f"{CYBER}/shellguard/shellguard_monitor.rsi/head-2"),
    monitor("Wardtakahashi", 15, f"{CYBER}/wardtakahashi/wardtakahashi_monitor.rsi/head"),
    monitor("Xion", 13, f"{CYBER}/xion/xion_monitor.rsi/head-1", f"{CYBER}/xion/xion_monitor.rsi/head-2"),
    # Dwarves, Felinids and Oni have the head of a Human.
    natural("Human", "Mobs/Species/Human/parts.rsi/head_m"),
    natural("Arachnid", "Mobs/Species/Arachnid/parts.rsi/head_m"),
    natural("Avali", "_Starlight/Mobs/Species/Avali/parts.rsi/head_m"),
    natural("Canine", "_WG/Species/Mobs/Species/Canine/parts.rsi/head_m"),
    natural("Chitinid", "_DV/Mobs/Species/Chitinid/parts.rsi/head_m", middle=16),
    natural("Diona", "Mobs/Species/Diona/parts.rsi/head_m"),
    natural("Felionoid", "_Starlight/Mobs/Species/Felionoid/parts.rsi/head"),
    natural("Feroxi", "_DV/Mobs/Species/Feroxi/parts.rsi/head_m"),
    natural("Goblin", "_NF/Mobs/Species/Goblin/parts.rsi/head_m"),
    natural("Harpy", "_DV/Mobs/Species/Harpy/parts.rsi/head_m"),
    natural("Moth", "Mobs/Species/Moth/parts.rsi/head_m"),
    natural("Moyo", "_WG/Moyo/Mobs/Species/moyo_parts.rsi/head_m"),
    natural("Reptilian", "Mobs/Species/Reptilian/parts.rsi/head_m"),
    natural("Resomi", "_Moffstation/Mobs/Species/Resomi/parts.rsi/head_m", middle=22),
    natural("Rodentia", "_DV/Mobs/Species/Rodentia/parts.rsi/head_m"),
    natural("Shadekin", "_Starlight/Mobs/Species/Shadekin/parts.rsi/head_m"),
    natural("Skrell", "_RMC14/Mobs/Skrells/parts.rsi/head_m"),
    natural("Slime", "Mobs/Species/Slime/parts.rsi/head_m"),
    natural("Tajaran", "_Goobstation/Mobs/Species/Tajaran/parts.rsi/head_m"),
    natural("Thaven", "_Impstation/Mobs/Species/Thaven/parts.rsi/head", middle=10, half=6, spread=0.8),
    natural("Vox", "Mobs/Species/Vox/parts.rsi/head", middle=12),
    natural("Vulpkanin", "_WG/Species/Mobs/Species/Vulpkanin/parts.rsi/head_m"),
]

# Half widths of the visor from top to bottom, and of a gap in the middle.
OUTLINES = [
    ("Classic", [0.45, 0.8, 1, 1, 0.8, 0.5], None),
    ("Oval", [0.4, 0.72, 0.92, 1, 1, 0.92, 0.72, 0.4], None),
    ("Block", [0.9, 1, 1, 1, 1, 0.9], None),
    ("Wedge", [1, 1, 0.9, 0.65, 0.4, 0.2], None),
    ("Crest", [0.2, 0.45, 0.7, 0.9, 1, 1], None),
    ("Goggles", [0.75, 1, 1, 1, 0.75], [0.4, 0.14, 0.14, 0.14, 0.4]),
    ("Slit", [0, 0, 0.9, 1, 1, 0.9, 0, 0], None),
    ("Hourglass", [1, 0.95, 0.75, 0.75, 0.95, 1], None),
    ("Fork", [0.8, 1, 1, 1, 0.95, 0.8], [0, 0, 0, 0, 0.2, 0.4]),
    ("Brow", [0.6, 0.9, 1, 1, 0, 0], None),
    ("Tube", [0.8, 1, 1, 1, 1, 1, 1, 0.8], None),
    ("Letterbox", [0, 1, 1, 1, 1, 0], None),
]

# Glyphs as rows. Those drawn by formula are added below.
ROWS = {
    "ArcUp": [".###.", "#...#"],
    "ArcDown": ["#...#", ".###."],
    "Smile": ["#......#", ".######."],
    "Frown": [".######.", "#......#"],
    "Spiral": ["#####", "#...#", "#.#.#", "#.###", "#...."],
    "Angled": ["##...", "####.", "#####", ".####"],
    "Sleepy": ["#####", ".###."],
    "Squint": ["#..", ".#.", "..#", ".#.", "#.."],
    "Cross": ["#...#", ".#.#.", "..#..", ".#.#.", "#...#"],
    "Plus": [".#.", "###", ".#."],
    "Heart": [".#.#.", "#####", "#####", ".###.", "..#.."],
    "Star": ["..#..", ".###.", "#####", ".###.", "#...#"],
    "Sparkle": ["..#..", "..#..", "#####", "..#..", "..#.."],
    "Drop": [".#.", ".#.", "###", "###", ".#."],
    "Bolt": ["..##", ".##.", "####", ".##.", "##.."],
    "Exclaim": ["#", "#", "#", ".", "#"],
    "Question": ["##.", "..#", ".#.", "...", ".#."],
    "Note": [".###", ".#.#", ".#..", "##..", "##.."],
    "Cat": ["#..#..#", ".##.##."],
    "Fangs": ["#######", ".#...#."],
    "Grin": ["#######", "#.#.#.#", ".#####."],
    "Wobble": [".##...##", "#..###.."],
    "Zigzag": ["#...#...#", ".#.#.#.#.", "..#...#.."],
    "Dots": ["#.#.#"],
    "Blush": [".#.#", "#.#."],
    "Brow": ["##..", ".###"],
    "Chevron": ["#....", "##...", ".###.", "##...", "#...."],
    "Bars": ["#.#.#", "#.#.#", "#.#.#"],
    "Moon": [".##.", "##..", "#...", "##..", ".##."],
    "Doze": ["####", "..#.", ".#..", "####"],
    "Whiskers": ["###", "...", "###"],
    "Signal": ["....#", "..#.#", "#.#.#"],
    "Prompt": ["#.....", ".#....", "..#...", ".#....", "#..###"],
    "Hourglass": ["#####", ".###.", "..#..", ".#.#.", "#####"],
    "Battery": ["#######.", "#.....##", "##....##", "##....##", "#######."],
    "Power": ["..#..", "#.#.#", "#.#.#", "#...#", ".###."],
    "Trace": ["..#.....", "..#.....", "##.#.###", "...#....", "...#...."],
    "Static": ["#.##.#", ".#..#.", "##.#.#", "..#.#.", "#.#..#"],
}

ORDER = [
    ("Eye", ["Round", "Oval", "Tall", "Wide", "Square", "Diamond", "Ring", "Dot", "Line", "Upright", "ArcUp", "ArcDown",
             "Angled", "Sleepy", "Half", "Squint", "Cross", "Plus", "Heart", "Star", "Spiral"]),
    ("Mouth", ["Smile", "Frown", "Flat", "Open", "Grin", "Fangs", "Cat", "Wobble", "Zigzag", "Dots"]),
    ("Extra", ["Blush", "Drop", "Sparkle", "Bolt", "Exclaim", "Question", "Note", "Brow", "Chevron", "Bars", "Moon",
               "Doze", "Whiskers", "Signal", "Triangle", "Prompt", "Cursor", "Hourglass", "Battery", "Power", "Trace",
               "Static"]),
]


def plot(width, height, inside):
    """Rows of a shape whose pixels satisfy inside(x, y), with both from -1 to 1."""
    return [
        "".join("#" if inside((2 * x + 1) / width - 1, (2 * y + 1) / height - 1) else "." for x in range(width))
        for y in range(height)
    ]


def ellipse(width, height):
    return plot(width, height, lambda x, y: x * x + y * y <= 1.05)


def glyphs():
    made = dict(ROWS)
    made.update({
        "Round": ellipse(4, 4),
        "Oval": ellipse(3, 4),
        "Tall": ellipse(3, 6),
        "Wide": ellipse(5, 3),
        "Square": plot(4, 4, lambda x, y: True),
        "Diamond": plot(5, 5, lambda x, y: abs(x) + abs(y) <= 1),
        "Ring": plot(5, 5, lambda x, y: 0.45 <= x * x + y * y <= 1.05),
        "Dot": plot(2, 2, lambda x, y: True),
        "Line": plot(4, 1, lambda x, y: True),
        "Upright": plot(1, 4, lambda x, y: True),
        "Half": plot(5, 3, lambda x, y: x * x + ((y + 1) / 2) ** 2 <= 1),
        "Flat": plot(6, 1, lambda x, y: True),
        "Open": ellipse(4, 3),
        "Triangle": plot(5, 3, lambda x, y: abs(x) <= (y + 1.3) / 2),
        "Cursor": plot(3, 5, lambda x, y: True),
    })
    for rows in made.values():
        assert len({len(row) for row in rows}) == 1 and "#" in "".join(rows)
    return made


def mask(sheets, facing, count):
    """The head in one facing, as 16 rows of 16 pixels that start 8 from the left, of which the first count are used."""
    left, top = facing % 2 * 32 + 8, facing // 2 * 32
    return [
        "".join("#" if y < count and any(sheet.getpixel((left + x, top + y)) for sheet in sheets) else "." for x in range(16))
        for y in range(16)
    ]


def whole(rows):
    """The largest piece of a head, without the hairs and twigs that stick out of it on their own."""
    left = {(x, y) for y, row in enumerate(rows) for x, pixel in enumerate(row) if pixel == "#"}
    best = set()
    while left:
        piece, edge = set(), [left.pop()]
        while edge:
            x, y = edge.pop()
            piece.add((x, y))
            for near in ((x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1)):
                if near in left:
                    left.remove(near)
                    edge.append(near)
        best = max(best, piece, key=len)
    return ["".join("#" if (x, y) in best else "." for x in range(16)) for y in range(16)]


def number(value):
    return f"{value:g}"


def listed(values):
    return "[ " + ", ".join(number(value) for value in values) + " ]"


def rows_of(name, rows, indent="  "):
    return [f"{indent}{name}:"] + [f'{indent}- "{row}"' for row in rows]


def alphas(textures, sprites):
    from PIL import Image

    sheets = []
    for sprite in sprites:
        with Image.open(textures / f"{sprite}.png") as image:
            sheets.append(image.convert("RGBA").getchannel("A"))
    return sheets


def build(textures):
    lines = ["# Written by Tools/_WG/RaceProtogen/gen_visor.py. Change the shapes there.", ""]
    for name, sprites, place in HEADS:
        sheets = alphas(textures, sprites)
        length, middle, half = place["side"]
        lines += ["- type: wgVisorHead", f"  id: WGVisorHead{name}"]
        lines += [f"  {key}: {place[key][0]}, {place[key][1]}" for key in ("center", "half", "spread")]
        lines += [f"  sideMiddle: {middle}", f"  sideHalf: {half}", f"  sideLength: {length}", f"  margin: {place['margin']}"]
        for key, facing in (("front", 0), ("side", 2)):
            rows = mask(sheets, facing, place["rows"])
            lines += rows_of(key, whole(rows) if place.get("whole") else rows)
        lines += [""]
    for name, rows, gap in OUTLINES:
        lines += ["- type: wgVisorOutline", f"  id: WGVisorOutline{name}", f"  name: wg-visor-outline-{name.lower()}",
                  f"  order: {[outline[0] for outline in OUTLINES].index(name)}", f"  rows: {listed(rows)}"]
        lines += [f"  gap: {listed(gap)}"] if gap else []
        lines += [""]

    made = glyphs()
    order = 0
    for group, names in ORDER:
        for name in names:
            lines += ["- type: wgVisorGlyph", f"  id: WGVisorGlyph{name}", f"  name: wg-visor-glyph-{name.lower()}",
                      f"  group: {group}", f"  order: {order}"] + rows_of("rows", made.pop(name)) + [""]
            order += 1
    assert not made, f"no place for {sorted(made)}"
    return "\n".join(lines).rstrip("\n") + "\n"


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--check", action="store_true", help="only say whether the file is up to date")
    parser.add_argument("--textures", type=pathlib.Path, default=TEXTURES, help="the folder the head sprites are read from")
    args = parser.parse_args()

    text = build(args.textures)
    if args.check:
        if OUT.read_text(encoding="utf-8") != text:
            sys.exit(f"{OUT} is out of date; run {pathlib.Path(__file__).name}")
        return

    OUT.write_text(text, encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
