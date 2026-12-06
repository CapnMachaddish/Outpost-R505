"""Placeholder test bodies for rig.py, cut from existing sprites: a human (the reference), a deer taur, a floating
rock with no limbs, and a four-armed lizard with big legs. Stand-ins for bodies a player would draw and mask.

    python bodies.py --repo <Wolfgate checkout> --out bodies
"""
import argparse
import json
import os

import numpy as np
from PIL import Image

import rig

SKIN = (232, 190, 160)
SCALES = (112, 168, 112)
DEER = "Mobs/Animals/reindeer_doe.rsi"
UPPER = ("torso", "head", "r_arm", "l_arm", "l_hand", "r_hand")


def species(repo, name, tint):
    """A species' base parts, tinted: {part: [facing cells]}."""
    folder = os.path.join(repo, rig.TEXTURES, f"Mobs/Species/{name}/parts.rsi")
    out = {}
    for part, state in rig.HUMAN_LAYERS:
        cells = rig.load_state(folder, state)
        for cell in cells:
            cell[:, :, :3] = cell[:, :, :3] * (np.array(tint) / 255)
        out[part] = cells
    return out


def place(cell, canvas, offset):
    """A cell on a canvas of another size, cut where it leaves it."""
    out = np.zeros((canvas[1], canvas[0], 4), np.uint8)
    height, width = cell.shape[:2]
    for y in range(max(0, -offset[1]), min(height, canvas[1] - offset[1])):
        for x in range(max(0, -offset[0]), min(width, canvas[0] - offset[0])):
            out[y + offset[1], x + offset[0]] = cell[y, x]
    return out


def shift(cell, dx, dy):
    return place(cell, (cell.shape[1], cell.shape[0]), (dx, dy))


def stretch(cell, wide, tall):
    """A cell scaled about the middle of its bottom edge, nearest pixel."""
    out = np.zeros_like(cell)
    height, width = cell.shape[:2]
    for y in range(height):
        for x in range(width):
            sx = int(np.floor(width / 2 + (x + 0.5 - width / 2) / wide))
            sy = int(np.floor(height - (height - (y + 0.5)) / tall))
            if 0 <= sx < width and 0 <= sy < height:
                out[y, x] = cell[sy, sx]
    return out


def write(folder, canvas, window, layers, parts, order, facing_orders=None):
    """Save a body: the art (layers drawn in order), a silhouette per part and the rig."""
    os.makedirs(os.path.join(folder, "masks"), exist_ok=True)
    art = []
    for facing in range(4):
        image = Image.new("RGBA", canvas)
        for name in (facing_orders or {}).get(rig.FACINGS[facing], order):
            image.alpha_composite(Image.fromarray(layers[name][facing]))
        art.append(np.array(image))
    rig.join(art).save(os.path.join(folder, "body.png"))
    for name, cells in layers.items():
        masks = []
        for cell in cells:
            mask = np.zeros_like(cell)
            mask[cell[:, :, 3] > 0] = 255
            masks.append(mask)
        rig.join(masks).save(os.path.join(folder, "masks", name + ".png"))
    data = {"canvas": canvas, "window": window, "parts": parts, "order": order}
    for facing, names in (facing_orders or {}).items():
        data["order_" + facing] = names
    with open(os.path.join(folder, "rig.json"), "w", encoding="utf-8") as file:
        json.dump(data, file, indent=2)


def human(repo, out):
    parts = species(repo, "Human", SKIN)
    write(os.path.join(out, "human"), (32, 32), (0, 0), parts,
          {name: {"source": name} for name in rig.HUMAN_PARTS}, rig.HUMAN_PARTS)


def taur(repo, out):
    """A human upper body, where a human's is, on a deer's body: wider and taller than the clothing frame."""
    canvas, window = (64, 48), (16, 0)
    parts = species(repo, "Human", SKIN)
    layers = {name: [place(cell, canvas, window) for cell in parts[name]] for name in UPPER}
    deer = rig.load_state(os.path.join(repo, rig.TEXTURES, DEER), "reindeer_doe_still")
    south, north, east, west = deer
    # The deer's head goes: in the side and back views it is cut off, in the front view painted over as chest.
    fur = np.median(south[6:13][south[6:13, :, 3] > 0], axis=0).astype(np.uint8)
    for y in range(13, 25):
        for x in range(32):
            if south[y, x, 3] == 0:
                continue
            if 12 <= x <= 19:
                south[y, x] = fur
                if x in (12, 19):
                    south[y, x, :3] = fur[:3] * 0.82
            else:
                south[y, x] = 0
    north[:8] = 0
    east[:15] = 0
    west[:15] = 0
    layers["barrel"] = [place(south, canvas, (16, 6)), place(north, canvas, (16, 12)),
                        place(east, canvas, (11, 6)), place(west, canvas, (21, 6))]
    rig_parts = {name: {"source": name} for name in UPPER}
    rig_parts["barrel"] = {"source": None, "drape": ["l_leg", "r_leg", "l_foot", "r_foot"]}
    write(os.path.join(out, "taur"), canvas, window, layers, rig_parts, ["barrel", *UPPER],
          {"north": [*UPPER, "barrel"]})


