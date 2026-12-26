#!/usr/bin/env python3
"""
A Cloudflare account with no room for another website (#723, rulings 103 and
244): contracts/shared-rules.json -> fullCloudflareAccount.

Neither app can be asked from here, so what these pin is that the contract
agrees with itself: a plain reading of the list's rule and of the row's rule
answers every case, the number stands in one place, the words that other parts
of the contract share are the same words, and the code it names is the one
deploy.py reads. Each app runs the same cases against its own functions.

Pure Python with no shell and no network, so Windows runs it as well.

    python3 -B scripts/test_full_cloudflare_account.py
"""

import json
import re
import unittest
from pathlib import Path

import deploy

REPOSITORY = Path(__file__).resolve().parent.parent
MONTHS = "Jan Feb Mar Apr May Jun Jul Aug Sep Oct Nov Dec".split()
KEPT = re.compile(r"section(\d+)\.previous-(\d{4})-(\d{2})-(\d{2})_(\d{6})(?:\.\d+)?\.json")


def read_json(*parts):
    with open(REPOSITORY.joinpath(*parts), encoding="utf-8") as handle:
        return json.load(handle)


SHARED = read_json("contracts", "shared-rules.json")
BLOCK = SHARED["fullCloudflareAccount"]


def rows_of(records):
    """`list.rule` and `list.order`, read plainly."""
    in_use = set()
    for record in records:
        if record["record"] == f"section{record['section']}.json":
            in_use.add(record["name"])
    newest = {}
    for record in records:
        kept = KEPT.fullmatch(record["record"])
        if not kept or record.get("reference") or record["name"] in in_use:
            continue
        stamp = kept.group(2, 3, 4, 5)
        if record["name"] not in newest or stamp > newest[record["name"]][0]:
            newest[record["name"]] = (stamp, record)
    ordered = sorted(newest.values(), key=lambda one: (one[0], one[1]["course"], one[1]["section"]))
    rows = []
    for (year, month, day, _), record in ordered:
        rows.append([
            BLOCK["list"]["classValue"].format(**record),
            record.get("subdomain") or record["name"] + ".pages.dev",
            f"{int(day)} {MONTHS[int(month) - 1]} {year}",
        ])
    return rows


class TheList(unittest.TestCase):

    def test_the_rule_answers_every_case(self):
        for case in BLOCK["list"]["cases"]:
            with self.subTest(case["why"]):
                self.assertEqual(rows_of(case["records"]), case["rows"])

    def test_every_record_is_named_as_roll_over_names_it(self):
        for case in BLOCK["list"]["cases"]:
            for record in case["records"]:
                kept = KEPT.fullmatch(record["record"])
                if kept:
                    self.assertEqual(int(kept.group(1)), record["section"])
                else:
                    self.assertEqual(record["record"], f"section{record['section']}.json")


class TheRow(unittest.TestCase):

    def test_the_rule_answers_every_case(self):
        row = BLOCK["rollOverRow"]
        for case in row["cases"]:
            with self.subTest(case["why"]):
                enough = case["websites"] is not None and case["websites"] >= row["leastWebsites"]
                self.assertEqual(enough and case["startsANewWebsite"] and case["deploysToCloudflare"], case["shown"])

    def test_the_number_is_written_in_one_place(self):
        row = BLOCK["rollOverRow"]
        self.assertEqual(row["leastWebsites"], 90)
        counts = [case["websites"] for case in row["cases"]]
        self.assertIn(row["leastWebsites"], counts)
        self.assertIn(row["leastWebsites"] - 1, counts)
        for words in (row["value"], row["rule"], row["note"]):
            self.assertNotIn(str(row["leastWebsites"]), words)

    def test_the_value_as_drawn(self):
        self.assertEqual(
            BLOCK["rollOverRow"]["value"].format(websites=96),
            "Your account has 96 websites. It may not have room for another. "
            "You can delete an old one on Cloudflare")


class TheWords(unittest.TestCase):

    def test_the_message_as_drawn(self):
        message = BLOCK["message"]
        self.assertEqual(message["title"], "Cloudflare has no room for another website.")
        self.assertEqual([message[key] for key in message["buttons"]],
                         ["Open Cloudflare", "Delete an Old Website…", "Done"])
        self.assertIn(message["defaultButton"], message["buttons"])

    def test_the_paragraph_does_not_send_the_teacher_to_cloudflare(self):
        cases = read_json("contracts", "app-rules.json")["failureExplanations"]["cases"]
        said = [case["expect"] for case in cases if "no room for another website" in case["output"]]
        self.assertEqual(len(said), 1)
        self.assertEqual(said[0].split("\n\n")[1],
                         "Delete a website you no longer need, such as one from an earlier year. "
                         "Its address will stop working.")
        # Sharing unit plans has no such button, so its advice still does.
        self.assertTrue(deploy.ACCOUNT_FULL_ADVICE[0].startswith("On Cloudflare, delete"))

    def test_the_question_as_drawn(self):
        question = BLOCK["confirmation"]
        self.assertEqual(question["title"].format(course="ICS4U", section=1),
                         "Delete the old website of ICS4U Section 1?")
        self.assertIsNone(question["defaultButton"])
        words = SHARED["undo"]["wording"]
        self.assertEqual(question["deleteButton"], words["undoRollOverNewWebsiteDeleteButton"])
        self.assertTrue(words["undoRollOverNewWebsiteMessage"].endswith(question["message"][1:]))

    def test_the_list_deletes_by_default_and_the_question_does_not(self):
        self.assertEqual(BLOCK["list"][BLOCK["list"]["defaultButton"]], "Delete Website")
        self.assertIsNone(BLOCK["confirmation"]["defaultButton"])

    def test_the_failure_alert_waits_for_its_words(self):
        # Whoever writes the owner's words takes wordsOwed out, and puts the
        # alert's row in problemMessages, in the same commit.
        failure = BLOCK["whenItFails"]
        rows = [row["id"] for row in SHARED["problemMessages"]["messages"]]
        self.assertEqual("wordsOwed" in failure, "title" not in failure)
        self.assertEqual("title" in failure, "oldWebsiteWasNotDeleted" in rows)
        if "wordsOwed" in failure:
            self.assertEqual(set(failure), {"wordsOwed", "rule"})


class TheRest(unittest.TestCase):

    def test_the_code_is_the_one_deploy_py_reads(self):
        self.assertEqual(BLOCK["recognisedBy"]["cloudflareCode"], deploy.CF_ACCOUNT_FULL_CODE)
        self.assertFalse(BLOCK["recognisedBy"]["proven"])

    def test_a_deleted_website_is_recorded(self):
        events = [row["event"] for row in SHARED["activityTrail"]["mustRecord"]]
        self.assertEqual(events.count("old website deleted"), 1)


if __name__ == "__main__":
    unittest.main()
