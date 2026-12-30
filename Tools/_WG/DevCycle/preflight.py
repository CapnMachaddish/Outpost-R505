#!/usr/bin/env python3
"""Runs the quick pull request checks on the work in this checkout, and says what CI will run for it.

Compares the working tree, committed or not, with the base branch. It runs the checks that need no build and give
the same answer on Windows as on the runner, then lists the workflows the changed paths start and what to run
locally first. Run it before every push.

    python Tools/_WG/DevCycle/preflight.py                   against origin/main
    python Tools/_WG/DevCycle/preflight.py --base origin/x   against another base, for a stacked pull request
    python Tools/_WG/DevCycle/preflight.py --committed       only what is committed, as the pre-push hook does
    python Tools/_WG/DevCycle/preflight.py --plan            only the list of workflows and local steps

Exits 1 when a check fails. Needs PyYAML (pip install pyyaml); the clothing check needs Pillow, the numob check Node.
"""
from __future__ import annotations

import argparse
import importlib.util
import os
import re
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

import yaml

REPO = Path(__file__).resolve().parents[3]
WORKFLOWS = REPO / ".github/workflows"
# Branches the build and test workflows accept as a pull request's base.
BUILD_BASES = ("main", "staging", "stable")
DRAFT_GATE = "pull_request.draft == false"
# CodeRabbit skips a pull request with more files than this.
FILE_LIMIT = 99

# Workflow file -> what gives the same answer locally. Workflows not listed here have no local stand-in.
LOCAL = {
    "build-test-debug.yml": "Tools/_WG/Testing/test.ps1 -Changed   (builds, then runs the touched modules' tests)",
    "yaml-linter.yml": "dotnet run --project Content.YAMLLinter -c Release   (never beside a test run; rebuild "
                       "DebugOpt after)",
    "test-packaging.yml": "start a client and search its log for 'Sandbox violation'",
    "wg-modules.yml": "this script",
    "check-crlf.yml": "this script",
}


def git(*args: str, env: dict | None = None, check: bool = True) -> str:
    proc = subprocess.run(["git", *args], cwd=REPO, capture_output=True, env=env)
    if check and proc.returncode != 0:
        sys.exit(f"git {' '.join(args)}\n{proc.stderr.decode('utf-8', 'replace').strip()}")
    return proc.stdout.decode("utf-8", "replace")


def glob_regex(pattern: str) -> re.Pattern:
    """A GitHub Actions path filter as a regex: ** crosses folders, * and ? don't."""
    out, i = "", 0
    while i < len(pattern):
        c = pattern[i]
        if pattern.startswith("**", i):
            out += ".*"
            i += 2
            # "**/" also matches no folder at all.
            if pattern.startswith("/", i):
                out = out[:-2] + "(?:.*/)?"
                i += 1
            continue
        out += "[^/]*" if c == "*" else "[^/]" if c == "?" else re.escape(c)
        i += 1
    return re.compile(out + r"\Z")


def matches(path: str, patterns: list[str]) -> bool:
    """Whether a path passes a filter list; a later pattern wins, and ! takes a path back out."""
    hit = False
    for pattern in patterns:
        negate = pattern.startswith("!")
        if glob_regex(pattern.lstrip("!")).match(path):
            hit = not negate
    return hit


def snapshot() -> str:
    """A commit of the working tree as it stands, untracked files included, made without touching the index."""
    # A user's settings can hide untracked files from git status; git add below takes them either way.
    if not git("-c", "status.showUntrackedFiles=all", "status", "--porcelain").strip():
        return "HEAD"
    index = Path(git("rev-parse", "--git-path", "index").strip())
    index = index if index.is_absolute() else REPO / index
    with tempfile.TemporaryDirectory() as tmp:
        env = dict(os.environ, GIT_INDEX_FILE=str(Path(tmp) / "index"))
        shutil.copyfile(index, env["GIT_INDEX_FILE"])
        git("add", "-A", env=env)
        tree = git("write-tree", env=env).strip()
    return git("commit-tree", tree, "-p", "HEAD", "-m", "preflight snapshot").strip()


def uncommitted() -> bool:
    """Whether tracked files, or untracked modules and skills, differ from HEAD: what the checks that read files see."""
    tracked = git("status", "--porcelain", "--untracked-files=no", "--ignore-submodules=all")
    untracked = git("ls-files", "--others", "--exclude-standard", "--", ":(glob)**/_WG/**",
                    ":(glob).agents/skills/wg-*/**", ":(glob).claude/skills/wg-*/**")
    return bool(tracked.strip() or untracked.strip())


