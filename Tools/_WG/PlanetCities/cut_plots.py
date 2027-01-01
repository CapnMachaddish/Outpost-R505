"""Cuts city plots out of maps we have, by the list in plots.yml, and checks each one.

    python Tools/_WG/PlanetCities/cut_plots.py                 cut every plot that isn't there yet
    python Tools/_WG/PlanetCities/cut_plots.py --force NAME    cut these again, over whatever a mapper changed
    python Tools/_WG/PlanetCities/cut_plots.py --check         only check the plots that are there

A cut is a start for a mapper. Once somebody has worked on a plot, its file is what counts, so it is never cut again
unless asked for by name. Content.Server/_WG/PlanetCities/README.md has the rules a plot follows.
"""
from __future__ import annotations

import argparse
import base64
import math
import re
import struct
import sys
from collections import Counter, deque
from dataclasses import dataclass, field
from pathlib import Path

import yaml

ROOT = Path(__file__).resolve().parents[3]
LIST = Path(__file__).with_name("plots.yml")
STEP, LEAST, MOST = 4, 8, 32
# Quarter turns, counterclockwise, that bring a side of the source round to the south.
TURNS = {"South": 0, "West": 1, "North": 2, "East": 3}
# Pieces drawn for one side only. A quarter turn makes each the next one.
TURNED = [("Left", "Bottom", "Right", "Top"), ("MiddleHorizontal", "MiddleVertical", "MiddleHorizontal", "MiddleVertical")]
# Windows drawn for a wall that runs across, and what stands for each in one that runs up and down. Two have no such piece.
SIDEWAYS = {"N14WindowHouse": "N14WindowHouseVertical", "N14WindowHouseBroken": "N14WindowHouseBrokenVertical",
            "N14WindowRuins": "N14WindowRuinsVertical", "N14WindowRuinsBroken": "N14WindowRuinsVerticalBroken"}
UPDOWN = {**SIDEWAYS, "N14WindowHouseWood": "N14WindowHouseVertical", "N14WindowHouseWoodBroken": "N14WindowHouseBrokenVertical",
          "N14WindowRuinsDestroyed": "N14WindowRuinsVerticalBroken", **{v: k for k, v in SIDEWAYS.items()}}
SHELL = re.compile(r"^(?!.*(Rock|Fence|Decor|Barricade|Scrap|Substation|Spawner|Frame))((N14|CE|RMC|WG|CM)?Wall(?!mount)|Coyote\w*Oldwood|Window|.*Window|Grille|Airlock|BlastDoor|.*Door)")
DOOR = re.compile(r"^(?!.*(Mat|Bell|Decor))(Airlock|BlastDoor|.*Door)")
# Links to things outside of a plot, and what a map keeps for itself.
LOST = {"BallisticAmmoProvider", "DeviceLinkSink", "DeviceLinkSource", "DeviceList", "DeviceNetwork", "Godmode", "WarpPoint", "ApcPowerReceiver"}


class Loader(getattr(yaml, "CSafeLoader", yaml.SafeLoader)):
    """Reads maps without knowing the engine's types."""


Loader.add_multi_constructor("!", lambda loader, suffix, node: loader.construct_mapping(node) if isinstance(node, yaml.MappingNode) else None)


@dataclass
class Thing:
    uid: int
    proto: str
    parent: int | None
    x: float
    y: float
    rot: float
    parts: list[str]

    @property
    def tile(self) -> tuple[int, int]:
        return math.floor(self.x), math.floor(self.y)


@dataclass
class Source:
    """A saved map: the tiles and decals of its biggest grid, and every thing in it."""
    grid: int = 0
    tiles: dict[tuple[int, int], tuple[str, bytes]] = field(default_factory=dict)
    decals: list[tuple[dict, float, float]] = field(default_factory=list)
    things: dict[int, Thing] = field(default_factory=dict)
    held: dict[int, list[int]] = field(default_factory=dict)


