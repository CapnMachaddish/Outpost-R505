#!/usr/bin/env python3
"""Builds the Moyo HUD icons: the sealed-membrane alert and the Purge action.

Usage: python Tools/_WG/Moyo/gen_moyo_icons.py

membrane.rsi  sealed: a deep-blue drop on the dark backing the Crescent health alerts draw inside their own sprites
              (read off bleed.rsi/bleed3, as Tools/_WG/Wolfmed/gen_wolfmed_overlays.py does); parched: the same drop
              drained to its bottom third, with the pain HUD's red border.
purge.rsi     the Purge action: a deep-blue cloud with three pale radiation specks, on a transparent frame.
radiation.rsi the radiation sense alert, sense.rsi the Sense action, charge.rsi the Open Core toggle, antennae.rsi the
              Still Antennae toggle.

Deterministic; rerunning rewrites both RSIs byte for byte.
"""
import json
import math
import os

from PIL import Image

FRAME = 32
ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", ".."))
TEXTURES = os.path.join(ROOT, "Resources", "Textures")
OUT = os.path.join(TEXTURES, "_WG", "Moyo", "Interface")
BACKING = os.path.join(TEXTURES, "_Crescent", "Interface", "Alerts", "bleed.rsi", "bleed3.png")
COPYRIGHT = "Made for Wolfgate (Moyo) by Tools/_WG/Moyo/gen_moyo_icons.py"

DEEP = (28, 79, 209, 255)
MID = (62, 128, 236, 255)
PALE = (140, 200, 255, 255)
GLINT = (225, 245, 255, 255)
DRY = (96, 72, 54, 255)
DRY_EDGE = (150, 120, 92, 255)
RED = (220, 30, 30, 255)
SPECK = (190, 255, 120, 255)


def write_rsi(directory, states):
    """states: [(name, Image)], one frame each."""
    os.makedirs(directory, exist_ok=True)
    for name, image in states:
        image.save(os.path.join(directory, name + ".png"), optimize=True)
    meta = {
        "version": 1,
        "license": "CC-BY-SA-3.0",
        "copyright": COPYRIGHT,
        "size": {"x": FRAME, "y": FRAME},
        "states": [{"name": name} for name, _ in states],
    }
    with open(os.path.join(directory, "meta.json"), "w", newline="\n") as handle:
        json.dump(meta, handle, indent=2)
        handle.write("\n")
    print(f"wrote {len(states)} states to {directory}")


def backing():
    """The health alerts' backing: each row's commonest colour in the side margins, where bleed3's drop never reaches."""
    source = Image.open(BACKING).convert("RGBA").crop((0, 0, FRAME, FRAME))
    out = Image.new("RGBA", (FRAME, FRAME), (0, 0, 0, 0))
    for y in range(FRAME):
        row = [source.getpixel((x, y)) for x in range(FRAME)]
        margin = [row[x] for x in (*range(1, 5), *range(FRAME - 5, FRAME - 1)) if row[x][3] > 0]
        mode = max(sorted(set(margin)), key=margin.count)
        for x in range(FRAME):
            if row[x][3] > 0:
                out.putpixel((x, y), mode)
    return out


def bordered(tile, colour=RED):
    """The pain HUD's border: the outermost opaque pixel of every row and column."""
    out = tile.copy()
    for y in range(FRAME):
        xs = [x for x in range(FRAME) if tile.getpixel((x, y))[3] > 0]
        if xs:
            out.putpixel((xs[0], y), colour)
            out.putpixel((xs[-1], y), colour)
    for x in range(FRAME):
        ys = [y for y in range(FRAME) if tile.getpixel((x, y))[3] > 0]
        if ys:
            out.putpixel((x, ys[0]), colour)
            out.putpixel((x, ys[-1]), colour)
    return out


def drop_mask():
    """A teardrop: a circle at the bottom and a point at the top, as a set of pixels."""
    pixels = set()
    cx, cy, r = 15.5, 19.5, 7.0
    for y in range(FRAME):
        for x in range(FRAME):
            px, py = x + 0.5, y + 0.5
            if (px - cx) ** 2 + (py - cy) ** 2 <= r * r:
                pixels.add((x, y))
            # The point: a wedge from the apex at y = 6 widening to the circle's width at its centre line.
            if 6 <= py <= cy:
                half = (py - 6) / (cy - 6) * r
                if abs(px - cx) <= half:
                    pixels.add((x, y))
    return pixels


def edge(pixels):
    return {(x, y) for x, y in pixels
            if any((x + dx, y + dy) not in pixels for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)))}


def build_membrane():
    drop = drop_mask()
    rim = edge(drop)

    sealed = backing()
    for x, y in drop:
        sealed.putpixel((x, y), PALE if (x, y) in rim else (MID if y < 16 else DEEP))
    for x, y in ((12, 15), (13, 15), (12, 16), (13, 17)):
        sealed.putpixel((x, y), GLINT)

    parched = backing()
    water_line = 22
    for x, y in drop:
        if (x, y) in rim:
            parched.putpixel((x, y), DRY_EDGE)
        elif y >= water_line:
            parched.putpixel((x, y), DEEP if y > water_line else MID)
        else:
            parched.putpixel((x, y), DRY)
    parched = bordered(parched)

    write_rsi(os.path.join(OUT, "Alerts", "membrane.rsi"), [("sealed", sealed), ("parched", parched)])


