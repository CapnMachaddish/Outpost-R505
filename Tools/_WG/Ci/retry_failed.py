#!/usr/bin/env python3
"""Runs a shard's failed tests again, alone, and tells a real failure from one that happened by chance.

The test step of .github/workflows/build-test-debug.yml calls this after a failed run. `plan` reads the NUnit XML
and prints the filter for a second run of only the failed tests. `report` reads that second run: a test that passes
alone failed by chance, or depends on what ran before it, and is written to flaky.json; a test that fails again is
a real failure. Only a second run in which every retried test passed makes the shard pass.

    python3 Tools/_WG/Ci/retry_failed.py plan <results dir>      print the NUnit where-clause, or exit 1 with the reason
    python3 Tools/_WG/Ci/retry_failed.py report <results dir>    exit 0 only when every retried test passed alone

Nothing is retried when the run left no result, failed without a failed test, failed more than five tests, or
failed a test in a test file the pull request itself changes. The second run writes into <results dir>/retry.
"""
from __future__ import annotations

import argparse
import json
import os
import re
import subprocess
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

# More failed tests than this is a break, not chance.
MAX_RETRIED = 5
MESSAGE_LINES = 3
# A name that can go into the filter's regex as it is, once its dots are bracketed.
SAFE_NAME = re.compile(r"[\w.]+\Z")
TEST_PROJECTS = ("Content.IntegrationTests/", "Content.Tests/")


def stop(reason: str) -> int:
    print(f"Not run again: {reason}", file=sys.stderr)
    return 1


def cases(folder: Path, skip: Path | None = None) -> list[ET.Element]:
    """Every test case in the NUnit XML under a folder, leaving a subfolder out."""
    found = []
    for xml in sorted(folder.rglob("*.xml")):
        if skip is not None and skip in xml.parents:
            continue
        try:
            found += list(ET.parse(xml).getroot().iter("test-case"))
        except ET.ParseError:
            # A run that was killed leaves its result file cut short. It then counts as no result.
            print(f"Unreadable result file: {xml}", file=sys.stderr)
    return found


def message_of(case: ET.Element) -> list[str]:
    text = case.findtext("failure/message") or ""
    return [line.strip() for line in text.splitlines() if line.strip()][:MESSAGE_LINES]


def changed_files(listed: str | None) -> list[str] | None:
    """The files the pull request changes; an empty list for a push; None when they can't be read."""
    if listed is not None:
        return Path(listed).read_text(encoding="utf-8").split()
    ref = re.match(r"refs/pull/(\d+)/", os.environ.get("GITHUB_REF", ""))
    if os.environ.get("GITHUB_EVENT_NAME") != "pull_request" or ref is None:
        return []
    proc = subprocess.run(["gh", "api", f"repos/{os.environ['GITHUB_REPOSITORY']}/pulls/{ref[1]}/files",
                           "--paginate", "--jq", ".[].filename"], capture_output=True)
    return proc.stdout.decode("utf-8").split() if proc.returncode == 0 else None