def boulder(cx, cy, rx, ry, seed):
    """A shaded rock, lit from the upper left."""
    tones = [(52, 48, 54), (84, 78, 82), (114, 107, 106), (144, 136, 132), (176, 168, 160)]
    random = np.random.default_rng(seed)
    phases = random.uniform(0, 2 * np.pi, 3)
    facets = random.uniform(-0.3, 0.3, (12, 12))
    inside, shade = np.zeros((32, 32), bool), np.zeros((32, 32))
    for y in range(32):
        for x in range(32):
            dx, dy = (x + 0.5 - cx) / rx, (y + 0.5 - cy) / ry
            angle = np.arctan2(dy, dx)
            edge = 1 + sum(a * np.sin(f * angle + p) for a, f, p in zip((0.09, 0.06, 0.04), (2, 3, 5), phases))
            inside[y, x] = np.hypot(dx, dy) < edge
            shade[y, x] = (-0.6 * dx - 0.8 * dy) / edge + facets[y // 3, x // 3]
    out = np.zeros((32, 32, 4), np.uint8)
    for y in range(32):
        for x in range(32):
            if not inside[y, x]:
                continue
            rim = any(not (0 <= y + j < 32 and 0 <= x + i < 32 and inside[y + j, x + i])
                      for i, j in ((1, 0), (-1, 0), (0, 1), (0, -1)))
            tone = 0 if rim else 1 + int(np.clip((shade[y, x] + 1) / 2 * 4, 0, 3))
            out[y, x] = (*tones[tone], 255)
    return out


def rock(repo, out):
    """A floating chest and head with no limbs."""
    chest, head = [], []
    for facing, (lean, wide) in enumerate(((0, 8), (0, 8), (1, 6.5), (-1, 6.5))):
        chest.append(boulder(15.5, 19.5, wide, 6.5, 7 + facing))
        skull = boulder(15.5 + lean, 7, 5 if lean == 0 else 4.5, 4.5, 31 + facing)
        eyes = {0: (13, 17), 2: (18,), 3: (12,)}.get(facing, ())
        for x in eyes:
            skull[6, x] = skull[7, x] = (120, 232, 255, 255)
        head.append(skull)
    write(os.path.join(out, "rock"), (32, 32), (0, 0), {"chest": chest, "head": head},
          {"chest": {"source": "torso"}, "head": {"source": "head"}}, ["chest", "head"])


def lizard(repo, out):
    """A reptilian raised on wide, tall legs, with a second pair of arms under the first."""
    parts = species(repo, "Reptilian", SCALES)
    layers = {name: [shift(cell, 0, -2) for cell in parts[name]] for name in UPPER}
    for name in ("r_leg", "l_leg", "l_foot", "r_foot"):
        layers[name] = [stretch(cell, 1.6, 11 / 9) for cell in parts[name]]
    for name in ("r_arm", "l_arm", "l_hand", "r_hand"):
        cells = []
        for facing, cell in enumerate(layers[name]):
            xs = np.where(cell[:, :, 3] > 0)[1]
            if facing < 2:
                dx = 0 if len(xs) == 0 else (2 if xs.mean() > 15.5 else -2)
            else:
                dx = 2 if facing == 2 else -2
            # The far hand shows as a sliver in a side view; a second one under it reads as a stray pixel.
            cells.append(shift(cell, dx, 4) if len(xs) > 4 else np.zeros_like(cell))
        layers[name + "2"] = cells
    order = ["torso", "head", "r_leg", "l_leg", "l_foot", "r_foot", "r_arm2", "l_arm2", "l_hand2", "r_hand2",
             "r_arm", "l_arm", "l_hand", "r_hand"]
    rig_parts = {name: {"source": name} for name in rig.HUMAN_PARTS}
    for name in ("r_arm", "l_arm", "l_hand", "r_hand"):
        rig_parts[name + "2"] = {"source": name, "extra": True}
    write(os.path.join(out, "lizard"), (32, 32), (0, 0), layers, rig_parts, order)


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--repo", default=".")
    parser.add_argument("--out", default="bodies")
    args = parser.parse_args()
    for build in (human, taur, rock, lizard):
        build(args.repo, args.out)


if __name__ == "__main__":
    main()