def changed_files(merge_base: str, head: str) -> list[str]:
    out = git("diff", "--name-only", "-z", "--no-renames", merge_base, head)
    return sorted(p for p in out.split("\0") if p)


def crlf_files(head: str, files: list[str]) -> list[str]:
    """Changed files that would be committed with CRLF or doubled carriage returns."""
    bad = []
    for start in range(0, len(files), 200):
        out = git("ls-tree", "-r", "--format=%(objectname) %(path)", head, "--", *files[start:start + 200], check=False)
        for line in out.splitlines():
            sha, path = line.split(" ", 1)
            blob = subprocess.run(["git", "cat-file", "blob", sha], cwd=REPO, capture_output=True).stdout
            if b"\0" not in blob[:8000] and b"\r\n" in blob:
                bad.append(path)
    return bad


def run_check(name: str, command: list[str]) -> bool:
    proc = subprocess.run(command, cwd=REPO, capture_output=True)
    ok = proc.returncode == 0
    print(f"  {'ok  ' if ok else 'FAIL'}  {name}")
    if not ok:
        text = (proc.stdout + proc.stderr).decode("utf-8", "replace").strip()
        for line in text.splitlines()[-40:]:
            print(f"        {line}")
    return ok


def skipped(name: str, why: str) -> None:
    print(f"  skip  {name}: {why}")


def checks(base: str, head: str, files: list[str], dirty: bool = False) -> bool:
    py = sys.executable
    ok = True
    print("Checks")
    ok &= run_check("marked edits to licensed files (modules.py --pr-check)",
                    [py, "Tools/_WG/Ci/modules.py", "--pr-check", base, "--head", head])
    bad = crlf_files(head, files)
    print(f"  {'FAIL' if bad else 'ok  '}  line endings of changed files")
    for path in bad[:20]:
        print(f"        {path}: would be committed with CRLF")
    ok &= not bad
    if dirty:
        # The rest read the files on disk, which are not what is pushed.
        skipped("the other checks", "the checkout has uncommitted changes")
        return ok
    if git("config", "--get", "core.sparseCheckout", check=False).strip() == "true":
        skipped("module docs and markers (modules.py --check)", "a sparse checkout lacks the module folders")
    else:
        ok &= run_check("module docs and markers (modules.py --check)", [py, "Tools/_WG/Ci/modules.py", "--check"])
    ok &= run_check("agent guidance (guidance.py --check)", [py, "Tools/_WG/Agents/guidance.py", "--check"])

    if any(f.startswith("Tools/_WG/Ci/modules") or f == "Tools/_WG/Ci/test_modules.py" for f in files):
        ok &= run_check("modules.py's own tests", [py, "Tools/_WG/Ci/test_modules.py"])
    if any(f.startswith("Tools/_WG/Agents/") for f in files):
        ok &= run_check("guidance.py's own tests", [py, "Tools/_WG/Agents/test_guidance.py"])

    name = "clothing shapes (shapes.py --check)"
    if any(".rsi/" in f and f.startswith("Resources/Textures/") or f.startswith("Tools/_WG/ClothingLayer/")
           or f == "Resources/Prototypes/_WG/ClothingLayer/shapes.yml" for f in files):
        if not (REPO / "Resources/Textures").is_dir():
            skipped(name, "Resources/Textures is not in this checkout")
        elif importlib.util.find_spec("PIL") is None:
            skipped(name, "Pillow is not installed (pip install pillow)")
        else:
            ok &= run_check(name, [py, "Tools/_WG/ClothingLayer/shapes.py", "--check"])

    name = "numob behaviour trees (serve.py --check, validate.mjs)"
    if any(f.startswith(("Resources/Prototypes/_WG/", "Tools/_WG/Numob/")) or "/Numob/" in f for f in files):
        if not (REPO / "Resources/Prototypes/_WG").is_dir() or not (REPO / "Content.Server").is_dir():
            skipped(name, "Resources/Prototypes or Content.Server is not in this checkout")
        else:
            ok &= run_check("numob behaviour trees (serve.py --check)", [py, "Tools/_WG/Numob/editor/serve.py", "--check"])
            if shutil.which("node"):
                ok &= run_check("numob behaviour trees (validate.mjs)", ["node", "Tools/_WG/Numob/editor/validate.mjs"])
            else:
                skipped("numob behaviour trees (validate.mjs)", "Node is not installed")
    return ok


