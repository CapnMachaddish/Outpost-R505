#!/usr/bin/env python3
"""Says why a pull request's checks are red, and whether main fails the same way.

Reads the checks of a pull request, pulls the log of every failed job, and prints the tests that failed with their
messages. Each failed test is compared, by name and message, with the last complete runs of Build & Test Debug on
main and with the recent failed runs of other branches, so a failure main has too and a test that fails by chance
are told apart from one the pull request caused.

    python Tools/_WG/DevCycle/ci_failures.py              the pull request of the current branch
    python Tools/_WG/DevCycle/ci_failures.py 1452         that pull request
    python Tools/_WG/DevCycle/ci_failures.py --run <id>   one workflow run
    python Tools/_WG/DevCycle/ci_failures.py --main       the last complete runs on main and what fails there
    python Tools/_WG/DevCycle/ci_failures.py --flakes 40  failed tests over the last 40 failed runs, by branch count

Exits 0 when every check passed, 2 while checks are still running, and 1 when a check failed, a job was cancelled
or ran past its time limit, or a ready pull request has no build and test run on its head commit. Needs the GitHub
CLI (gh). Job logs and finished runs are kept in the temp folder, so a second call is quick.
"""
from __future__ import annotations

import argparse
import json
import re
import subprocess
import sys
import tempfile
from collections import defaultdict
from pathlib import Path

GH_REPO = "VanguardControl/Wolfgate"
WORKFLOW = "build-test-debug.yml"
# The workflow's name, and the name of its job that sums up the others.
SUMMARY = "Build & Test Debug"
FAILED_JOB = ("failure", "timed_out", "startup_failure")
# The jobs that run a shard of the tests, and the line the integration suite prints once it has run them all.
SHARD_JOB = "build ("
SUITE_DONE = re.compile(r"(?:Passed|Failed)!\s+- Failed:.*Content\.IntegrationTests\.dll")
CACHE = Path(tempfile.gettempdir()) / "wolfgate-ci-logs"
# How many complete runs on main a failure is compared with.
MAIN_RUNS = 8
# How many of main's newest complete runs must fail the same way before a failure counts as main's.
INHERITED_RUNS = 2
# How many recent failed runs, on any branch, a failure that main doesn't have is looked up in.
OTHER_RUNS = 20
MESSAGE_LINES = 6

ANSI = re.compile(r"\x1b\[[0-9;]*[A-Za-z]")
STAMP = re.compile(r"^\ufeff?\d{4}-\d\d-\d\dT[\d:.]+Z ?")
FAILED = re.compile(r"^\s{2}Failed (\S.*?) \[[^\]]*\]\s*$")
# The line that ends a failed test's block: the next test's result, a memory line or the run's summary.
RESULT = re.compile(r"^\s{2}(?:Failed|Passed|Skipped) \S|^\[memory\]|^(?:Passed|Failed|Skipped)!|^Results File|^##\[")
BLOCK_LINES = 120
FRAME = re.compile(r"\bat (Content\.(?:IntegrationTests|Tests)\.[\w.]+?)\.(?:<|(\w+)\()")
JOB_URL = re.compile(r"/actions/runs/(\d+)/job/(\d+)")
# What a job says when it died without naming a test.
ABORTS = ("The active test run was aborted", "Test host process crashed", "lost communication with the server",
          "The operation was canceled", "exceeded the maximum execution time", "hang timeout")


def gh(*args: str, check: bool = True) -> str:
    proc = subprocess.run(["gh", *args], capture_output=True)
    if check and proc.returncode != 0:
        sys.exit(f"gh {' '.join(args)}\n{proc.stderr.decode('utf-8', 'replace').strip()}")
    return proc.stdout.decode("utf-8", "replace")


def api(path: str, check: bool = True):
    out = gh("api", f"repos/{GH_REPO}/{path}", check=check)
    return json.loads(out) if out.strip() else None


