#!/usr/bin/env python3
"""
The tips' contract (#851): contracts/shared-rules.json → tips.

Neither app can be asked from here, so what these pin is that the contract
agrees with itself: a plain reading of its rules answers every case, every
fact decides at least one of them, every tip shows in at least one, the
sentences keep to the HIG's length and to the words a teacher may be shown,
and each Help page a tip opens exists. Each app runs the same cases against
its own function.

Pure Python with no shell, so Windows runs it as well.

    python3 -B scripts/test_tips.py
"""

import json
import re
import unittest
from pathlib import Path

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
        if tip["id"] in facts["used"] and not facts["askedForAgain"]:
            continue
        shown = [tip["id"]]
        for other in tips:
            if audience == "earlier" and other["audience"] == "withTheFirst" and other["id"] not in facts["seen"]:
                shown.append(other["id"])
        return shown
    return []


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
        after.update({"tipsAreOn": True, "seen": [], "hoursSinceLastTip": None, "askedForAgain": True})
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
                # Null only for the one that comes with whichever tip is first.
                self.assertEqual(tip["usedWhen"] is None, tip["audience"] == "withTheFirst")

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
        self.assertEqual(audiences.count("earlier") + audiences.count("withTheFirst"), 7)
        self.assertEqual(audiences.count("withTheFirst"), 1)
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


if __name__ == "__main__":
    unittest.main(verbosity=2)
