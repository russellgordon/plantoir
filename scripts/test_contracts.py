#!/usr/bin/env python3
"""
Unit tests for contracts.py — the scripts' reader for the Plantoir contract.

Pure stdlib, no Docker and no network. What these pin is not the contract's
CONTENT (the apps' suites do that) but the property that makes reading it safe
to build a rule on: a missing or malformed contract RAISES rather than quietly
falling back, because a build using a rule nobody can see is the exact failure
the shared contract exists to prevent.

Run with:

    python3 scripts/test_contracts.py
"""
import json
import tempfile
import unittest
from pathlib import Path

import contracts
import toolchain_paths


class ContractLoadingTests(unittest.TestCase):

    def setUp(self):
        self._original = toolchain_paths.CONTRACTS_DIR
        self._temp = tempfile.TemporaryDirectory()
        toolchain_paths.CONTRACTS_DIR = Path(self._temp.name)
        contracts.reset_cache()

    def tearDown(self):
        toolchain_paths.CONTRACTS_DIR = self._original
        contracts.reset_cache()
        self._temp.cleanup()

    def _write(self, name: str, payload) -> None:
        path = Path(self._temp.name) / name
        path.write_text(json.dumps(payload), encoding="utf-8")

    def test_suffix_is_optional(self):
        """load('x') and load('x.json') are the same file, read once."""
        self._write("sample.json", {"a": 1})
        self.assertEqual(contracts.load("sample"), {"a": 1})
        self.assertEqual(contracts.load("sample.json"), {"a": 1})

    def test_a_missing_file_raises(self):
        """The point of the module: no silent fallback to a built-in default."""
        with self.assertRaises(contracts.ContractMissing):
            contracts.load("not-here")

    def test_malformed_json_raises(self):
        (Path(self._temp.name) / "broken.json").write_text("{oh dear", encoding="utf-8")
        with self.assertRaises(contracts.ContractMissing):
            contracts.load("broken")

    def test_optional_returns_none_instead_of_raising(self):
        self.assertIsNone(contracts.load("not-here", optional=True))
        (Path(self._temp.name) / "broken.json").write_text("{oh dear", encoding="utf-8")
        self.assertIsNone(contracts.load("broken", optional=True))

    def test_section_walks_nested_keys(self):
        self._write("nested.json", {"outer": {"inner": {"cases": [1, 2]}}})
        self.assertEqual(contracts.section("nested", "outer", "inner", "cases"), [1, 2])

    def test_section_names_the_key_it_could_not_find(self):
        """A wrong shape must fail where it happened, not travel as a None."""
        self._write("nested.json", {"outer": {}})
        with self.assertRaises(contracts.ContractMissing) as caught:
            contracts.section("nested", "outer", "missing")
        self.assertIn("outer.missing", str(caught.exception))

    def test_section_optional_returns_none_for_a_missing_key(self):
        self._write("nested.json", {"outer": {}})
        self.assertIsNone(contracts.section("nested", "outer", "missing", optional=True))

    def test_walking_into_a_non_dict_raises_rather_than_crashing(self):
        self._write("nested.json", {"outer": [1, 2, 3]})
        with self.assertRaises(contracts.ContractMissing):
            contracts.section("nested", "outer", "inner")


