#!/usr/bin/env python3
"""Fails a build whose Wolfgate files gained compiler or analyzer warnings.

Reads a build log, counts the warnings of each code in each Wolfgate file, and compares them with the ones already
there, kept in build_warnings.json. Other files aren't counted: an upstream merge brings its own.

    python Tools/_WG/Ci/build_warnings.py <build log>            lists what is new; exits 1 if anything is
    python Tools/_WG/Ci/build_warnings.py <build log> --write    records the log's warnings as the ones already there

Fix a new warning rather than recording it. Record only after clearing warnings, so they can't come back.
"""
from __future__ import annotations

import argparse
import json
import re
import sys
from collections import Counter
from pathlib import Path

REPO = Path(__file__).resolve().parents[3]
KNOWN = REPO / "Tools/_WG/Ci/build_warnings.json"

# <file>(<line>,<column>): warning <code>: <message> [<project>]
WARNING = re.compile(
    r"(?P<file>[^\s(]*(?:Content\.\w+(?:\.\w+)*)/[^(:]+\.cs)\((?P<line>\d+),(?P<column>\d+)[^)]*\):\s*warning "
    r"(?P<code>[A-Za-z]+\d+):\s*(?P<text>.*?)(?:\s*\[[^\]]+\])?$")


def is_ours(path: str) -> bool:
    """Whether a file is Wolfgate's: in a _WG folder, or part of Symphony."""
    return "/obj/" not in path and ("/_WG/" in path or "/Symphony/" in path or path.endswith(".Symphony.cs"))


def read_log(log: Path) -> dict[tuple[str, int, int, str], str]:
    """The log's Wolfgate warnings, each once, though MSBuild prints them again in its summary."""
    found: dict[tuple[str, int, int, str], str] = {}
    for line in log.read_text(encoding="utf-8-sig", errors="replace").splitlines():
        match = WARNING.search(line.replace("\\", "/"))
        if match is None:
            continue
        path = match["file"]
        path = path[path.index("Content."):]
        if is_ours(path):
            found[path, int(match["line"]), int(match["column"]), match["code"]] = match["text"]
    return found


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("log", type=Path)
    parser.add_argument("--write", action="store_true", help="record the log's warnings as the ones already there")
    args = parser.parse_args()

    found = read_log(args.log)
    counts = Counter((path, code) for path, _, _, code in found)
    if args.write:
        known: dict[str, dict[str, int]] = {}
        for (path, code), count in sorted(counts.items()):
            known.setdefault(path, {})[code] = count
        KNOWN.write_text(json.dumps(known, indent=2) + "\n", encoding="utf-8", newline="\n")
        print(f"build_warnings.py: recorded {len(found)} warnings in {len(known)} files.")
        return 0

    known = json.loads(KNOWN.read_text(encoding="utf-8"))
    gained = {key for key, count in counts.items() if count > known.get(key[0], {}).get(key[1], 0)}
    for (path, line, column, code), text in sorted(found.items()):
        if (path, code) in gained:
            print(f"{path}({line},{column}): {code}: {text}")
            print(f"::error file={path},line={line},col={column},title={code}::{text}")

    if gained:
        print(f"build_warnings.py: {len(gained)} Wolfgate files have warnings they didn't have before, listed above. "
              "Where a file already had some of the same code, all of them are listed.")
        return 1

    cleared = sum(count - counts.get((path, code), 0) for path, codes in known.items() for code, count in codes.items())
    print(f"build_warnings.py: OK, {len(found)} known warnings" + (f", {cleared} fewer than recorded." if cleared else "."))
    return 0


if __name__ == "__main__":
    sys.exit(main())