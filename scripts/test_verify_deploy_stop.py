#!/usr/bin/env python3
"""
verify-deploy.sh's Stop Sharing leg (#1087), the REAL functions cut from it by
their markers, against a stand-in launcher and a stand-in Cloudflare. Nothing
is sent anywhere.

A stop that cannot see every address closed says "unconfirmed", keeps the
year's marker and is finished by Try Again. The leg used to call every such
stop a failure and, two lines on, to pass "said stopped only once the address
had stopped answering" though stopped was never said (2026-12-24).

The facts of a just-published share that may come a moment late are held here
too (LateFactTests), cut by their own markers.

    python3 scripts/test_verify_deploy_stop.py
"""
import json
import re
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

import launcher_test_trail  # noqa: F401  every launcher run here keeps its trail in a temp folder (#738)

sys.dont_write_bytecode = True

import launcher_test_trail  # noqa: E402,F401

REPOSITORY = Path(__file__).resolve().parent.parent

MAIN = "https://plans.example/"
COPY = "https://copy.plans.example/"
LISTED = '{"result": [{"url": "https://copy.plans.example"}]}'

HARNESS = r'''
set -u
WORK="$1"; PLANS_MARKER="$WORK/marker.json"; PLANS_URL="@MAIN@"; PLANS_NAME=plans
MEASURED=()
ok() { echo "OK $1"; }
no() { echo "NO $1"; }
sleep() { command sleep 0.05; }
plans_api() { cat "$WORK/listed"; }
# What each address answers now is a file the stand-in launcher writes. Once
# it has said stopped, $WORK/later-main and later-copy hold one answer a look,
# in order, and then the file's again.
plan_status() {
  local which=copy next; [ "$1" = "$PLANS_URL" ] && which=main
  if [ -e "$WORK/stopped" ] && [ -s "$WORK/later-$which" ]; then
    next=$(head -n 1 "$WORK/later-$which"); tail -n +2 "$WORK/later-$which" >"$WORK/rest"; mv "$WORK/rest" "$WORK/later-$which"
    printf '%s' "$next"
  else cat "$WORK/$which"; fi
}
plans_share() {  # one line of $WORK/stops per press: exit, word, main, copy, stillOpen
  local press code word main copy open
  press=$(cat "$WORK/press"); echo $((press+1)) >"$WORK/press"
  read -r code word main copy open <<<"$(sed -n "${press}p" "$WORK/stops")"
  printf '%s' "$main" >"$WORK/main"; printf '%s' "$copy" >"$WORK/copy"
  command sleep 0.4
  echo "PLANTOIR_PLAN_STOPPED: ICS3U 2099 $PLANS_URL $word" >"$1"
  if [ "$code" = 0 ]; then : >"$WORK/stopped"; [ -e "$WORK/keeps-marker" ] || rm "$PLANS_MARKER"
  elif [ -e "$WORK/marker-after" ]; then cat "$WORK/marker-after" >"$PLANS_MARKER"
  elif [ "$open" = none ]; then echo '{"state": "stopping"}' >"$PLANS_MARKER"
  else echo "{\"state\": \"stopping\", \"stillOpen\": [\"$open\"]}" >"$PLANS_MARKER"; fi
  return "$code"
}
'''.replace("@MAIN@", MAIN)


