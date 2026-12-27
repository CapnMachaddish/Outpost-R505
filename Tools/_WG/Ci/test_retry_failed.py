#!/usr/bin/env python3
"""Tests for retry_failed.py: what is run again, and what counts as having passed alone.

    python Tools/_WG/Ci/test_retry_failed.py
"""
from __future__ import annotations

import json
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

SCRIPT = Path(__file__).resolve().parent / "retry_failed.py"
NS = "Content.IntegrationTests.Tests._WG"


def case(cls: str, method: str, result: str, args: str = "", message: str = "It broke.", thrown_in: str = "") -> str:
    trace = f"at {NS}.{thrown_in or cls}.<>c__DisplayClass4_0.<{method}>b__0() in /home/runner/Test.cs:line 8"
    failure = (f"<failure><message><![CDATA[{message}]]></message><stack-trace><![CDATA[{trace}]]></stack-trace></failure>"
               if result == "Failed" else "")
    return (f'<test-case name="{method}{args}" fullname="{NS}.{cls}.{method}{args}" methodname="{method}" '
            f'classname="{NS}.{cls}" result="{result}">{failure}</test-case>')


def run_xml(*cases: str) -> str:
    return f'<?xml version="1.0"?><test-run><test-suite>{"".join(cases)}</test-suite></test-run>'


