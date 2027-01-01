#!/usr/bin/env python3
# Installs git hooks, updates them, updates submodules, that kind of thing.

import subprocess
import sys
import os
import shutil
from pathlib import Path
from typing import List

SOLUTION_PATH = Path("..") / "SpaceStation14.slnx"
# If this doesn't match the saved version we overwrite them all.
CURRENT_HOOKS_VERSION = "2"
QUIET = len(sys.argv) == 2 and sys.argv[1] == "--quiet"


def run_command(command: List[str], capture: bool = False) -> subprocess.CompletedProcess:
    """
    Runs a command with pretty output.
    """
    text = ' '.join(command)
    if not QUIET:
        print("$ {}".format(text))

    sys.stdout.flush()

    completed = None

    if capture:
        completed = subprocess.run(command, cwd="..", stdout=subprocess.PIPE)
    else:
        completed = subprocess.run(command, cwd="..")

    if completed.returncode != 0:
        print("Error: command exited with code {}!".format(completed.returncode))

    return completed


def update_submodules():
    """
    Updates all submodules.
    """

    if ('GITHUB_ACTIONS' in os.environ):
        return

    if os.path.isfile("DISABLE_SUBMODULE_AUTOUPDATE"):
        return

    if shutil.which("git") is None:
        raise FileNotFoundError("git not found in PATH")

    # If the status doesn't match, force VS to reload the solution.
    # status = run_command(["git", "submodule", "status"], capture=True)
    # WOLFGATE(Engine): pick up the Lupine URL in clones made before the submodule moved off space-wizards
    run_command(["git", "submodule", "sync", "--recursive"])
    run_command(["git", "submodule", "update", "--init", "--recursive"])
    # status2 = run_command(["git", "submodule", "status"], capture=True)

    # Something changed.
    # if status.stdout != status2.stdout:
    #     print("Git submodules changed. Reloading solution.")
    #     reset_solution()


# WOLFGATE(DevCycle) START: works in a git worktree, keeps hooks that aren't ours, and installs pre-push only on request
def in_worktree() -> bool:
    """
    Whether this checkout is a linked worktree, which shares its hooks with the rest of the clone.
    """

    git_dir = git_path("--git-dir")
    return git_dir is not None and git_dir.resolve() != git_path("--git-common-dir").resolve()


def find_hooks_dir():
    """
    The folder git reads this clone's hooks from. Every worktree shares it, and in a worktree .git is a file.
    """

    common_dir = git_path("--git-common-dir")
    return common_dir/"hooks" if common_dir else None


def git_path(option: str):
    """
    A folder of this checkout as git rev-parse gives it, or None outside a git checkout.
    """

    result = subprocess.run(["git", "rev-parse", option], cwd="..", stdout=subprocess.PIPE, stderr=subprocess.DEVNULL)
    if result.returncode != 0:
        return None

    return Path("..")/result.stdout.decode("utf-8").strip()


def is_our_hook(path: Path) -> bool:
    """
    Whether a hook was installed by this script, so it may be replaced.
    """

    text = path.read_text(encoding="utf-8", errors="replace")
    return any(mark in text for mark in ("git_helper.py --quiet", "Just call post-checkout since it does the same thing",
                                         "WOLFGATE(DevCycle): runs preflight.py"))


def install_hooks(only_pre_push: bool = False):
    """
    Installs the necessary git hooks into .git/hooks.
    """

    # Read version file.
    if not only_pre_push and os.path.isfile("INSTALLED_HOOKS_VERSION"):
        with open("INSTALLED_HOOKS_VERSION", "r") as f:
            if f.read() == CURRENT_HOOKS_VERSION:
                if not QUIET:
                    print("No hooks change detected.")
                return

    print("Hooks need updating.")

    hooks_target_dir = find_hooks_dir()
    if hooks_target_dir is None:
        print("Not a git checkout, no hooks installed.")
        return

    custom = subprocess.run(["git", "config", "core.hooksPath"], cwd="..", stdout=subprocess.PIPE).stdout.decode().strip()
    if custom:
        print("core.hooksPath is {}, so git won't run hooks from {}. No hooks installed.".format(custom, hooks_target_dir))
        return  # Nothing was installed, so no version is recorded and a later build tries again.

    hooks_source_dir = Path("hooks")
    hooks_target_dir.mkdir(parents=True, exist_ok=True)

    # Every worktree shares these hooks, so a build in one of them installs nothing. pre-push is only for who asks for it.
    names = ["pre-push"] if only_pre_push else [] if in_worktree() else ["post-checkout", "post-merge"]
    for filename in names:
        target = hooks_target_dir/filename
        if target.exists() and not is_our_hook(target):
            print("Keeping your own hook {}".format(filename))
            continue

        print("Copying hook {}".format(filename))
        # bash can't read a script with the line endings of a Windows checkout.
        target.write_bytes((hooks_source_dir/filename).read_bytes().replace(b"\r\n", b"\n"))
        target.chmod(0o755)

    if only_pre_push:
        return

    with open("INSTALLED_HOOKS_VERSION", "w") as f:
        f.write(CURRENT_HOOKS_VERSION)
# WOLFGATE END


def reset_solution():
    """
    Force VS to think the solution has been changed to prompt the user to reload it, thus fixing any load errors.
    """

    with SOLUTION_PATH.open("r") as f:
        content = f.read()

    with SOLUTION_PATH.open("w") as f:
        f.write(content)


if __name__ == '__main__':
    # WOLFGATE(DevCycle) START: --pre-push installs that hook alone and leaves the submodules as they are
    if "--pre-push" in sys.argv:
        os.chdir(os.path.dirname(os.path.abspath(__file__)))
        install_hooks(only_pre_push=True)
        sys.exit()
    # WOLFGATE END
    install_hooks()
    # WOLFGATE(DevCycle): the checkout hook also runs in worktrees that leave the engine out on purpose
    if QUIET and in_worktree() and not os.path.exists("../RobustToolbox/.git"):
        sys.exit()
    update_submodules()
