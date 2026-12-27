#!/usr/bin/env python3
"""Writes the test shards of one run of .github/workflows/build-test-debug.yml as its matrix.

The shards come from shards.json. A pull request that changes what the Shipyard tests check gets one more shard,
`shipyard`, which runs the ShipyardTest fixtures from the binaries the compile job built. Every other shard's filter
leaves those fixtures out.

    python3 Tools/_WG/Ci/shard_matrix.py                  prints "shards=<json>" for $GITHUB_OUTPUT
    python3 Tools/_WG/Ci/shard_matrix.py --files <file>   decide from a list of changed paths instead of asking GitHub

On a pull request the changed files come from the GitHub API (gh, GH_TOKEN). When they can't be read, the Shipyard
shard is added: running it without need costs minutes, leaving it out hides a broken ship.
"""
from __future__ import annotations

import argparse
import json
import os
import re
import subprocess
import sys
from pathlib import Path

REPO = Path(__file__).resolve().parents[3]
PLAN = REPO / "Tools/_WG/Ci/shards.json"
SHIPYARD = {"name": "shipyard", "where": "test =~ ShipyardTest", "unit": False}
# What the Shipyard tests check. A path filter as GitHub Actions reads it: ** crosses folders, * doesn't.
SHIPYARD_PATHS = (
    "Resources/SharedMaps/_Mono/Shuttles/**/*.yml",  # ship grids
    "Resources/Prototypes/_Mono/Shipyard/**/*.yml",  # vessel prototypes
    "Resources/Prototypes/Entities/**/*.yml",        # an entity may have changed price
    "Resources/SharedMaps/_WG/**/*.yml",             # Wolfgate ship grids
    "Resources/Prototypes/_WG/**/*.yml",             # Wolfgate vessels and entity prices, which sit in module folders
    "Content.*/**/Shipyard/**",                      # shipyard code and its tests
    "Content.IntegrationTests/Tests/_NF/ShipyardTests.cs",
    ".github/workflows/build-test-debug.yml",        # the workflow that runs them
    "Tools/_WG/Ci/shard_matrix.py",
)
# A page of the pull request files API. GitHub lists 3000 files at most.
LISTED_AT_MOST = 3000


def glob_regex(pattern: str) -> re.Pattern:
    out, i = "", 0
    while i < len(pattern):
        if pattern.startswith("**/", i):
            out += "(?:.*/)?"
            i += 3
        elif pattern.startswith("**", i):
            out += ".*"
            i += 2
        else:
            out += "[^/]*" if pattern[i] == "*" else re.escape(pattern[i])
            i += 1
    return re.compile(out + r"\Z")


SHIPYARD_REGEX = [glob_regex(p) for p in SHIPYARD_PATHS]


def needs_shipyard(files: list[str]) -> bool:
    return any(regex.match(path) for path in files for regex in SHIPYARD_REGEX)


def pull_request_files() -> list[str] | None:
    """The changed files of the pull request this run is for; None when they can't be read or the list is cut off."""
    number = os.environ.get("PR_NUMBER")
    proc = subprocess.run(["gh", "api", f"repos/{os.environ['GITHUB_REPOSITORY']}/pulls/{number}/files",
                           "--paginate", "--jq", ".[].filename"], capture_output=True)
    if proc.returncode != 0:
        print(proc.stderr.decode("utf-8", "replace").strip(), file=sys.stderr)
        return None
    files = proc.stdout.decode("utf-8").split("\n")
    files = [f for f in files if f]
    return files if len(files) < LISTED_AT_MOST else None


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("--files", metavar="FILE", help="a file listing changed paths, one per line")
    args = parser.parse_args()

    # minutes is the plan's estimate, which the workflow compares a shard's real time with. The Shipyard shard has none.
    shards = [{"name": s["name"], "where": s["where"], "unit": s["unit"], "minutes": s["minutes"]}
              for s in json.loads(PLAN.read_text(encoding="utf-8"))["shards"]]
    if args.files:
        files = [line.strip() for line in Path(args.files).read_text(encoding="utf-8").splitlines() if line.strip()]
    elif os.environ.get("GITHUB_EVENT_NAME") == "pull_request":
        files = pull_request_files()
    else:
        # A push or a merge group runs the plan's shards only, as before.
        files = []
    if files is None or needs_shipyard(files):
        shards.append(SHIPYARD)
        print("Shipyard shard added." if files is not None else "Changed files unreadable: Shipyard shard added.",
              file=sys.stderr)
    print("shards=" + json.dumps(shards, separators=(",", ":")))
    return 0


if __name__ == "__main__":
    sys.exit(main())
