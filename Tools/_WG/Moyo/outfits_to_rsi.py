"""Pack the Moyo art project's outfit sheets into the module's clothing RSI folders.

usage: python Tools/_WG/Moyo/outfits_to_rsi.py <moyo-art-dir>

Each outfit is one worn sheet: 64x64, four 32x32 tiles in the RSI direction order (south and north on the top row,
east and west on the bottom). The sheets come from the art project's workbench
(aseprite-workbench/items/<name>/<name>.rsi) unless SHEETS names a hand-drawn one. No icons were drawn, so the icon
is the south tile with its empty rows closed up, centred. The RSI folders are overwritten on every run.

Since 2026-12-12 the outfit and abyssal hardsuit RSIs the prototypes name hold the art project's recolourable grey
layers (<state>-<n>-c<N>, read by the Gags module) split from this script's output. The script leaves an RSI folder
that holds such layers alone, since its single-colour sprites would drop the states the prototypes name.
"""
import json
import os
import re
import sys

from PIL import Image

LICENSE = "CC-BY-SA-3.0"
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "..", "Resources", "Textures", "_WG", "Moyo",
                   "Clothing")
DESIGN = ("Designs redrawn from the RimWorld mod \"Moyo - From the Depth\" by Nemonian, used with permission, and from "
          "Kiki's reference images.")
CREDIT = ("Moyo outfit for Wolfgate, pixel art by the Moyo SS14 art project (drawn with Claude, reviewed and approved by "
          "Kiki). " + DESIGN + " Icon made from the worn sprite by Tools/_WG/Moyo/outfits_to_rsi.py")
KIKI_CREDIT = ("Moyo outfit for Wolfgate, pixel art by Kiki for the Moyo SS14 art project. " + DESIGN +
               " Icon made from the worn sprite by Tools/_WG/Moyo/outfits_to_rsi.py")

# name -> (folder under Clothing, equipped state). The holo suit, royal suit, cartel royal suit and royal gown wait for
# another art pass, and the composite suit, cartel holo suit, royal overcoat and tribal wrap for approval.
OUTFITS = {
    "basic_suit": ("Uniforms", "equipped-INNERCLOTHING"),
    "commoner_bodysuit": ("Uniforms", "equipped-INNERCLOTHING"),
    "cartel_suit": ("Uniforms", "equipped-INNERCLOTHING"),
    "sailor_uniform": ("Uniforms", "equipped-INNERCLOTHING"),
    "cartel_overcoat": ("OuterClothing", "equipped-OUTERCLOTHING"),
    "hooded_cloak": ("Neck", "equipped-NECK"),
    "cloak_hood": ("Head", "equipped-HELMET"),
    "abyss_hardsuit": ("OuterClothing", "equipped-OUTERCLOTHING"),
    "abyss_hardsuit_helmet": ("Head", "equipped-HELMET"),
}
# Sheets drawn by hand outside the workbench: name -> (path under the art dir, credit).
SHEETS = {
    "cartel_overcoat": (os.path.join("aseprite", "Cartel_Overcoat.png"), KIKI_CREDIT),
    "abyss_hardsuit": (os.path.join("aseprite", "moyo_armor_1.png"), KIKI_CREDIT),
    "abyss_hardsuit_helmet": (os.path.join("aseprite", "moyo_helmet_1.png"), KIKI_CREDIT),
}


def sheet(art, name, state):
    """The worn sheet and its credit, checked: 64x64, every facing drawn, no half-transparent pixels."""
    if name in SHEETS:
        relative, credit = SHEETS[name]
    else:
        relative = os.path.join("aseprite-workbench", "items", name, name + ".rsi", state + ".png")
        credit = CREDIT
    image = Image.open(os.path.join(art, relative)).convert("RGBA")
    if image.size != (64, 64):
        raise SystemExit(f"{relative}: {image.size}, wanted 64x64")
    alphas = set(image.getchannel("A").getdata())
    if alphas - {0, 255}:
        raise SystemExit(f"{relative}: half-transparent pixels (alpha {sorted(alphas - {0, 255})})")
    for facing, (x, y) in zip(("south", "north", "east", "west"), ((0, 0), (32, 0), (0, 32), (32, 32))):
        if image.crop((x, y, x + 32, y + 32)).getbbox() is None:
            raise SystemExit(f"{relative}: the {facing} facing is empty")
    return image, credit


def icon(worn):
    """The south tile with runs of empty rows closed up to one, centred on a 32x32 tile."""
    south = worn.crop((0, 0, 32, 32))
    left, top, right, bottom = south.getbbox()
    rows, gap = [], False
    for y in range(top, bottom):
        row = south.crop((left, y, right, y + 1))
        if row.getbbox() is None:
            if gap:
                continue
            gap = True
        else:
            gap = False
        rows.append(row)
    width, height = right - left, len(rows)
    tile = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
    for i, row in enumerate(rows):
        tile.paste(row, ((32 - width) // 2, (32 - height) // 2 + i))
    return tile


def layered(rsi):
    """Whether an RSI folder already holds recolourable layers (<state>-<n>-c<N>)."""
    path = os.path.join(rsi, "meta.json")
    if not os.path.exists(path):
        return False
    with open(path, encoding="utf-8") as handle:
        return any(re.search(r"-\d+-c\d+$", s["name"]) for s in json.load(handle).get("states", []))


def main():
    if len(sys.argv) != 2:
        raise SystemExit(__doc__)
    art = sys.argv[1]
    for name, (folder, state) in OUTFITS.items():
        rsi = os.path.join(OUT, folder, name + ".rsi")
        if layered(rsi):
            print("kept", os.path.relpath(rsi, os.path.join(OUT, "..", "..", "..", "..", "..")),
                  "- it holds the recolourable layers")
            continue
        worn, credit = sheet(art, name, state)
        os.makedirs(rsi, exist_ok=True)
        worn.save(os.path.join(rsi, state + ".png"), optimize=True)
        icon(worn).save(os.path.join(rsi, "icon.png"), optimize=True)
        meta = {
            "version": 1,
            "license": LICENSE,
            "copyright": credit,
            "size": {"x": 32, "y": 32},
            "states": [{"name": "icon"}, {"name": state, "directions": 4}],
        }
        with open(os.path.join(rsi, "meta.json"), "w", encoding="utf-8", newline="\n") as handle:
            json.dump(meta, handle, indent=2)
            handle.write("\n")
        print("wrote", os.path.relpath(rsi, os.path.join(OUT, "..", "..", "..", "..", "..")))


if __name__ == "__main__":
    main()
