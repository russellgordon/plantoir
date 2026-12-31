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

# Every sentence a teacher reads in these sheets, whole, as it was ruled: the
# drawings 13 to 15 of ruling 127, the steps of 316 (with 313.20), and 318.1.
WORDS = {
    "chooseTitle": "Choose a Website Address for Section {section}",
    "chooseExplanation": "Students and families will open {course} Section {section} at this address. "
                         "Nobody else on Netlify can have the same one.",
    "chooseNewTitle": "Choose a New Website Address for Section {section}",
    "takenTitle": "Choose Another Website Address",
    "takenExplanation": "Someone else on Netlify already uses {address}.netlify.app. "
                        "Adding your school’s initials usually makes it unique.",
    "takenSteps": ["Add a number suffix (such as -01, pre-filled below).",
                   "Or add your school’s initials (e.g. jhc-mcv4u-s1-2026-quillfeather).",
                   "Use only lowercase letters, numbers, and hyphens."],
    "lastNameOnlyTitle": "Enter Your Last Name",
    "lastNameOnlyExplanation": "Plantoir puts it in the addresses of your class websites, "
                               "such as ics3u-s2-2026-quillfeather.",
    "lastNameLabel": "Last name",
    "lastNameNote": "Asked once, then remembered.",
    "addressLabel": "Website address",
    "addressSuffix": ".netlify.app",
    "addressNote": "Students will open https://{address}.netlify.app",
    "addressCannotBeUsed": "Use only lowercase letters, numbers, and hyphens.",
    "cancelButton": "Cancel",
    "deployButton": "Deploy",
    "stopButton": "Stop Deploying",
    "useButton": "Use This Address",
}