@unittest.skipUnless(shutil.which("bash") and sys.platform != "win32", "needs bash")
class StopLegTests(unittest.TestCase):

    def run_leg(self, *stops, copy_before="200", listed=LISTED, **files):
        source = (REPOSITORY / "verify-deploy.sh").read_text(encoding="utf-8")
        found = re.search(r"^# BEGIN plans_stop_leg$.*?^# END plans_stop_leg$", source, re.S | re.M)
        self.assertIsNotNone(found, "the leg's markers moved")
        with tempfile.TemporaryDirectory() as folder:
            work = Path(folder)
            (work / "stops").write_text("\n".join(stops) + "\n")
            (work / "press").write_text("1")
            (work / "main").write_text("200")
            (work / "copy").write_text(copy_before)
            (work / "listed").write_text(listed)
            for name, text in files.items():
                (work / name.replace("_", "-")).write_text(text)
            (work / "marker.json").write_text(json.dumps({"state": "shared"}))
            script = HARNESS + found.group(0) + '\nplans_stop_leg\nprintf "MEASURED %s\\n" "${MEASURED[@]}"\n'
            done = subprocess.run(["bash", "-c", script, "leg", folder], capture_output=True, text=True, timeout=60)
            self.assertEqual(done.stderr, "")
            return done.stdout

    def test_a_stop_that_closes_at_once_passes(self):
        text = self.run_leg("0 deleted 522 404 none")
        self.assertNotIn("NO ", text)
        self.assertIn("OK Stop Sharing removed the year's marker", text)
        self.assertIn("Try Agains needed: 0", text)

    def test_an_unconfirmed_stop_that_was_true_passes_once_try_again_confirms_it(self):
        text = self.run_leg(f"1 unconfirmed 522 200 {COPY}", "0 alreadyGone 522 522 none")
        self.assertNotIn("NO ", text)
        self.assertIn(f"they were: {COPY}", text)
        self.assertNotIn("OK Stop Sharing said stopped", text, "it never said stopped")
        self.assertIn("Try Agains needed: 1", text)
        self.assertRegex(text, rf"MEASURED Stop Sharing, .*{re.escape(COPY)} last answered with the plans")

    def test_still_opens_is_wrong_when_the_check_saw_the_address_closed(self):
        text = self.run_leg(f"1 unconfirmed 522 522 {COPY}", copy_before="522")
        self.assertIn(f"NO Stop Sharing said {COPY} still opens", text)

    def test_could_not_check_is_a_failure_here(self):
        self.assertIn("NO Stop Sharing could not check", self.run_leg("1 unconfirmed 522 522 none"))

    def test_plans_that_never_close_fail(self):
        still = f"1 unconfirmed 522 200 {COPY}"
        self.assertIn("NO the plans were still open after Stop Sharing and 3 Try Agains",
                      self.run_leg(still, still, still, still))

    def test_a_refused_stop_fails(self):
        self.assertIn("NO Stop Sharing failed", self.run_leg("1 failed 200 200 none"))

    def test_stopped_while_a_copy_still_opens_fails(self):
        text = self.run_leg("0 deleted 522 200 none")
        self.assertIn(f"NO Stop Sharing said stopped while an address still answered with the plans: {COPY} (200)", text)

    def test_an_address_that_opens_again_after_stopped_fails(self):
        # Seen in the real run: the main address gave the plans again at 18 s
        # and 33 s, one look each. 200 without a password, 401 with one.
        for which, address in (("later_main", MAIN), ("later_copy", COPY)):
            for answer in ("200", "401"):
                with self.subTest(which=which, answer=answer):
                    text = self.run_leg("0 deleted 530 404 none", **{which: "530\n" * 20 + answer + "\n"})
                    self.assertRegex(text, rf"NO Stop Sharing said stopped and {re.escape(address)} answered with the plans again")
                    self.assertNotIn("OK Stop Sharing ended with every address closed", text)

    def test_addresses_that_stay_closed_after_stopped_are_watched_and_pass(self):
        text = self.run_leg("0 deleted 530 404 none", later_main="530\n" * 20 + "522\n")
        self.assertNotIn("NO ", text)
        self.assertIn("OK every address stayed closed for 60 s after Stop Sharing said stopped", text)

    def test_an_unconfirmed_stop_that_does_not_keep_the_marker_as_stopping_fails(self):
        text = self.run_leg(f"1 unconfirmed 522 200 {COPY}",
                            marker_after=json.dumps({"state": "shared", "stillOpen": [COPY]}))
        self.assertIn("NO Stop Sharing could not confirm the stop and did not keep the year's marker as stopping", text)

    def test_stopped_with_the_marker_left_behind_fails(self):
        text = self.run_leg("0 deleted 522 404 none", keeps_marker="")
        self.assertIn("NO Stop Sharing said stopped and left the year's marker", text)

    def test_no_copy_listed_fails(self):
        text = self.run_leg("0 deleted 522 404 none", listed='{"result": []}')
        self.assertIn("NO Cloudflare listed no copy of the plans", text)


