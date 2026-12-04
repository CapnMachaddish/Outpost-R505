"""Body rig render experiment: clothing drawn for humans, refitted to other body shapes.

A body is a folder with body.png (the art), masks/<part>.png (each part's whole silhouette) and rig.json (which
human part each one wears the clothing of). Images hold the four facings as an RSI does: south, north, east, west
in a 2x2 grid. From those this writes one displacement map per clothing slot, in the game's own format, and
contact sheets of real garments drawn through the maps exactly as displacement.swsl would draw them.

    python rig.py --repo <Wolfgate checkout> --bodies bodies --out out
"""
import argparse
import json
import os

import numpy as np
from PIL import Image, ImageDraw
from scipy.ndimage import distance_transform_edt

FACINGS = ("south", "north", "east", "west")
CELL = 32  # clothing is drawn in a 32x32 frame; a map can't move a pixel out of it
TEXTURES = "Resources/Textures"
HUMAN = "Mobs/Species/Human/parts.rsi"
# The human base layers in the order the game draws them (Entities/Mobs/Species/base.yml).
HUMAN_LAYERS = (
    ("torso", "torso_m"), ("head", "head_m"), ("r_arm", "r_arm"), ("l_arm", "l_arm"), ("r_leg", "r_leg"),
    ("l_leg", "l_leg"), ("l_foot", "l_foot"), ("r_foot", "r_foot"), ("l_hand", "l_hand"), ("r_hand", "r_hand"),
)
HUMAN_PARTS = [name for name, _ in HUMAN_LAYERS]

# Clothing slots in draw order, with the equipped state each uses.
SLOTS = (
    ("jumpsuit", "INNERCLOTHING"), ("gloves", "HAND"), ("shoes", "FEET"), ("outerClothing", "OUTERCLOTHING"),
    ("eyes", "EYES"), ("belt", "BELT"), ("back", "BACKPACK"), ("mask", "MASK"), ("head", "HELMET"), ("neck", "NECK"),
)
# The human parts a slot dresses. An extra part (a second pair of arms) only wears the slots of its source part,
# so a backpack isn't drawn again on the lower arms.
SLOT_PARTS = {
    "jumpsuit": {"torso", "l_arm", "r_arm", "l_leg", "r_leg"},
    "outerClothing": set(HUMAN_PARTS),
    "gloves": {"l_hand", "r_hand", "l_arm", "r_arm"},
    "shoes": {"l_foot", "r_foot", "l_leg", "r_leg"},
    "head": {"head"}, "mask": {"head"}, "eyes": {"head"},
    "back": {"torso"}, "belt": {"torso"}, "neck": {"torso", "head"},
}
EXTRA_REACH = 1  # an extra part wears the clothing on its source part and this many pixels around it
INPAINT_REACH = 4  # how far to look for cloth when the pixel a part should wear is hidden behind another part
DRAPE_COVER = 0.6  # a garment drapes a part that stands in for human parts once it covers this much of them
DRAPE_SLOTS = ("jumpsuit", "outerClothing")  # boots cover much of a leg too, and would repaint a taur boot brown

