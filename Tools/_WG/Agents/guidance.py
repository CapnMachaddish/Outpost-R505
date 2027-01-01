#!/usr/bin/env python3
"""Keeps the guidance for coding agents short, in sync and free of dead paths.

AGENTS.md is loaded for every task, so it has a size limit. The skills in .agents/skills are loaded when a task needs
them. Codex reads them there; Claude Code reads .claude/skills, which holds identical copies.

    python Tools/_WG/Agents/guidance.py --write   copy .agents/skills to .claude/skills
    python Tools/_WG/Agents/guidance.py --check   fail if a limit, a copy, a skill or a path is wrong
"""
import argparse
import re
import shutil
import subprocess
import sys
from pathlib import Path

REPO = Path(__file__).resolve().parents[3]
WRITE_COMMAND = "python Tools/_WG/Agents/guidance.py --write"

CORE = "AGENTS.md"
SKILLS = ".agents/skills"
COPIES = ".claude/skills"
LESSONS = "Docs/_WG/Agents/LESSONS.md"
# Every task pays for the core. Move a rule to a skill before raising these.
CORE_LINES = 150
CORE_BYTES = 10 * 1024
SKILL_LINES = 100
SKILL_BYTES = 6 * 1024
# Skills with another name are a contributor's own and are left alone.
PREFIX = "wg-"
# The description is loaded for every task too.
DESCRIPTION_LENGTH = 300
OPEN_LESSONS = 30

# First folders of the paths checked. RobustToolbox is left out: the submodule is often not checked out.
PATH_ROOTS = ("Content.", "Docs/", "Tools/", "Resources/", "Scripts/", "BuildChecker/", ".github/", ".agents/",
              ".claude/", "LICENSES/")
# A path with one of these is a pattern or a placeholder.
PLACEHOLDER = re.compile(r"[<>*{}]|\.\.\.")
CODE_SPAN = re.compile(r"`([^`\n]+)`")
SKILL_NAME = re.compile(r"\bwg-[a-z]+(?:-[a-z]+)*\b")


def read(path):
    return (REPO / path).read_bytes().decode("utf-8").replace("\r\n", "\n")


def skill_names(root):
    folder = REPO / root
    return sorted(p.name for p in folder.iterdir() if p.is_dir() and p.name.startswith(PREFIX)) if folder.is_dir() else []


def skill_files(root, name):
    """Path inside the skill -> its bytes, with the line endings of a Windows checkout evened out."""
    folder = REPO / root / name
    return {p.relative_to(folder).as_posix(): p.read_bytes().replace(b"\r\n", b"\n")
            for p in sorted(folder.rglob("*")) if p.is_file()}


def front_matter(text):
    """The name and description lines at the top of a SKILL.md, or None."""
    match = re.match(r"---\n(.*?)\n---\n", text, re.S)
    if not match:
        return None
    return dict(re.findall(r"^([a-z-]+): (.+)$", match.group(1), re.M))


class Paths:
    """Whether a path is in the repository: on disk, or tracked but left out of a sparse checkout."""

    def __init__(self):
        self.tracked = None

    def exists(self, path):
        path = path.rstrip("/")
        if (REPO / path).exists():
            return True
        if self.tracked is None:
            listing = subprocess.run(["git", "ls-files", "-z"], cwd=REPO, capture_output=True, check=True).stdout
            self.tracked = set()
            for file in listing.decode("utf-8").split("\0"):
                while file and file not in self.tracked:
                    self.tracked.add(file)
                    file = file.rpartition("/")[0]
        return path in self.tracked


def left_out_skills(root):
    """Skills under root that a sparse checkout leaves out. git marks those files; a deleted file has no mark."""
    listing = subprocess.run(["git", "ls-files", "-v", "-z", "--", root], cwd=REPO, capture_output=True, check=True)
    left_out = {}
    for entry in filter(None, listing.stdout.decode("utf-8").split("\0")):
        tag, path = entry[0], entry[2:]
        name = path[len(root) + 1:].partition("/")[0]
        skipped = tag.upper() == "S" and not (REPO / path).exists()
        left_out[name] = left_out.get(name, True) and skipped
    return {name for name, skipped in left_out.items() if skipped}


def open_lessons(text):
    """The entries under "## Open", or None without that section. Fenced examples aren't entries."""
    section = re.search(r"(?ms)^## Open$(.*?)(?=^## |\Z)", re.sub(r"(?ms)^```.*?^```", "", text))
    return None if section is None else len(re.findall(r"^### ", section.group(1), re.M))