class RetryFailedTest(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.results = Path(self.tmp.name) / "test_results"
        (self.results / "logs").mkdir(parents=True)
        self.changed = Path(self.tmp.name) / "changed.txt"
        self.changed.write_text("Content.Server/_WG/Audio/AmbientSystem.cs\n", encoding="utf-8")

    def tearDown(self):
        self.tmp.cleanup()

    def first_run(self, *cases: str) -> None:
        (self.results / "logs" / "Content.IntegrationTests.xml").write_text(run_xml(*cases), encoding="utf-8")

    def second_run(self, *cases: str) -> None:
        (self.results / "retry" / "logs").mkdir(parents=True, exist_ok=True)
        (self.results / "retry" / "logs" / "Content.IntegrationTests.xml").write_text(run_xml(*cases), encoding="utf-8")

    def call(self, mode: str, *extra: str) -> subprocess.CompletedProcess:
        return subprocess.run([sys.executable, str(SCRIPT), mode, str(self.results), *extra],
                              capture_output=True, text=True)

    def plan(self) -> subprocess.CompletedProcess:
        return self.call("plan", "--changed", str(self.changed))

    def test_plan_selects_every_case_of_a_failed_method(self):
        self.first_run(case("Audio.PlaylistTest", "Waits", "Failed"),
                       case("RoundSetup.UiTest", "RowsFit", "Failed", "(1.0f)"),
                       case("RoundSetup.UiTest", "RowsFit", "Passed", "(1.25f)"),
                       case("RoundSetup.UiTest", "Other", "Passed"))
        out = self.plan()
        self.assertEqual(out.returncode, 0, out.stderr)
        self.assertEqual(out.stdout.strip(),
                         "test =~ '^(Content[.]IntegrationTests[.]Tests[.]_WG[.]Audio[.]PlaylistTest[.]Waits|"
                         "Content[.]IntegrationTests[.]Tests[.]_WG[.]RoundSetup[.]UiTest[.]RowsFit)([(]|$)'")
        saved = json.loads((self.results / "retry" / "plan.json").read_text(encoding="utf-8"))
        self.assertEqual([len(entry["cases"]) for entry in saved], [1, 1])

    def test_a_test_that_carries_another_tests_failure_is_left_out(self):
        # The pair's first test is marked failed with the stack of the test that failed on that pair later.
        self.first_run(case("Administration.FollowTest", "Follows", "Failed", thrown_in="Audio.PlaylistTest"),
                       case("Audio.PlaylistTest", "Waits", "Failed"))
        out = self.plan()
        self.assertEqual(out.returncode, 0, out.stderr)
        self.assertIn("carries another test's failure", out.stderr)
        self.assertNotIn("FollowTest", out.stdout)
        self.assertIn("PlaylistTest[.]Waits", out.stdout)

    def test_a_lone_failure_thrown_elsewhere_is_still_retried(self):
        self.first_run(case("Administration.FollowTest", "Follows", "Failed", thrown_in="Audio.PlaylistTest"))
        out = self.plan()
        self.assertEqual(out.returncode, 0, out.stderr)
        self.assertIn("FollowTest[.]Follows", out.stdout)

    def test_no_result_file_is_not_retried(self):
        out = self.plan()
        self.assertEqual(out.returncode, 1)
        self.assertIn("no result file", out.stderr)

    def test_a_failed_run_without_a_failed_test_is_not_retried(self):
        self.first_run(case("Audio.PlaylistTest", "Waits", "Passed"))
        out = self.plan()
        self.assertEqual(out.returncode, 1)
        self.assertIn("without a failed test", out.stderr)

    def test_many_failures_are_not_retried(self):
        self.first_run(*[case("Audio.PlaylistTest", f"Test{n}", "Failed") for n in range(6)])
        out = self.plan()
        self.assertEqual(out.returncode, 1)
        self.assertIn("6 tests failed", out.stderr)

    def test_a_test_file_the_pull_request_changes_is_not_retried(self):
        self.changed.write_text("Content.IntegrationTests/Tests/_WG/Audio/PlaylistTest.Tracks.cs\n", encoding="utf-8")
        self.first_run(case("Audio.PlaylistTest", "Waits", "Failed"))
        out = self.plan()
        self.assertEqual(out.returncode, 1)
        self.assertIn("this pull request changes", out.stderr)

    def test_a_name_the_filter_cannot_hold_is_not_retried(self):
        self.first_run(case("Audio.PlaylistTest`1", "Waits", "Failed"))
        self.assertEqual(self.plan().returncode, 1)

    def test_passing_alone_is_recorded_and_passes(self):
        self.first_run(case("RoundSetup.UiTest", "RowsFit", "Failed", "(1.0f)", "Sequence contains no elements"))
        self.assertEqual(self.plan().returncode, 0)
        self.second_run(case("RoundSetup.UiTest", "RowsFit", "Passed", "(1.0f)"),
                        case("RoundSetup.UiTest", "RowsFit", "Passed", "(1.25f)"))
        out = self.call("report", "--shard", "8")
        self.assertEqual(out.returncode, 0, out.stdout + out.stderr)
        self.assertIn("::warning title=Failed, then passed alone::", out.stdout)
        record = json.loads((self.results / "flaky.json").read_text(encoding="utf-8"))
        self.assertEqual(record["shard"], "8")
        self.assertEqual(record["tests"][0]["test"], f"{NS}.RoundSetup.UiTest.RowsFit(1.0f)")
        self.assertEqual(record["tests"][0]["message"], ["Sequence contains no elements"])

    def test_failing_again_fails(self):
        self.first_run(case("RoundSetup.UiTest", "RowsFit", "Failed", "(1.0f)"))
        self.assertEqual(self.plan().returncode, 0)
        self.second_run(case("RoundSetup.UiTest", "RowsFit", "Failed", "(1.0f)"))
        out = self.call("report")
        self.assertEqual(out.returncode, 1)
        self.assertIn("::error title=Failed twice::", out.stdout)
        self.assertFalse((self.results / "flaky.json").exists())

    def test_another_case_of_the_method_failing_fails(self):
        self.first_run(case("RoundSetup.UiTest", "RowsFit", "Failed", "(1.0f)"))
        self.assertEqual(self.plan().returncode, 0)
        self.second_run(case("RoundSetup.UiTest", "RowsFit", "Passed", "(1.0f)"),
                        case("RoundSetup.UiTest", "RowsFit", "Failed", "(1.5f)"))
        self.assertEqual(self.call("report").returncode, 1)

    def test_a_test_the_second_run_never_reached_fails(self):
        self.first_run(case("RoundSetup.UiTest", "RowsFit", "Failed", "(1.0f)"))
        self.assertEqual(self.plan().returncode, 0)
        self.second_run(case("Audio.PlaylistTest", "Waits", "Passed"))
        self.assertEqual(self.call("report").returncode, 1)

    def test_one_of_two_failing_again_fails_and_still_records_the_other(self):
        self.first_run(case("Audio.PlaylistTest", "Waits", "Failed"), case("RoundSetup.UiTest", "RowsFit", "Failed"))
        self.assertEqual(self.plan().returncode, 0)
        self.second_run(case("Audio.PlaylistTest", "Waits", "Passed"), case("RoundSetup.UiTest", "RowsFit", "Failed"))
        self.assertEqual(self.call("report").returncode, 1)
        record = json.loads((self.results / "flaky.json").read_text(encoding="utf-8"))
        self.assertFalse(record["passed_overall"])
        self.assertEqual(len(record["tests"]), 1)

    def test_the_first_run_is_not_read_as_the_second(self):
        self.first_run(case("RoundSetup.UiTest", "RowsFit", "Failed", "(1.0f)"),
                       case("RoundSetup.UiTest", "RowsFit", "Passed", "(1.25f)"))
        self.assertEqual(self.plan().returncode, 0)
        # No second run was written: the first run's passing case must not stand in for it.
        self.assertEqual(self.call("report").returncode, 1)


if __name__ == "__main__":
    unittest.main()
