#!/usr/bin/env python3
"""
Where a Curriculum connection ends reaches a page that prints (#1070, ruling 234.3).

`%%curriculum-end%%` is a comment, so Quartz takes it off the page; the words
under it would then be part of the connection, which is never printed. The build
puts an element there, and the page's print code reads it. The cases are
`contracts/shared-rules.json` -> `printablePages.curriculumConnection.theMark`.
What the print code does with it, and a whole page through the build, are run by
check_print_rules_against_the_site.py.

Pure Python, no Docker.
"""
import re
import sys
import unittest
from pathlib import Path

scripts_dir = Path(__file__).resolve().parent
if str(scripts_dir) not in sys.path:
    sys.path.insert(0, str(scripts_dir))

import build_site  # noqa: E402
import contracts  # noqa: E402
import toolchain_paths  # noqa: E402

REPO = scripts_dir.parent


def setUpModule():
    if (REPO / "contracts").is_dir():
        toolchain_paths.CONTRACTS_DIR = REPO / "contracts"
    contracts.reset_cache()


def the_mark() -> dict:
    return contracts.section("shared-rules", "printablePages", "curriculumConnection", "theMark")


class TheMarkReachesThePageTests(unittest.TestCase):
    def test_every_case(self):
        for case in the_mark()["cases"]:
            with self.subTest(case=case["name"]):
                built = build_site.with_the_curriculum_end_shown(case["text"], case["printable"])
                self.assertEqual(built, case["built"])
                self.assertEqual(build_site.with_the_curriculum_end_shown(built, case["printable"]), built)

    def test_the_print_code_looks_for_the_same_element(self):
        attribute = re.fullmatch(r"<div (data-[a-z-]+) hidden></div>", the_mark()["element"])
        self.assertIsNotNone(attribute)
        source = (REPO / "support" / "quartz" / "components" / "scripts" / "print.inline.ts").read_text(encoding="utf-8")
        self.assertIn(f'"[{attribute.group(1)}]"', source)


if __name__ == "__main__":
    unittest.main()
