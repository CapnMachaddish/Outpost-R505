"""Convert the commissioned Moyo BYOND icons (.dmi) into the module's RSI folders.

usage: python Tools/_WG/Moyo/dmi_to_rsi.py <equinox-repo> <misc-art-dir>

A .dmi is a PNG whose zTXt "Description" chunk lists its states. Cells are laid out in a
row-major grid; each state takes dirs*frames cells, stored frame by frame with the four
directions in S, N, E, W order, which is also the RSI direction order. The RSI folders
are overwritten on every run.

Since 2026-12-12 the five clothing RSIs hold the art project's recolourable grey layers
(<state>-<n>-c<N>, read by the Gags module) split from this script's output. The script
leaves an RSI folder that holds such layers alone, since its single-colour sprites would
drop the states the prototypes name.
"""
import json
import math
import os
import re
import struct
import sys
import zlib

from PIL import Image

LICENSE = "CC-BY-SA-3.0"
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "..", "Resources", "Textures", "_WG", "Moyo")

ACCESSORY_CREDIT = (
    "Moyo antennae and tail commissioned for Wolfgate; first added to Equinox SS13 in commit "
    "04319fcc63f414e0b0986b4b70827f534feeeffc (PR #155) by GitHub user Michiyamenotehifunana. "
    "Converted from .dmi by Tools/_WG/Moyo/dmi_to_rsi.py"
)
CLOTHING_CREDIT = (
    "Moyo clothing sprites by Crumpaloo, commissioned for Wolfgate. "
    "Converted from .dmi by Tools/_WG/Moyo/dmi_to_rsi.py"
)
TAIL_SPLIT_NOTE = ", which also splits each tail state's south frame into a BEHIND state for the TailBehind layer."


def read_description(path):
    data = open(path, "rb").read()
    pos = 8
    while pos < len(data):
        length, ctype = struct.unpack(">I4s", data[pos:pos + 8])
        body = data[pos + 8:pos + 8 + length]
        if ctype in (b"zTXt", b"tEXt"):
            key, rest = body.split(b"\x00", 1)
            if key == b"Description":
                return zlib.decompress(rest[1:]).decode() if ctype == b"zTXt" else rest.decode()
        pos += 12 + length
    raise ValueError(f"{path}: no DMI description chunk")


def parse_states(desc):
    size = 32
    states = []
    for line in desc.splitlines():
        line = line.strip()
        if line.startswith("width"):
            size = int(line.split("=")[1])
        elif line.startswith("state"):
            states.append({"name": line.split("=", 1)[1].strip().strip('"'), "dirs": 1, "frames": 1, "delay": None})
        elif line.startswith("dirs") and states:
            states[-1]["dirs"] = int(line.split("=")[1])
        elif line.startswith("frames") and states:
            states[-1]["frames"] = int(line.split("=")[1])
        elif line.startswith("delay") and states:
            states[-1]["delay"] = [float(d) for d in line.split("=")[1].split(",")]
    return size, states


