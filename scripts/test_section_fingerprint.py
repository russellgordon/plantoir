#!/usr/bin/env python3
"""
The "— Edited" fingerprint's rules (#330, and #1068's rule 3), as
`section_fingerprint.py` computes them for Windows' scheduled wrapper.

`contracts/app-rules.json` -> `publishedFreshness.filesCountedUnderRule2` and
`filesCountedUnderRule3` through the Python filter AND the walk; every case of
`stampRuleCases` as the fingerprint before and after its change; and that the
default is rule 1, what a stamp naming no rule means
(`fingerprintRules.pythonDefault`).

Stdlib only and no Docker, so Windows' `PythonToolchainTests` discovers and
runs it too.
"""
import contextlib
import io
import shutil
import tempfile
import unittest
from pathlib import Path

import contracts
import section_fingerprint
import toolchain_paths


def _rules() -> dict:
    repo_contracts = Path(__file__).resolve().parent.parent / "contracts"
    if repo_contracts.is_dir():
        toolchain_paths.CONTRACTS_DIR = repo_contracts
    contracts.reset_cache()
    return contracts.load("app-rules")["publishedFreshness"]


class SectionFingerprintRuleTests(unittest.TestCase):

    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.course = Path(self.temporary.name) / "ICS3U"
        self.write("course_config.json", "{}")
        self.write("Unit 1/Lesson.md", "# A shared lesson")
        self.write("section1/Classes/Unit 1, Day 1.md", "# Day one")

    def tearDown(self):
        self.temporary.cleanup()

    def write(self, relative: str, text: str) -> None:
        path = self.course / relative
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text, encoding="utf-8")

    def fingerprint(self, rule: int) -> str:
        return section_fingerprint.fingerprint(str(self.course), 1, [], rule)

    def check_the_files_counted(self, key: str, rule: int) -> None:
        section = _rules()[key]
        number = section["sectionNumber"]
        for case in section["cases"]:
            with self.subTest(case["path"]):
                self.assertEqual(
                    section_fingerprint.counts_toward_fingerprint(case["path"], number, rule),
                    case["counts"], case.get("why", ""))
                self.write(case["path"], "first")
                before = self.fingerprint(rule)
                self.write(case["path"], "second, and longer")
                after = self.fingerprint(rule)
                self.assertEqual(before != after, case["counts"], case.get("why", ""))
                (self.course / case["path"]).unlink()

    def test_the_rule_2_cases_through_the_filter_and_the_walk(self):
        self.check_the_files_counted("filesCountedUnderRule2", 2)

    def test_the_rule_3_cases_through_the_filter_and_the_walk(self):
        self.check_the_files_counted("filesCountedUnderRule3", 3)

    def test_an_older_rules_cases_still_hold_under_a_newer_one(self):
        for key, rules in (("filesCounted", (2, 3)), ("filesCountedUnderRule2", (3,))):
            for rule in rules:
                for case in _rules()[key]["cases"]:
                    with self.subTest(case["path"], rule=rule):
                        self.assertEqual(
                            section_fingerprint.counts_toward_fingerprint(case["path"], 1, rule),
                            case["counts"])

    def test_the_current_rule_is_the_newest_one_known(self):
        rules = _rules()["fingerprintRules"]
        self.assertEqual(rules["current"], max(section_fingerprint.KNOWN_RULES))
        self.assertEqual(sorted(rules["rules"]), [str(rule) for rule in section_fingerprint.KNOWN_RULES])

    def test_the_stamp_cases_as_fingerprints_before_and_after(self):
        """`stampRuleCases`. The stamp is the C# app's; here, what the wrapper
        prints under the stamp's rule moves exactly when the case says edited."""
        for case in _rules()["stampRuleCases"]["cases"]:
            with self.subTest(case["name"]):
                shutil.rmtree(self.course)
                self.write("Unit 1/Lesson.md", "# A shared lesson")
                if not case.get("withoutTheHowITeachPage"):
                    self.write("How I Teach.md", "# How I teach")
                if not case.get("withoutAnythingKeptByUndo"):
                    self.write("Unit 1/Lesson (kept by Undo).md", "# Kept")
                    self.write("Unit 1 (kept by Undo)/Lesson.md", "# In a kept folder")
                if "sameUnderRules" in case:
                    first, second = case["sameUnderRules"]
                    self.assertEqual(self.fingerprint(first), self.fingerprint(second))
                    continue
                rule = case["stampRule"] or _rules()["fingerprintRules"]["absentMeans"]
                if rule not in section_fingerprint.KNOWN_RULES:
                    self.assertTrue(case["expectEdited"])
                    continue
                before = self.fingerprint(rule)
                self.make_the_change(case["change"])
                self.assertEqual(before != self.fingerprint(rule), case["expectEdited"], case.get("why", ""))

    def make_the_change(self, change: str) -> None:
        rewritten = {
            "howITeachPage": "How I Teach.md",
            "lesson": "Unit 1/Lesson.md",
            "keptPage": "Unit 1/Lesson (kept by Undo).md",
            "pageInAKeptFolder": "Unit 1 (kept by Undo)/Lesson.md",
        }
        if change in rewritten:
            self.write(rewritten[change], "# Rewritten, and a good deal longer than it was")
        elif change == "keptPageDeleted":
            (self.course / "Unit 1/Lesson (kept by Undo).md").unlink()
        elif change == "keptFolderDeleted":
            shutil.rmtree(self.course / "Unit 1 (kept by Undo)")
        else:
            self.assertEqual(change, "nothing")

    def test_the_default_is_what_a_stamp_naming_no_rule_means(self):
        self.write("How I Teach.md", "# How I teach")
        self.assertEqual(section_fingerprint.DEFAULT_RULE, 1)
        self.assertEqual(_rules()["fingerprintRules"]["absentMeans"], 1)
        printed = io.StringIO()
        with contextlib.redirect_stdout(printed):
            section_fingerprint.main(["section_fingerprint.py", str(self.course), "1"])
        self.assertEqual(printed.getvalue().strip(), self.fingerprint(1))

    def test_the_rule_flag_is_read_only_before_the_positional_arguments(self):
        self.write("How I Teach.md", "# How I teach")
        printed = io.StringIO()
        with contextlib.redirect_stdout(printed):
            section_fingerprint.main(["section_fingerprint.py", "--rule", "2", str(self.course), "1"])
        self.assertEqual(printed.getvalue().strip(), self.fingerprint(2))
        self.write("Unit 1/Lesson (kept by Undo).md", "# Kept")
        printed = io.StringIO()
        with contextlib.redirect_stdout(printed):
            section_fingerprint.main(["section_fingerprint.py", "--rule", "3", str(self.course), "1"])
        self.assertEqual(printed.getvalue().strip(), self.fingerprint(3))
        self.assertNotEqual(self.fingerprint(3), self.fingerprint(2))
        # After the positionals, "--rule" is an exclude path like any other.
        printed = io.StringIO()
        with contextlib.redirect_stdout(printed):
            section_fingerprint.main(["section_fingerprint.py", str(self.course), "1", "--rule", "2"])
        self.assertEqual(printed.getvalue().strip(), self.fingerprint(1))

    def test_a_rule_it_does_not_know_is_refused(self):
        with contextlib.redirect_stderr(io.StringIO()):
            self.assertEqual(section_fingerprint.main(
                ["section_fingerprint.py", "--rule", "4", str(self.course), "1"]), 2)


if __name__ == "__main__":
    unittest.main()