# What each moment shows: title, explanation, steps, fields, left button, right button.
MOMENTS = {
    "atDeploy": ("chooseTitle", "chooseExplanation", None, ["lastName", "address"],
                 "cancelButton", "deployButton"),
    "lastNameOnly": ("lastNameOnlyTitle", "lastNameOnlyExplanation", None, ["lastName"],
                     "cancelButton", "deployButton"),
    "websiteDeleted": ("chooseNewTitle", "chooseExplanation", None, ["address"], "stopButton", "useButton"),
    "addressTaken": ("takenTitle", "takenExplanation", "takenSteps", ["address"], "stopButton", "useButton"),
}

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
                under = "addressNote"
                if state == "cannotBeUsed":
                    under = "addressCannotBeUsed"
                elif holds == "":
                    under = "nothing"
                self.assertEqual((case["holds"], case["state"], case["under"]), (holds, state, under))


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

    def test_every_sentence_is_the_one_ruled(self):
        self.assertEqual(WORDS, RULES["words"])

    def test_every_moment_shows_what_was_ruled(self):
        shown = {sheet["moment"]: (sheet["title"], sheet["explanation"], sheet.get("steps"), sheet["fields"],
                                   sheet["cancelButton"], sheet["defaultButton"])
                 for sheet in RULES["sheets"]}
        self.assertEqual(MOMENTS, shown)
        self.assertEqual(len(MOMENTS), len(RULES["sheets"]))

    def test_githubs_sheet_is_the_one_ruled(self):
        """Page forty-one's 7c, ruling 313.20's steps, ruling 316's buttons."""
        github = dict(contracts.section("shared-rules", "githubPages", "nameTaken", "sheet"))
        github.pop("approved")
        self.assertEqual(
            {"title": "Website Address Already Taken",
             "explanation": "You already have a repository with that name on GitHub.",
             "steps": ["Add a number suffix (such as -2, pre-filled below).",
                       "Or add your school’s initials (e.g. jhc-mcv4u-s1-2026-quillfeather).",
                       "Use only lowercase letters, numbers, and hyphens."],
             "fieldLabel": "Website address", "fieldHolds": "the `suggested` of the line",
             "button": "Use This Address", "cancelButton": "Stop Deploying"}, github)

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
             "Choose Deploy again. If it happens again, choose Report a Problem… from the Help menu."], stopped["says"])
        self.assertIn("teacherSurname with nothing held", stopped["rule"])
        self.assertIn("deployWithNoSheet", QUESTIONS["teacherSurname"]["alreadyHeld"])

    def test_the_records_four_lines_are_the_ones_he_chose(self):
        """Ruling 340, 1a: one line for each sheet and button, with nothing typed in it."""
        trail = RULES["trail"]
        self.assertEqual(
            [("atDeploy", "deployButton", "asked for the website address before deploying — Deploy"),
             ("atDeploy", "cancelButton", "asked for the website address before deploying — Cancel"),
             ("lastNameOnly", "deployButton", "asked for a last name before deploying — Deploy"),
             ("lastNameOnly", "cancelButton", "asked for a last name before deploying — Cancel")],
            [(row["sheet"], row["pressed"], row["line"]) for row in trail["cases"]])
        for row in trail["cases"]:
            self.assertTrue(row["line"].endswith(" — " + RULES["words"][row["pressed"]]), row)
        lines = [row["line"] for row in contracts.section("shared-rules", "activityTrail", "mustRecord")
                 if row["event"] == trail["event"]]
        self.assertEqual(["{course}/{section} · " + trail["cases"][0]["line"]], lines)

    def test_the_same_rule_is_said_in_the_same_words(self):
        """Ruling 340, 2a: the third suggestion and the sentence under the box."""
        self.assertEqual(RULES["words"]["takenSteps"][2], RULES["words"]["addressCannotBeUsed"])

    def test_try_again_then_report_has_one_form(self):
        """Ruling 340, 9a: the two other forms are said nowhere."""
        one = "If it happens again, choose Report a Problem… from the Help menu."
        self.assertIn(one, contracts.section("shared-rules", "keptDownloads", "stop", "whatToDo", "notReady"))
        self.assertIn(one, contracts.section("shared-rules", "siteFonts", "words", "notSetUp"))
        root = Path(__file__).resolve().parent.parent
        read = [root / "contracts" / "shared-rules.json", root / "contracts" / "app-rules.json"]
        read += sorted((root / "help" / "pages").glob("*.md"))
        for path in read:
            text = path.read_text(encoding="utf-8")
            for older in ("If it stops the same way, choose", "If it stops again, choose"):
                self.assertNotIn(older, text, path.name)

    def test_the_rows_whose_answer_may_be_held(self):
        held = {name for name, row in QUESTIONS.items() if "alreadyHeld" in row}
        self.assertEqual({"teacherSurname", "siteName", "unitPlanPassword"}, held)
        for name in held:
            self.assertEqual("sheet", QUESTIONS[name]["answeredBy"], name)

    def test_the_plans_step_has_its_words(self):
        """Drawing 16 of ruling 127, with ruling 321.3's line under Username."""
        self.assertEqual(
            {"heading": "Choose a Username and Password for These Plans",
             "explanation": "Colleagues will be asked for these before the unit plans open. "
                            "Do not use a password from one of your own accounts.",
             "usernameLabel": "Username",
             "usernameNote": "Type a username of 1 to 32 letters, digits, dots, dashes or underscores.",
             "passwordLabel": "Password",
             "passwordNote": "Use 8 to 64 letters, digits, spaces or symbols.",
             "cancelButton": "Cancel", "continueButton": "Continue"}, PLANS["words"])
        self.assertIn("usernameNote stands under the username from the start", PLANS["rule"])


class StoppingADeploy(unittest.TestCase):
    """duringADeploy.stopDeploying: q ends the question about a taken address,
    and is an address like any other at the first question."""

    def test_it_is_the_teachers_stop_of_the_whole_run(self):
        rule = RULES["duringADeploy"]["stopDeploying"]
        for part in ("the teacher's own stop of the whole run", "no later place is deployed to",
                     "ends as a cancelled deploy", '"Stop the deploy?" (stopQuestions.questions.deploy) is not asked',
                     "siteNameConflict and repositoryNameConflict are sent q", "nothing is sent there"):
            self.assertIn(part, rule)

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
