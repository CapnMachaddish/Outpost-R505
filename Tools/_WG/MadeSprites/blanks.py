#!/usr/bin/env python3
"""Writes the blank sprites that WGMadeSprites (Content.Client/_WG/MadeSprites) gives its pictures to.

Each file is a packed RSI (.rsic) of one transparent pixel. Only its list of states matters: their names, their four
facings and how many frames they have. Run it again after adding a name here or in WGMadeSprites.
"""

import json
import struct
import zlib
from pathlib import Path

OUT = Path(__file__).resolve().parents[3] / "Resources/Textures/_WG/MadeSprites"

# The most frames a made sprite has (WGMadeSprites.MaxFrames).
MAX_FRAMES = 32

SLOTS = ["jumpsuit", "outerClothing", "gloves", "shoes"]

# Sprites of a single state, which may be animated.
SINGLE = ["art", "visor", "organ", "drape", "whole", "slant", "wound", *SLOTS]

# Runs of a custom body's parts at one depth, at most two for each of its 24 parts and the one at rest; and the steps of
# what loops in one, with the one at rest (BodyRigRules.MaxPartsCap and MaxLoopFrames).
RUNS = 49
STEPS = 33

# The width and height of a company rank's icon (WGCompanyPolicy.IconSize).
ICON = 8


def chunk(kind: bytes, data: bytes) -> bytes:
    return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))


def write(name: str, states: list[str], frames: int = 1, size: int = 1, facings: int = 4) -> None:
    listed = []
    for state in states:
        entry: dict = {"name": state}
        if facings > 1:
            entry["directions"] = facings
        if frames > 1:
            entry["delays"] = [[1] * frames] * facings
        listed.append(entry)

    manifest = json.dumps(
        {
            "version": 1,
            "license": "CC0-1.0",
            "copyright": "Made for Wolfgate. One transparent pixel.",
            "size": {"x": size, "y": size},
            "states": listed,
        },
        separators=(",", ":"),
    )
    header = struct.pack(">IIBBBBB", size, size, 8, 6, 0, 0, 0)
    rows = (b"\0" + b"\0" * size * 4) * size
    (OUT / f"{name}.rsic").write_bytes(
        b"\x89PNG\r\n\x1a\n"
        + chunk(b"IHDR", header)
        + chunk(b"tEXt", b"robusttoolbox_rsic_meta\0" + manifest.encode("ascii"))
        + chunk(b"IDAT", zlib.compress(rows))
        + chunk(b"IEND", b"")
    )


def main() -> None:
    OUT.mkdir(parents=True, exist_ok=True)
    for old in OUT.glob("*.rsic"):
        old.unlink()

    write("body", ["behind", "body", "front"])
    write("maps", [*SLOTS, *(f"{slot}-short" for slot in SLOTS), "fire"])
    for run in range(RUNS):
        write(f"slice-{run}", [f"{depth}-{run}-{step}" for depth in ("Behind", "Body", "Front") for step in range(STEPS)])
    for frames in range(1, MAX_FRAMES + 1):
        write(f"one-{frames}", SINGLE, frames)
    write("rank", ["icon"], size=ICON, facings=1)
    print(f"{len(list(OUT.glob('*.rsic')))} files in {OUT}")


if __name__ == "__main__":
    main()