C = "Clothing/"
GARMENTS = {
    "jumpsuit": [C + "Uniforms/Jumpsuit/" + n + ".rsi" for n in
                 ("engineering", "security", "captain", "scientist", "chef", "clown", "medical", "detective")]
                + [C + "Uniforms/Jumpskirt/captain.rsi", C + "Uniforms/Jumpskirt/medical.rsi"],
    "outerClothing": [C + "OuterClothing/" + n + ".rsi" for n in
                      ("Hardsuits/engineering", "Hardsuits/security", "Hardsuits/syndicate", "Suits/eva",
                       "Coats/labcoat", "WinterCoats/coat", "Coats/detective", "Coats/hos_trenchcoat",
                       "Armor/security", "Vests/hazard", "Misc/apronchef")],
    "head": [C + "Head/" + n + ".rsi" for n in
             ("Hardsuits/engineering", "Hardsuits/security", "Hardsuits/syndicate", "Helmets/eva", "Helmets/security",
              "Hardhats/yellow", "Welding/welding", "Hats/beret", "Hats/tophat", "Hats/capcap", "Hats/chefhat")],
    "gloves": [C + "Hands/Gloves/" + n + ".rsi" for n in ("Color/yellow", "combat", "latex", "captain")],
    "shoes": [C + "Shoes/" + n + ".rsi" for n in
              ("Boots/jackboots", "Boots/workboots", "Boots/magboots", "Boots/winterboots", "Specific/clown")],
    "back": [C + "Back/" + n + ".rsi" for n in
             ("Backpacks/backpack", "Backpacks/engineering", "Satchels/satchel", "Duffels/duffel")],
    "belt": [C + "Belt/utility.rsi", C + "Belt/security.rsi"],
    "mask": [C + "Mask/gas.rsi", C + "Mask/breath.rsi"],
    "eyes": [C + "Eyes/Glasses/sunglasses.rsi", C + "Eyes/Glasses/meson.rsi"],
    "neck": [C + "Neck/Scarfs/red.rsi", C + "Neck/Cloaks/cap.rsi", C + "Neck/mantles/capmantle.rsi"],
}
OUTFITS = {
    "engineer": {"jumpsuit": "Jumpsuit/engineering", "gloves": "Color/yellow", "shoes": "workboots",
                 "belt": "utility", "head": "Hardhats/yellow", "back": "Backpacks/engineering"},
    "security": {"jumpsuit": "Jumpsuit/security", "outerClothing": "Armor/security", "head": "Helmets/security",
                 "shoes": "jackboots", "gloves": "combat", "eyes": "sunglasses", "belt": "security"},
    "captain": {"jumpsuit": "Jumpsuit/captain", "head": "capcap", "neck": "capmantle", "gloves": "captain",
                "shoes": "jackboots", "back": "Satchels/satchel"},
    "scientist": {"jumpsuit": "scientist", "outerClothing": "labcoat", "eyes": "meson", "gloves": "latex",
                  "shoes": "workboots", "back": "Backpacks/backpack"},
    "eng hardsuit": {"jumpsuit": "Jumpsuit/engineering", "outerClothing": "Hardsuits/engineering",
                     "head": "Hardsuits/engineering", "shoes": "magboots", "gloves": "Color/yellow"},
    "nukie": {"outerClothing": "Hardsuits/syndicate", "head": "Hardsuits/syndicate", "mask": "gas",
              "shoes": "jackboots", "gloves": "combat", "back": "Duffels/duffel"},
    "eva": {"jumpsuit": "Jumpsuit/medical", "outerClothing": "Suits/eva", "head": "Helmets/eva", "mask": "breath",
            "shoes": "winterboots"},
    "winter skirt": {"jumpsuit": "Jumpskirt/medical", "outerClothing": "WinterCoats/coat", "neck": "Scarfs/red",
                     "shoes": "winterboots"},
    "detective": {"jumpsuit": "detective", "outerClothing": "Coats/detective", "head": "tophat",
                  "shoes": "jackboots"},
    "chef": {"jumpsuit": "chef", "outerClothing": "apronchef", "head": "chefhat", "shoes": "clown"},
}
BACKDROP = (58, 62, 72, 255)


