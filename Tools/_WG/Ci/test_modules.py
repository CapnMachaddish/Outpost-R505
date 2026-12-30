#!/usr/bin/env python3
"""Tests for modules.py --pr-check, --find and the licenses config, each run in a throwaway git repository.

    python Tools/_WG/Ci/test_modules.py

Needs git and PyYAML.
"""
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

TOOL = Path(__file__).resolve().parent / "modules.py"

CONFIG = """\
licenses:
  Starlight:
    spdx: [LicenseRef-Starlight]
    paths:
      - "**/_Starlight/**"
    exclude:
      - Resources/Textures/**
  MPL-2.0:
    spdx: [MPL-2.0]
    lists:
      - Tools/_WG/Ci/mpl-2.0.txt
unmarked:
"""

BASE = {
    "Content.Server/Ordinary/Thing.cs": "namespace A;\n\npublic sealed class Thing\n{\n    int a;\n}\n",
    "Content.Server/_Starlight/Star.cs": "namespace B;\n\npublic sealed class Star\n{\n    int a;\n}\n",
    "Content.Server/Listed/Mpl.cs": "namespace C;\n\npublic sealed class Mpl\n{\n    int a;\n}\n",
    "Content.Server/Headed/Head.cs": ("// SPDX-License-Identifier: MPL-2.0\n\nnamespace D;\n\npublic sealed class Head\n"
                                      "{\n    int a;\n}\n"),
    "Content.Server/_Starlight/data.json": "{}\n",
    "Resources/Textures/_Starlight/a.rsi/meta.json": "{}\n",
    "Content.Server/_WG/Traders/README.md": "# Traders\n\nSells things.\n",
    "Content.Server/_WG/Traders/Trader.cs": "namespace Content.Server._WG.Traders;\n",
    "Tools/_WG/Ci/mpl-2.0.txt": "# list\nContent.Server/Listed/Mpl.cs\n",
}

ADDED = "    int b;\n"
MARKED = "    int b; // WOLFGATE(Traders): test\n"


