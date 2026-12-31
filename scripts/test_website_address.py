#!/usr/bin/env python3
"""
The website address sheets' cases, against deploy.py's own functions (#1019).

The apps suggest an address and tidy what is typed before deploy.py ever sees
it. `contracts/shared-rules.json` -> `websiteAddress` holds the cases both apps
run; these tests prove that the script gives the same answers, so what a
teacher reads in the sheet is the address Netlify is asked for.

Pure stdlib, no Docker, no network, no credentials. Run with:

    python3 scripts/test_website_address.py
"""
import io
import os
import re
import unittest
from contextlib import redirect_stdout
from pathlib import Path
from unittest import mock

os.environ.setdefault("PLANTOIR_CONTRACTS_DIR", str(Path(__file__).resolve().parent.parent / "contracts"))

import contracts  # noqa: E402
import deploy  # noqa: E402

RULES = contracts.section("shared-rules", "websiteAddress")
PLANS = contracts.section("shared-rules", "unitPlanning", "share", "usernameAndPassword")
QUESTIONS = {row["id"]: row for row in contracts.section("app-rules", "scriptQuestions")["questions"]}


class TheSuggestedAddress(unittest.TestCase):

    def test_every_case_is_what_the_script_suggests(self):
        for case in RULES["suggestedCases"]:
            with self.subTest(case=case):
                now = deploy.NOW.replace(year=case["year"], month=1, day=1)
                with mock.patch.object(deploy, "NOW", now):
                    suggested = deploy.suggest_site_base(
                        case["course"], case["section"], deploy.sanitize_last_name(case["lastName"]))
                self.assertEqual(case["expect"], suggested)

    def test_every_suggestion_can_be_used_as_it_stands(self):
        for case in RULES["suggestedCases"]:
            with self.subTest(case=case):
                self.assertEqual(case["expect"], deploy.sanitize_netlify_name(case["expect"]))


class TheTypedAddress(unittest.TestCase):

    def test_an_address_that_can_be_used_is_sent_exactly_as_shown(self):
        for case in RULES["typedCases"]:
            if case["state"] != "canBeUsed":
                continue
            with self.subTest(case=case):
                self.assertEqual(case["holds"], deploy.tidy_typed_site_name(case["holds"], "another"))
                self.assertEqual(case["holds"], deploy.sanitize_netlify_name(case["holds"]))
                self.assertEqual(case["holds"], deploy.sanitize_netlify_name(case["typed"]),
                                 "the box tidies what is typed as the script would")

    def test_the_script_would_change_any_other(self):
        for case in RULES["typedCases"]:
            if case["state"] == "canBeUsed":
                continue
            with self.subTest(case=case):
                self.assertNotEqual(case["holds"], deploy.sanitize_netlify_name(case["holds"]))

    def test_each_case_follows_the_rule_as_it_is_written(self):
        for case in RULES["typedCases"]:
            with self.subTest(case=case):
                holds = re.sub(r"-{2,}", "-", case["typed"].lower())
                if re.search(r"[^a-z0-9-]", holds):
                    state = "cannotBeUsed"
                elif holds == "" or holds.startswith("-") or holds.endswith("-"):
                    state = "unfinished"
                else:
                    state = "canBeUsed"
                self.assertEqual((case["holds"], case["state"]), (holds, state))


