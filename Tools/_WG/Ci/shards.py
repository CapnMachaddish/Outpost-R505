#!/usr/bin/env python3
"""Plans the integration test shards of .github/workflows/build-test-debug.yml from measured test times.

Reads the NUnit XML of earlier CI runs, weighs every test group (a Wolfgate module, `_WG.<Module>`, or the first
namespace or class under `Content.IntegrationTests.Tests`) by the runner time it took, and packs the groups into
shards of about equal time. The last shard, `rest`, runs every test no other shard names, so a new module or test
always runs somewhere. The plan goes to shards.json, which the workflow reads.

    python Tools/_WG/Ci/shards.py                 the last 3 successful runs of the workflow on main
    python Tools/_WG/Ci/shards.py --run 1 2       the given workflow run ids
    python Tools/_WG/Ci/shards.py --from <dir>    NUnit XML already on disk, searched recursively

Downloading runs needs the GitHub CLI (gh).
"""
from __future__ import annotations

import argparse
import json
import re
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET
from collections import defaultdict
from datetime import datetime, timedelta
from pathlib import Path

REPO = Path(__file__).resolve().parents[3]
PLAN = REPO / "Tools/_WG/Ci/shards.json"
GH_REPO = "VanguardControl/Wolfgate"
WORKFLOW = "build-test-debug.yml"
PREFIX = "Content.IntegrationTests.Tests."
# Run as a shard of their own, which shard_matrix.py adds when a pull request touches what they check.
EXCLUDE = "ShipyardTest"
# Stands for Content.Tests while packing.
UNIT = " unit"


def group_of(fullname: str) -> str:
    """The shard unit a test belongs to: `_WG.<Module>`, else the first segment under the Tests namespace."""
    if not fullname.startswith(PREFIX):
        return ""
    seg = fullname[len(PREFIX):].split(".")
    return ".".join(seg[:2]) if seg[0] == "_WG" and len(seg) > 2 else seg[0]


def parse_time(s: str) -> datetime:
    # NUnit writes seven fractional digits, which fromisoformat on older Pythons rejects.
    s = s.rstrip("Z")
    if "." in s:
        head, frac = s.split(".")
        s = f"{head}.{frac[:6]}"
    return datetime.fromisoformat(s)


def runner_shares(xml: Path) -> dict[str, float]:
    """Seconds of runner wall time each test used: its duration split evenly with the tests running beside it."""
    cases = []
    for c in ET.parse(xml).getroot().iter("test-case"):
        if c.get("start-time") is None:
            continue
        start = parse_time(c.get("start-time"))
        cases.append((c.get("fullname"), start, start + timedelta(seconds=float(c.get("duration", 0)))))

    # A test that took no time takes no share; in the sweep its end would come before its start.
    timed = [i for i, (_, a, b) in enumerate(cases) if b > a]
    events = sorted({t for i in timed for t in cases[i][1:]})
    index = {t: i for i, t in enumerate(events)}
    starts, ends = defaultdict(list), defaultdict(list)
    for i in timed:
        starts[index[cases[i][1]]].append(i)
        ends[index[cases[i][2]]].append(i)

    share = [0.0] * len(cases)
    active: set[int] = set()
    for i in range(len(events) - 1):
        active.difference_update(ends[i])
        active.update(starts[i])
        if active:
            slice_ = (events[i + 1] - events[i]).total_seconds() / len(active)
            for t in active:
                share[t] += slice_
    return {cases[i][0]: share[i] for i in range(len(cases))}


def escape(name: str) -> str:
    """A literal for an NUnit (.NET) regex inside a single-quoted filter string."""
    return "".join(c if c.isalnum() or c == "_" else f"[{c}]" for c in name)


def group_regex(groups: list[str]) -> str:
    # Anchored, so a test's parameter text can't match another group.
    return "^" + escape(PREFIX) + "(" + "|".join(escape(g) for g in sorted(groups)) + ")[.]"


def fetch_runs(run_ids: list[str], count: int, into: Path) -> list[str]:
    if not run_ids:
        out = subprocess.run(
            ["gh", "run", "list", "--repo", GH_REPO, "--workflow", WORKFLOW, "--branch", "main", "--event", "push",
             "--status", "success", "--limit", str(count), "--json", "databaseId"],
            check=True, capture_output=True, text=True).stdout
        run_ids = [str(r["databaseId"]) for r in json.loads(out)]
        if not run_ids:
            sys.exit("No successful runs on main to measure.")
    for run in run_ids:
        print(f"Downloading the test results of run {run}")
        subprocess.run(["gh", "run", "download", run, "--repo", GH_REPO, "--pattern", "nunit3-results-*",
                        "--dir", str(into / run)], check=True)
    return run_ids