def job_log(job_id: int) -> list[str]:
    """A finished job's log, one entry per line without its timestamp."""
    CACHE.mkdir(parents=True, exist_ok=True)
    cached = CACHE / f"{job_id}.log"
    if not cached.exists():
        # gh refuses a response with colour codes unless told to pass it on.
        text = gh("api", "--allow-escape-sequences", f"repos/{GH_REPO}/actions/jobs/{job_id}/logs", check=False)
        if not text:
            return []
        cached.write_text(text, encoding="utf-8")
    return [STAMP.sub("", ANSI.sub("", line)) for line in cached.read_text(encoding="utf-8").splitlines()]


def fixture_of(test: str, trace: list[str]) -> str:
    """The test's class, from the stack frame that names the test, else the first frame under a Tests namespace."""
    method = test.split("(")[0]
    fallback = ""
    for line in trace:
        for match in FRAME.finditer(line):
            name = match[1].rsplit(".", 1)[-1]
            if match[2] == method or f"<{method}>" in line:
                return name
            if not fallback and ".Tests." in match[1]:
                fallback = name
    return fallback


def failed_tests(lines: list[str]) -> list[tuple[str, list[str]]]:
    """(Fixture.Test, message lines) for every test the log reports as failed."""
    found = []
    i = 0
    while i < len(lines):
        match = FAILED.match(lines[i])
        if match is None:
            i += 1
            continue
        message, trace, part = [], [], None
        i += 1
        # The block runs to the next test's result line. The assertion text inside it isn't indented.
        end = min(len(lines), i + BLOCK_LINES)
        while i < end and not RESULT.match(lines[i]):
            text = lines[i].strip()
            if text == "Error Message:":
                part = message
            elif text == "Stack Trace:":
                part = trace
            elif part is not None and text:
                part.append(text)
            i += 1
        fixture = fixture_of(match[1], trace)
        found.append((f"{fixture}.{match[1]}" if fixture else match[1], message))
    return found


def other_errors(lines: list[str]) -> list[str]:
    """What a failed job without a failed test says: its error annotations and abort notices."""
    out = []
    for line in lines:
        if "##[error]" in line:
            out.append(line.split("##[error]", 1)[1].strip())
        elif any(a in line for a in ABORTS):
            out.append(line.strip())
    seen: set[str] = set()
    return [x for x in out if x and not (x in seen or seen.add(x))][:12]


def signature(message: list[str]) -> str:
    """A failure's message with the parts that change between runs taken out, so two failures can be compared."""
    text = " ".join(message[:MESSAGE_LINES])
    text = re.sub(r"0x[0-9a-fA-F]+|\b[0-9a-f]{8,}\b|\d+(?:\.\d+)?", "#", text)
    return re.sub(r"\s+", " ", text).strip()


def run_result(run: dict) -> tuple[dict[str, list[str]], list[str]]:
    """A run's failed tests with their messages, and the jobs whose tests have no result that can be read."""
    CACHE.mkdir(parents=True, exist_ok=True)
    cached = CACHE / f"run3-{run['id']}-{run.get('run_attempt', 1)}.json"
    if cached.exists() and run.get("status") == "completed":
        data = json.loads(cached.read_text(encoding="utf-8"))
        return data["tests"], data["unknown"]
    jobs = api(f"actions/runs/{run['id']}/jobs?per_page=100&filter=latest")["jobs"]
    # The job that only sums up the others has nothing of its own to say.
    work = [j for j in jobs if j["name"] != SUMMARY]
    tests: dict[str, list[str]] = {}
    unknown: list[str] = []
    for job in work:
        if job["conclusion"] in FAILED_JOB:
            lines = job_log(job["id"])
            if not lines:
                unknown.append(f"{job['name']} (log unreadable)")
            elif job["name"].startswith(SHARD_JOB) and not any(SUITE_DONE.match(line) for line in lines):
                # The integration tests never reached their closing line: the unit tests failed before them, or
                # the host crashed or hung part way. The tests that didn't run neither passed nor failed.
                unknown.append(f"{job['name']} (tests did not finish)")
            for name, message in failed_tests(lines):
                tests.setdefault(name, message)
        elif job["conclusion"] not in ("success", "neutral"):
            # Cancelled, which is also how a job past its time limit is reported, or skipped because the build
            # before it failed: its tests neither passed nor failed.
            unknown.append(f"{job['name']} ({job['conclusion'] or 'no result'})")
    if run.get("status") == "completed":
        cached.write_text(json.dumps({"tests": tests, "unknown": unknown}), encoding="utf-8")
    return tests, unknown


