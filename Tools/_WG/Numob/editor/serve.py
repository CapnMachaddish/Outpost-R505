"""Serves the numob behaviour editor on localhost and reads and writes the behaviour prototypes for it: every numob
prototype, and the HTN compounds, traits and families of every other Wolfgate module.

    python Tools/_WG/Numob/editor/serve.py          # then open the printed address
    python Tools/_WG/Numob/editor/serve.py --check  # re-emits every prototype it edits and reports any that change
    python Tools/_WG/Numob/editor/serve.py --dump   # prints the data the page loads, for validate.mjs
"""

import argparse
import json
import re
import socket
import sys
import webbrowser
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import numob_yaml  # noqa: E402

EDITOR = Path(__file__).resolve().parent
REPO = EDITOR.parents[3]
PROTOTYPES = REPO / "Resources" / "Prototypes" / "_WG"
NUMOB = "Numob"
SCHEMA = REPO / "Tools" / "_WG" / "Numob" / "numob_nodes.json"
SOURCES = [REPO / "Content.Server"]
KINDS = {"htnCompound", "mobFamily", "mobTrait"}
_KIND_LINE = re.compile(rb"^- type:[ \t]*(?:htnCompound|mobTrait|mobFamily)[ \t]*\r?$", re.MULTILINE)
STATIC = {".html": "text/html", ".js": "text/javascript", ".css": "text/css"}

_CLASS = re.compile(r"((?:[ \t]*///[^\n]*\n)+)(?:[ \t]*\[[^\n]*\n)*[ \t]*public[^\n{]*\bclass\s+(\w+)")
_MEMBER = re.compile(r"((?:[ \t]*///[^\n]*\n)+)((?:[ \t]*\[[^\n]*\n)*)[ \t]*public\s+[^\n;=({]*?\b(\w+)\s*(?:=|;|\{)")


# Supply missing or misleading help without editing upstream or ported sources.
EDITOR_SUMMARIES = {
    "AddFloatOperator": "Add to the number stored in the key.",
    "AltInteractOperator": "Use the target's alternate action.",
    "ContainerOperator": "Save the outermost container as a target.",
    "EquipOperator": "Pick up the selected item.",
    "EscapeOperator": "Try to open the container, then break out if trapped.",
    "FaunaEatCorpseOperator": "Eat or cocoon the selected corpse.",
    "FaunaEmoteOperator": "Show the selected emote.",
    "FaunaGunOperator": "Fire until empty, then allow another action.",
    "FaunaHealthBelowPrecondition": "Health is below the selected fraction.",
    "FaunaInflatedPrecondition": "Check whether the creature is inflated or deflated.",
    "GunAmmoPrecondition": "Check the selected gun's ammo fraction, including both limits.",
    "GunOperator": "Fire at the selected target.",
    "HandcuffedPrecondition": "Check for full or partial hand restraints.",
    "HasOrdersPrecondition": "Match the current order.",
    "HungryPrecondition": "Hunger has reached the selected level or worse.",
    "InteractWithOperator": "Interact with the selected entity.",
    "JukeOperator": "Dodge using the selected movement pattern.",
    "KeyBoolEqualsPrecondition": "Check a true or false value.",
    "KeyEqualsPrecondition": "Check a stored value for an exact match.",
    "KeyExistsPrecondition": "Check whether the key has a value.",
    "KeyFloatEqualsPrecondition": "Check whether the stored number equals the given value.",
    "KeyFloatGreaterPrecondition": "The stored number exceeds the given value.",
    "KeyFloatLessPrecondition": "The stored number falls below the given value.",
    "KeyNotExistsPrecondition": "Check whether the key is unset.",
    "MedibotInjectOperator": "Inject the selected patient.",
    "MoveToOperator": "Move within range of the destination.",
    "NoOperator": "Finish immediately without taking an action.",
    "PickFleePointOperator": "Choose a reachable spot farther from the threat.",
    "PickNearbyInjectableOperator": "Find a nearby patient for the medibot.",
    "PickPathfindPointOperator": "Choose a random pathfinding marker on this grid.",
    "PickRandomRotationOperator": "Choose a random heading.",
    "PickSlimeLatchTargetOperator": "Find a nearby non-slime target. Only hungry adult slimes target tamers.",
    "PlaySoundOperator": "Play the selected sound.",
    "RandomOperator": "Store a random number between the two limits.",
    "RotateToTargetOperator": "Turn toward the selected target.",
    "SayKeyOperator": "Say the message stored in the key.",
    "SetBoolOperator": "Store true or false in the selected key.",
    "SetFloatOperator": "Store a number in the selected key.",
    "SetRandomFloatOperator": "Store a random number between the two limits.",
    "ShipFireGunsOperator": "Fire the ship's guns at the selected target.",
    "ShipMoveToOperator": "Steer the ship toward the destination.",
    "SpeakOperator": "Say the specified line.",
    "TargetInLOSPrecondition": "Check for a clear line of sight to the target.",
    "ThirstyPrecondition": "Thirst has reached the selected level or worse.",
    "UnPullOperator": "Try to break free of a pull.",
    "UnbuckleOperator": "Try to unbuckle from the current seat.",
    "UtilityOperator": "Score candidates and store the best match.",
    "WGHideOperator": "Stay hidden under cover until interrupted.",
    "WGLeapOperator": "Leap at the selected target.",
    "WGPickCorpseOperator": "Find the nearest corpse that can still turn.",
    "WGPickCoverOperator": "Choose a hiding place and the distance to stop at.",
    "WGPickWallOperator": "Choose a spot against a wall.",
    "WGReanimateOperator": "Stay with a corpse until it turns.",
    "WGSkirmishOperator": "Close to firing range and back away if the target gets too close.",
    "WGWildSlimeHomeOperator": "Return to the slime's home patch.",
}