def build_purge():
    cloud = set()
    for cx, cy, r in ((11, 19, 6.5), (19, 17, 7.5), (23, 21, 5.5), (15, 13, 5.5)):
        for y in range(FRAME):
            for x in range(FRAME):
                if (x + 0.5 - cx) ** 2 + (y + 0.5 - cy) ** 2 <= r * r and y < 27:
                    cloud.add((x, y))
    rim = edge(cloud)
    image = Image.new("RGBA", (FRAME, FRAME), (0, 0, 0, 0))
    for x, y in cloud:
        image.putpixel((x, y), PALE if (x, y) in rim else (MID if y < 17 else DEEP))
    for x, y in ((12, 13), (13, 12), (12, 12)):
        image.putpixel((x, y), GLINT)
    for x, y in ((10, 20), (18, 15), (21, 22), (15, 23)):
        image.putpixel((x, y), SPECK)
        image.putpixel((x + 1, y), SPECK)
        image.putpixel((x, y + 1), SPECK)
        image.putpixel((x + 1, y + 1), SPECK)
    write_rsi(os.path.join(OUT, "Actions", "purge.rsi"), [("purge", image)])


def antenna(image, colour, tip):
    """A pair of antennae: two stalks leaning apart from a common root, each with a lit tip."""
    for side in (-1, 1):
        for step in range(13):
            x = 15.5 + side * (1 + step * step * 0.045)
            y = 25 - step
            image.putpixel((int(x), y), colour)
        tx, ty = int(15.5 + side * 8.6), 12
        for dx, dy in ((0, 0), (1, 0), (0, 1), (1, 1), (0, -1), (1, -1), (-1, 0), (2, 0)):
            image.putpixel((tx + dx - (1 if side > 0 else 0), ty + dy), tip)


def build_radiation():
    """The radiation sense: antennae on the health backing, with one more ring of specks around the tips per level."""
    states = []
    rings = (("low", 1), ("med", 2), ("high", 3), ("extreme", 4))
    for name, level in rings:
        tile = backing()
        for ring in range(level):
            radius = 3.5 + ring * 2.5
            for index in range(8 + ring * 4):
                angle = index / (8 + ring * 4) * 2 * math.pi + ring * 0.4
                for cx in (7.5, 24.5):
                    x, y = int(cx + math.cos(angle) * radius), int(12.5 + math.sin(angle) * radius)
                    if 1 <= x < FRAME - 1 and 2 <= y < FRAME - 2 and tile.getpixel((x, y))[3] > 0:
                        tile.putpixel((x, y), SPECK)
        antenna(tile, PALE, GLINT)
        states.append((name, bordered(tile) if level == 4 else tile))
    write_rsi(os.path.join(OUT, "Alerts", "radiation.rsi"), states)


def build_sense():
    """The Feel action: antennae inside a ring of pressure, on a transparent frame."""
    image = Image.new("RGBA", (FRAME, FRAME), (0, 0, 0, 0))
    for index in range(96):
        angle = index / 96 * 2 * math.pi
        for radius, colour in ((14.0, DEEP), (13.0, MID)):
            image.putpixel((int(15.5 + math.cos(angle) * radius), int(15.5 + math.sin(angle) * radius)), colour)
    antenna(image, PALE, GLINT)
    write_rsi(os.path.join(OUT, "Actions", "sense.rsi"), [("sense", image)])


def build_antennae():
    """The Still Antennae toggle: antennae awake, with flutter marks beside the tips; and stilled, dim under a bar."""
    awake = Image.new("RGBA", (FRAME, FRAME), (0, 0, 0, 0))
    antenna(awake, PALE, GLINT)
    for side in (-1, 1):
        for radius in (4.0, 6.0):
            for index in range(5):
                angle = (index - 2) * 0.35 + (0 if side > 0 else math.pi)
                x = int(15.5 + side * 8.6 + math.cos(angle) * radius)
                y = int(12.5 + math.sin(angle) * radius)
                if 0 <= x < FRAME and 0 <= y < FRAME and awake.getpixel((x, y))[3] == 0:
                    awake.putpixel((x, y), MID)
    still = Image.new("RGBA", (FRAME, FRAME), (0, 0, 0, 0))
    antenna(still, DEEP, MID)
    for x in range(6, 26):
        for y in (18, 19):
            still.putpixel((x, y), RED)
    write_rsi(os.path.join(OUT, "Actions", "antennae.rsi"), [("antennae", awake), ("antennae-off", still)])


def build_charge():
    """The Open Core action: a banked core, a dim disc; and an open one, bright with a bolt through it."""
    states = []
    bolt = ((17, 6), (16, 7), (15, 8), (14, 9), (13, 10), (12, 11), (11, 12), (10, 13), (10, 14), (11, 14), (12, 14),
            (13, 14), (14, 14), (15, 14), (16, 14), (17, 14), (18, 14), (19, 14), (20, 15), (19, 16), (18, 17),
            (17, 18), (16, 19), (15, 20), (14, 21), (13, 22), (12, 23), (16, 8), (15, 9), (14, 10), (13, 11),
            (12, 12), (11, 13), (18, 16), (17, 17), (16, 18), (15, 19), (14, 20), (13, 21), (19, 15), (18, 15))
    for name, core, rim, mark in (("charge", DEEP, MID, PALE), ("charge-on", MID, PALE, GLINT)):
        image = Image.new("RGBA", (FRAME, FRAME), (0, 0, 0, 0))
        disc = {(x, y) for y in range(FRAME) for x in range(FRAME) if (x - 15.5) ** 2 + (y - 15.5) ** 2 <= 12.5 ** 2}
        for x, y in disc:
            image.putpixel((x, y), rim if (x, y) in edge(disc) else core)
        for x, y in bolt:
            image.putpixel((x, y), mark)
        states.append((name, image))
    write_rsi(os.path.join(OUT, "Actions", "charge.rsi"), states)


def main():
    build_membrane()
    build_purge()
    build_radiation()
    build_sense()
    build_antennae()
    build_charge()


if __name__ == "__main__":
    main()
