#!/usr/bin/env python3
"""Tests for guidance.py, each run in a throwaway git repository.

    python Tools/_WG/Agents/test_guidance.py
"""
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

TOOL = "Tools/_WG/Agents/guidance.py"
SOURCE = Path(__file__).resolve().parent / "guidance.py"
SKILL = "---\nname: wg-port\ndescription: Use when porting.\n---\n\n# Porting\n\nRead `Docs/_WG/Port.md`.\n"
BASE = {
    "AGENTS.md": "# Rules\n\nUse `wg-port` when porting. Run `python Tools/_WG/Agents/guidance.py --check`.\n",
    "CLAUDE.md": "@AGENTS.md\n",
    "Docs/_WG/Port.md": "# Port\n",
    ".agents/skills/wg-port/SKILL.md": SKILL,
    ".claude/skills/wg-port/SKILL.md": SKILL,
}


class Guidance(unittest.TestCase):
    def setUp(self):
        self.dir = Path(tempfile.mkdtemp())
        self.write(BASE)
        shutil.copy(SOURCE, self.path(TOOL))
        subprocess.run(["git", "init", "-q"], cwd=self.dir, check=True)
        subprocess.run(["git", "add", "-A"], cwd=self.dir, check=True)

    def tearDown(self):
        shutil.rmtree(self.dir, ignore_errors=True)

    def path(self, path):
        full = self.dir / path
        full.parent.mkdir(parents=True, exist_ok=True)
        return full

    def write(self, files):
        for path, text in files.items():
            self.path(path).write_bytes(text.encode("utf-8"))

    def run_tool(self, mode="--check"):
        result = subprocess.run([sys.executable, TOOL, mode], cwd=self.dir, capture_output=True, text=True)
        return result.returncode, result.stdout + result.stderr

    def assert_fails(self, text):
        code, out = self.run_tool()
        self.assertEqual(code, 1, out)
        self.assertIn(text, out)

    def test_good_guidance_passes(self):
        code, out = self.run_tool()
        self.assertEqual(code, 0, out)

    def test_a_long_core_fails(self):
        self.write({"AGENTS.md": BASE["AGENTS.md"] + "a rule\n" * 150})
        self.assert_fails("the limit is 150")

    def test_a_long_skill_fails(self):
        text = SKILL + "a rule\n" * 100
        self.write({".agents/skills/wg-port/SKILL.md": text, ".claude/skills/wg-port/SKILL.md": text})
        self.assert_fails("the limit is 100")

    def test_claude_md_must_only_import(self):
        self.write({"CLAUDE.md": "@AGENTS.md\n\nOne more rule.\n"})
        self.assert_fails("CLAUDE.md: must hold only")

    def test_a_changed_copy_fails_until_written(self):
        self.write({".agents/skills/wg-port/SKILL.md": SKILL + "\nNew.\n"})
        self.assert_fails("differs from")
        self.run_tool("--write")
        self.assertEqual(self.run_tool()[0], 0)
        self.assertIn("New.", self.path(".claude/skills/wg-port/SKILL.md").read_text())

    def test_windows_line_endings_are_not_a_difference(self):
        self.write({".claude/skills/wg-port/SKILL.md": SKILL.replace("\n", "\r\n")})
        self.assertEqual(self.run_tool()[0], 0)

    def test_a_copy_without_a_source_fails_until_written(self):
        self.write({".claude/skills/wg-old/SKILL.md": SKILL})
        self.assert_fails("wg-old: has no source")
        self.run_tool("--write")
        self.assertFalse((self.dir / ".claude/skills/wg-old").exists())

    def test_a_contributors_own_skill_is_left_alone(self):
        self.write({".claude/skills/my-notes/SKILL.md": "mine\n"})
        self.assertEqual(self.run_tool()[0], 0)
        self.run_tool("--write")
        self.assertTrue((self.dir / ".claude/skills/my-notes/SKILL.md").is_file())

    def test_a_skill_with_long_lines_fails(self):
        text = SKILL + "a long rule " * 600
        self.write({".agents/skills/wg-port/SKILL.md": text, ".claude/skills/wg-port/SKILL.md": text})
        self.assert_fails("the limit is 100 and 6144")

    def test_the_core_and_the_skills_must_match(self):
        self.write({"AGENTS.md": "# Rules\n\nUse `wg-maps` for maps.\n"})
        self.assert_fails("doesn't say when to use the skill wg-port")
        self.assert_fails("names a skill that doesn't exist: wg-maps")

    def test_front_matter_is_required(self):
        self.write({".agents/skills/wg-port/SKILL.md": "# Porting\n", ".claude/skills/wg-port/SKILL.md": "# Porting\n"})
        self.assert_fails("needs front matter")

    def test_a_dead_path_fails(self):
        self.path("Docs/_WG/Port.md").unlink()
        subprocess.run(["git", "add", "-A"], cwd=self.dir, check=True)
        self.assert_fails("no such path: Docs/_WG/Port.md")

    def test_a_path_left_out_of_a_sparse_checkout_passes(self):
        self.path("Docs/_WG/Port.md").unlink()
        self.assertEqual(self.run_tool()[0], 0)

    def test_placeholders_are_not_paths(self):
        self.write({"AGENTS.md": BASE["AGENTS.md"] + "Code is in `Content.Server/_WG/<Module>` and `Docs/**`.\n"})
        self.assertEqual(self.run_tool()[0], 0)

    def test_too_many_open_lessons_fail(self):
        self.write({"Docs/_WG/Agents/LESSONS.md": "# Lessons\n\n## Open\n" + "\n### 2026-12-28: a thing\n" * 31})
        self.assert_fails("31 open lessons")

    def test_only_entries_under_open_are_counted(self):
        entry = "\n### 2026-12-28: a thing\n"
        self.write({"Docs/_WG/Agents/LESSONS.md": "# Lessons\n" + entry + "\n## Open\n" + entry * 30
                                                  + "\n## Later\n" + entry})
        code, out = self.run_tool()
        self.assertEqual(code, 0, out)

    def test_lessons_need_an_open_section(self):
        self.write({"Docs/_WG/Agents/LESSONS.md": "# Lessons\n"})
        self.assert_fails("needs a '## Open' section")

    def test_the_example_entry_is_not_counted(self):
        example = "# Lessons\n\n```text\n### 2026-12-28: what went wrong\n```\n\n## Open\n"
        entry = "\n### 2026-12-28: a thing\n"
        self.write({"Docs/_WG/Agents/LESSONS.md": example + entry * 30})
        code, out = self.run_tool()
        self.assertEqual(code, 0, out)
        self.write({"Docs/_WG/Agents/LESSONS.md": example + entry * 31})
        self.assert_fails("31 open lessons")

    def commit(self):
        identity = ["-c", "user.name=t", "-c", "user.email=t@t"]
        subprocess.run(["git", "add", "-A"], cwd=self.dir, check=True)
        subprocess.run(["git", *identity, "commit", "-q", "-m", "base"], cwd=self.dir, check=True)

    def leave_out(self, *patterns):
        subprocess.run(["git", "sparse-checkout", "set", "--no-cone", "/*", *patterns], cwd=self.dir, check=True)

    def test_skills_left_out_of_a_sparse_checkout_pass(self):
        self.commit()
        for left_out in (["!/.agents/", "!/.claude/"], ["!/.agents/"], ["!/.claude/"]):
            self.leave_out(*left_out)
            code, out = self.run_tool()
            self.assertEqual(code, 0, out)
            self.assertEqual(self.run_tool("--write")[0], 0)
            self.assertEqual(self.run_tool()[0], 0)

    def test_one_skill_left_out_of_a_sparse_checkout_passes(self):
        maps = SKILL.replace("wg-port", "wg-maps")
        self.write({"AGENTS.md": BASE["AGENTS.md"] + "Use `wg-maps` for maps.\n",
                    ".agents/skills/wg-maps/SKILL.md": maps, ".claude/skills/wg-maps/SKILL.md": maps})
        self.commit()
        self.leave_out("!/.agents/skills/wg-port/")
        code, out = self.run_tool()
        self.assertEqual(code, 0, out)
        self.assertEqual(self.run_tool("--write")[0], 0)
        self.assertTrue((self.dir / ".claude/skills/wg-port/SKILL.md").is_file())

    def test_deleted_skills_still_fail(self):
        shutil.rmtree(self.dir / ".agents")
        self.assert_fails("names a skill that doesn't exist: wg-port")

    def test_deleted_skills_still_fail_in_a_sparse_checkout(self):
        self.commit()
        self.leave_out("!/Docs/")
        shutil.rmtree(self.dir / ".agents")
        self.assert_fails("names a skill that doesn't exist: wg-port")


if __name__ == "__main__":
    unittest.main()