def _clean(doc):
    text = " ".join(line.strip().lstrip("/").strip() for line in doc.strip().splitlines())
    text = re.sub(r'<see(?:also)? cref="(?:[A-Z]:)?([^"]+)"\s*/>', lambda m: m.group(1).split(".")[-1], text)
    text = re.sub(r'<paramref name="([^"]+)"\s*/>', r"\1", text)
    text = re.sub(r"</?(?:summary|c|para|remarks|b|i)>", " ", text)
    text = re.sub(r"<[^>]+>", "", text)
    return re.sub(r"\s+", " ", text).strip()


def read_docs(schema):
    """Class and data field summaries of every schema node, read from the C# sources."""
    wanted = set(schema["nodes"])
    docs = {}
    for root in SOURCES:
        for path in root.rglob("*.cs"):
            if "obj" in path.parts or "bin" in path.parts:
                continue
            text = path.read_text(encoding="utf-8", errors="replace")
            if not any(name in text for name in ("HTNOperator", "HTNPrecondition", "Operator", "Precondition")):
                continue
            for match in _CLASS.finditer(text):
                name = match.group(2)
                if name in wanted:
                    docs.setdefault(name, {"summary": "", "fields": {}})["summary"] = _clean(match.group(1))
            for match in _MEMBER.finditer(text):
                if "DataField" not in match.group(2):
                    continue
                owner = _owner(text, match.start())
                if owner:
                    docs.setdefault(owner, {"summary": "", "fields": {}})["fields"][match.group(3)] = _clean(match.group(1))
    for name, summary in EDITOR_SUMMARIES.items():
        if name in wanted:
            docs.setdefault(name, {"fields": {}})["summary"] = summary
    return docs


def _owner(text, position):
    classes = list(re.finditer(r"\bclass\s+(\w+)", text[:position]))
    return classes[-1].group(1) if classes else None