def load_state(rsi, state):
    """An RSI state's first frame per facing, or None if the RSI lacks it or isn't 32x32."""
    with open(os.path.join(rsi, "meta.json"), encoding="utf-8-sig") as file:
        meta = json.load(file)
    entry = next((s for s in meta["states"] if s["name"] == state), None)
    width, height = meta["size"]["x"], meta["size"]["y"]
    if entry is None or (width, height) != (CELL, CELL):
        return None
    frames = len(entry["delays"][0]) if "delays" in entry else 1
    sheet = Image.open(os.path.join(rsi, state + ".png")).convert("RGBA")
    columns = sheet.width // width
    cells = []
    for facing in range(4):
        index = (facing if entry.get("directions", 1) == 4 else 0) * frames
        x, y = (index % columns) * width, (index // columns) * height
        cells.append(np.array(sheet.crop((x, y, x + width, y + height))))
    return cells


def load_equipped(rsi, tag):
    for state in ("equipped-" + tag, "off-equipped-" + tag, "on-equipped-" + tag):
        cells = load_state(rsi, state)
        if cells is not None:
            return cells
    return None


def split(image, size):
    """The four facings of a 2x2 sheet."""
    width, height = size
    return [np.array(image.crop(((i % 2) * width, (i // 2) * height, (i % 2 + 1) * width, (i // 2 + 1) * height)))
            for i in range(4)]


def join(cells):
    height, width = cells[0].shape[:2]
    sheet = Image.new("RGBA", (width * 2, height * 2))
    for i, cell in enumerate(cells):
        sheet.paste(Image.fromarray(cell), ((i % 2) * width, (i // 2) * height))
    return sheet


def owners(masks):
    """Which mask shows at each pixel when they are drawn in order, -1 where none does."""
    out = np.full(masks[0].shape, -1)
    for index, mask in enumerate(masks):
        out[mask] = index
    return out


def nearest(mask):
    """For every pixel, how far the nearest pixel of the mask is and where."""
    if not mask.any():
        return np.full(mask.shape, np.inf), None
    distance, where = distance_transform_edt(~mask, return_indices=True)
    return distance, where


class Human:
    """What a garment is drawn for: each human part's silhouette and what shows of it, per facing."""

    def __init__(self, repo):
        folder = os.path.join(repo, TEXTURES, HUMAN)
        sprites = [load_state(folder, state) for _, state in HUMAN_LAYERS]
        self.full = [[sprite[f][:, :, 3] > 0 for sprite in sprites] for f in range(4)]
        self.shown = [owners(self.full[f]) for f in range(4)]
        self.cell, self.near = [], []
        for f in range(4):
            self.near.append([nearest(self.shown[f] == p) for p in range(len(HUMAN_PARTS))])
            # The nearest part to each pixel; the earlier part wins a tie, as in build_map.
            self.cell.append(np.argmin([distance for distance, _ in self.near[f]], axis=0))


class Body:
    def __init__(self, folder):
        self.name = os.path.basename(folder)
        with open(os.path.join(folder, "rig.json"), encoding="utf-8") as file:
            rig = json.load(file)
        self.canvas = tuple(rig["canvas"])
        self.window = tuple(rig["window"])
        self.parts = rig["parts"]
        self.order = [rig.get("order_" + facing, rig["order"]) for facing in FACINGS]
        self.art = split(Image.open(os.path.join(folder, "body.png")).convert("RGBA"), self.canvas)
        self.full = {}
        for name in self.parts:
            mask = Image.open(os.path.join(folder, "masks", name + ".png")).convert("RGBA")
            self.full[name] = [cell[:, :, 3] > 0 for cell in split(mask, self.canvas)]

    def shown(self, facing):
        order = self.order[facing]
        return order, owners([self.full[name][facing] for name in order])


def _rows(mask):
    """Each row's first and last column, with empty rows inside the silhouette taking the nearest row's."""
    ys = np.where(mask.any(axis=1))[0]
    if len(ys) == 0:
        return None
    top, bottom = ys[0], ys[-1]
    first, last = np.zeros(mask.shape[0], int), np.zeros(mask.shape[0], int)
    for y in range(top, bottom + 1):
        row = ys[np.argmin(np.abs(ys - y))]
        xs = np.where(mask[row])[0]
        first[y], last[y] = xs[0], xs[-1]
    return top, bottom, first, last


def _spread(position, start, end, source_start, source_end):
    """Where `position` in start..end falls in source_start..source_end, ends meeting ends."""
    if end == start:
        return (source_start + source_end) // 2
    return source_start + int(np.floor((position - start) * (source_end - source_start) / (end - start) + 0.5))


def fit(target, source):
    """For every pixel, the pixel of `source` it wears when `source` is reshaped into `target`.

    Rows are spread over rows and each row's span over the matching span; outside the silhouette a pixel keeps
    its distance from the edge, so loose cloth around a part follows it.
    """
    target_rows, source_rows = _rows(target), _rows(source)
    if target_rows is None or source_rows is None:
        return None
    top, bottom, first, last = target_rows
    source_top, source_bottom, source_first, source_last = source_rows
    height, width = target.shape
    xs, ys = np.zeros((height, width), int), np.zeros((height, width), int)
    for y in range(height):
        row = min(max(y, top), bottom)
        source_row = _spread(row, top, bottom, source_top, source_bottom)
        for x in range(width):
            column = min(max(x, first[row]), last[row])
            source_column = _spread(column, first[row], last[row], source_first[source_row], source_last[source_row])
            xs[y, x] = source_column + x - column
            ys[y, x] = source_row + y - row
    return xs, ys


def build_map(body, human, facing, slot):
    """The displacement map that dresses `body` in a human garment of `slot`, for one facing.

    Red and green are how far right and down of a pixel the garment is sampled, around 128; alpha 0 draws nothing.
    Also returns how many shown pixels of dressed parts lie outside the clothing frame.
    """
    width, height = body.canvas
    left, top = body.window
    order, shown = body.shown(facing)
    out = np.zeros((CELL, CELL, 4), np.uint8)

    # Each pixel goes to the nearest part: a part with no clothing only keeps its own pixels (so it crops what is
    # under it), an extra part its own and a margin, and any other part everything nearer to it than to the rest.
    claim = np.full((height, width), -1)
    best = np.full((height, width), np.inf)
    for index, name in enumerate(order):
        part = body.parts[name]
        distance, _ = nearest(shown == index)
        if part.get("source") is None:
            reach = 0
        elif part.get("extra"):
            reach = EXTRA_REACH if part["source"] in SLOT_PARTS[slot] else 0
        else:
            reach = np.inf
        mine = (distance <= reach) & (distance < best)
        claim[mine], best[mine] = index, distance[mine]

    outside = 0
    for index, name in enumerate(order):
        part = body.parts[name]
        if part.get("source") is None or not (claim == index).any():
            continue
        p = HUMAN_PARTS.index(part["source"])
        source = np.zeros((height, width), bool)
        source[top:top + CELL, left:left + CELL] = human.full[facing][p]
        fitted = fit(body.full[name][facing], source)
        if fitted is None:
            continue
        distance, where = human.near[facing][p]
        for y, x in zip(*np.where(claim == index)):
            wx, wy = x - left, y - top
            if not (0 <= wx < CELL and 0 <= wy < CELL):
                outside += shown[y, x] == index
                continue
            sx, sy = fitted[0][y, x] - left, fitted[1][y, x] - top
            if not (0 <= sx < CELL and 0 <= sy < CELL):
                continue
            if part.get("extra"):
                if distance[sy, sx] > EXTRA_REACH or human.cell[facing][sy, sx] != p:
                    continue
            elif human.cell[facing][sy, sx] != p:
                # The cloth this pixel should wear is hidden behind another part (a sleeve over the chest in a
                # side view): take the nearest cloth of this part that does show.
                if not human.full[facing][p][sy, sx] or where is None or distance[sy, sx] > INPAINT_REACH:
                    continue
                sy, sx = where[0][sy, sx], where[1][sy, sx]
            out[wy, wx] = (128 + sx - wx, 128 + sy - wy, 0, 255)
    return out, outside


def apply(garment, displacement):
    """A garment drawn through a displacement map, as displacement.swsl draws it."""
    out = np.zeros_like(garment)
    ys, xs = np.where(displacement[:, :, 3] > 0)
    sx = xs + displacement[ys, xs, 0].astype(int) - 128
    sy = ys + displacement[ys, xs, 1].astype(int) - 128
    inside = (sx >= 0) & (sx < CELL) & (sy >= 0) & (sy < CELL)
    out[ys[inside], xs[inside]] = garment[sy[inside], sx[inside]]
    return out


def _light(pixels):
    return pixels[..., 0] * 0.299 + pixels[..., 1] * 0.587 + pixels[..., 2] * 0.114


def drape(body, human, facing, slot, garment):
    """Parts no clothing fits (a taur's barrel), repainted in the colours the garment has on the human parts
    they stand in for: the art keeps its shading, its tones take the garment's from dark to light.

    Not a displacement map: in game this would be a copy of the body layer under a palette shader.
    """
    order, shown = body.shown(facing)
    out = np.zeros_like(body.art[facing])
    for index, name in enumerate(order):
        stands = body.parts[name].get("drape")
        if not stands:
            continue
        # Measured on the parts the slot dresses: a jumpsuit covers legs, not feet.
        parts = [HUMAN_PARTS.index(part) for part in stands if part in SLOT_PARTS[slot]]
        cloth, skin = [], 0
        for f in range(4):
            on = np.isin(human.shown[f], parts)
            skin += on.sum()
            cloth.append(garment[f][on & (garment[f][:, :, 3] > 0)])
        cloth = np.concatenate(cloth)
        if len(cloth) < DRAPE_COVER * skin:
            continue
        cloth = cloth[np.argsort(_light(cloth), kind="stable")]
        mine = shown == index
        tones = _light(body.art[facing][mine])
        whole = np.sort(np.concatenate([_light(cell[body.full[name][f]]) for f, cell in enumerate(body.art)]))
        # A tone sits in the middle of its share of the art, so the body's main tone takes the garment's main colour.
        rank = (np.searchsorted(whole, tones, side="left") + np.searchsorted(whole, tones, side="right")) / 2
        rank = rank / max(len(whole), 1)
        out[mine] = cloth[np.minimum((rank * len(cloth)).astype(int), len(cloth) - 1)]
        out[mine, 3] = 255
    return out


def dress(body, maps, facing, worn, human=None):
    """The body's art with garments ({slot: cells}) drawn over it; with `human`, draped too."""
    image = Image.fromarray(body.art[facing])
    for slot, _ in SLOTS:
        if slot in worn:
            if human is not None and slot in DRAPE_SLOTS:
                image.alpha_composite(Image.fromarray(drape(body, human, facing, slot, worn[slot])))
            layer = apply(worn[slot][facing], maps[slot][facing])
            image.alpha_composite(Image.fromarray(layer), body.window)
    return image


def sheet(rows, scale, title):
    """A contact sheet: rows of (label, images), enlarged, on the game's dark backdrop."""
    pad, label = 2, 96
    height = max(image.height for _, images in rows for image in images)
    width = max(sum(image.width + pad for image in images) for _, images in rows)
    out = Image.new("RGBA", (label + width * scale, 14 + len(rows) * (height + pad) * scale), BACKDROP)
    draw = ImageDraw.Draw(out)
    draw.text((4, 2), title, fill=(255, 255, 255, 255))
    for r, (name, images) in enumerate(rows):
        y = 14 + r * (height + pad) * scale
        draw.text((4, y + height * scale // 2), name, fill=(220, 220, 220, 255))
        x = label
        for image in images:
            big = image.resize((image.width * scale, image.height * scale), Image.NEAREST)
            out.alpha_composite(big, (x, y))
            x += (image.width + pad) * scale
    return out


def pick(garments, slot, name):
    for path, cells in garments[slot]:
        if path.endswith(name + ".rsi"):
            return cells
    raise KeyError(f"{slot}: {name}")


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--repo", default=".")
    parser.add_argument("--bodies", default="bodies")
    parser.add_argument("--out", default="out")
    parser.add_argument("--scale", type=int, default=4)
    args = parser.parse_args()

    human = Human(args.repo)
    garments = {}
    for slot, tag in SLOTS:
        garments[slot] = []
        for path in GARMENTS[slot]:
            cells = load_equipped(os.path.join(args.repo, TEXTURES, path), tag)
            if cells is None:
                print(f"skipped {path}: no 32x32 equipped-{tag}")
            else:
                garments[slot].append((path, cells))

    bodies = [Body(os.path.join(args.bodies, name)) for name in sorted(os.listdir(args.bodies))]
    bodies.sort(key=lambda body: body.name != "human")
    os.makedirs(args.out, exist_ok=True)
    maps = {}
    for body in bodies:
        maps[body.name] = {}
        folder = os.path.join(args.out, "maps", body.name + ".rsi")
        os.makedirs(folder, exist_ok=True)
        for slot, _ in SLOTS:
            built = [build_map(body, human, facing, slot) for facing in range(4)]
            maps[body.name][slot] = [cells for cells, _ in built]
            join(maps[body.name][slot]).save(os.path.join(folder, slot + ".png"))
            if slot == "outerClothing":
                print(f"{body.name}: pixels of dressed parts outside the clothing frame, per facing:",
                      [int(outside) for _, outside in built])
        meta = {"version": 1, "license": "CC-BY-SA-3.0", "copyright": "Generated by rig.py",
                "size": {"x": CELL, "y": CELL}, "load": {"srgb": False},
                "states": [{"name": slot, "directions": 4} for slot, _ in SLOTS]}
        with open(os.path.join(folder, "meta.json"), "w", encoding="utf-8") as file:
            json.dump(meta, file, indent=2)

    # A garment made for a human must come out untouched on a human.
    reference = next((body for body in bodies if body.name == "human"), None)
    if reference is not None:
        for slot, _ in SLOTS:
            for facing in range(4):
                for _, cells in garments[slot]:
                    drawn = apply(cells[facing], maps["human"][slot][facing])
                    assert (drawn == cells[facing])[cells[facing][:, :, 3] > 0].all(), (slot, FACINGS[facing])
        print("human: every garment comes out unchanged")

    def faces(body, worn, draped=False):
        return [dress(body, maps[body.name], facing, worn, human if draped else None) for facing in range(4)]

    rows = []
    for name, outfit in [("bare", {})] + list(OUTFITS.items()):
        worn = {slot: pick(garments, slot, item) for slot, item in outfit.items()}
        rows.append((name, [image for body in bodies for image in faces(body, worn)]))
    sheet(rows, 3, "outfits: " + ", ".join(body.name for body in bodies) + " (south, north, east, west each)") \
        .save(os.path.join(args.out, "outfits.png"))

    for body in bodies:
        if body.name == "human":
            continue
        rows = []
        for name, outfit in [("bare", {})] + list(OUTFITS.items()):
            worn = {slot: pick(garments, slot, item) for slot, item in outfit.items()}
            draped = any(part.get("drape") for part in body.parts.values())
            rows.append((name, faces(body, worn) + (faces(body, worn, True) if draped else [])))
        title = body.name + ": outfits" + (" (cropped, then draped)" if draped else "")
        sheet(rows, 4 if draped else 6, title).save(os.path.join(args.out, body.name + "_outfits.png"))
        for slot, _ in SLOTS:
            rows = []
            for path, cells in garments[slot]:
                name = "/".join(path[:-4].split("/")[-2:])
                images = faces(reference, {slot: cells}) if reference else []
                rows.append((name[-15:], images + faces(body, {slot: cells})))
            if rows:
                sheet(rows, args.scale, f"{body.name}: {slot} (human, then {body.name})") \
                    .save(os.path.join(args.out, f"{body.name}_{slot}.png"))


if __name__ == "__main__":
    main()
