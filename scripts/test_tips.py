#!/usr/bin/env python3
"""
The tips' contract (#851): contracts/shared-rules.json → tips.

Neither app can be asked from here, so what these pin is that the contract
agrees with itself: a plain reading of its rules answers every case, every
fact decides at least one of them, every tip shows in at least one, the
sentences keep to the HIG's length and to the words a teacher may be shown,
and each Help page a tip opens exists. Each app runs the same cases against
its own function.

The subject tips (#1194, tips.subjectTips) are read the same way: every code
of both provinces' lists comes to one tip or none, every place and every page
answers as its case says, and a Help page may be missing only while its tip
waits for its feature.

Pure Python with no shell, so Windows runs it as well.

    python3 -B scripts/test_tips.py
"""

import json
import os
import re
import unittest
from pathlib import Path

os.environ.setdefault("PLANTOIR_CONTRACTS_DIR", str(Path(__file__).resolve().parent.parent / "contracts"))

import circuits
import markdown_code
import models
import music
import page_features
import plots

REPOSITORY = Path(__file__).resolve().parent.parent


def read_json(*parts):
    with open(REPOSITORY.joinpath(*parts), encoding="utf-8") as handle:
        return json.load(handle)


def feature_release(version):
    """2.0.4 is of the feature release (2, 0), and "1.4 (3)" of (1, 4)."""
    numbers = version.split(" ")[0].split(".")
    return (int(numbers[0]), int(numbers[1]))


def tips_to_show(facts, tips, release):
    """`tips.rule` and `tips.releaseRule`, read plainly."""
    if not facts["tipsAreOn"] or facts["heldForThisRun"]:
        return []
    if facts["hoursSinceLastTip"] is not None and facts["hoursSinceLastTip"] < 24:
        return []
    first = feature_release(facts["firstRelease"])
    running = feature_release(facts["runningRelease"])
    audience = "new" if first == running else "earlier"
    # `release` belongs to the tips for what is new: only they retire.
    if audience == "earlier" and running != feature_release(release):
        return []
    for tip in tips:
        if tip["audience"] != audience:
            continue
        if tip["id"] in facts["seen"] or tip["id"] not in facts["placesReady"]:
            continue
        if tip["id"] in facts["used"]:
            continue
        return [tip["id"]]
    return []


def subject_tips_to_show(facts, block):
    """`tips.subjectTips.rule` and `.audienceRule`, after `tips_to_show`."""
    general = tips_to_show(facts, block["tips"], block["release"])
    if general or not facts["tipsAreOn"] or facts["heldForThisRun"]:
        return general
    if facts["hoursSinceLastTip"] is not None and facts["hoursSinceLastTip"] < 24:
        return []
    first = feature_release(facts["firstRelease"])
    running = feature_release(facts["runningRelease"])
    if first == running and "newToPlantoir" not in facts["seen"] + facts["used"]:
        return []
    for tip in block["subjectTips"]["tips"]:
        if tip["id"] in facts["seen"] + facts["used"] or tip["id"] not in facts["placesReady"]:
            continue
        return [tip["id"]]
    return []


def showing_after(case, block):
    """`tips.whenATipIsShowing`: the id showing once something has happened."""
    if case["happens"] in ("clickElsewhere", "greyed", "anotherFeatureUsed"):
        return case["showing"]
    if case["happens"] in ("placeGone", "turnedOff", "shownAgain"):
        return None
    if case["happens"] not in ("closed", "itsButton", "used"):
        raise ValueError(case["happens"])
    facts = {**block["factDefaults"], "seen": [case["showing"]], "hoursSinceLastTip": 0, **case.get("given", {})}
    running = feature_release(facts["runningRelease"])
    if feature_release(facts["firstRelease"]) == running or running != feature_release(block["release"]):
        return None
    for tip in block["tips"]:
        if tip["audience"] == "afterTheFirst" and tip["id"] not in facts["seen"]:
            return tip["id"]
    return None


