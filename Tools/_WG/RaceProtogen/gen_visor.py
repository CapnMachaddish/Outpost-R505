#!/usr/bin/env python3
"""Writes the shapes of the Protogen visor editor to Resources/Prototypes/_WG/RaceProtogen/visor_shapes.yml.

The outlines are half widths from top to bottom. The glyphs are small pixel shapes, drawn here by formula or as the rows
below. The masks say which pixels are head in the front and right side view; they are read from the Protogen head sprite.
All of it is original to Wolfgate, but for the outline of the head.

    python Tools/_WG/RaceProtogen/gen_visor.py            # needs Pillow and the textures
    python Tools/_WG/RaceProtogen/gen_visor.py --check    # fails if the file is out of date
"""

import argparse
import pathlib
import sys

ROOT = pathlib.Path(__file__).resolve().parents[3]
HEAD = ROOT / "Resources/Textures/_Mono/Mobs/Species/Protogen/parts.rsi/head_m.png"
OUT = ROOT / "Resources/Prototypes/_WG/RaceProtogen/visor_shapes.yml"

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
}

ORDER = [
    ("Eye", ["Round", "Oval", "Tall", "Wide", "Square", "Diamond", "Ring", "Dot", "Line", "Upright", "ArcUp", "ArcDown",
             "Angled", "Sleepy", "Half", "Squint", "Cross", "Plus", "Heart", "Star", "Spiral"]),
    ("Mouth", ["Smile", "Frown", "Flat", "Open", "Grin", "Fangs", "Cat", "Wobble", "Zigzag", "Dots"]),
    ("Extra", ["Blush", "Drop", "Sparkle", "Bolt", "Exclaim", "Question", "Note", "Brow", "Chevron", "Bars", "Moon",
               "Doze", "Whiskers", "Signal", "Triangle"]),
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
    })
    for rows in made.values():
        assert len({len(row) for row in rows}) == 1 and "#" in "".join(rows)
    return made


def mask(image, facing):
    """The head in one facing, as 16 rows of 16 pixels that start 8 from the left."""
    left, top = facing % 2 * 32 + 8, facing // 2 * 32
    alpha = image.convert("RGBA").getchannel("A")
    return ["".join("#" if alpha.getpixel((left + x, top + y)) else "." for x in range(16)) for y in range(16)]


def number(value):
    return f"{value:g}"


def listed(values):
    return "[ " + ", ".join(number(value) for value in values) + " ]"


def rows_of(name, rows, indent="  "):
    return [f"{indent}{name}:"] + [f'{indent}- "{row}"' for row in rows]


def build(head):
    from PIL import Image

    with Image.open(head) as image:
        front, side = mask(image, 0), mask(image, 2)

    lines = ["# Written by Tools/_WG/RaceProtogen/gen_visor.py. Change the shapes there.", ""]
    lines += ["- type: wgVisorHead", "  id: WGVisorHeadProtogen"]
    lines += rows_of("front", front) + rows_of("side", side) + [""]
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
    parser.add_argument("--head", type=pathlib.Path, default=HEAD, help="the head sprite the masks are read from")
    args = parser.parse_args()

    text = build(args.head)
    if args.check:
        if OUT.read_text(encoding="utf-8") != text:
            sys.exit(f"{OUT} is out of date; run {pathlib.Path(__file__).name}")
        return

    OUT.write_text(text, encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