FACTS = r'''
set -u
WORK="$1"; PLANS_URL="https://plans.example/"; PLANS_NAME=plans
MEASURED=(); PLANS_SHARE_OPEN=""
sleep() { echo x >>"$WORK/slept"; }
# Each ask reads the next line of its own file; the last line stays.
next() {
  local line; line=$(head -n 1 "$WORK/$1")
  if [ "$(wc -l <"$WORK/$1")" -gt 1 ]; then tail -n +2 "$WORK/$1" >"$WORK/rest"; mv "$WORK/rest" "$WORK/$1"; fi
  printf '%b' "$line"
}
plan_header() { case "$2 $1" in x-robots-tag*) next robots-tag ;; *no-such-page) next missing-share ;; *) next share ;; esac; }
curl() { next robots-txt; }
plans_api() { case "$1" in */deployments) next deployments ;; *) next project ;; esac; }
'''


@unittest.skipUnless(shutil.which("bash") and sys.platform != "win32", "needs bash")
class LateFactTests(unittest.TestCase):
    """A fact about a just-published site is asked for until it is so, and one
    that never is still fails: single fetches failed good shares twice."""

    CLOSED = '{"result": {"deployment_configs": {"production": {"fail_open": false}, "preview": {"fail_open": false}}}}'
    OPEN = CLOSED.replace("false}, \"preview", "true}, \"preview")

    def ask(self, command, open_share="", **answers):
        source = (REPOSITORY / "verify-deploy.sh").read_text(encoding="utf-8")
        found = re.search(r"^# BEGIN plans_facts$.*?^# END plans_facts$", source, re.S | re.M)
        self.assertIsNotNone(found, "the facts' markers moved")
        with tempfile.TemporaryDirectory() as folder:
            for name, lines in answers.items():
                (Path(folder) / name.replace("_", "-")).write_text("\n".join(lines) + "\n")
            script = (FACTS + found.group(0) + f'\nPLANS_SHARE_OPEN="{open_share}"\nplans_fact "it" {command}; echo "EXIT $?"\n'
                      'printf "MEASURED %s\\n" ${MEASURED[@]+"${MEASURED[@]}"}\n')
            done = subprocess.run(["bash", "-c", script, "facts", folder], capture_output=True, text=True, timeout=60)
            self.assertEqual(done.stderr, "")
            slept = Path(folder) / "slept"
            return done.stdout, len(slept.read_text().split()) if slept.exists() else 0

    def test_each_fact_late_at_first_passes_and_is_counted(self):
        two_lines = "User-agent: *\\r\\nDisallow: /\\r\\n"
        for command, answers in (
            ("plans_not_indexed", {"robots_tag": ["", "", "noindex, nofollow"]}),
            ("plans_carry_the_share", {"share": ["new"], "missing_share": ["old", "", "new"]}),
            ("plans_robots_two_lines", {"robots_txt": ["", "<html>", two_lines]}),
            ("plans_fail_closed", {"project": ["", self.OPEN, self.CLOSED]}),
            ("plans_new_share_answers", {"open_share": "old", "share": ["old", "", "new"]}),
            ("plans_one_deployment", {"deployments": ["", '{"result": [1, 2]}', '{"result": [1]}']}),
        ):
            with self.subTest(command=command):
                text, slept = self.ask(command, **answers)
                self.assertIn("EXIT 0", text)
                self.assertIn("MEASURED unit plans, it: so at ask 3, not the first", text)
                self.assertEqual(slept, 2)

    def test_a_fact_true_at_once_is_asked_once(self):
        text, slept = self.ask("plans_not_indexed", robots_tag=["noindex, nofollow"])
        self.assertIn("EXIT 0", text)
        self.assertNotIn("so at ask", text)
        self.assertEqual(slept, 0)

    def test_a_fact_that_never_comes_fails_at_the_bound(self):
        for command, answers in (
            ("plans_not_indexed", {"robots_tag": ["noindex"]}),
            ("plans_carry_the_share", {"share": [""], "missing_share": [""]}),
            ("plans_robots_two_lines", {"robots_txt": ["User-agent: *"]}),
            ("plans_fail_closed", {"project": [self.OPEN]}),
            ("plans_new_share_answers", {"open_share": "old", "share": ["old"]}),
            ("plans_one_deployment", {"deployments": ['{"result": [1, 2]}']}),
        ):
            with self.subTest(command=command):
                text, slept = self.ask(command, **answers)
                self.assertIn("EXIT 1", text)
                self.assertEqual(slept, 14)


if __name__ == "__main__":
    unittest.main()