def subject_tip_for(code, which, ontario, british_columbia):
    """`tips.subjectTips.whichCourse.rule`."""
    code = code.strip().upper()
    if code in british_columbia:
        found = [tip_id for tip_id, codes in which["britishColumbia"].items() if code in codes]
        return found[0] if found else None
    if code not in ontario:
        if not re.fullmatch(r".{5}[A-Z0-9]", code) or code[:5] not in ontario:
            return None
    found = [tip_id for tip_id, beginnings in which["ontario"].items() if code[:3] in beginnings]
    return found[0] if found else None


def subject_place_ready(given, which, ontario, british_columbia, waiting):
    """`tips.subjectTips.place.rule`."""
    if given["class_page_scheme"] == "numbered" or given["kept_for_reference"]:
        return None
    tip_id = subject_tip_for(given["course_code"], which, ontario, british_columbia)
    if tip_id in waiting:
        return None
    if tip_id == "showDatesInFrench":
        ready = given["selected"] == "courseSettings" and not given["locale"].startswith("fr")
    else:
        ready = given["selected"] == "section" and given["obsidianIsInstalled"]
    return tip_id if ready else None


def held_by(page):
    """`tips.subjectTips.usedInPages.holds`, for the features that are built."""
    settings = re.match(r"---\n(.*?)\n---\n", page, re.DOTALL)
    keys = settings.group(1).split("\n") if settings else []
    held = set()
    if "printable: true" in keys:
        held.add("printAPageAsAHandout")
    if page_features.runner_fences(page, "codeRunner: true" in keys):
        held.add("letStudentsRunAProgram")
    for fence in markdown_code.fenced_blocks_the_site_shows(page):
        language = (fence["info"].split() or [""])[0]
        if language == "geogebra":
            held.add("addAGeoGebraSketch")
        if language == "phet":
            held.add("addAScienceSimulation")
        if language == "mermaid" and fence["body"].split()[:1] == ["timeline"]:
            held.add("drawATimeline")
    if plots.plots_on_page(page):
        held.add("showAStatisticalPlot")
    if models.models_on_page(page) or models.embeds_on_page(page):
        held.add("showA3DModel")
    if circuits.circuits_on_page(page):
        held.add("letStudentsChangeACircuit")
    if music.tunes_on_page(page):
        held.add("writeMusicStudentsCanHear")
    for _ in markdown_code.matches_outside_code(re.compile(r"\\ce\{"), page):
        held.add("writeChemicalFormulas")
    video = re.compile(r"!\[[^\]]*\]\(https?://(?:www\.|player\.)?(?:youtube\.com|youtu\.be|vimeo\.com)/")
    for _ in markdown_code.matches_outside_code(video, page):
        held.add("putAVideoOnAPage")
    return held


def after_action(before, action):
    """`tips.actionRule`, `settingsSwitch.rule` and `helpMenu.rule`."""
    after = dict(before)
    if "shown" in action:
        after["seen"] = before["seen"] + action["shown"]
        after["hoursSinceLastTip"] = 0
    if "turnedOff" in action:
        after["tipsAreOn"] = False
    if "turnedOn" in action:
        after["tipsAreOn"] = True
    for tip_id in action.get("used", []):
        if tip_id not in after["used"]:
            after["used"] = after["used"] + [tip_id]
    if "showTipsAgain" in action:
        after = {"tipsAreOn": True, "seen": [], "hoursSinceLastTip": None, "used": []}
    return after


