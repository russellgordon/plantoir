"""
Guards `contracts/shared-rules.json` -> `clubWords` (#1031): in a club every
sentence a teacher reads says "meeting", so every sentence of the listed
tables that says "class" has a twin beside it (its key + ForAMeeting) or is on
`staysClass` with its reason, and no twin says "class".

Usage (from the repo root):
    python3 scripts/test_club_words.py -v
"""

import json
import re
import unittest
from pathlib import Path

CONTRACTS = Path(__file__).resolve().parent.parent / "contracts"
TWIN = "ForAMeeting"
SAYS_CLASS = re.compile(r"\b[Cc]lass(es)?\b")
# "class website" is the product's name for any site it builds, and a name in
# braces is a placeholder, not a word a teacher reads. Nor is a menu named by
# its own title for each noun, or a folder in an example path.
NOT_THE_NOUN = re.compile(r"class website(s|\(s\))?|\{class\}|“All Classes”|\{Section\|Classes\|Meetings\}|/Classes/")
WHOLE_TABLES = ("copyingAPageBetweenCourses.wording", "courseSettingsWording", "linksChecklist.wording",
                "undo.wording")


def says_class(text: str) -> bool:
    return SAYS_CLASS.search(NOT_THE_NOUN.sub("", text)) is not None


class ClubWordsTests(unittest.TestCase):

    def setUp(self):
        self.rules = json.loads((CONTRACTS / "shared-rules.json").read_text(encoding="utf-8"))
        self.club = self.rules["clubWords"]

    def sentences(self):
        """(where, its object, key, text) for every sentence of the tables."""
        found = []
        for table in self.club["tables"]:
            node = self.rules
            for part in table.split("."):
                node = node[part]
            for entry in (node if isinstance(node, list) else [node]):
                for key, text in entry.items():
                    if not isinstance(text, str) or key in self.club["commentaryKeys"]:
                        continue
                    base = key.removesuffix(TWIN)
                    named = (table in WHOLE_TABLES
                             or base in self.club["keysThatAreSentences"]
                             or (table == "specialFoldersHelp.rows" and base == "why"))
                    if named:
                        found.append((table, entry, key, text))
        return found

    def test_every_sentence_that_says_class_has_a_twin_or_a_reason(self):
        without = []
        for table, entry, key, text in self.sentences():
            if key.endswith(TWIN) or not says_class(text):
                continue
            reasons = self.club["staysClass"]
            named = key in reasons or f"{table.split('.')[-1]}.{key}" in reasons
            if key + TWIN not in entry and not named:
                without.append(f"{table}: {key}: {text}")
        self.assertEqual(without, [])

    def test_no_twin_says_class_and_every_twin_has_its_sentence(self):
        twins = 0
        for table, entry, key, text in self.sentences():
            if not key.endswith(TWIN):
                continue
            twins += 1
            self.assertFalse(says_class(text), f"{table}: {key}: {text}")
            self.assertRegex(text, r"\b[Mm]eetings?\b", f"{table}: {key}")
            self.assertTrue(says_class(entry[key.removesuffix(TWIN)]), f"{table}: {key}")
        self.assertGreaterEqual(twins, 30)


if __name__ == "__main__":
    unittest.main()
