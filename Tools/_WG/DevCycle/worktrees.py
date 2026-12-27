#!/usr/bin/env python3
"""Lists this repository's worktrees with the state of their pull requests, and removes the finished ones.

Every agent session works in a worktree of its own, about 1.3 GB each before a build. This lists them with their
branch, pull request and idle time, and marks the ones that are safe to remove: the pull request
is merged, the worktree holds exactly the merged commit, nothing in it is uncommitted, it has no checked-out
submodule, and nothing has touched it for a day.

    python Tools/_WG/DevCycle/worktrees.py                             the list
    python Tools/_WG/DevCycle/worktrees.py --remove-merged --dry-run   what would be removed
    python Tools/_WG/DevCycle/worktrees.py --remove-merged             remove them; branches are kept
    python Tools/_WG/DevCycle/worktrees.py --idle-hours 72             ask for three idle days instead of one

Needs the GitHub CLI (gh). A removed worktree's build output goes with it; its branch and its commits stay.

Nothing is ever removed by force, and nothing is removed except on Windows. There a worktree is first moved aside
to a folder name no other session can guess. Windows refuses to move a folder that a process is inside or holds a
file of, so a move that succeeds shows nothing was writing to it, and afterwards nothing can reach it. It is
checked there for the last time and put back if anything has appeared in it. Git itself refuses a worktree with a
modified or untracked file, and this asks it to look past any setting that hides files. On other systems a process
inside a folder keeps writing after it is moved, so this lists the worktrees and keeps them all.

A worktree with a checked-out submodule is kept: the submodule's stashes and local branches live inside the
worktree's own git folder and would go with it. Remove such a worktree by hand once the submodule holds nothing
of its own.
"""
from __future__ import annotations

import argparse
import json
import os
import re
import secrets
import subprocess
import sys
import time
from concurrent.futures import ThreadPoolExecutor
from dataclasses import dataclass
from pathlib import Path

GH_REPO = "VanguardControl/Wolfgate"
REPO = Path(__file__).resolve().parents[3]
REFLOG_TIME = re.compile(r"> (\d+) [+-]\d{4}\t")
# A user's settings can hide untracked files, and a submodule's changes, from git status and from git worktree
# remove's own check. This overrides them.
SEE_ALL = ("-c", "status.showUntrackedFiles=all")
# Removal needs proof that no process is still inside a worktree. Only Windows gives it, by refusing to move a
# folder that is in use; elsewhere a process inside keeps writing after the move, and this can't see every process.
WINDOWS = os.name == "nt"
NOT_HERE = "kept on this system: only Windows can show that no process is still inside a worktree"


@dataclass
class Worktree:
    path: Path
    head: str = ""
    branch: str = ""
    locked: bool = False
    exists: bool = True
    dirty: int = 0
    idle_hours: float = 0.0
    built: bool = False
    submodule: bool = False
    pr: dict | None = None
    keep: str = ""


def run(*args: str, cwd: Path = REPO) -> tuple[int, str]:
    proc = subprocess.run(args, cwd=cwd, capture_output=True)
    return proc.returncode, (proc.stdout + proc.stderr).decode("utf-8", "replace")


def list_worktrees() -> list[Worktree]:
    trees: list[Worktree] = []
    for line in run("git", "worktree", "list", "--porcelain")[1].splitlines():
        key, _, value = line.partition(" ")
        if key == "worktree":
            trees.append(Worktree(Path(value)))
        elif key == "HEAD":
            trees[-1].head = value
        elif key == "branch":
            trees[-1].branch = value.removeprefix("refs/heads/")
        elif key == "locked":
            trees[-1].locked = True
    return trees


def pull_requests() -> dict[str, dict]:
    """The newest pull request of each branch of this repository."""
    code, out = run("gh", "pr", "list", "--repo", GH_REPO, "--state", "all", "--limit", "5000", "--json",
                    "number,state,headRefName,headRefOid,isCrossRepository")
    if code != 0:
        sys.exit(out.strip())
    newest: dict[str, dict] = {}
    for pr in json.loads(out):
        if not pr["isCrossRepository"] and pr["number"] > newest.get(pr["headRefName"], {}).get("number", 0):
            newest[pr["headRefName"]] = pr
    return newest


def inspect(tree: Worktree) -> None:
    """Fills in what the worktree's folder says without reading its files."""
    if not tree.path.is_dir():
        tree.exists = False
        return
    tree.built = (tree.path / "bin").is_dir()
    code, git_dir = run("git", "rev-parse", "--absolute-git-dir", cwd=tree.path)
    if code != 0:
        return
    # A checked-out submodule keeps its git data, stashes and local branches included, in the worktree's own folder.
    modules = Path(git_dir.strip()) / "modules"
    tree.submodule = modules.is_dir() and any(modules.iterdir())
    # The time of the last commit, checkout or reset, from the reflog's last entry. File times don't serve: a git
    # status rewrites the index and a gc rewrites the reflog.
    log = Path(git_dir.strip()) / "logs/HEAD"
    last = log.read_text(encoding="utf-8", errors="replace").strip().splitlines()[-1:] if log.exists() else []
    stamp = REFLOG_TIME.search(last[0]) if last else None
    if stamp:
        tree.idle_hours = (time.time() - int(stamp[1])) / 3600