class TheTips(unittest.TestCase):

    def setUp(self):
        self.rules = read_json("contracts", "shared-rules.json")
        self.block = self.rules["tips"]
        self.tips = self.block["tips"]
        self.ids = [tip["id"] for tip in self.tips]

    def facts_of(self, case):
        unknown = set(case["given"]) - set(self.block["factDefaults"])
        self.assertEqual(unknown, set(), case["name"])
        return {**self.block["factDefaults"], **case["given"]}

    def test_every_case_follows_from_the_rules(self):
        for case in self.block["cases"]:
            with self.subTest(case=case["name"]):
                facts = self.facts_of(case)
                for tip_id in facts["seen"] + facts["used"] + facts["placesReady"] + case["expect"]:
                    self.assertIn(tip_id, self.ids)
                self.assertEqual(tips_to_show(facts, self.tips, self.block["release"]), case["expect"])

    def test_no_case_shows_two_tips(self):
        for case in self.block["cases"] + self.block["subjectTips"]["cases"]:
            self.assertLessEqual(len(case["expect"]), 1, case["name"])

    def test_what_is_showing_after_each_thing_that_happens(self):
        for case in self.block["whenATipIsShowing"]["cases"]:
            with self.subTest(case=case["name"]):
                self.assertIn(case["showing"], self.ids)
                self.assertIn(case["showing"], case.get("given", {}).get("seen", [case["showing"]]))
                self.assertEqual(showing_after(case, self.block), case["expect"])

    def test_every_fact_decides_a_case(self):
        self.assertEqual(set(self.block["facts"]), set(self.block["factDefaults"]))
        for fact, default in self.block["factDefaults"].items():
            deciding = []
            for case in self.block["cases"]:
                without = {**self.facts_of(case), fact: default}
                if tips_to_show(without, self.tips, self.block["release"]) != case["expect"]:
                    deciding.append(case["name"])
            self.assertTrue(deciding, f"no case turns on {fact}")

    def test_the_first_release_is_recorded_once(self):
        for case in self.block["firstReleaseCases"]:
            with self.subTest(case=case["name"]):
                answer = case["recorded"] or case["lastLaunched"] or case["running"]
                self.assertEqual(answer, case["expect"])

    def test_each_action_does_what_the_rules_say(self):
        for case in self.block["actionCases"]:
            with self.subTest(case=case["name"]):
                before = {**self.block["actionStateDefaults"], **case["before"]}
                after = {**self.block["actionStateDefaults"], **case["after"]}
                self.assertEqual(after_action(before, case["action"]), after)

    def test_every_tip_has_a_place_and_says_what_counts_as_used(self):
        for tip in self.tips:
            with self.subTest(tip=tip["id"]):
                self.assertTrue(tip["pointsAt"])
                self.assertNotIn("placeOwed", tip)
                # Null only for the one that comes after whichever tip is first.
                self.assertEqual(tip["usedWhen"] is None, tip["audience"] == "afterTheFirst")

    def test_the_switch_is_a_settings_step_on_its_pane(self):
        switch = self.block["settingsSwitch"]
        self.assertEqual((switch["pane"], switch["label"]), ("General", "Show tips"))
        steps = self.rules["undo"]["settingsSteps"]["steps"]
        self.assertEqual([row["pane"] for row in steps if row["key"] == "tipsAreOn"], ["general"])
        opens = [tip["buttonOpens"]["settings"] for tip in self.tips if "settings" in tip.get("buttonOpens", {})]
        self.assertEqual(opens, ["general"])

    def test_one_tip_for_a_new_teacher_and_seven_for_an_earlier_one(self):
        audiences = [tip["audience"] for tip in self.tips]
        self.assertEqual(audiences.count("new"), 1)
        self.assertEqual(audiences.count("earlier") + audiences.count("afterTheFirst"), 7)
        self.assertEqual(audiences.count("afterTheFirst"), 1)
        self.assertEqual(len(set(self.ids)), len(self.ids))

    def test_the_words_are_short_and_a_teachers(self):
        forbidden = self.rules["userFacingLabelWords"]["forbidden"]
        for tip in self.tips:
            with self.subTest(tip=tip["id"]):
                # HIG, Offering help: "Keep your tips to one or two sentences".
                self.assertIn(len(re.findall(r"[.!?](?:\s|$)", tip["text"])), (1, 2))
                self.assertEqual("button" in tip, "buttonOpens" in tip)
                said = " ".join([tip["title"], tip["text"], tip.get("button", "")])
                for word in re.findall(r"[a-z0-9]+", said.lower()):
                    self.assertNotIn(word, forbidden)

    def test_each_help_page_a_tip_opens_exists(self):
        for tip in self.tips:
            page = tip.get("buttonOpens", {}).get("helpPage")
            if page is not None:
                self.assertTrue((REPOSITORY / "help" / "pages" / f"{page}.md").is_file(), page)

    def test_the_trail_has_each_event(self):
        recorded = [row["event"] for row in self.rules["activityTrail"]["mustRecord"]]
        for event in self.block["trail"]["events"]:
            self.assertEqual(recorded.count(event), 1, event)


