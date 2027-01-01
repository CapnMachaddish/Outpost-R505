#!/usr/bin/env python3
"""
Posts to Discord when a Build & Test Debug run on main fails, and once when main passes again.

Runs from .github/workflows/wg-main-red.yml after every such run. A failed run is posted with the tests that
failed, or the build errors, and the commit main has been failing since. A passing run is posted only when the
complete run before it failed. A cancelled run is neither.

Environment:
  RUN_ID               The workflow run to report.
  GITHUB_REPOSITORY    owner/name.
  GITHUB_TOKEN         Reads the run, its jobs and their logs.
  DISCORD_WEBHOOK_URL  Discord webhook to post to. If unset the script does nothing and exits 0.
  DRY_RUN=1            Print the payload instead of sending it.

Standard library only, so no pip install is needed on the runner.
"""

import json
import os
import re
import sys
import urllib.error
import urllib.request

GITHUB_API_URL = os.environ.get("GITHUB_API_URL", "https://api.github.com")
DISCORD_WEBHOOK_URL = os.environ.get("DISCORD_WEBHOOK_URL")
DRY_RUN = os.environ.get("DRY_RUN") == "1"
USER_AGENT = "Wolfgate-Main-Red (+https://github.com/VanguardControl/Wolfgate)"

# The job that only sums up the others.
SUMMARY_JOB = "Build & Test Debug"
FAILED = ("failure", "timed_out", "startup_failure")
# How many earlier runs to look through for the one main has been failing since.
HISTORY = 30
LISTED_TESTS = 10
LISTED_ERRORS = 3
# https://discord.com/developers/docs/resources/message#embed-object-embed-limits
TITLE_LIMIT = 256
FIELD_VALUE_LIMIT = 1024

COLOR_RED = 0xCF222E
COLOR_GREEN = 0x2DA44E

STAMP = re.compile(r"^\ufeff?\d{4}-\d\d-\d\dT[\d:.]+Z ?")
ANSI = re.compile(r"\x1b\[[0-9;]*[A-Za-z]")
FAILED_TEST = re.compile(r"^\s{2}Failed (\S.*?) \[[^\]]*\]\s*$")
BUILD_ERROR = re.compile(r"(?:^|/)(Content\.[\w./]+\.cs)\((\d+),\d+\): error (\w+): (.*?)(?: \[[^\]]*\])?$")


def main() -> int:
    repo = os.environ["GITHUB_REPOSITORY"]
    run = github_get(f"/repos/{repo}/actions/runs/{os.environ['RUN_ID']}")
    if run["event"] != "push" or run["head_branch"] != "main":
        print(f"Run {run['id']} is a {run['event']} on {run['head_branch']}, not a push to main; nothing to do")
        return 0
    if run["conclusion"] not in FAILED + ("success",):
        print(f"Run {run['id']} ended {run['conclusion']}; nothing to do")
        return 0

    earlier = earlier_runs(repo, run)
    if run["conclusion"] == "success":
        if not earlier or earlier[0]["conclusion"] == "success":
            print("main was passing before this run too; nothing to post")
            return 0
        payload = build_green(run, failing_since(earlier))
    else:
        tests, errors, jobs = failures(repo, run)
        payload = build_red(run, tests, errors, jobs, failing_since([run] + earlier))

    if DRY_RUN:
        print(json.dumps(payload, indent=2))
        return 0
    if not DISCORD_WEBHOOK_URL:
        print("No discord webhook URL found, skipping discord send")
        return 0
    return send(payload)


def earlier_runs(repo, run):
    """Complete runs of the same workflow on main from before this one, newest first. Cancelled runs say nothing."""
    listed = github_get(f"/repos/{repo}/actions/workflows/{run['workflow_id']}/runs"
                        f"?branch=main&event=push&status=completed&per_page={HISTORY}")["workflow_runs"]
    return [r for r in listed
            if r["run_number"] < run["run_number"] and r["conclusion"] in FAILED + ("success",)]


def failing_since(runs):
    """The oldest run of the unbroken row of failed runs that the list starts with; None when it starts with a pass."""
    since = None
    for run in runs:
        if run["conclusion"] == "success":
            break
        since = run
    return since


