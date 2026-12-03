"""Draws the Pyramid's antimatter missile and the tiles of its blast.

Run from the repository root:  python Tools/_WG/Pyramid/draw_antimatter.py   (needs Pillow)
"""

import json
import math
import os
import random

from PIL import Image

OUT = os.path.join("Resources", "Textures", "_WG", "Pyramid")
SIZE = 32
META = {"version": 1, "license": "CC-BY-SA-3.0", "copyright": "Made for Wolfgate by Drift.", "size": {"x": SIZE, "y": SIZE}}

VIOLET = (176, 108, 255)
DEEP = (58, 30, 120)
PALE = (240, 230, 255)
PINK = (255, 122, 217)


def blend(a, b, t):
    return tuple(int(a[i] + (b[i] - a[i]) * t) for i in range(3))


def missile():
    """A hole with light falling into it: a black heart, and rings that shrink toward it frame by frame."""
    frames = 6
    sheet = Image.new("RGBA", (SIZE * frames, SIZE), (0, 0, 0, 0))
    centre = (SIZE - 1) / 2
    for frame in range(frames):
        phase = frame / frames
        for y in range(SIZE):
            for x in range(SIZE):
                dx, dy = x - centre, y - centre
                d = math.hypot(dx, dy)
                angle = math.atan2(dy, dx)
                if d < 3.2:
                    sheet.putpixel((frame * SIZE + x, y), (4, 0, 12, 255))
                    continue

                # Rings falling inward, broken where a spiral arm isn't.
                ring = (d / 4.5 + phase) % 1.0
                arm = 0.5 + 0.5 * math.sin(angle * 2 + d * 0.55 + phase * math.tau)
                glow = max(0.0, 1.0 - d / 14.0)
                light = glow * (0.35 + 0.65 * (1.0 - ring) ** 2) * (0.45 + 0.55 * arm)
                rim = max(0.0, 1.0 - abs(d - 4.0) / 1.3)
                light = min(1.0, light + rim)
                if light < 0.06:
                    continue

                colour = blend(DEEP, VIOLET, min(1.0, light * 1.6))
                if rim > 0.5:
                    colour = blend(colour, PALE, rim)
                elif arm > 0.9 and ring < 0.2:
                    colour = PINK
                sheet.putpixel((frame * SIZE + x, y), colour + (int(255 * min(1.0, light * 1.5)),))

    folder = os.path.join(OUT, "missile.rsi")
    os.makedirs(folder, exist_ok=True)
    sheet.save(os.path.join(folder, "missile.png"))
    meta = dict(META, states=[{"name": "missile", "delays": [[0.06] * frames]}])
    with open(os.path.join(folder, "meta.json"), "w", newline="\n") as file:
        json.dump(meta, file, indent=2)
        file.write("\n")


def blast():
    """Three strengths of unmade tile: a dark that isn't shadow, cracked with violet, crawling with pale specks."""
    frames = 6
    folder = os.path.join(OUT, "antimatter.rsi")
    os.makedirs(folder, exist_ok=True)
    states = []
    for strength in (1, 2, 3):
        rng = random.Random(strength)
        sheet = Image.new("RGBA", (SIZE * frames, SIZE), (0, 0, 0, 0))
        # Cracks keep their place across frames and shiver by a pixel.
        cracks = []
        for _ in range(1 + strength * 2):
            x, y = rng.uniform(0, SIZE), rng.uniform(0, SIZE)
            heading = rng.uniform(0, math.tau)
            path = []
            for _ in range(rng.randint(8, 18)):
                path.append((x, y))
                heading += rng.uniform(-0.9, 0.9)
                x += math.cos(heading) * 1.6
                y += math.sin(heading) * 1.6
            cracks.append(path)

        for frame in range(frames):
            dark = 60 + strength * 50 + rng.randint(-15, 15)
            for y in range(SIZE):
                for x in range(SIZE):
                    # Blocks of dark, missing here and there, more of them the stronger it is.
                    block = hash((x // 4, y // 4, frame, strength)) % 100
                    if block < 22 + strength * 22:
                        tone = blend((6, 0, 18), DEEP, (block % 7) / 14)
                        sheet.putpixel((frame * SIZE + x, y), tone + (min(255, dark),))

            for path in cracks:
                shiver = rng.choice((-1, 0, 0, 1))
                for index, (x, y) in enumerate(path):
                    px, py = int(x) + shiver, int(y)
                    if 0 <= px < SIZE and 0 <= py < SIZE:
                        colour = PALE if index % 5 == frame % 5 else VIOLET
                        sheet.putpixel((frame * SIZE + px, py), colour + (235,))

            for _ in range(6 + strength * 8):
                x, y = rng.randrange(SIZE), rng.randrange(SIZE)
                sheet.putpixel((frame * SIZE + x, y), rng.choice((PALE, PINK, VIOLET)) + (255,))

        sheet.save(os.path.join(folder, f"{strength}.png"))
        states.append({"name": str(strength), "delays": [[0.07, 0.09, 0.07, 0.11, 0.07, 0.09]]})

    with open(os.path.join(folder, "meta.json"), "w", newline="\n") as file:
        json.dump(dict(META, states=states), file, indent=2)
        file.write("\n")


if __name__ == "__main__":
    missile()
    blast()
    print("drew missile.rsi and antimatter.rsi")