class TheSubjectTips(unittest.TestCase):
    """tips.subjectTips (#1194, ruling 235)."""

    def setUp(self):
        self.rules = read_json("contracts", "shared-rules.json")
        self.tips_block = self.rules["tips"]
        self.block = self.tips_block["subjectTips"]
        self.tips = self.block["tips"]
        self.ids = [tip["id"] for tip in self.tips]
        self.which = self.block["whichCourse"]
        self.ontario = read_json("support", "ontario_secondary_courses.json")
        self.british_columbia = read_json("support", "british_columbia_secondary_courses.json")

    def tip_for(self, code):
        return subject_tip_for(code, self.which, self.ontario, self.british_columbia)

    def test_eleven_tips_each_with_its_words_and_the_one_button(self):
        self.assertEqual(len(self.ids), 11)
        all_ids = self.ids + [tip["id"] for tip in self.tips_block["tips"]]
        self.assertEqual(len(set(all_ids)), len(all_ids))
        forbidden = self.rules["userFacingLabelWords"]["forbidden"]
        for tip in self.tips:
            with self.subTest(tip=tip["id"]):
                self.assertEqual((tip["audience"], tip["button"]), ("subject", "Show How in Help"))
                self.assertIn(len(re.findall(r"[.!?](?:\s|$)", tip["text"])), (1, 2))
                self.assertTrue(tip["pointsAt"] and tip["placeReadyWhen"] and tip["usedWhen"])
                for word in re.findall(r"[a-z0-9]+", (tip["title"] + " " + tip["text"]).lower()):
                    # The language a teacher types a program in, in the words he approved.
                    if (tip["id"], word) != ("letStudentsRunAProgram", "python"):
                        self.assertNotIn(word, forbidden)

    def test_a_help_page_is_missing_only_while_its_tip_waits(self):
        for tip in self.tips:
            page = tip["buttonOpens"]["helpPage"]
            if "waitsFor" in tip:
                self.assertRegex(tip["waitsFor"], r"^#\d+$")
            else:
                self.assertTrue((REPOSITORY / "help" / "pages" / f"{page}.md").is_file(), page)

    def test_every_code_case_is_answered(self):
        for case in self.which["cases"]:
            with self.subTest(code=case["code"]):
                self.assertEqual(self.tip_for(case["code"]), case["expect"])
        self.assertEqual({case["expect"] for case in self.which["cases"]}, set(self.ids) | {None})

    def test_no_code_comes_to_two_tips_and_every_entry_is_a_real_code(self):
        beginnings = [one for row in self.which["ontario"].values() for one in row]
        self.assertEqual(len(set(beginnings)), len(beginnings))
        self.assertEqual(set(beginnings) - {code[:3] for code in self.ontario}, set())
        codes = [one for row in self.which["britishColumbia"].values() for one in row]
        self.assertEqual(len(set(codes)), len(codes))
        self.assertEqual(set(codes) - set(self.british_columbia), set())
        self.assertEqual(set(self.which["ontario"]), set(self.ids))
        self.assertLessEqual(set(self.which["britishColumbia"]), set(self.ids))

    def test_the_ontario_beginnings_are_the_kinds_the_page_names(self):
        kinds = read_json("support", "skeletons", "families.json")["prefixes"]
        expected = {
            "showAStatisticalPlot": (["mathematics"], []),
            "addAGeoGebraSketch": (["mathematics"], ["MDM"]),
            "writeChemicalFormulas": (["chemistry"], []),
            "addAScienceSimulation": (["science", "biology", "physics", "earth-and-space", "environmental-science"], []),
            "letStudentsRunAProgram": (["computer-science"], []),
            # Not computer repair or networking.
            "letStudentsChangeACircuit": (["computer-engineering"], ["TEC", "TEN", "TET", "TEW"]),
            "showA3DModel": (["technological-design", "manufacturing"], []),
            "writeMusicStudentsCanHear": (["music"], []),
            # PLE is a credit from elsewhere.
            "putAVideoOnAPage": (["drama", "dance", "physical-education", "media-arts"], ["PLE"]),
            "drawATimeline": (["history"], []),
            "showDatesInFrench": (["french"], []),
        }
        for tip_id, (families, left_out) in expected.items():
            with self.subTest(tip=tip_id):
                named = {one for one, kind in kinds.items() if kind in families} - set(left_out)
                if tip_id == "showAStatisticalPlot":
                    named = {"MDM"}
                self.assertEqual(set(self.which["ontario"][tip_id]), named)

    def test_every_place_case_is_answered(self):
        place = self.block["place"]
        for case in place["cases"]:
            with self.subTest(case=case["name"]):
                self.assertEqual(set(case["given"]) - set(place["given"]), set())
                given = {**place["defaults"], **case["given"]}
                self.assertEqual(self.place_ready(given, self.waiting()), case["expect"])

    def waiting(self):
        return {tip["id"] for tip in self.tips if "waitsFor" in tip}

    def place_ready(self, given, waiting):
        return subject_place_ready(given, self.which, self.ontario, self.british_columbia, waiting)

    def test_a_tip_that_waits_for_its_feature_has_no_place(self):
        # A loop, so the piece that takes `waitsFor` out changes nothing here.
        for tip in self.tips:
            beginning = self.which["ontario"][tip["id"]][0]
            code = min(one for one in self.ontario if one.startswith(beginning))
            selected = "courseSettings" if tip["id"] == "showDatesInFrench" else "section"
            given = {**self.block["place"]["defaults"], "course_code": code, "selected": selected}
            with self.subTest(tip=tip["id"], code=code):
                expected = None if "waitsFor" in tip else tip["id"]
                self.assertEqual(self.place_ready(given, self.waiting()), expected)
                self.assertEqual(self.place_ready(given, self.waiting() | {tip["id"]}), None)
                self.assertEqual(self.place_ready(given, self.waiting() - {tip["id"]}), tip["id"])

    def answer(self, given):
        self.assertEqual(set(given) - set(self.tips_block["factDefaults"]), set())
        return subject_tips_to_show({**self.tips_block["factDefaults"], **given}, self.tips_block)

    def test_every_case_follows_from_the_rules(self):
        for case in self.block["cases"]:
            with self.subTest(case=case["name"]):
                self.assertEqual(self.answer(case["given"]), case["expect"])

    def test_the_eight_tips_cases_answer_as_they_did(self):
        for case in self.tips_block["cases"]:
            with self.subTest(case=case["name"]):
                self.assertEqual(self.answer(case["given"]), case["expect"])

    def test_what_is_showing_after_each_thing_that_happens(self):
        for case in self.block["showingCases"]:
            with self.subTest(case=case["name"]):
                self.assertIn(case["showing"], self.ids)
                self.assertEqual(showing_after(case, self.tips_block), case["expect"])

    def test_what_a_page_holds(self):
        pages = self.block["usedInPages"]
        for case in pages["holdsCases"]:
            with self.subTest(case=case["name"]):
                self.assertEqual(held_by(case["page"]), set(case["expect"]))
        # Every tip read from pages is named; every built one is found in a case.
        read_from_pages = set(self.ids) - {"showDatesInFrench"} | {"printAPageAsAHandout"}
        self.assertEqual(set(pages["holds"]), read_from_pages)
        waiting = self.waiting()
        found = {tip_id for case in pages["holdsCases"] for tip_id in case["expect"]}
        self.assertEqual(found, read_from_pages - waiting)

    def test_which_pages_count(self):
        pages = self.block["usedInPages"]
        for case in pages["countsCases"]:
            with self.subTest(case=case["name"]):
                self.assertEqual(set(case["given"]) - set(pages["countsDefaults"]), set())
                page = {**pages["countsDefaults"], **case["given"]}
                as_plantoir_left_it = page["putThereByPlantoir"] and page["isAsItCame"]
                counts = (page["changedSinceCountingBegan"] and not page["courseIsKeptForReference"]
                          and not as_plantoir_left_it)
                self.assertEqual(counts, case["expect"])

    def test_nothing_is_owed_and_windows_menu_ends_with_about(self):
        self.assertNotIn("usedOwed", json.dumps(self.tips_block))
        order = self.tips_block["helpMenu"]["orderOnWindows"]
        item = self.tips_block["helpMenu"]["item"]
        self.assertEqual(order[-5:], ["Report a Problem…", "-", item, "-", "About Plantoir"])


if __name__ == "__main__":
    unittest.main(verbosity=2)