class PrCheck(unittest.TestCase):
    def setUp(self):
        self.dir = Path(tempfile.mkdtemp())
        (self.dir / "Tools/_WG/Ci").mkdir(parents=True)
        shutil.copy(TOOL, self.dir / "Tools/_WG/Ci/modules.py")
        self.write({"Tools/_WG/Ci/modules.yml": CONFIG, **BASE})
        self.git("init", "-q", "-b", "main")
        self.git("-c", "user.name=t", "-c", "user.email=t@t", "add", "-A")
        self.git("-c", "user.name=t", "-c", "user.email=t@t", "commit", "-q", "-m", "base")
        self.git("checkout", "-q", "-b", "pr")

    def tearDown(self):
        shutil.rmtree(self.dir, ignore_errors=True)

    def git(self, *args):
        subprocess.run(["git", *args], cwd=self.dir, check=True, capture_output=True)

    def write(self, files):
        for path, text in files.items():
            full = self.dir / path
            full.parent.mkdir(parents=True, exist_ok=True)
            full.write_bytes(text.encode("utf-8"))

    def edit(self, path, line=ADDED):
        """Adds line inside the class body of path."""
        text = BASE[path].replace("    int a;\n", "    int a;\n" + line)
        self.commit({path: text})

    def commit(self, files):
        self.write(files)
        self.git("-c", "user.name=t", "-c", "user.email=t@t", "commit", "-q", "-am", "edit")

    def run_tool(self, *args):
        result = subprocess.run([sys.executable, "Tools/_WG/Ci/modules.py", *args], cwd=self.dir,
                                capture_output=True, text=True)
        return result.returncode, result.stdout + result.stderr

    def assert_passes(self):
        code, out = self.run_tool("--pr-check", "main")
        self.assertEqual(code, 0, out)

    def assert_fails(self, text):
        code, out = self.run_tool("--pr-check", "main")
        self.assertEqual(code, 1, out)
        self.assertIn(text, out)

    def test_ordinary_file_needs_no_marker(self):
        self.edit("Content.Server/Ordinary/Thing.cs")
        self.assert_passes()

    def test_starlight_file_needs_a_marker(self):
        self.edit("Content.Server/_Starlight/Star.cs")
        self.assert_fails("Content.Server/_Starlight/Star.cs:6 (Starlight;")

    def test_listed_mpl_file_needs_a_marker(self):
        self.edit("Content.Server/Listed/Mpl.cs")
        self.assert_fails("Content.Server/Listed/Mpl.cs:6 (MPL-2.0;")

    def test_mpl_header_needs_a_marker(self):
        self.edit("Content.Server/Headed/Head.cs")
        self.assert_fails("Content.Server/Headed/Head.cs:8 (MPL-2.0;")

    def test_removed_header_still_needs_a_marker(self):
        text = BASE["Content.Server/Headed/Head.cs"].replace("// SPDX-License-Identifier: MPL-2.0\n", "// none\n")
        self.commit({"Content.Server/Headed/Head.cs": text})
        self.assert_fails("Content.Server/Headed/Head.cs:1 (MPL-2.0;")

    def add_to_main(self, files):
        """Commits new files to main and brings the pr branch up to it."""
        self.git("checkout", "-q", "main")
        self.write(files)
        self.git("add", "-A")
        self.git("-c", "user.name=t", "-c", "user.email=t@t", "commit", "-q", "-m", "add")
        self.git("checkout", "-q", "pr")
        self.git("merge", "-q", "--ff-only", "main")

    def test_header_after_many_comment_lines_counts(self):
        files = {number: (f"Content.Server/Headed/Long{number}.cs",
                          "// Copyright\n" * (number - 1) + "// SPDX-License-Identifier: MPL-2.0\n\nclass Long\n{\n"
                          "    int a;\n}\n") for number in (40, 41, 60)}
        self.add_to_main(dict(files.values()))
        for number, (path, text) in files.items():
            with self.subTest(line=number):
                self.commit({path: text.replace("    int a;\n", "    int a;\n" + ADDED)})
                self.assert_fails(f"{path}:{number + 5} (MPL-2.0;")

    def test_identifier_below_code_is_not_a_header(self):
        path = "Content.Server/Ordinary/Late.cs"
        text = "class Late\n{\n" + "    // filler\n" * 45 + "    // SPDX-License-Identifier: MPL-2.0\n    int a;\n}\n"
        self.add_to_main({path: text})
        self.commit({path: text.replace("    int a;\n", "    int a;\n" + ADDED)})
        self.assert_passes()

    def rename_head(self, text):
        self.git("mv", "Content.Server/Headed/Head.cs", "Content.Server/Headed/Moved.cs")
        self.commit({"Content.Server/Headed/Moved.cs": text})

    def test_rename_keeping_the_header_needs_a_marker(self):
        self.rename_head(BASE["Content.Server/Headed/Head.cs"])
        self.assert_fails("Content.Server/Headed/Moved.cs:1 (MPL-2.0;")

    def test_rename_removing_the_header_needs_a_marker(self):
        self.rename_head(BASE["Content.Server/Headed/Head.cs"].replace("// SPDX-License-Identifier: MPL-2.0\n", ""))
        self.assert_fails("Content.Server/Headed/Moved.cs:")

    def test_marked_edits_pass(self):
        for path in ("Content.Server/_Starlight/Star.cs", "Content.Server/Listed/Mpl.cs",
                     "Content.Server/Headed/Head.cs"):
            self.write({path: BASE[path].replace("    int a;\n", "    int a;\n" + MARKED)})
        self.git("-c", "user.name=t", "-c", "user.email=t@t", "commit", "-q", "-am", "edit")
        self.assert_passes()

    def test_wg_file_needs_nothing(self):
        self.commit({"Content.Server/_WG/Traders/Trader.cs": "namespace Content.Server._WG.Traders;\n\nclass X {}\n"})
        self.assert_passes()

    def test_deletion_in_licensed_file_needs_a_marker(self):
        self.commit({"Content.Server/_Starlight/Star.cs": BASE["Content.Server/_Starlight/Star.cs"].replace(
            "    int a;\n", "")})
        self.assert_fails("Changed licensed files without a marker")

    def test_unmarkable_licensed_file_needs_an_entry(self):
        self.commit({"Content.Server/_Starlight/data.json": "{\"a\": 1}\n"})
        self.assert_fails("can't hold a marker")
        self.commit({"Tools/_WG/Ci/modules.yml": CONFIG + (
            "  - path: Content.Server/_Starlight/data.json\n    module: Traders\n    reason: test\n")})
        self.assert_passes()

    def test_excluded_path_needs_nothing(self):
        self.commit({"Resources/Textures/_Starlight/a.rsi/meta.json": "{\"a\": 1}\n"})
        self.assert_passes()

    def test_check_reports_a_listed_path_that_matches_no_file(self):
        self.commit({"Tools/_WG/Ci/mpl-2.0.txt": "Content.Server/Gone.cs\n"})
        code, out = self.run_tool("--check")
        self.assertEqual(code, 1, out)
        self.assertIn("license MPL-2.0 path Content.Server/Gone.cs: matches no file", out)

    def test_find_puts_the_named_module_first(self):
        self.write({
            "Content.Server/_WG/Cargo/README.md": "# Cargo\n\nCrates. Traders buy them.\n",
            "Content.Client/_WG/Tether/README.md": "# Tether\n\nTows a ship.\n",
        })
        code, out = self.run_tool("--find", "trader")
        self.assertEqual(code, 0, out)
        self.assertLess(out.index("Traders: Sells things."), out.index("Cargo: Crates."))
        self.assertNotIn("Tether", out)

    def test_find_takes_plurals_and_falls_back_to_any_word(self):
        self.write({"Content.Client/_WG/Tether/README.md": "# Tether\n\nTows a ship.\n"})
        self.assertIn("Tether: Tows a ship.", self.run_tool("--find", "tethers")[1])
        self.assertIn("Tether: Tows a ship.", self.run_tool("--find", "tether", "unrelated")[1])

    def test_find_matches_a_plural_in_ies(self):
        self.write({"Content.Client/_WG/Hunts/README.md": "# Hunts\n\nBounties on monsters.\n"})
        self.assertIn("Hunts: Bounties on monsters.", self.run_tool("--find", "bounty")[1])
        self.assertIn("Hunts: Bounties on monsters.", self.run_tool("--find", "bounties")[1])

    def test_find_prefers_the_opening_sentence_to_repetition(self):
        self.write({
            "Content.Client/_WG/Aboard/README.md": "# Aboard\n\nSeats. " + "Ropes hang here. " * 9 + "\n\nRopes. Ropes.\n",
            "Content.Client/_WG/Tether/README.md": "# Tether\n\nTows a ship with ropes.\n",
        })
        out = self.run_tool("--find", "rope")[1]
        self.assertLess(out.index("Tether:"), out.index("Aboard:"))

    def test_find_prefers_words_that_stand_together(self):
        self.write({
            "Content.Client/_WG/Aboard/README.md": "# Aboard\n\nBlack paint and green goo.\n",
            "Content.Client/_WG/Tether/README.md": "# Tether\n\nMade of black goo.\n",
        })
        out = self.run_tool("--find", "black", "goo")[1]
        self.assertLess(out.index("Tether:"), out.index("Aboard:"))

    def test_find_takes_a_sentence(self):
        self.write({
            "Content.Client/_WG/Tether/README.md": "# Tether\n\nTows a ship.\n",
            "Content.Client/_WG/Aboard/README.md": "# Aboard\n\nSeats.\n\nLet players from another ship tow their own chair to the wall.\n",
        })
        out = self.run_tool("--find", "Let players tether another ship to their own.")[1]
        self.assertLess(out.index("Tether:"), out.index("Aboard:"))

    def test_find_matches_the_start_of_a_word(self):
        self.write({"Content.Client/_WG/Tether/README.md": "# Tether\n\nTo repair a campaign.\n"})
        self.assertNotIn("Tether", self.run_tool("--find", "ai")[1])

    def test_find_shows_a_short_plain_sentence(self):
        self.write({"Content.Client/_WG/Tether/README.md": "# Tether\n\n> **Tether.** " + "\n> rope and more" * 40 + "\n"})
        out = self.run_tool("--find", "rope")[1]
        self.assertIn("Tether: Tether.", out)
        self.assertNotIn(">", out.split("\n")[0])

    def test_find_says_when_nothing_matches(self):
        code, out = self.run_tool("--find", "zeppelin")
        self.assertEqual(code, 0, out)
        self.assertIn("No module matches.", out)
        self.assertIn("grep the code", out)

    def test_agent_skills_are_not_scanned_for_markers(self):
        self.write({".agents/skills/wg-modules/SKILL.md": "// WOLFGATE(NoSuchModule) START: an example\n"})
        self.assertNotIn("NoSuchModule", self.run_tool("--check")[1])


if __name__ == "__main__":
    unittest.main()