def main_runs() -> list[dict]:
    """The last complete runs of the test workflow on main, newest first, each with its failed tests."""
    runs = api(f"actions/workflows/{WORKFLOW}/runs?branch=main&event=push&status=completed&per_page=30")
    done = [r for r in runs["workflow_runs"] if r["conclusion"] in ("success", "failure")][:MAIN_RUNS]
    for run in done:
        run["tests"], run["unknown"] = run_result(run) if run["conclusion"] == "failure" else ({}, [])
    return done


_elsewhere: dict[str, set[str]] | None = None


def failed_elsewhere(test: str, branch: str) -> list[str]:
    """Other branches where the test failed in the recent failed runs: the mark of a test that fails by chance."""
    global _elsewhere
    if _elsewhere is None:
        _elsewhere = defaultdict(set)
        runs = api(f"actions/workflows/{WORKFLOW}/runs?status=failure&per_page={OTHER_RUNS}")["workflow_runs"]
        for run in runs:
            for name in run_result(run)[0]:
                _elsewhere[name].add(run["head_branch"])
    return sorted(_elsewhere.get(test, set()) - {branch, "main"})


def when(run: dict) -> str:
    return run["created_at"][5:16].replace("T", " ") + " UTC"


def describe(run: dict) -> str:
    title = run["head_commit"]["message"].splitlines()[0][:60]
    return f"{run['head_sha'][:10]} {when(run)} {title}"


def compare(test: str, message: list[str], mains: list[dict], branch: str) -> str:
    """One line placing a failed test against main and the other branches."""
    if not mains:
        return "no complete run on main to compare with"
    # Only a run in which every job gave a result can show that a test passed there.
    whole = [r for r in mains if not r["unknown"]]
    failing = [r for r in mains if test in r["tests"]]
    if not failing:
        if not whole:
            return (f"unknown on main: none of its last {len(mains)} complete runs gave every job's result, so "
                    f"whether this test passes there can't be told")
        seen = f"{len(whole)} of its last {len(mains)} complete runs" if len(whole) < len(mains) else \
            f"its last {len(mains)} complete runs"
        others = failed_elsewhere(test, branch)
        if others:
            return (f"passes on main in {seen}; failed on {len(others)} other branch{'es' if len(others) != 1 else ''} "
                    f"lately ({', '.join(others[:3])}): a test that fails by chance")
        return (f"passes on main in {seen} and on the other branches' last {OTHER_RUNS} failed runs: "
                f"this pull request's until shown otherwise")
    same = [r for r in failing if signature(r["tests"][test]) == signature(message)]
    if not same:
        return (f"main fails this test with a different message, at {describe(failing[0])}: "
                f"read both before calling it main's")
    newest = mains[:INHERITED_RUNS]
    if all(r in same for r in newest):
        return (f"main fails this the same way in its last {len(newest)} complete run{'s' if len(newest) != 1 else ''}, "
                f"as of {describe(mains[0])}: not this pull request's")
    if same[0] is mains[0]:
        return (f"failed the same way once, on main's latest run {describe(mains[0])}: main's, or a test that fails "
                f"by chance; another run of this pull request settles neither")
    later = [r for r in mains[:mains.index(same[0])] if not r["unknown"]]
    if not later:
        return (f"failed the same way on main at {describe(same[0])}; no later run there gave every job's result, "
                f"so whether it passes since is unknown")
    return (f"failed the same way on main at {describe(same[0])}, passes since {later[-1]['head_sha'][:10]}: "
            f"merge main into the branch")


def print_job(title: str, job_id: int, mains: list[dict] | None, branch: str) -> None:
    lines = job_log(job_id)
    tests = failed_tests(lines)
    print(f"\nFAILED  {title}")
    for name, message in tests:
        print(f"  {name}")
        for text in message[:MESSAGE_LINES]:
            print(f"      {text[:200]}")
        if mains is not None:
            print(f"    > {compare(name, message, mains, branch)}")
    if not tests:
        errors = other_errors(lines)
        for text in errors:
            print(f"  {text[:300]}")
        if not errors:
            print("  no failed test or error line in the log; open the job on GitHub" if lines
                  else "  no log yet")