def read(path: Path) -> Source:
    text = path.read_text(encoding="utf-8").replace("\r\n", "\n")
    start = text.index("\nentities:\n")
    tilemap = {int(k): v for k, v in yaml.load(text[:start], Loader=Loader)["tilemap"].items()}
    source, most = Source(), 0
    proto = ""
    for block in re.split(r"^(?=- proto: |  - uid: )", text[start + len("\nentities:\n"):], flags=re.M):
        if block.startswith("- proto: "):
            proto = block.split("\n", 1)[0][len("- proto: "):].strip('"')
            continue
        if not block.startswith("  - uid: "):
            continue
        uid = int(block.split("\n", 1)[0].split(": ")[1])
        parts = re.split(r"^(?=    - type: )", block.rstrip("\n") + "\n", flags=re.M)[1:]
        found = {part.split("\n", 1)[0][len("    - type: "):]: part for part in parts}
        if "MapGrid" in found:
            grid = yaml.load(found["MapGrid"], Loader=Loader)[0]
            if len(grid["chunks"]) > most:
                most, source.grid = len(grid["chunks"]), uid
                source.tiles = {}
                for key, chunk in grid["chunks"].items():
                    cx, cy = map(int, key.split(","))
                    raw = base64.b64decode(chunk["tiles"])
                    for i in range(256):
                        name = tilemap.get(struct.unpack_from("<i", raw, i * 7)[0], "Space")
                        if name != "Space":
                            source.tiles[cx * 16 + i % 16, cy * 16 + i // 16] = name, raw[i * 7 + 4:i * 7 + 7]
                nodes = yaml.load(found["DecalGrid"], Loader=Loader)[0]["chunkCollection"]["nodes"] if "DecalGrid" in found else []
                source.decals = [(node["node"], *map(float, str(at).split(","))) for node in nodes for at in node["decals"].values()]
            continue
        place = yaml.load(found.get("Transform", "    - type: Transform\n"), Loader=Loader)[0]
        x, y = map(float, str(place.get("pos", "0,0")).split(","))
        parent = place.get("parent")
        source.things[uid] = Thing(uid, proto, parent if isinstance(parent, int) else None, x, y, float(str(place.get("rot", "0")).split(" ")[0]),
                                   [part for name, part in found.items() if name != "Transform"])
        if isinstance(parent, int):
            source.held.setdefault(parent, []).append(uid)
    return source


def upright() -> set[str]:
    """The prototypes that always stand upright (noRot on their Transform), by their own word or a parent's."""
    said: dict[str, tuple[bool | None, list[str]]] = {}
    for path in (ROOT / "Resources" / "Prototypes").rglob("*.yml"):
        text = path.read_text(encoding="utf-8-sig", errors="replace").replace("\r\n", "\n")
        for block in re.split(r"^(?=- type: )", text, flags=re.M):
            if not block.startswith("- type: entity\n") or not (name := re.search(r"^  id: (\S+)", block, re.M)):
                continue
            parent = re.search(r"^  parent:(.*(?:\n  ?  ?- .*)*)", block, re.M)
            own = re.search(r"^  ?  ?- type: Transform\n(?:      ?.*\n|    [^-].*\n)*?\s+noRot: (\w+)", block, re.M)
            said[name.group(1)] = (own.group(1).lower() == "true" if own else None, re.findall(r"[\w-]+", re.sub(r"#.*", "", parent.group(1))) if parent else [])

    def stands(name: str, seen: frozenset[str] = frozenset()) -> bool | None:
        own, parents = said.get(name, (None, []))
        if own is not None or name in seen:
            return own
        return next((found for p in parents if (found := stands(p, seen | {name})) is not None), None)

    return {name for name in said if stands(name)}


def turn_name(proto: str, turns: int) -> str | None:
    """The piece that stands in for this one after some quarter turns, or None if it is no such piece."""
    for ring in TURNED:
        for i, side in enumerate(ring):
            if "Window" in proto and proto.endswith(side):
                return proto[:-len(side)] + ring[(i + turns) % 4]
    return UPDOWN.get(proto) if turns % 2 else None


def cut(source: Source, plot: dict, rules: dict, still: set[str]) -> tuple[dict, list, list, tuple[int, int]]:
    """The tiles, things and decals of one plot in its own frame, its street in the south, padded to a size that is allowed."""
    x0, y0, x1, y1 = map(int, str(plot["box"]).split(","))
    turns = TURNS[plot.get("front", "South")]
    size = x1 - x0 + 1, y1 - y0 + 1
    if turns % 2:
        size = size[1], size[0]
    full = tuple(max(LEAST, math.ceil(side / STEP) * STEP) for side in size)
    shift = (full[0] - size[0]) // 2, 0
    middle = (x0 + x1 + 1) / 2, (y0 + y1 + 1) / 2

    def place(x: float, y: float) -> tuple[float, float]:
        x, y = x - middle[0], y - middle[1]
        for _ in range(turns):
            x, y = -y, x
        return round(x + size[0] / 2 + shift[0], 4), round(y + size[1] / 2 + shift[1], 4)

    tiles = {(x, y): (rules["yard"], b"\0\0\0") for x in range(full[0]) for y in range(full[1])}
    for (x, y), (name, rest) in source.tiles.items():
        if x0 <= x <= x1 and y0 <= y <= y1:
            to = place(x + 0.5, y + 0.5)
            tiles[math.floor(to[0]), math.floor(to[1])] = rules["tiles"].get(name, name), rest

    things = []

    def take(uid: int, at: tuple[float, float] | None, rot: float) -> None:
        thing = source.things[uid]
        proto = rules["replace"].get(thing.proto, thing.proto)
        if proto is None or any(re.fullmatch(p, proto) for p in rules["drop"]):
            return
        if at is not None and turns and (piece := turn_name(proto, turns)):
            proto = piece
        elif at is not None and turns and proto not in still and not SHELL.match(proto):
            rot += turns * math.pi / 2
        parts = [part for part in thing.parts if part.split("\n", 1)[0][len("    - type: "):] not in LOST]
        me = len(things)
        things.append([proto, at or (thing.x, thing.y), math.remainder(rot, math.tau), uid, parts, thing.parent if at is None else None])
        for child in source.held.get(uid, []):
            take(child, None, source.things[child].rot)
        things[me][4] = parts

    skip = {tuple(map(int, str(at).split(","))) for at in plot.get("without", [])}
    for uid in source.held.get(source.grid, []):
        thing = source.things[uid]
        if x0 <= thing.tile[0] <= x1 and y0 <= thing.tile[1] <= y1 and thing.tile not in skip:
            take(uid, place(thing.x, thing.y), thing.rot)
    decals = []
    for node, x, y in source.decals:
        if x0 <= x + 0.5 <= x1 + 1 and y0 <= y + 0.5 <= y1 + 1:
            to = place(x + 0.5, y + 0.5)
            angle = float(str(node.get("angle", "0")).split(" ")[0]) + turns * math.pi / 2
            decals.append(({**node, "angle": angle}, to[0] - 0.5, to[1] - 0.5))
    for proto, at in [(add["proto"], add["at"]) for add in plot.get("add", [])]:
        x, y = map(int, str(at).split(","))
        things.append([proto, (x + 0.5, y + 0.5), 0.0, 0, [], None])
    return tiles, things, decals, full


def walls(things: list, full: tuple[int, int]) -> tuple[set, set, set]:
    """Where walls and doors stand, and which tiles they shut in."""
    shell = {(math.floor(t[1][0]), math.floor(t[1][1])) for t in things if t[5] is None and SHELL.match(t[0])}
    doors = {(math.floor(t[1][0]), math.floor(t[1][1])) for t in things if t[5] is None and DOOR.match(t[0])}
    todo = deque((x, y) for x in range(-1, full[0] + 1) for y in range(-1, full[1] + 1) if x in (-1, full[0]) or y in (-1, full[1]))
    out = set(todo)
    while todo:
        x, y = todo.popleft()
        for n in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
            if n not in out and n not in shell and -1 <= n[0] <= full[0] and -1 <= n[1] <= full[1]:
                out.add(n)
                todo.append(n)
    return shell, doors, {(x, y) for x in range(full[0]) for y in range(full[1])} - out


def faults(things: list, full: tuple[int, int]) -> list[str]:
    """What a mapper has to look at: no way in from the street, rooms nobody can reach, nothing under a roof."""
    shell, doors, inside = walls(things, full)
    found = []
    fronts = {d for d in doors if d[1] == 0}
    if not fronts:
        found.append("no door on the street")
    todo, seen = deque(fronts), set(fronts)
    while todo:
        x, y = todo.popleft()
        for n in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
            if n in inside and n not in seen and (n not in shell or n in doors):
                seen.add(n)
                todo.append(n)
    rooms = {t for t in inside if t not in shell}
    if len(rooms) < 12:
        found.append("no closed rooms, so there is a gap in the outer wall")
    elif shut := rooms - seen:
        found.append(f"{len(shut)} of {len(rooms)} floor tiles can't be reached from the street")
    return found


def saved(path: Path, rules: dict) -> list[str]:
    """What is wrong with a plot as its file is now, whether it was cut or a mapper has worked on it."""
    try:
        # All of it first: read only looks into the parts a cut needs.
        yaml.load(path.read_text(encoding="utf-8"), Loader=Loader)
        source = read(path)
    except Exception as e:  # Whatever is wrong with the file, the others are still to be checked.
        return [f"can't be read: {type(e).__name__}: {e}"]
    if not source.tiles or not source.things:
        return ["there is nothing in it"]

    full = max(x for x, _ in source.tiles) + 1, max(y for _, y in source.tiles) + 1
    things = [[t.proto, (t.x, t.y), t.rot, t.uid, t.parts, None if t.parent == source.grid else t.parent]
              for t in source.things.values() if not t.proto.startswith("WGCity")]
    found = faults(things, full)
    if any(side % STEP or not LEAST <= side <= MOST for side in full):
        found.append(f"{full[0]}x{full[1]} is no size a plot can have")
    for proto, count in sorted(Counter(t[0] for t in things).items()):
        if proto in rules["replace"]:
            found.append(f"{count} {proto}, which should be {rules['replace'][proto]}")
        elif any(re.fullmatch(p, proto) for p in rules["drop"]):
            found.append(f"{count} {proto}, which has no place in a plot")
    return found


def write(path: Path, tiles: dict, things: list, decals: list, full: tuple[int, int]) -> None:
    shell, doors, inside = walls(things, full)
    for x, y in sorted(doors):
        if y == 0:
            things.append(["WGCityFrontDoor", (x + 0.5, y + 0.5), 0.0, 0, [], None])
        elif y == full[1] - 1:
            things.append(["WGCityBackDoor", (x + 0.5, y + 0.5), 0.0, 0, [], None])

    names = ["Space"] + sorted({name for name, _ in tiles.values()})
    chunks: dict[tuple[int, int], bytearray] = {}
    for (x, y), (name, rest) in tiles.items():
        chunk = chunks.setdefault((x // 16, y // 16), bytearray(struct.pack("<iBBB", 0, 0, 0, 0) * 256))
        chunk[((y % 16) * 16 + x % 16) * 7:((y % 16) * 16 + x % 16) * 7 + 7] = struct.pack("<i", names.index(name)) + rest
    roof: dict[tuple[int, int], int] = {}
    for x, y in inside:
        roof[x // 8, y // 8] = roof.get((x // 8, y // 8), 0) | 1 << ((y % 8) * 8 + x % 8)

    # New numbers for everything, and the same ones wherever a container names what it holds.
    numbers = {thing[3]: i for i, thing in enumerate(things, 2) if thing[3]}
    lines = ["meta:", "  format: 7", "  category: Grid", "  engineVersion: 299.0.0", '  forkId: ""', '  forkVersion: ""', "  time: 01/01/2027 00:00:00",
             f"  entityCount: {len(things) + 1}", "maps: []", "grids:", "- 1", "orphans:", "- 1", "nullspace: []", "tilemap:"]
    lines += [f"  {i}: {name}" for i, name in enumerate(names)]
    lines += ["entities:", '- proto: ""', "  entities:", "  - uid: 1", "    components:", "    - type: MetaData", "    - type: Transform",
              "      parent: invalid", "    - type: MapGrid", "      chunks:"]
    for (x, y), raw in sorted(chunks.items()):
        lines += [f"        {x},{y}:", f"          ind: {x},{y}", f"          tiles: {base64.b64encode(bytes(raw)).decode()}", "          version: 7"]
    lines += ["    - type: Roof", "      data:"] + [f"        {x},{y}: {mask}" for (x, y), mask in sorted(roof.items())]
    if decals:
        lines += ["    - type: DecalGrid", "      chunkCollection:", "        version: 2", "        nodes:"]
        alike: dict[str, list[str]] = {}
        for i, (node, x, y) in enumerate(sorted(decals, key=lambda d: (d[0]["id"], d[1], d[2]))):
            angle = math.remainder(node["angle"], math.tau)
            head = [f"            {key}: {quoted(node[key])}" for key in ("cleanable", "zIndex", "color", "id") if key in node]
            if abs(angle) > 1e-6:
                head.append(f"            angle: {angle:g} rad")
            alike.setdefault("\n".join(head), []).append(f"            {i}: {x:g},{y:g}")
        for head, at in alike.items():
            lines += ["        - node:", head, "          decals:"] + at
    order = sorted(range(len(things)), key=lambda i: things[i][0])
    last = None
    for i in order:
        proto, (x, y), rot, _, parts, parent = things[i]
        if proto != last:
            lines += [f"- proto: {proto}", "  entities:"]
            last = proto
        lines += [f"  - uid: {i + 2}", "    components:", "    - type: Transform"]
        if abs(rot) > 1e-6:
            lines.append(f"      rot: {rot:.16g} rad")
        lines += [f"      pos: {x:g},{y:g}", f"      parent: {numbers.get(parent, 1) if parent else 1}"]
        for part in parts:
            # Where things lie in a storage goes by their numbers, so it is lost with the first of them that stays behind.
            if part.startswith("    - type: Storage\n"):
                held = [int(uid) for uid in re.findall(r"^        (\d+):$", part, re.M)]
                if any(uid not in numbers for uid in held):
                    continue
                part = re.sub(r"(?m)^        (\d+):$", lambda m: f"        {numbers[int(m.group(1))]}:", part)
            lines.append(re.sub(r"(?m)^(\s+- |\s+ent: )(\d+)$", lambda m: f"{m.group(1)}{numbers.get(int(m.group(2)), 'invalid')}" if "Container" in part[:40] or "Slots" in part[:40] else m.group(0), part.rstrip("\n")))
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text("\n".join(lines) + "\n...\n", encoding="utf-8", newline="\n")


def quoted(value: object) -> str:
    return f"'{value}'" if isinstance(value, str) and value.startswith("#") else str(value)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--force", nargs="+", default=[], metavar="NAME")
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    listed = yaml.safe_load(LIST.read_text(encoding="utf-8"))
    rules = {"yard": listed["yard"], "tiles": listed.get("tiles") or {}, "replace": listed.get("replace") or {}, "drop": listed.get("drop") or []}
    still = set() if args.check else upright()
    bad = 0
    for origin in listed["maps"]:
        source = None
        for plot in origin["plots"]:
            path = ROOT / origin["to"] / plot["district"] / f"{plot['name']}_ground.yml"
            if args.check:
                found = saved(path, rules) if path.exists() else ["not cut yet"]
                bad += bool(found)
                print(f"{plot['name']}: {'; '.join(found) or 'ok'}")
                continue
            if path.exists() and plot["name"] not in args.force:
                continue
            source = source or read(ROOT / origin["map"])
            tiles, things, decals, full = cut(source, plot, rules, still)
            found = faults(things, full)
            write(path, tiles, things, decals, full)
            bad += bool(found)
            kinds = Counter(t[0] for t in things)
            print(f"{plot['name']}: {full[0]}x{full[1]}, {len(things)} things of {len(kinds)} kinds" + "".join(f"; {f}" for f in found))
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main())