def count_dirty(tree: Worktree) -> None:
    """Uncommitted and untracked files, whatever the user's settings hide. Slow, so only run on a worktree that may go."""
    code, out = run("git", *SEE_ALL, "--no-optional-locks", "status", "--porcelain", "--ignore-submodules=none",
                    cwd=tree.path)
    tree.dirty = len(out.splitlines()) if code == 0 else -1


def reason_to_keep(tree: Worktree, current: Path, main: Path, idle_hours: float) -> str:
    if tree.path == main:
        return "the main checkout"
    if tree.path == current:
        return "this worktree"
    if not tree.exists:
        return "folder is gone: git worktree prune clears the entry"
    if tree.locked:
        return "locked"
    if not tree.branch:
        return "detached HEAD"
    if tree.pr is None:
        return "no pull request"
    if tree.pr["state"] != "MERGED":
        return f"pull request is {tree.pr['state'].lower()}"
    if tree.head != tree.pr["headRefOid"]:
        return "holds commits the merged pull request doesn't"
    if tree.submodule:
        return "has a checked-out submodule, whose own stashes and branches would go with it"
    if tree.idle_hours < idle_hours:
        return f"last commit or checkout {tree.idle_hours:.0f} h ago"
    if tree.dirty:
        return "uncommitted files" if tree.dirty > 0 else "git status failed"
    return "" if WINDOWS else NOT_HERE


def remove(tree: Worktree) -> str:
    """Removes a clean worktree, never by force; returns why it was kept, or nothing."""
    if not WINDOWS:
        return NOT_HERE
    # Taken out of reach first. Windows refuses to move a folder that a process is inside or holds a file of, so a
    # move that succeeds shows no writer was in it, and the name it moves to is one no other session can guess.
    # Only then is it looked at for the last time, so nothing can be written between that look and the removal.
    aside = tree.path.with_name(f"{tree.path.name}.removing-{secrets.token_hex(8)}")
    code, out = run("git", "worktree", "move", str(tree.path), str(aside))
    if code != 0:
        return "in use, or it could not be moved aside: " + last_line(out)
    moved = Worktree(aside)
    count_dirty(moved)
    if moved.dirty:
        why = "files appeared in it since it was listed" if moved.dirty > 0 else "git status failed"
    else:
        # Git checks once more as it removes, and refuses a worktree with modified or untracked files.
        code, out = run("git", *SEE_ALL, "worktree", "remove", str(aside))
        if code == 0:
            return ""
        why = last_line(out)
    code, out = run("git", "worktree", "move", str(aside), str(tree.path))
    return why if code == 0 else f"{why}; it could not be moved back and is now at {aside}"

def last_line(out: str) -> str:
    return (out.strip().splitlines() or ["git gave no message"])[-1]


def main() -> int:
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("--remove-merged", action="store_true", help="remove the worktrees marked removable")
    parser.add_argument("--dry-run", action="store_true", help="with --remove-merged: only say what would go")
    parser.add_argument("--idle-hours", type=float, default=24, help="hours untouched before removal (24)")
    args = parser.parse_args()

    trees = list_worktrees()
    prs = pull_requests()
    with ThreadPoolExecutor(8) as pool:
        list(pool.map(inspect, trees))
    current = Path(run("git", "rev-parse", "--show-toplevel")[1].strip())
    for tree in trees:
        tree.pr = prs.get(tree.branch)
        tree.keep = reason_to_keep(tree, current, trees[0].path, args.idle_hours)
    candidates = [t for t in trees if not t.keep]
    with ThreadPoolExecutor(4) as pool:
        list(pool.map(count_dirty, candidates))
    for tree in candidates:
        tree.keep = reason_to_keep(tree, current, trees[0].path, args.idle_hours)

    removable = [t for t in trees if not t.keep]
    for tree in sorted(trees, key=lambda t: (bool(t.keep), t.keep, str(t.path).lower())):
        pr = f"#{tree.pr['number']} {tree.pr['state'].lower()}" if tree.pr else "-"
        print(f"{'remove' if not tree.keep else 'keep  '}  {str(tree.path):58} {tree.branch or '(detached)':38} "
              f"{pr:14} {'built ' if tree.built else '      '}{tree.keep}")
    built = sum(t.built for t in removable)
    print(f"\n{len(trees)} worktrees; {len(removable)} removable ({built} with a build), {len(trees) - len(removable)} kept")

    if not args.remove_merged:
        return 0
    failed = 0
    for tree in removable:
        if args.dry_run:
            print(f"would remove {tree.path}")
            continue
        error = remove(tree)
        failed += bool(error)
        print(f"removed {tree.path}" if not error else f"kept {tree.path}: {error}")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