def failures(repo, run):
    """The failed tests, the build errors and the names of the failed jobs of a run."""
    jobs = github_get(f"/repos/{repo}/actions/runs/{run['id']}/jobs?per_page=100&filter=latest")["jobs"]
    failed = [j for j in jobs if j["conclusion"] in FAILED and j["name"] != SUMMARY_JOB]
    tests, errors = [], []
    for job in failed:
        for line in job_log(repo, job["id"]):
            test = FAILED_TEST.match(line)
            error = BUILD_ERROR.search(line.replace("\\", "/"))
            if test and test[1] not in tests:
                tests.append(test[1])
            elif error:
                text = f"{error[1].rsplit('/', 1)[-1]}:{error[2]} {error[3]}: {error[4]}"
                if text not in errors:
                    errors.append(text)
    return tests, errors, [j["name"] for j in failed]


def build_red(run, tests, errors, jobs, since):
    fields = []
    if tests:
        fields.append({"name": f"Failed tests ({len(tests)})", "value": listing(tests, LISTED_TESTS)})
    if errors:
        fields.append({"name": f"Build errors ({len(errors)})", "value": listing(errors, LISTED_ERRORS)})
    if jobs and not tests and not errors:
        fields.append({"name": "Failed jobs", "value": listing(jobs, LISTED_TESTS)})
    if since is not None and since["id"] != run["id"]:
        fields.append({"name": "Failing since", "value": commit_line(since)})
    return embed("main is failing", COLOR_RED, run, fields)


def build_green(run, since):
    fields = [{"name": "It had been failing since", "value": commit_line(since)}] if since is not None else []
    return embed("main is passing again", COLOR_GREEN, run, fields)


def embed(title, color, run, fields):
    return {
        "embeds": [{
            "title": truncate(f"{title}: {run['name']}", TITLE_LIMIT),
            "url": run["html_url"],
            "color": color,
            "description": commit_line(run),
            "fields": fields,
            "footer": {"text": run["repository"]["full_name"]},
        }],
        "allowed_mentions": {"parse": []},
    }


def commit_line(run):
    commit = run["head_commit"]
    title = commit["message"].splitlines()[0]
    url = f"{run['repository']['html_url']}/commit/{run['head_sha']}"
    return truncate(f"[`{run['head_sha'][:10]}`]({url}) {title}", FIELD_VALUE_LIMIT)


def listing(items, limit):
    lines = [f"`{truncate(item, 120)}`" for item in items[:limit]]
    if len(items) > limit:
        lines.append(f"and {len(items) - limit} more")
    return truncate("\n".join(lines), FIELD_VALUE_LIMIT)


def truncate(text, limit):
    return text if len(text) <= limit else text[: limit - 1].rstrip() + "…"


def github_request(path):
    headers = {"Accept": "application/vnd.github+json", "User-Agent": USER_AGENT}
    token = os.environ.get("GITHUB_TOKEN")
    if token:
        headers["Authorization"] = f"Bearer {token}"
    return urllib.request.Request(f"{GITHUB_API_URL}{path}", headers=headers)


def github_get(path):
    with urllib.request.urlopen(github_request(path), timeout=30) as resp:
        return json.load(resp)


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, *args, **kwargs):
        return None


def job_log(repo, job_id):
    """A job's log, one entry per line without its timestamp; nothing when it can't be read."""
    # GitHub answers with a redirect to the file's store, which refuses a request that carries the API token.
    try:
        urllib.request.build_opener(NoRedirect).open(github_request(f"/repos/{repo}/actions/jobs/{job_id}/logs"), timeout=30)
        return []
    except urllib.error.HTTPError as e:
        location = e.headers.get("Location")
        if e.code not in (301, 302, 307) or not location:
            print(f"Log of job {job_id} unreadable: HTTP {e.code}", file=sys.stderr)
            return []
    try:
        with urllib.request.urlopen(urllib.request.Request(location, headers={"User-Agent": USER_AGENT}), timeout=60) as resp:
            text = resp.read().decode("utf-8", "replace")
    except urllib.error.URLError as e:
        print(f"Log of job {job_id} unreadable: {e}", file=sys.stderr)
        return []
    return [STAMP.sub("", ANSI.sub("", line)) for line in text.splitlines()]


def send(payload) -> int:
    separator = "&" if "?" in DISCORD_WEBHOOK_URL else "?"
    req = urllib.request.Request(
        f"{DISCORD_WEBHOOK_URL}{separator}wait=true",
        data=json.dumps(payload).encode("utf-8"),
        headers={"Content-Type": "application/json", "User-Agent": USER_AGENT},
    )
    try:
        with urllib.request.urlopen(req, timeout=30) as resp:
            print(f"Discord responded {resp.status}")
            return 0
    except urllib.error.HTTPError as e:
        print(f"Discord returned HTTP {e.code}: {e.read().decode('utf-8', 'replace')}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
