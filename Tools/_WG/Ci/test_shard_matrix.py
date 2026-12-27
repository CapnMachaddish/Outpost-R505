#!/usr/bin/env python3
"""Tests for shard_matrix.py: which changes add the Shipyard shard.

    python Tools/_WG/Ci/test_shard_matrix.py
"""
from __future__ import annotations

import json
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

SCRIPT = Path(__file__).resolve().parent / "shard_matrix.py"
sys.path.insert(0, str(SCRIPT.parent))
import shard_matrix  # noqa: E402


class ShardMatrixTest(unittest.TestCase):
    def test_what_the_shipyard_tests_check_adds_the_shard(self):
        for path in ("Resources/SharedMaps/_WG/Traders/hauler.yml",
                     "Resources/SharedMaps/_Mono/Shuttles/kestrel.yml",
                     "Resources/SharedMaps/_Mono/Shuttles/Civilian/kestrel.yml",
                     "Resources/Prototypes/_WG/Traders/vessels.yml",
                     "Resources/Prototypes/_Mono/Shipyard/Civilian/kestrel.yml",
                     "Resources/Prototypes/Entities/Structures/Walls/walls.yml",
                     "Content.Server/_NF/Shipyard/Systems/ShipyardSystem.cs",
                     "Content.Shared/_WG/Shipyard/WGShipyardPrices.cs",
                     "Content.IntegrationTests/Tests/_NF/ShipyardTests.cs",
                     ".github/workflows/build-test-debug.yml",
                     "Tools/_WG/Ci/shard_matrix.py"):
            self.assertTrue(shard_matrix.needs_shipyard([path]), path)

    def test_other_changes_do_not(self):
        for path in ("Content.Server/_WG/Traders/TraderSystem.cs",
                     "Resources/Locale/en-US/_WG/Traders/traders.ftl",
                     "Resources/Prototypes/Maps/dev.yml",
                     "Resources/Maps/_WG/Stations/outpost.yml",
                     "Resources/Prototypes/_WG/Traders/readme.txt",
                     "Resources/Textures/_WG/Traders/hauler.rsi/meta.json",
                     "Docs/_WG/Ci/README.md",
                     "Content.Server/Shipyards.cs",
                     ".github/workflows/yaml-linter.yml"):
            self.assertFalse(shard_matrix.needs_shipyard([path]), path)

    def test_one_matching_file_among_many_is_enough(self):
        self.assertTrue(shard_matrix.needs_shipyard(["Docs/a.md", "Resources/Prototypes/_WG/Traders/vessels.yml"]))
        self.assertFalse(shard_matrix.needs_shipyard([]))

    def shards(self, *paths: str) -> list[dict]:
        with tempfile.TemporaryDirectory() as tmp:
            listed = Path(tmp) / "files.txt"
            listed.write_text("\n".join(paths), encoding="utf-8")
            out = subprocess.run([sys.executable, str(SCRIPT), "--files", str(listed)], capture_output=True, text=True)
        self.assertEqual(out.returncode, 0, out.stderr)
        self.assertTrue(out.stdout.startswith("shards="))
        return json.loads(out.stdout[len("shards="):])

    def test_the_matrix_is_the_plan_plus_the_shard(self):
        plain = self.shards("Docs/_WG/Ci/README.md")
        with_ships = self.shards("Resources/SharedMaps/_WG/Traders/hauler.yml")
        self.assertEqual(with_ships[:-1], plain)
        self.assertEqual(with_ships[-1], {"name": "shipyard", "where": "test =~ ShipyardTest", "unit": False})
        self.assertNotIn("shipyard", [s["name"] for s in plain])
        for shard in plain:
            self.assertEqual(set(shard), {"name", "where", "unit", "minutes"})
            self.assertGreater(shard["minutes"], 0)
            self.assertIn("ShipyardTest", shard["where"])


if __name__ == "__main__":
    unittest.main()