def plan(results: Path, listed: str | None) -> int:
    retry = results / "retry"
    all_cases = cases(results, skip=retry)
    if not all_cases:
        return stop("the run wrote no result file, so the test host ended before it finished")
    failed = [c for c in all_cases if c.get("result") == "Failed"]
    # An assertion that fails on a pooled client's own thread is also written onto the test that started that
    # client, long after it passed. Its stack names the test that did fail and not the one it is written on.
    classes = {c.get("classname", "") for c in failed}
    for case in list(failed):
        trace = case.findtext("failure/stack-trace") or ""
        own = case.get("classname", "")
        if own not in trace and any(other in trace for other in classes - {own}):
            print(f"Left out: {case.get('fullname')} carries another test's failure.", file=sys.stderr)
            failed.remove(case)
    if not failed:
        return stop("the run failed without a failed test: a crash, a hang or the test host's own error")
    methods: dict[tuple[str, str], list[ET.Element]] = {}
    for case in failed:
        methods.setdefault((case.get("classname", ""), case.get("methodname", "")), []).append(case)
    if len(methods) > MAX_RETRIED:
        return stop(f"{len(methods)} tests failed, more than the {MAX_RETRIED} that chance explains")
    for cls, method in methods:
        if not (SAFE_NAME.match(cls) and SAFE_NAME.match(method)):
            return stop(f"{cls}.{method} has a name the filter can't hold")

    files = changed_files(listed)
    if files is None:
        return stop("the pull request's file list could not be read")
    # A partial class keeps its fixture's name up to the first dot: WGEncounterTest.Range.cs is WGEncounterTest.
    own = {Path(f).name.split(".")[0] for f in files if f.startswith(TEST_PROJECTS) and f.endswith(".cs")}
    for cls, method in methods:
        if cls.rsplit(".", 1)[-1] in own:
            return stop(f"{cls}.{method} is in a test file this pull request changes, so its failure is the pull request's")

    retry.mkdir(parents=True, exist_ok=True)
    saved = [{"class": cls, "method": method,
              "cases": [{"test": c.get("fullname"), "message": message_of(c)} for c in found]}
             for (cls, method), found in methods.items()]
    (retry / "plan.json").write_text(json.dumps(saved, indent=1), encoding="utf-8")
    names = "|".join(f"{cls}.{method}".replace(".", "[.]") for cls, method in methods)
    # Every case of a failed method runs again: a case's arguments can hold what the filter can't quote.
    print(f"test =~ '^({names})([(]|$)'")
    return 0


def report(results: Path, shard: str) -> int:
    retry = results / "retry"
    planned = json.loads((retry / "plan.json").read_text(encoding="utf-8"))
    again = cases(retry)
    flaky, real = [], []
    for entry in planned:
        ran = [c for c in again if c.get("classname") == entry["class"] and c.get("methodname") == entry["method"]]
        # No case at all means the second run never reached the test: that proves nothing, so it stays failed.
        passed = bool(ran) and all(c.get("result") == "Passed" for c in ran)
        (flaky if passed else real).extend(entry["cases"])

    for case in flaky:
        first = case["message"][0] if case["message"] else "no message"
        print(f"::warning title=Failed, then passed alone::{case['test']}: {first} "
              f"It fails by chance, or depends on what ran before it.")
    for case in real:
        print(f"::error title=Failed twice::{case['test']} failed again when run alone.")

    if flaky:
        env = os.environ
        record = {"repository": env.get("GITHUB_REPOSITORY"), "sha": env.get("GITHUB_SHA"),
                  "run_id": env.get("GITHUB_RUN_ID"), "run_attempt": env.get("GITHUB_RUN_ATTEMPT"),
                  "event": env.get("GITHUB_EVENT_NAME"), "branch": env.get("GITHUB_HEAD_REF") or env.get("GITHUB_REF_NAME"),
                  "ref": env.get("GITHUB_REF"), "shard": shard, "passed_overall": not real, "tests": flaky}
        (results / "flaky.json").write_text(json.dumps(record, indent=1), encoding="utf-8")

    summary = os.environ.get("GITHUB_STEP_SUMMARY")
    if summary:
        with open(summary, "a", encoding="utf-8") as out:
            out.write(f"### Shard {shard}: failed tests run again alone\n\n| Test | Second run |\n| --- | --- |\n")
            for case in flaky:
                out.write(f"| `{case['test']}` | passed: failed by chance |\n")
            for case in real:
                out.write(f"| `{case['test']}` | failed again |\n")
    print(f"{len(flaky)} passed alone, {len(real)} failed again.")
    return 1 if real else 0


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("mode", choices=("plan", "report"))
    parser.add_argument("results", type=Path, help="the folder the test run wrote its NUnit XML into")
    parser.add_argument("--changed", metavar="FILE", help="a file listing the pull request's changed paths, "
                        "in place of asking GitHub")
    parser.add_argument("--shard", default="", help="the shard's name, for the record")
    args = parser.parse_args()
    return plan(args.results, args.changed) if args.mode == "plan" else report(args.results, args.shard)


if __name__ == "__main__":
    sys.exit(main())