def print_cancelled(title: str, job_id: int | None) -> None:
    """A job that ended without a result: its annotations say whether it hit the time limit."""
    print(f"\nNO RESULT  {title}\n  cancelled, past its time limit or never started, so no test is named and its "
          f"tests' result is unknown")
    notes = api(f"check-runs/{job_id}/annotations", check=False) if job_id else None
    for note in (notes or [])[:3]:
        print(f"  {note.get('message', '').strip()[:300]}")


def show_pr(number: str | None) -> int:
    fields = "number,title,headRefOid,headRefName,baseRefName,isDraft,state,statusCheckRollup"
    args = ["pr", "view", "--repo", GH_REPO, "--json", fields] + ([number] if number else [])
    out = subprocess.run(["gh", *args], capture_output=True)
    if out.returncode != 0:
        sys.exit(out.stderr.decode("utf-8", "replace").strip() or "no pull request found for this branch")
    pr = json.loads(out.stdout.decode("utf-8", "replace"))
    built = pr["baseRefName"] in ("main", "staging", "stable")
    notes = [f"head {pr['headRefOid'][:10]}", f"base {pr['baseRefName']}", pr["state"].lower()]
    if pr["isDraft"]:
        notes.append("draft: the build, tests, linter and packaging wait until it is marked ready")
    if not built:
        notes.append("base is not main: Build & Test Debug and Test Packaging do not run")
    print(f"#{pr['number']} {pr['title']}\n  {'; '.join(notes)}")

    checks = [c for c in pr["statusCheckRollup"] if c.get("__typename") == "CheckRun"]
    failed = [c for c in checks if c["conclusion"] in ("FAILURE", "TIMED_OUT", "STARTUP_FAILURE")]
    running = [c for c in checks if c["status"] != "COMPLETED"]
    passed = [c for c in checks if c["conclusion"] in ("SUCCESS", "NEUTRAL", "SKIPPED")]
    # Cancelled, waiting for approval or gone stale: not a failure and not a pass.
    cancelled = [c for c in checks if c["conclusion"] in ("CANCELLED", "ACTION_REQUIRED", "STALE")]
    print(f"  checks: {len(passed)} passed, {len(failed)} failed, {len(running)} running or queued"
          + (f", {len(cancelled)} cancelled" if cancelled else ""))

    def is_summary(check: dict) -> bool:
        return check["name"] == SUMMARY and check.get("workflowName") == SUMMARY

    def job_of(check: dict) -> int | None:
        match = JOB_URL.search(check.get("detailsUrl") or "")
        return int(match[2]) if match else None

    def title_of(check: dict) -> str:
        return f"{check.get('workflowName') or ''} / {check['name']}".strip(" /")

    tested = [c for c in checks if c.get("workflowName") == SUMMARY]
    # A run that was cancelled whole leaves its jobs cancelled or skipped: that is no result.
    resulted = [c for c in tested if c["status"] != "COMPLETED" or c["conclusion"] in ("SUCCESS", "FAILURE", "TIMED_OUT")]
    mains = main_runs() if any(c in failed for c in tested) else None
    for check in failed:
        if is_summary(check):
            continue
        job = job_of(check)
        if job is None:
            print(f"\nFAILED  {title_of(check)}\n  {check.get('detailsUrl')}")
        else:
            print_job(title_of(check), job, mains if check in tested else None, pr["headRefName"])
    for check in cancelled:
        print_cancelled(title_of(check), job_of(check))
    # The summary fails when a job it needs didn't succeed. Say so when none of the jobs above accounts for it.
    if any(is_summary(c) for c in failed) and not any(c in tested and not is_summary(c) for c in failed + cancelled):
        print(f"\nFAILED  {SUMMARY} / {SUMMARY}\n  a job it needs did not succeed, and no failed or cancelled job "
              f"accounts for it; open the run on GitHub")
    # A retarget, a base branch deleted on merge or a first contribution awaiting approval leaves a ready pull request
    # with lint results only.
    missing = built and not pr["isDraft"] and pr["state"] == "OPEN" and not resulted
    if missing:
        print(f"\nNO RUN  {SUMMARY} has no result on this head commit, so nothing here has been built or tested.\n"
              f"  A push starts it. Changing the base does not, and a first contribution waits for approval.")
    if running:
        print("\nstill running or queued: " + ", ".join(sorted({c["name"] for c in running})))
    if mains:
        print(f"\nmain: last complete run {mains[0]['conclusion']}, {describe(mains[0])}")
    return 1 if failed or cancelled or missing else 2 if running else 0