class RealContractDirectoryTests(unittest.TestCase):
    """
    The repository's own contracts/ must be readable by this loader — the
    check that the files the apps generate are the files the scripts can
    consume. Skipped when the directory is not present (an installed
    container has it at /opt/contracts; a bare checkout of scripts/ alone
    would not).
    """

    def setUp(self):
        contracts.reset_cache()
        self._original = toolchain_paths.CONTRACTS_DIR
        repo_contracts = Path(__file__).resolve().parent.parent / "contracts"
        if not repo_contracts.is_dir():
            self.skipTest("no contracts/ directory beside scripts/")
        toolchain_paths.CONTRACTS_DIR = repo_contracts

    def tearDown(self):
        toolchain_paths.CONTRACTS_DIR = self._original
        contracts.reset_cache()

    def test_every_assistant_says_how_a_pc_sets_it_up(self):
        """#903: each has its whole Windows half, or says why it has none yet."""
        whole = {"installerURL", "interpreter", "allowedAddresses", "reachabilityHosts", "extraEnvironment",
                 "programs", "removes", "keeps", "pathEntries", "measured"}
        for agent in contracts.section("app-rules", "outsideAgents", "setUp", "agents"):
            here = agent["onWindows"]
            if set(here) == {"notSettled"}:
                continue
            # A maker with no set-up for Windows publishes its program in an archive instead.
            self.assertEqual(set(here) - {"archive"}, whole, agent["key"])
            self.assertEqual("archive" in here, here["interpreter"] is None, agent["key"])
            self.assertTrue(any(here["installerURL"].startswith(allowed) for allowed in here["allowedAddresses"]), agent["key"])
            for program in here["programs"]:
                self.assertEqual(set(program) - {"updatesLeave"}, {"path", "signedOrganisation", "required"}, agent["key"])

    def test_every_contract_file_parses(self):
        found = sorted(contracts.contracts_dir().glob("*.json"))
        self.assertTrue(found, "contracts/ has no .json files")
        for path in found:
            with self.subTest(contract=path.name):
                self.assertIsInstance(contracts.load(path.name), (dict, list))

    def test_the_lines_after_cancel_at_deploy_are_the_entrys_own(self):
        """
        Each case of the record's line after Cancel at Deploy (#1068, ruling
        240.3) is one of the entry's two lines, filled in.
        """
        entry = None
        for row in contracts.section("shared-rules.json", "activityTrail", "mustRecord"):
            if row["event"] == "unticked classes after Cancel at Deploy":
                entry = row
        self.assertIsNotNone(entry, "the event is not in the contract")
        self.assertTrue(entry["cases"])
        for case in entry["cases"]:
            with self.subTest(expect=case["expect"]):
                noun = case.get("noun", "class")
                several = {"class": "classes", "meeting": "meetings"}[noun]
                hidden = case["stillHidden"]
                line = entry["line"] if case["isTakenBack"] else entry["lineStillHidden"]
                count = len(case["unticked"]) if case["isTakenBack"] else len(hidden)
                places = "; ".join(hidden[:10])
                if len(hidden) > 10:
                    places += f"; and {len(hidden) - 10} more"
                filled = (
                    line.replace("{course}/{section} · ", "")
                    .replace("{N}", f"{count} {noun if count == 1 else several}")
                    .replace("{it is|they are}", "it is" if count == 1 else "they are")
                    .replace("{places}", places)
                )
                self.assertEqual(filled, case["expect"])

    def test_every_plan_a_unit_case_is_the_message_filled_in(self):
        """Ruling 350.1: the whole messages, each one line with no semicolon and no double quote."""
        outside = contracts.section("app-rules", "outsideAgents")
        block = outside["planAUnit"]
        editing = outside["greetingEditingSentence"] + " " + outside["greetingToolsSentence"]
        self.assertIn(" " + editing + " ", block["message"])
        opening = block["message"].split("{course}")[0]
        for case in block["messageCases"]:
            with self.subTest(case=case["name"]):
                self.assertTrue(case["text"].startswith(opening + case["course"]))
                named = case["text"][len(opening):].split(" in Plantoir, and ")[0]
                filled = (
                    block["message"].replace("{course}", named)
                    .replace("{howITeach}", outside["greetingHowITeachSentence"])
                    .replace("{handouts}", outside["greetingHandoutsSentence"])
                )
                self.assertEqual(filled, case["text"])
                for mark in (";", '"', "\n"):
                    self.assertNotIn(mark, case["text"])

    def test_every_plan_with_a_timetable_opens_with_its_own_sentences(self):
        """Rulings 350.4 and 352.1: the cases' plans open with assist-wording.json's sentences."""
        wording = contracts.section("assist-wording", "wording")
        seen = set()
        for case in contracts.section("assist-cases", "outsideAssistantTools", "rollingOver", "cases"):
            if "plan" in case:
                key = "reDatingReplacesTheDatesOnFile" if "onFileBefore" in case else "reDatingBecomesTheDatesOnFile"
                seen.add(key)
                opening = (
                    wording["reDatingOntoTheNewTimetable"].replace("{course}", "ICS3U").replace("{section}", "1")
                    + "\n" + wording[key]
                    + "\n\n" + wording["reDatingUndoLeavesTheDatesOnFile"] + "\n\n"
                )
                with self.subTest(case=case["name"]):
                    self.assertTrue(case["plan"].startswith(opening), case["plan"])
        self.assertEqual(seen, {"reDatingReplacesTheDatesOnFile", "reDatingBecomesTheDatesOnFile"})

    def test_a_class_left_out_is_never_said_to_link_to_nothing(self):
        """Ruling 350.5: with a class left out, the line speaks of the classes that moved."""
        seen = 0
        for case in contracts.section("assist-cases", "outsideAssistantTools", "rollingOver", "cases"):
            classes = [page for page in case["pages"] if "/All Classes/" in page["path"]]
            if len(case.get("classes", classes)) == len(classes):
                continue
            for line in case.get("worthLookingAt", []):
                if " still dated " in line:
                    seen += 1
                    with self.subTest(case=case["name"]):
                        if len(case["classes"]) == 1 and not line.startswith("1 page "):
                            # Several pages and one class moved keep the older line.
                            self.assertIn("No class links to them", line)
                            continue
                        self.assertNotIn("No class links to", line)
                        self.assertNotIn("outside the course", line)
                        self.assertIn(" that moved (", line)
        self.assertEqual(seen, 4)

    def test_an_assistant_is_told_to_plan_a_rollover_onto_a_new_website(self):
        """Ruling 350.4: whatever roll_over_section takes its plan takes too, and is told to give website "new"."""
        offered = {}
        for tool in contracts.section("assist-cases", "toolSchemas", "mcp"):
            offered[tool["function"]["name"]] = tool["function"]
        rolling = offered["roll_over_section"]
        plan = offered["plan_re_date_classes"]["parameters"]["properties"]
        for name in rolling["parameters"]["properties"]:
            self.assertIn(name, plan)
        self.assertIn('always "new" before roll_over_section', plan["website"]["description"])
        told = 'Call plan_re_date_classes first, with the same timetable and with website "new"'
        self.assertIn(told, rolling["description"])
        self.assertIn(told, contracts.section("assist-cases", "toolDescriptions", "descriptions")["roll_over_section"])


if __name__ == "__main__":
    unittest.main(verbosity=2)