class TheSheets(unittest.TestCase):

    def test_every_word_a_sheet_names_is_there_and_every_word_is_used(self):
        words = set(RULES["words"])
        used = {"addressLabel", "addressSuffix", "addressNote", "addressCannotBeUsed",
                "lastNameLabel", "lastNameNote"}
        for sheet in RULES["sheets"]:
            for part in ("title", "explanation", "cancelButton", "defaultButton"):
                self.assertIn(sheet[part], words, sheet["moment"])
                used.add(sheet[part])
            if "steps" in sheet:
                self.assertIn(sheet["steps"], words, sheet["moment"])
                used.add(sheet["steps"])
        self.assertEqual(words, used)

    def test_a_name_in_use_has_the_same_sheet_on_every_service(self):
        """Ruling 316: three suggestions, Stop Deploying and Use This Address,
        each naming the ending its own question fills in."""
        words = RULES["words"]
        taken = [sheet for sheet in RULES["sheets"] if sheet["moment"] == "addressTaken"][0]
        github = contracts.section("shared-rules", "githubPages", "nameTaken", "sheet")
        for steps, stop, use, ending in (
                (words[taken["steps"]], words[taken["cancelButton"]], words[taken["defaultButton"]], "-01"),
                (github["steps"], github["cancelButton"], github["button"],
                 deploy.another_repository_name(["ics3u"]).removeprefix("ics3u"))):
            self.assertEqual((3, "Stop Deploying", "Use This Address"), (len(steps), stop, use))
            self.assertIn(f"such as {ending},", steps[0])
        self.assertEqual({name for name in QUESTIONS if name.endswith("NameConflict")},
                         {row["question"] for row in RULES["nameAlreadyInUse"]["services"]})

    def test_the_last_name_alone_is_asked_in_the_words_ruled(self):
        """Ruling 318.1, the sheet at Deploy; 318.2, the step while sharing."""
        words = RULES["words"]
        sheet = [sheet for sheet in RULES["sheets"] if sheet["moment"] == "lastNameOnly"][0]
        self.assertEqual(["lastName"], sheet["fields"])
        self.assertEqual(
            ["Enter Your Last Name",
             "Plantoir puts it in the addresses of your class websites, such as ics3u-s2-2026-quillfeather.",
             "Last name", "Asked once, then remembered.", "Cancel", "Deploy"],
            [words[sheet["title"]], words[sheet["explanation"]], words["lastNameLabel"], words["lastNameNote"],
             words[sheet["cancelButton"]], words[sheet["defaultButton"]]])
        step = contracts.section("shared-rules", "unitPlanning", "share", "lastNameStep")["words"]
        self.assertEqual(
            {"heading": "Enter Your Last Name",
             "explanation": "Plantoir puts it in the address of your unit plans.",
             "lastNameLabel": words["lastNameLabel"], "lastNameNote": words["lastNameNote"],
             "cancelButton": "Cancel", "continueButton": "Continue"}, step)

    def test_a_deploy_stopped_at_a_question_with_no_sheet_says_why(self):
        """Rulings 317 and 318.4: what went wrong, the likely cause, what to do."""
        stopped = contracts.section("app-rules", "scriptQuestions", "deployWithNoSheet")
        self.assertEqual("Something went wrong", stopped["title"])
        self.assertEqual(
            ["The deploy stopped at a question that Plantoir could not show you.",
             "This is most likely a fault in Plantoir, not something you did.",
             "Choose Deploy again. If it stops again, choose Help ▸ Report a Problem…"], stopped["says"])

    def test_the_rows_whose_answer_may_be_held(self):
        held = {name for name, row in QUESTIONS.items() if "alreadyHeld" in row}
        self.assertEqual({"teacherSurname", "siteName", "unitPlanPassword"}, held)
        for name in held:
            self.assertEqual("sheet", QUESTIONS[name]["answeredBy"], name)

    def test_the_plans_step_has_its_words(self):
        self.assertEqual({"heading", "explanation", "usernameLabel", "passwordLabel", "passwordNote",
                          "cancelButton", "continueButton"}, set(PLANS["words"]))


class StoppingADeploy(unittest.TestCase):
    """duringADeploy.stopDeploying: q ends the question about a taken address,
    and is an address like any other at the first question."""

    def names_sent(self, answers: list, taken: int) -> list:
        sent: list = []
        waiting = list(answers)

        def fake_netlify(method, path, token, payload=None, **named):
            sent.append(payload["name"])
            if len(sent) <= taken:
                raise RuntimeError('Netlify API error 422: {"errors":{"subdomain":["must be unique"]}}')
            return {"id": "an-id", "name": payload["name"]}

        terminal = mock.Mock()
        terminal.isatty.return_value = True
        with mock.patch.object(deploy, "prompt", lambda *words, **named: waiting.pop(0)), \
             mock.patch.object(deploy, "netlify_api", fake_netlify), \
             mock.patch.object(deploy.sys, "stdin", terminal), \
             redirect_stdout(io.StringIO()):
            try:
                deploy.maybe_create_netlify_site_simple("a-token", None, "ICS3U", "2", "quillfeather")
            except RuntimeError as error:
                self.assertIn("cancelled", str(error))
                sent.append("stopped")
        return sent

    def test_q_stops_when_the_address_is_taken(self):
        self.assertEqual(["ics3u-s2", "stopped"], self.names_sent(["ics3u-s2", "q"], taken=1))

    def test_q_is_an_address_at_the_first_question(self):
        self.assertEqual(["q"], self.names_sent(["q"], taken=0))


if __name__ == "__main__":
    unittest.main()
