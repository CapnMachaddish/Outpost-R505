#!/usr/bin/env python3
"""Lists the tests that failed in a CI run and passed when run again alone.

Each shard of .github/workflows/build-test-debug.yml that had such a test uploads a small flaky.json
(retry_failed.py writes it). This collects those records and counts them by test. The daily Flaky Tests workflow
runs it with --issue, which keeps one issue up to date with the list.

    python Tools/_WG/Ci/flaky_tests.py               the last 14 days
    python Tools/_WG/Ci/flaky_tests.py --days 30     another window
    python Tools/_WG/Ci/flaky_tests.py --from <dir>  flaky.json files already on disk, searched recursively
    python Tools/_WG/Ci/flaky_tests.py --issue       write the list into the issue "Tests That Fail by Chance"

Needs the GitHub CLI (gh), except with --from.
"""
from __future__ import annotations

import argparse
import io
import json
import os
import subprocess
import sys
import tempfile
import zipfile
from datetime import datetime, timedelta, timezone
from pathlib import Path

REPO = Path(__file__).resolve().parents[3]
GH_REPO = os.environ.get("GITHUB_REPOSITORY") or "VanguardControl/Wolfgate"
PLAN = REPO / "Tools/_WG/Ci/shards.json"
ISSUE_TITLE = "Tests That Fail by Chance"
LISTED = 60


def gh(*args: str) -> bytes:
    proc = subprocess.run(["gh", *args], capture_output=True)
    if proc.returncode != 0:
        sys.exit(f"gh {' '.join(args)}\n{proc.stderr.decode('utf-8', 'replace').strip()}")
    return proc.stdout


def downloaded(days: int) -> list[dict]:
    """The flaky.json of every shard artifact newer than the window."""
    since = datetime.now(timezone.utc) - timedelta(days=days)
    records = []
    for shard in json.loads(PLAN.read_text(encoding="utf-8"))["shards"]:
        listing = gh("api", "--paginate", f"repos/{GH_REPO}/actions/artifacts?name=flaky-tests-{shard['name']}&per_page=100",
                     "--jq", '.artifacts[] | select(.expired | not) | "\\(.id) \\(.created_at)"').decode("utf-8")
        for line in listing.splitlines():
            artifact, created = line.split()
            if datetime.fromisoformat(created.replace("Z", "+00:00")) < since:
                continue
            with zipfile.ZipFile(io.BytesIO(gh("api", f"repos/{GH_REPO}/actions/artifacts/{artifact}/zip"))) as archive:
                record = json.loads(archive.read("flaky.json").decode("utf-8"))
            record["seen"] = created[:10]
            records.append(record)
    return records


def on_disk(folder: Path) -> list[dict]:
    records = []
    for path in sorted(folder.rglob("flaky.json")):
        record = json.loads(path.read_text(encoding="utf-8"))
        record.setdefault("seen", datetime.fromtimestamp(path.stat().st_mtime, timezone.utc).strftime("%Y-%m-%d"))
        records.append(record)
    return records


def tally(records: list[dict]) -> list[dict]:
    """One row per test, the one seen on the most branches first."""
    rows: dict[str, dict] = {}
    for record in records:
        for case in record["tests"]:
            row = rows.setdefault(case["test"], {"test": case["test"], "times": 0, "branches": set(), "seen": "",
                                                 "message": "", "main": False})
            row["times"] += 1
            row["branches"].add(record.get("branch") or "?")
            row["main"] |= record.get("event") == "push"
            if record["seen"] >= row["seen"]:
                row["seen"] = record["seen"]
                row["message"] = case["message"][0] if case.get("message") else ""
    return sorted(rows.values(), key=lambda r: (-len(r["branches"]), -r["times"], r["test"]))


def issue_body(rows: list[dict], days: int) -> str:
    lines = [f"Tests that failed in a CI run and passed when run again alone, in the last {days} days. "
             f"`Tools/_WG/Ci/flaky_tests.py` rewrites this text once a day, so edits to it are lost; comments stay.",
             "",
             "A test listed here fails by chance, or depends on what ran before it. The second run keeps it from "
             "blocking other work. It does not fix it: find the cause and fix that.",
             ""]
    if not rows:
        return "\n".join(lines + ["None in this window."])
    lines += ["| Test | Times | Branches | On main | Last seen | Last message |", "| --- | --- | --- | --- | --- | --- |"]
    for row in rows[:LISTED]:
        message = row["message"].replace("|", "\\|")[:140]
        lines.append(f"| `{row['test']}` | {row['times']} | {len(row['branches'])} | {'yes' if row['main'] else ''} "
                     f"| {row['seen']} | {message} |")
    if len(rows) > LISTED:
        lines += ["", f"{len(rows) - LISTED} more are not listed."]
    return "\n".join(lines)


def write_issue(body: str) -> None:
    found = json.loads(gh("issue", "list", "--repo", GH_REPO, "--state", "open", "--search",
                          f'in:title "{ISSUE_TITLE}"', "--json", "number,title"))
    number = next((i["number"] for i in found if i["title"] == ISSUE_TITLE), None)
    with tempfile.TemporaryDirectory() as tmp:
        path = Path(tmp) / "body.md"
        path.write_text(body, encoding="utf-8")
        if number is None:
            print(gh("issue", "create", "--repo", GH_REPO, "--title", ISSUE_TITLE, "--body-file", str(path)).decode().strip())
        else:
            gh("issue", "edit", str(number), "--repo", GH_REPO, "--body-file", str(path))
            print(f"Updated issue #{number}")


def main() -> int:
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("--days", type=int, default=14, help="how far back to look (14)")
    parser.add_argument("--from", dest="folder", type=Path, help="read flaky.json files under this folder instead")
    parser.add_argument("--issue", action="store_true", help=f'write the list into the issue "{ISSUE_TITLE}"')
    args = parser.parse_args()

    records = on_disk(args.folder) if args.folder else downloaded(args.days)
    rows = tally(records)
    if args.issue:
        write_issue(issue_body(rows, args.days))
        return 0
    print(f"{len(rows)} tests failed and then passed alone, in {len(records)} shard runs over {args.days} days")
    for row in rows:
        print(f"{row['times']:4}  {len(row['branches']):3} branches  {row['seen']}  {row['test']}"
              + ("  [on main]" if row["main"] else ""))
        if row["message"]:
            print(f"          {row['message'][:160]}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