def dead_paths(text, paths):
    """The paths named in code spans that don't exist. A span may be a command with a path in it."""
    dead = []
    for span in CODE_SPAN.findall(text):
        for word in span.split():
            word = word.rstrip(".,:;)")
            if word.startswith(PATH_ROOTS) and "/" in word and not PLACEHOLDER.search(word) and not paths.exists(word):
                dead.append(word)
    return dead


def check():
    problems = []
    paths = Paths()

    core = read(CORE)
    lines, size = core.count("\n"), len(core.encode("utf-8"))
    if lines > CORE_LINES or size > CORE_BYTES:
        problems.append(f"{CORE}: {lines} lines and {size} bytes; the limit is {CORE_LINES} and {CORE_BYTES}. "
                        "Move what only some tasks need to a skill")
    if read("CLAUDE.md").strip() != "@AGENTS.md":
        problems.append("CLAUDE.md: must hold only the line @AGENTS.md, so every tool reads the same rules")

    names = skill_names(SKILLS)
    named = set(SKILL_NAME.findall(core))
    hidden, hidden_copies = left_out_skills(SKILLS), left_out_skills(COPIES)
    problems += [f"{CORE}: doesn't say when to use the skill {name}" for name in names if name not in named]
    problems += [f"{CORE}: names a skill that doesn't exist: {name}" for name in sorted(named - set(names) - hidden)]

    for name in names:
        path = f"{SKILLS}/{name}/SKILL.md"
        if not (REPO / path).is_file():
            problems.append(f"{SKILLS}/{name}: has no SKILL.md")
            continue
        text = read(path)
        meta = front_matter(text)
        if meta is None or meta.get("name") != name or not meta.get("description"):
            problems.append(f"{path}: needs front matter with 'name: {name}' and a one-line description")
        elif len(meta["description"]) > DESCRIPTION_LENGTH:
            problems.append(f"{path}: the description has {len(meta['description'])} characters; the limit is "
                            f"{DESCRIPTION_LENGTH}")
        lines, size = text.count("\n"), len(text.encode("utf-8"))
        if lines > SKILL_LINES or size > SKILL_BYTES:
            problems.append(f"{path}: {lines} lines and {size} bytes; the limit is {SKILL_LINES} and {SKILL_BYTES}. "
                            "Move detail to a doc and say when to read it")
        if name not in hidden_copies and skill_files(SKILLS, name) != skill_files(COPIES, name):
            problems.append(f"{COPIES}/{name}: differs from {SKILLS}/{name}. Edit the one in {SKILLS}, then run "
                            f"{WRITE_COMMAND}")
    problems += [f"{COPIES}/{name}: has no source in {SKILLS}" for name in skill_names(COPIES)
                 if name not in names and name not in hidden]

    guidance = [CORE] + [f"{SKILLS}/{name}/SKILL.md" for name in names if (REPO / SKILLS / name / "SKILL.md").is_file()]
    if (REPO / LESSONS).is_file():
        guidance.append(LESSONS)
        lessons = open_lessons(read(LESSONS))
        if lessons is None:
            problems.append(f"{LESSONS}: needs a '## Open' section for the entries")
        elif lessons > OPEN_LESSONS:
            problems.append(f"{LESSONS}: {lessons} open lessons; the limit is {OPEN_LESSONS}. Give each one a home, "
                            "then delete it")
    for path in guidance:
        problems += [f"{path}: no such path: {dead}" for dead in dead_paths(read(path), paths)]
    return problems


def write():
    names = skill_names(SKILLS)
    hidden, hidden_copies = left_out_skills(SKILLS), left_out_skills(COPIES)
    for name in skill_names(COPIES):
        if name not in names and name not in hidden:
            shutil.rmtree(REPO / COPIES / name)
            print(f"Removed {COPIES}/{name}")
    for name in names:
        if name in hidden_copies or skill_files(SKILLS, name) == skill_files(COPIES, name):
            continue
        shutil.rmtree(REPO / COPIES / name, ignore_errors=True)
        shutil.copytree(REPO / SKILLS / name, REPO / COPIES / name)
        print(f"Copied {name}")


def main():
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument("--write", action="store_true", help=f"copy {SKILLS} to {COPIES}")
    mode.add_argument("--check", action="store_true", help="fail if the guidance breaks a rule")
    args = parser.parse_args()
    if args.write:
        write()
        return 0
    problems = check()
    for problem in problems:
        print(f"  {problem}")
    print(f"guidance.py: {len(problems)} problem{'s' if len(problems) != 1 else ''}." if problems
          else "guidance.py: OK.")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