class Dmi:
    """One icon file: its states, each with the list of 32x32 cells in storage order."""

    def __init__(self, path):
        self.image = Image.open(path).convert("RGBA")
        self.size, states = parse_states(read_description(path))
        cols = self.image.width // self.size
        self.states = {}
        index = 0
        for st in states:
            cells = []
            for k in range(st["dirs"] * st["frames"]):
                c = index + k
                x, y = (c % cols) * self.size, (c // cols) * self.size
                cells.append(self.image.crop((x, y, x + self.size, y + self.size)))
            index += st["dirs"] * st["frames"]
            self.states.setdefault(st["name"], []).append({**st, "cells": cells})

    def state(self, name, occurrence=0):
        return self.states[name][occurrence]


def rsi_order(st):
    """DMI stores frame 1's S,N,E,W, then frame 2's; RSI wants all of S's frames, then N's."""
    dirs, frames, cells = st["dirs"], st["frames"], st["cells"]
    return [cells[f * dirs + d] for d in range(dirs) for f in range(frames)]


def write_state(folder, name, st, size, first_frame_only=False, south_only=False, keep_dirs=None):
    """keep_dirs blanks every direction (0 S, 1 N, 2 E, 3 W) not listed and keeps the state's direction count."""
    frames = rsi_order(st)
    dirs, nframes = st["dirs"], st["frames"]
    if keep_dirs is not None:
        blank = Image.new("RGBA", (size, size), (0, 0, 0, 0))
        frames = [cell if i // nframes in keep_dirs else blank for i, cell in enumerate(frames)]
    if south_only:
        frames, dirs = frames[:nframes], 1
    if first_frame_only:
        frames, nframes = [frames[i * nframes] for i in range(dirs)], 1
    cols = math.ceil(math.sqrt(len(frames)))
    rows = math.ceil(len(frames) / cols)
    sheet = Image.new("RGBA", (cols * size, rows * size), (0, 0, 0, 0))
    for i, cell in enumerate(frames):
        sheet.paste(cell, ((i % cols) * size, (i // cols) * size))
    sheet.save(os.path.join(folder, f"{name}.png"))
    entry = {"name": name}
    if dirs > 1:
        entry["directions"] = dirs
    if nframes > 1:
        delay = st["delay"] or [1.0] * nframes
        entry["delays"] = [[round(d / 10, 3) for d in delay] for _ in range(dirs)]  # BYOND ticks are 0.1 s
    return entry


def write_rsi(folder, copyright_, build):
    existing = os.path.join(folder, "meta.json")
    if os.path.exists(existing):
        with open(existing, encoding="utf-8") as f:
            if any(re.search(r"-\d+-c\d+$", s["name"]) for s in json.load(f).get("states", [])):
                print("kept", os.path.relpath(folder), "- it holds the recolourable layers")
                return
    os.makedirs(folder, exist_ok=True)
    states = build(folder)
    for stale in os.listdir(folder):  # a state renamed since the last run leaves no sheet behind
        if stale.endswith(".png") and stale[:-4] not in {s["name"] for s in states}:
            os.remove(os.path.join(folder, stale))
    meta = {"version": 1, "license": LICENSE, "copyright": copyright_, "size": {"x": 32, "y": 32}, "states": states}
    with open(os.path.join(folder, "meta.json"), "w", newline="\n") as f:
        json.dump(meta, f, indent=2)
        f.write("\n")
    print("wrote", os.path.relpath(folder), [s["name"] for s in states])


def main():
    equinox, misc = sys.argv[1], sys.argv[2]
    ears = Dmi(os.path.join(equinox, "icons", "mob", "sprite_accessory", "ears.dmi"))
    tails = Dmi(os.path.join(equinox, "icons", "mob", "sprite_accessory", "tails.dmi"))
    comm = Dmi(os.path.join(misc, "Oriana_Comm.dmi"))
    scout = Dmi(os.path.join(misc, "moyo_scout.dmi"))
    boots_icon = Dmi(os.path.join(misc, "moyo_boots_icon.dmi"))

    customization = os.path.join(OUT, "Mobs", "Customization")
    clothing = os.path.join(OUT, "Clothing")

    write_rsi(os.path.join(customization, "moyo_antennae.rsi"), ACCESSORY_CREDIT, lambda d: [
        write_state(d, "antennae", ears.state("moyo"), 32),
        write_state(d, "antennae_tips", ears.state("moyo1"), 32),
    ])
    # A marking draws every facing at one depth, and facing south the tail is behind the body with only its tips
    # showing, which the top layer put on the chest. So, as the Genitals module does for every tail, the south frame
    # goes to a BEHIND state the marking maps to TailBehind and the other facings stay in a FRONT state.
    write_rsi(os.path.join(customization, "moyo_tail.rsi"), ACCESSORY_CREDIT + TAIL_SPLIT_NOTE, lambda d: [
        write_state(d, f"{name}_{half}", tails.state(source), 32, keep_dirs=keep)
        for half, keep in (("FRONT", (1, 2, 3)), ("BEHIND", (0,)))
        for name, source in (("tail", "moyo"), ("tail_inner", "moyo1"), ("tail_tips", "moyo2"))
    ])
    write_rsi(os.path.join(clothing, "Uniforms", "abyss_suit.rsi"), CLOTHING_CREDIT, lambda d: [
        write_state(d, "icon", comm.state("moyo_under"), 32),
        write_state(d, "equipped-INNERCLOTHING", comm.state("moyo_leotard"), 32),
    ])
    write_rsi(os.path.join(clothing, "Hands", "abyss_gloves.rsi"), CLOTHING_CREDIT, lambda d: [
        write_state(d, "icon", comm.state("moyo_gloveitem"), 32),
        write_state(d, "equipped-HAND", comm.state("moyo_gloves"), 32),
    ])
    write_rsi(os.path.join(clothing, "Shoes", "abyss_thighhighs.rsi"), CLOTHING_CREDIT, lambda d: [
        write_state(d, "icon", boots_icon.state("moyo_boots"), 32),
        write_state(d, "equipped-FEET", comm.state("moyo_boots"), 32),
    ])
    write_rsi(os.path.join(clothing, "OuterClothing", "abyss_formal.rsi"), CLOTHING_CREDIT, lambda d: [
        write_state(d, "icon", comm.state("moyo_formalitem"), 32),
        write_state(d, "equipped-OUTERCLOTHING", comm.state("moyo_formal"), 32),
    ])
    write_rsi(os.path.join(clothing, "OuterClothing", "abyss_scout_armour.rsi"), CLOTHING_CREDIT, lambda d: [
        write_state(d, "icon", scout.state("moyo_scout"), 32, first_frame_only=True, south_only=True),
        write_state(d, "equipped-OUTERCLOTHING", scout.state("moyo_scout"), 32),
    ])


if __name__ == "__main__":
    main()
