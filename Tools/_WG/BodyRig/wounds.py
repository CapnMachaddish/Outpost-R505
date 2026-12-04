"""Generates the tiling wound textures custom bodies cut to each part's shape.

    python Tools/_WG/BodyRig/wounds.py

Writes Resources/Textures/_WG/BodyRig/wounds.rsi: brute and burn, 64x64, one direction. Both tile, since a body
samples them at any offset. Severity is drawn by the client as the layer's alpha, so each texture is the worst case.
"""

import json
import math
from pathlib import Path

import numpy as np
from PIL import Image

SIZE = 64
ROOT = Path(__file__).resolve().parents[3]
OUT = ROOT / "Resources" / "Textures" / "_WG" / "BodyRig" / "wounds.rsi"


def periodic_noise(rng, octaves):
    """Value noise that wraps at the texture's edges: a sum of random integer-frequency waves."""
    y, x = np.mgrid[0:SIZE, 0:SIZE] / SIZE
    field = np.zeros((SIZE, SIZE))
    for octave in range(octaves):
        freq = 2 ** octave
        for _ in range(8):
            fx, fy = rng.integers(-freq * 2, freq * 2 + 1, size=2)
            phase = rng.uniform(0, 2 * math.pi)
            field += np.cos(2 * math.pi * (fx * x + fy * y) + phase) / (octave + 1)
    field -= field.min()
    return field / field.max()


def strokes(rng, count, length, width):
    """Wrapped straight cuts, as a 0-1 coverage mask."""
    mask = np.zeros((SIZE, SIZE))
    for _ in range(count):
        cx, cy = rng.uniform(0, SIZE, size=2)
        angle = rng.uniform(0, math.pi)
        dx, dy = math.cos(angle), math.sin(angle)
        for step in np.linspace(-length / 2, length / 2, int(length * 2)):
            for w in np.linspace(-width / 2, width / 2, max(1, int(width * 2))):
                px = int(round(cx + dx * step - dy * w)) % SIZE
                py = int(round(cy + dy * step + dx * w)) % SIZE
                mask[py, px] = 1
    return mask


def brute(rng):
    """Grey, as the client tints it with the wearer's blood colour: bruises darker, cuts the full colour."""
    bruise = periodic_noise(rng, 3)
    cuts = strokes(rng, 7, 9, 1)
    image = np.zeros((SIZE, SIZE, 4), dtype=np.uint8)
    blot = np.clip((bruise - 0.55) / 0.3, 0, 1)
    shade = (170 + 60 * bruise).astype(np.uint8)
    image[..., 0] = shade
    image[..., 1] = shade
    image[..., 2] = shade
    image[..., 3] = (blot * 170).astype(np.uint8)
    cut = cuts > 0
    image[cut] = (255, 255, 255, 235)
    return image


def burn(rng):
    char = periodic_noise(rng, 3)
    blisters = periodic_noise(rng, 4)
    image = np.zeros((SIZE, SIZE, 4), dtype=np.uint8)
    patch = np.clip((char - 0.45) / 0.3, 0, 1)
    image[..., 0] = 200 - 150 * patch
    image[..., 1] = 90 - 70 * patch
    image[..., 2] = 30 - 20 * patch
    image[..., 3] = (patch * 200).astype(np.uint8)
    blister = (blisters > 0.82) & (patch > 0.2)
    image[blister] = (230, 150, 110, 220)
    return image


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    for name, make, seed in (("brute", brute, 14), ("burn", burn, 41)):
        Image.fromarray(make(np.random.default_rng(seed)), "RGBA").save(OUT / f"{name}.png")

    meta = {
        "version": 1,
        "license": "CC-BY-SA-3.0",
        "copyright": "Made for Wolfgate (BodyRig) by Tools/_WG/BodyRig/wounds.py",
        "size": {"x": SIZE, "y": SIZE},
        "states": [{"name": "brute"}, {"name": "burn"}],
    }
    (OUT / "meta.json").write_text(json.dumps(meta, indent=4) + "\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