def workflow_plan(files: list[str], base_branch: str) -> list[tuple[str, str, str]]:
    """(workflow file, name, note) for every workflow a pull request with these files starts."""
    plan = []
    for path in sorted(WORKFLOWS.glob("*.yml")):
        text = path.read_text(encoding="utf-8")
        data = yaml.safe_load(text)
        # YAML reads the bare key "on" as true.
        on = data.get("on", data.get(True)) or {}
        if not isinstance(on, dict):
            continue
        # pull_request_target workflows label, notify and comment; they check nothing.
        for event in ("pull_request",):
            if event not in on:
                continue
            trigger = on[event] or {}
            branches = trigger.get("branches")
            if branches and not matches(base_branch, branches):
                plan.append((path.name, data.get("name", path.name), f"does not run: base is {base_branch}"))
                continue
            if "paths" in trigger and not any(matches(f, trigger["paths"]) for f in files):
                continue
            if "paths-ignore" in trigger and all(matches(f, trigger["paths-ignore"]) for f in files):
                continue
            plan.append((path.name, data.get("name", path.name), "waits while a draft" if DRAFT_GATE in text else ""))
    return plan


def local_steps(files: list[str]) -> list[str]:
    """What AGENTS.md and the wg-testing skill ask to be run by hand for these kinds of change."""
    steps = []
    code = [f for f in files if f.endswith((".cs", ".xaml", ".csproj", ".props", ".targets"))]
    if code:
        steps.append("Build and run the touched modules' tests: Tools/_WG/Testing/test.ps1 -Changed")
    if any(f.startswith(("Content.Client/", "Content.Shared/")) for f in code):
        steps.append("Client or Shared code: start a real client and search its log for 'Sandbox violation'")
    if any(f.startswith("Resources/Prototypes/") for f in files):
        steps.append("Prototypes: start a headless server and search its log for [ERRO] and [FATL]; then the YAML "
                     "linter in Release")
    if any(f.startswith("Content.Server.Database/") for f in files):
        steps.append("Database: Tools/_WG/Testing/test.ps1 -Test RollbackCoverageTest")
    if any(f.startswith(("Resources/Maps/", "Resources/SharedMaps/")) for f in files):
        steps.append("Maps: the map checks give false results on Windows; read them from the pull request's checks")
    if any(f.startswith(".github/workflows/") for f in files):
        steps.append("Workflows: only a run on GitHub proves a workflow edit; push it once, with everything else done")
    return steps


def main() -> int:
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("--base", default="origin/main", help="the branch the pull request targets (origin/main)")
    parser.add_argument("--plan", action="store_true", help="skip the checks; only list workflows and local steps")
    parser.add_argument("--committed", action="store_true", help="check the commits alone, not uncommitted work")
    args = parser.parse_args()

    merge_base = git("merge-base", args.base, "HEAD").strip()
    head = "HEAD" if args.committed else snapshot()
    files = changed_files(merge_base, head)
    behind = int(git("rev-list", "--count", f"HEAD..{args.base}").strip())
    branch = git("branch", "--show-current").strip() or "detached HEAD"
    print(f"{branch}: {len(files)} changed file{'s' if len(files) != 1 else ''} against {args.base}"
          + (", uncommitted work included" if head != "HEAD" else "")
          + (f"; {behind} commit{'s' if behind != 1 else ''} behind it" if behind else ""))
    if branch == "main":
        print("  on main: move the work to a branch before committing")
    if not files:
        return 0
    if len(files) > FILE_LIMIT:
        print(f"  WARNING: CodeRabbit won't review a pull request with more than {FILE_LIMIT} files; split it if you can")

    ok = True if args.plan else checks(args.base, head, files, dirty=args.committed and uncommitted())

    base_branch = args.base.split("/", 1)[-1]
    print("\nCI will run")
    for file, name, note in workflow_plan(files, base_branch):
        local = LOCAL.get(file)
        print(f"  {name}" + (f"  [{note}]" if note else "") + (f"\n      locally: {local}" if local and not note.startswith("does") else ""))
    steps = local_steps(files)
    if steps:
        print("\nBefore pushing")
        for step in steps:
            print(f"  {step}")
    print("\npreflight: " + ("OK." if ok else "a check failed."))
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())