def prototype_paths():
    """Every numob prototype file, and every other Wolfgate prototype file that holds a compound, trait or family."""
    paths = []
    for path in sorted(PROTOTYPES.rglob("*.yml")):
        if path.relative_to(PROTOTYPES).parts[0] == NUMOB or _KIND_LINE.search(path.read_bytes()):
            paths.append(path)
    return paths


def load_files():
    return {path.relative_to(PROTOTYPES).as_posix(): numob_yaml.PrototypeFile(path, KINDS) for path in prototype_paths()}


_KEY_SET = re.compile(r'(?:SetBlackboard\([^,()]+,\s*|SetValue\(|\{\s*)"([A-Za-z]\w*)"\s*,')
_KEY_CONST = re.compile(r'const\s+string\s+\w*Key\s*=\s*"([A-Za-z]\w*)"')
_ANY_CONST = re.compile(r'const\s+string\s+\w+\s*=\s*"([A-Za-z]\w*)"')


def read_keys():
    """
    Blackboard keys the C# sets by name: a system through SetBlackboard, a node through SetValue or its plan effects,
    a key constant (often declared apart from the code that sets it) and every constant of a blackboard key list.
    """
    keys = set()
    for root in SOURCES:
        for path in (root / "_WG").rglob("*.cs"):
            text = path.read_text(encoding="utf-8", errors="replace")
            keys.update(_KEY_CONST.findall(text))
            if "Blackboard" in path.stem:
                keys.update(_ANY_CONST.findall(text))
            if "lackboard" in text:
                keys.update(_KEY_SET.findall(text))
    return keys


def page_data(with_docs=True):
    """What the page loads from /api/data: the schema with the keys the C# sets, node help and the files."""
    schema = json.loads(SCHEMA.read_text(encoding="utf-8"))
    schema["knownKeys"] = sorted(set(schema["knownKeys"]) | read_keys())
    return {"schema": schema, "docs": read_docs(schema) if with_docs else {}, "files": snapshot(load_files())}


def snapshot(files):
    result = []
    for name, file in files.items():
        prototypes = [s.data for s in file.segments if s.data and s.data.get("type") in KINDS]
        comments = {s.data["id"]: "".join(s.comments).strip() for s in file.segments
                    if s.data and s.data.get("type") == "htnCompound" and s.comments}
        result.append({"path": name, "prototypes": prototypes, "comments": comments})
    return result


def apply(files, changes):
    """Applies an editor save: compounds written, added or removed, and family roots set."""
    for change in changes.get("compounds", []):
        file = files.get(change["file"])
        if file is None:
            raise KeyError(f"no prototype file {change['file']}")
        if change.get("remove"):
            file.remove("htnCompound", change["id"])
        elif file.find("htnCompound", change["id"]) is not None:
            file.replace("htnCompound", change["id"], change["data"])
        else:
            file.add(change["data"], change.get("comment"))

    for change in changes.get("families", []):
        for file in files.values():
            segment = file.find("mobFamily", change["id"])
            if segment is None:
                continue
            segment.body = _set_root(segment.body, change.get("root"))
            segment.data = numob_yaml.parse(segment.body)[0]
            break
        else:
            raise KeyError(f"no mobFamily {change['id']}")


def _set_root(body, root):
    """The family's text with its root line set, added or removed; every other line is kept."""
    lines = [line for line in body.splitlines(keepends=True) if not line.startswith("  root:")]
    if root:
        lines.append(f"  root: {root}\n")
    return "".join(lines)


def upload_yaml(changes, files):
    """The YAML an admin uploads with loadprototype to push the changes to a running dev server."""
    parts = []
    for change in changes.get("compounds", []):
        if not change.get("remove"):
            parts.append(numob_yaml.emit(change["data"]))
    for change in changes.get("families", []):
        for file in files.values():
            segment = file.find("mobFamily", change["id"])
            if segment is not None:
                data = dict(segment.data)
                data.pop("root", None)
                if change.get("root"):
                    data["root"] = change["root"]
                parts.append(numob_yaml.emit(data))
    return "\n".join(parts)


