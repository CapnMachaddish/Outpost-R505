"""Draws the signs over and under an Oni: a breath's flame, a kata's dots and the ripples someone sits in.

    python Tools/_WG/RaceOni/signs.py

Writes Resources/Textures/_WG/RaceOni/signs.rsi. Everything is drawn here, pixel by pixel.
"""
import json
import math
from pathlib import Path

from PIL import Image

OUT = Path(__file__).resolve().parents[3] / "Resources/Textures/_WG/RaceOni/signs.rsi"
SIZE = 32
FRAMES = 4

# A small flame, one letter a pixel: outer, middle and core.
FLAME = [
    [
        "...o....",
        "...oo...",
        "..omo...",
        ".oommo..",
        ".omcmo..",
        ".omccmo.",
        ".omccmo.",
        "..omco..",
    ],
    [
        "....o...",
        "...oo...",
        "...omo..",
        "..ommoo.",
        "..omcmo.",
        ".omccmo.",
        ".omccmo.",
        "..ocmo..",
    ],
    [
        "........",
        "...o....",
        "...oo...",
        "..ommo..",
        ".oomcmo.",
        ".omccmo.",
        ".omccmo.",
        "..omco..",
    ],
    [
        "...o....",
        "....o...",
        "..omoo..",
        "..ommo..",
        ".omcmoo.",
        ".omccmo.",
        ".omccmo.",
        "..ocmo..",
    ],
]
FLAME_COLORS = {"o": (232, 112, 48, 230), "m": (250, 184, 72, 245), "c": (255, 244, 200, 255)}


def sheet():
    return Image.new("RGBA", (SIZE * 2, SIZE * 2), (0, 0, 0, 0))


def frames(draw):
    """Lays FRAMES pictures out the way an RSI wants them, two to a row."""
    image = sheet()
    for frame in range(FRAMES):
        left, top = frame % 2 * SIZE, frame // 2 * SIZE
        for x in range(SIZE):
            for y in range(SIZE):
                color = draw(frame, x, y)
                if color:
                    image.putpixel((left + x, top + y), color)
    return image


def flame(frame, x, y):
    rows = FLAME[frame]
    column, row = x - 12, y - 12
    if not (0 <= row < len(rows) and 0 <= column < len(rows[row])):
        return None
    return FLAME_COLORS.get(rows[row][column])


def ripples(frame, x, y):
    """Three flat rings that draw in towards the middle."""
    dx, dy = (x - 15.5) / 15.5, (y - 15.5) / 8.0
    distance = math.hypot(dx, dy)
    for ring in range(3):
        radius = 1.0 - (ring + frame / FRAMES) / 3.0
        if radius > 0.12 and abs(distance - radius) < 0.055:
            return 150, 205, 240, int(70 + 130 * (1.0 - radius))
    return None


def dot(frame, x, y):
    distance = math.hypot(x - 15.5, y - 15.5)
    if distance < 2.3:
        return 255, 246, 214, 255
    if distance < 3.4:
        return 240, 178, 62, 255
    if distance < 4.6:
        return 60, 34, 12, 220
    return None


def save(name, image):
    image.save(OUT / f"{name}.png", optimize=True)


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    save("flame", frames(flame))
    save("ripples", frames(ripples))
    single = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    for x in range(SIZE):
        for y in range(SIZE):
            if color := dot(0, x, y):
                single.putpixel((x, y), color)
    save("dot", single)
    meta = {
        "version": 1,
        "license": "CC-BY-SA-3.0",
        "copyright": "Made for Wolfgate by Tools/_WG/RaceOni/signs.py",
        "size": {"x": SIZE, "y": SIZE},
        "states": [
            {"name": "dot"},
            {"name": "flame", "delays": [[0.14] * FRAMES]},
            {"name": "ripples", "delays": [[0.5] * FRAMES]},
        ],
    }
    (OUT / "meta.json").write_text(json.dumps(meta, indent=2) + "\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
