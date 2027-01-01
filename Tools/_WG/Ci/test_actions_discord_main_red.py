#!/usr/bin/env python3
"""Tests for actions_discord_main_red.py: what it reads from a log and what it posts.

    python Tools/_WG/Ci/test_actions_discord_main_red.py
"""
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import actions_discord_main_red as alert  # noqa: E402


def run(sha, conclusion, number=1, title="A commit"):
    return {"id": number, "run_number": number, "name": "Build & Test Debug", "conclusion": conclusion,
            "head_sha": sha * 40, "head_commit": {"message": f"{title}\n\nbody"},
            "html_url": f"https://github.com/o/r/actions/runs/{number}",
            "repository": {"full_name": "o/r", "html_url": "https://github.com/o/r"}}


class MainRedTest(unittest.TestCase):
    def test_failing_since_is_the_oldest_of_the_unbroken_failures(self):
        runs = [run("a", "failure", 5), run("b", "failure", 4), run("c", "success", 3), run("d", "failure", 2)]
        self.assertEqual(alert.failing_since(runs)["id"], 4)
        self.assertIsNone(alert.failing_since([run("a", "success")]))
        self.assertIsNone(alert.failing_since([]))

    def test_a_first_failure_names_its_tests_and_no_earlier_commit(self):
        this = run("a", "failure", 7, "Innate Organs (#1376)")
        payload = alert.build_red(this, ["FooTest.Bar"], [], ["build (ubuntu-24.04, rest)"], this)
        embed = payload["embeds"][0]
        self.assertEqual(embed["title"], "main is failing: Build & Test Debug")
        self.assertIn("Innate Organs (#1376)", embed["description"])
        self.assertIn("/commit/" + "a" * 40, embed["description"])
        self.assertEqual([f["name"] for f in embed["fields"]], ["Failed tests (1)"])
        self.assertEqual(payload["allowed_mentions"], {"parse": []})

    def test_a_later_failure_says_since_when(self):
        payload = alert.build_red(run("a", "failure", 9), ["FooTest.Bar"], [], [], run("b", "failure", 7, "The break"))
        fields = {f["name"]: f["value"] for f in payload["embeds"][0]["fields"]}
        self.assertIn("The break", fields["Failing since"])

    def test_a_failure_without_a_named_test_lists_the_jobs(self):
        this = run("a", "failure")
        payload = alert.build_red(this, [], [], ["build (ubuntu-24.04, 3)"], this)
        self.assertEqual([f["name"] for f in payload["embeds"][0]["fields"]], ["Failed jobs"])

    def test_a_long_list_is_cut_and_counted(self):
        tests = [f"Fixture.Test{n}" for n in range(25)]
        value = alert.listing(tests, alert.LISTED_TESTS)
        self.assertEqual(value.count("\n"), alert.LISTED_TESTS)
        self.assertTrue(value.endswith("and 15 more"))
        self.assertLessEqual(len(alert.listing(["x" * 500] * 20, 20)), alert.FIELD_VALUE_LIMIT)

    def test_passing_again_names_the_commit_that_broke_it(self):
        payload = alert.build_green(run("a", "success", 9), run("b", "failure", 6, "The break"))
        embed = payload["embeds"][0]
        self.assertEqual(embed["title"], "main is passing again: Build & Test Debug")
        self.assertIn("The break", embed["fields"][0]["value"])

    def test_log_lines(self):
        self.assertEqual(alert.FAILED_TEST.match("  Failed RowsFit(1.0f) [155 ms]")[1], "RowsFit(1.0f)")
        self.assertIsNone(alert.FAILED_TEST.match("Failed!  - Failed:     1, Passed:  1452"))
        error = alert.BUILD_ERROR.search(
            "/home/runner/work/Wolfgate/Wolfgate/Content.Server/_WG/Drydock/WGDrydockSystem.Visits.cs(50,13): "
            "error CS0103: The name 'ShipFaction' does not exist in the current context "
            "[/home/runner/work/Wolfgate/Wolfgate/Content.Server/Content.Server.csproj]")
        self.assertEqual((error[2], error[3]), ("50", "CS0103"))
        self.assertTrue(error[4].endswith("current context"))


if __name__ == "__main__":
    unittest.main()