class Handler(BaseHTTPRequestHandler):
    schema = None
    docs = None

    def log_message(self, format, *args):
        pass

    def _send(self, status, body, kind="application/json"):
        data = body.encode("utf-8") if isinstance(body, str) else body
        self.send_response(status)
        self.send_header("Content-Type", f"{kind}; charset=utf-8")
        self.send_header("Content-Length", str(len(data)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(data)

    def _json(self, status, value):
        self._send(status, json.dumps(value))

    def do_GET(self):
        if self.path == "/api/data":
            self._json(200, {"schema": Handler.schema, "docs": Handler.docs, "files": snapshot(load_files())})
            return

        name = "index.html" if self.path in ("/", "") else self.path.lstrip("/").split("?")[0]
        path = (EDITOR / name).resolve()
        if path.parent != EDITOR or path.suffix not in STATIC or not path.exists():
            self._send(404, "not found", "text/plain")
            return
        self._send(200, path.read_bytes(), STATIC[path.suffix])

    def do_POST(self):
        if self.headers.get("Origin") not in (None, f"http://{self.headers.get('Host')}"):
            self._send(403, "cross-origin request refused", "text/plain")
            return
        length = int(self.headers.get("Content-Length", "0"))
        try:
            changes = json.loads(self.rfile.read(length) or b"{}")
            files = load_files()
            if self.path == "/api/save":
                apply(files, changes)
                for file in files.values():
                    file.save()
                self._json(200, {"files": snapshot(load_files())})
            elif self.path == "/api/upload":
                self._send(200, upload_yaml(changes, files), "text/plain")
            else:
                self._send(404, "not found", "text/plain")
        except Exception as error:  # Reported to the page, which shows it.
            self._json(400, {"error": f"{type(error).__name__}: {error}"})


class Server(ThreadingHTTPServer):
    """Refuses a port another editor holds; Windows would otherwise let both listen and split the requests."""

    allow_reuse_address = False

    def server_bind(self):
        if hasattr(socket, "SO_EXCLUSIVEADDRUSE"):
            self.socket.setsockopt(socket.SOL_SOCKET, socket.SO_EXCLUSIVEADDRUSE, 1)
        super().server_bind()


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--port", type=int, default=8417)
    parser.add_argument("--no-browser", action="store_true")
    parser.add_argument("--check", action="store_true", help="check that every prototype it edits re-emits unchanged")
    parser.add_argument("--dump", action="store_true", help="print the data the page loads as JSON, without node help")
    parser.add_argument("--prototypes", type=Path, help="edit another copy of Resources/Prototypes/_WG")
    args = parser.parse_args()

    global PROTOTYPES
    if args.prototypes:
        PROTOTYPES = args.prototypes.resolve()

    if args.check:
        paths = prototype_paths()
        numob = [path for path in paths if path.relative_to(PROTOTYPES).parts[0] == NUMOB]
        problems = numob_yaml.check(numob) + numob_yaml.check([p for p in paths if p not in numob], KINDS)
        for problem in problems:
            print(f"changes when re-emitted: {problem}")
        print("numob_yaml: OK." if not problems else f"numob_yaml: {len(problems)} prototype(s) change.")
        return 1 if problems else 0

    if args.dump:
        sys.stdout.write(json.dumps(page_data(with_docs=False)))
        return 0

    data = page_data()
    Handler.schema = data["schema"]
    Handler.docs = data["docs"]
    try:
        server = Server(("127.0.0.1", args.port), Handler)
    except OSError:
        print(f"Port {args.port} is in use, likely by another editor. Close it or pass --port.", file=sys.stderr)
        return 1
    address = f"http://127.0.0.1:{args.port}/"
    print(f"Numob editor on {address} (Ctrl+C to stop). Files: {PROTOTYPES}")
    if not args.no_browser:
        webbrowser.open(address)
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        pass
    return 0


if __name__ == "__main__":
    sys.exit(main())