def plan(sources: list[Path], shards: int) -> dict:
    # Each source is one run; a group's weight is its mean over the runs it appears in.
    per_run: dict[str, list[float]] = defaultdict(list)
    tests: dict[str, set[str]] = defaultdict(set)
    excluded: set[str] = set()
    unit_seconds = []
    for source in sources:
        totals: dict[str, float] = defaultdict(float)
        for xml in source.rglob("Content.IntegrationTests.xml"):
            for name, seconds in runner_shares(xml).items():
                # No shard runs these, so they don't weigh on the plan.
                if re.search(EXCLUDE, name):
                    excluded.add(name)
                    continue
                group = group_of(name)
                if group:
                    totals[group] += seconds
                    tests[group].add(name)
        for group, seconds in totals.items():
            per_run[group].append(seconds)
        for xml in source.rglob("Content.Tests.xml"):
            unit_seconds.append(float(ET.parse(xml).getroot().get("duration", 0)))
    if not per_run:
        sys.exit("No Content.IntegrationTests.xml found in the sources.")
    weight = {g: sum(v) / len(v) / 60 for g, v in per_run.items()}
    # Content.Tests runs on one shard, before its integration tests.
    weight[UNIT] = (sum(unit_seconds) / len(unit_seconds) / 60) if unit_seconds else 0.5

    # Longest first onto the lightest shard. Memory grows with the tests a host has run, and a shard of about 2,300
    # ran its runner out, so a shard takes no more than a third above its share of tests while another has room.
    count = {g: len(tests[g]) for g in weight}
    cap = sum(count.values()) / shards * 4 / 3
    bins: list[list[str]] = [[] for _ in range(shards)]
    load = [0.0] * shards
    size = [0] * shards
    for group in sorted(weight, key=lambda g: (-weight[g], g)):
        i = min(range(shards), key=lambda i: (size[i] + count[group] > cap, load[i], i))
        bins[i].append(group)
        load[i] += weight[group]
        size[i] += count[group]

    # The shard with the most groups takes everything unnamed, which keeps its exclusion list the shortest.
    rest = max(range(shards), key=lambda i: (len(bins[i]), -i))
    order = sorted((i for i in range(shards) if i != rest), key=lambda i: -load[i]) + [rest]
    groups = [[g for g in b if g != UNIT] for b in bins]

    named = [g for i in range(shards) if i != rest for g in groups[i]]
    result = []
    for n, i in enumerate(order, 1):
        if i == rest:
            where = f"test !~ '{group_regex(named)}' && test !~ {EXCLUDE}"
        else:
            where = f"test =~ '{group_regex(groups[i])}' && test !~ {EXCLUDE}"
        result.append({
            "name": "rest" if i == rest else str(n),
            "minutes": round(load[i], 1),
            "tests": sum(len(tests[g]) for g in groups[i]),
            "unit": UNIT in bins[i],
            "where": where,
            "groups": sorted(groups[i]),
        })

    check_coverage(result, {t for names in tests.values() for t in names}, excluded)
    return {"generated_by": "python Tools/_WG/Ci/shards.py", "shards": result}


def check_coverage(result: list[dict], names: set[str], excluded: set[str]) -> None:
    """Evaluates every shard's whole filter: each measured test runs in exactly one shard, an excluded one in none."""
    clause = re.compile(r"test (=~|!~) (?:'([^']*)'|(\S+))")
    filters = []
    for shard in result:
        parts = shard["where"].split(" && ")
        matches = [clause.fullmatch(p) for p in parts]
        if not all(matches):
            sys.exit(f"Shard {shard['name']} has a filter this check can't read: {shard['where']}")
        filters.append([(m.group(1) == "=~", re.compile(m.group(2) or m.group(3))) for m in matches])

    def hits(name: str) -> list[str]:
        return [s["name"] for s, f in zip(result, filters, strict=True)
                if all(bool(rx.search(name)) == inc for inc, rx in f)]

    for name in names:
        if len(found := hits(name)) != 1:
            sys.exit(f"{name} lands in {found or 'no shard'}; the plan is broken.")
    for name in excluded | {f"{PREFIX}_NF.{EXCLUDE}s.Probe"}:
        if found := hits(name):
            sys.exit(f"{name} should run in no shard but lands in {found}; the plan is broken.")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--run", nargs="+", default=[], help="workflow run ids to measure")
    parser.add_argument("--runs", type=int, default=3, help="how many recent runs on main to measure")
    parser.add_argument("--from", dest="sources", nargs="+", type=Path, help="directories of NUnit XML, one per run")
    parser.add_argument("--shards", type=int, default=9)
    args = parser.parse_args()

    with tempfile.TemporaryDirectory() as tmp:
        if args.sources:
            sources = args.sources
        else:
            sources = [Path(tmp) / r for r in fetch_runs(args.run, args.runs, Path(tmp))]
        result = plan(sources, args.shards)

    PLAN.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8", newline="\n")
    for s in result["shards"]:
        print(f"  {s['name']:>4}: {s['minutes']:4.1f} min, {s['tests']:4d} tests, {len(s['groups'])} groups"
              + (", unit tests" if s["unit"] else ""))
    print(f"Wrote {PLAN.relative_to(REPO)}")


if __name__ == "__main__":
    main()