def show_run(run_id: int) -> int:
    run = api(f"actions/runs/{run_id}")
    print(f"{run['name']} run {run_id}: {run['conclusion'] or run['status']}, {run['event']} on {run['head_branch']}")
    jobs = [j for j in api(f"actions/runs/{run_id}/jobs?per_page=100&filter=latest")["jobs"] if j["name"] != SUMMARY]
    failed = [j for j in jobs if j["conclusion"] in FAILED_JOB]
    cancelled = [j for j in jobs if j["conclusion"] in ("cancelled", "action_required")]
    mains = main_runs() if failed and run["path"].endswith(WORKFLOW) and run["head_branch"] != "main" else None
    for job in failed:
        print_job(job["name"], job["id"], mains, run["head_branch"])
    for job in cancelled:
        print_cancelled(job["name"], job["id"])
    unexplained = run["conclusion"] not in (None, "success", "skipped", "neutral") and not failed and not cancelled
    if unexplained:
        print(f"\nFAILED  the run ended {run['conclusion']} and no failed or cancelled job accounts for it; "
              f"open the run on GitHub")
    return 1 if failed or cancelled or unexplained else 2 if run["status"] != "completed" else 0


def show_main() -> int:
    mains = main_runs()
    for run in mains:
        print(f"{run['conclusion']:8} {describe(run)}")
        for name, message in run["tests"].items():
            print(f"    {name}" + (f": {message[0][:150]}" if message else ""))
        for name in run["unknown"]:
            print(f"    {name}: its tests' result is unknown")
    if mains and mains[0]["conclusion"] == "failure":
        first = mains[0]
        for run in mains[1:]:
            if run["conclusion"] != "failure" or not set(run["tests"]) & set(mains[0]["tests"]):
                break
            first = run
        print(f"\nmain is failing. The oldest of these runs with the same failure: {describe(first)}")
        return 1
    return 0


def show_flakes(count: int) -> int:
    runs = api(f"actions/workflows/{WORKFLOW}/runs?status=failure&per_page={min(count, 100)}")["workflow_runs"]
    branches: dict[str, set[str]] = defaultdict(set)
    hits: dict[str, int] = defaultdict(int)
    lost = 0
    for run in runs:
        tests, unknown = run_result(run)
        lost += bool(unknown)
        for name in tests:
            hits[name] += 1
            branches[name].add(run["head_branch"])
    print(f"{len(runs)} failed runs of Build & Test Debug, {runs[-1]['created_at'][:16]} to {runs[0]['created_at'][:16]} UTC"
          if runs else "no failed runs")
    if lost:
        print(f"{lost} of them had a job cancelled or past its time limit, whose tests are not counted")
    print("runs  branches  test   (several branches: fails by chance, or main had it)")
    for name in sorted(hits, key=lambda n: (-len(branches[n]), -hits[n], n)):
        on_main = "  [also on main]" if "main" in branches[name] else ""
        print(f"{hits[name]:4}  {len(branches[name]):8}  {name}{on_main}")
    return 0


def main() -> int:
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("pr", nargs="?", help="pull request number; the current branch's when left out")
    parser.add_argument("--run", type=int, metavar="ID", help="a workflow run id instead of a pull request")
    parser.add_argument("--main", action="store_true", help="the last complete runs on main")
    parser.add_argument("--flakes", type=int, nargs="?", const=30, metavar="N",
                        help="tally failed tests over the last N failed runs (30)")
    args = parser.parse_args()
    if args.main:
        return show_main()
    if args.flakes:
        return show_flakes(args.flakes)
    if args.run:
        return show_run(args.run)
    return show_pr(args.pr)


if __name__ == "__main__":
    sys.exit(main())
